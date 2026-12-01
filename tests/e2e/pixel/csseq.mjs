// csseq: static cascade comparison of two built dists (the Tailwind move must not change which declaration wins where).
//
//   node pixel/run.mjs csseq        <distA> <distB> [--ignore-layers] [--fold-color-mix] [--fold-variants] [--json <file>] [--limit <n>]
//   node pixel/run.mjs csseq-dump   <dist> [--out <file>]
//   node pixel/run.mjs csseq-flips  <distA> <distB> [--fold-color-mix] [--fold-variants] [--audit <raw.json>] [--json <file>] [--limit <n>]
//   node pixel/run.mjs csseq-selftest
//
// A dist is a folder name below tests/e2e/.pixel/dist or an absolute path. Its CSS is read in runtime order: the stylesheets linked from
// index.html, then the lazily loaded chunks in the order in which the entry script lists them (Vite's preload map, i.e. the order in which a
// page that loads them all inserts them), then any CSS file nobody references (reported). Every file is parsed with the Lightning CSS of
// frontend/node_modules and flattened into a sequence of entries:
//
//   { ctx: [@media / @supports / @container … preludes, outer to inner], layer: 'components' | null (null = unlayered),
//     selector, spec: [a, b, c], decls: ['prop: value', … 'prop: value !important'] }
//
// One entry per selector of a selector list (".a, .b {…}" becomes two entries in the same place); consecutive entries with the same ctx, layer
// and selector are merged (cascade-equivalent, it absorbs minifier rule merging). Other at-rules (@font-face, @keyframes, @property …) are entries
// with their normalised text. "@layer a, b;" statements are entries of their own.
//
// csseq diffs two sequences (Myers) and classifies every difference: changed (same place and selector, other declarations; listed per
// declaration), moved (identical entry at another position), removed, added. --ignore-layers drops the layer from the comparison and ignores the
// "@layer …;" statements (their count is reported), so it proves "same rules, same order, only wrapped in a layer".
//
// csseq-flips answers what a pure diff cannot: whether moving rules between layers (or out of them) changes a winner. For every pair of
// entries that exist in both dists (matched by everything except the layer) and declare an overlapping property, it computes the winner in A
// and in B (importance, layer order, specificity, order of appearance) and lists the pairs whose winner differs. Pairs that can never style the
// same element are skipped: different pseudo-element, different type selector or different id on the subject compound. Everything else is
// listed for review; @media contexts are ignored (conservative: both may apply). Name-defining at-rules (@keyframes, @property, @font-face
// family+weight+style) that exist more than once are listed too, because the layer decides which one wins.
//
// --fold-variants: building blocks write their "Leicht" overrides with @variant leicht, which compiles to "X:is(html[data-design=leicht] *)"
// instead of the former "html[data-design=leicht] X". The fold maps the first form back to the second before anything is compared (see
// foldVariants). --audit <tests/e2e/.pixel/audit/<dist A>/raw.json>: the static flips are conservative (two class rules count as competing
// whenever their properties overlap); the cascade audit of dist A records which rules really competed for a property on one element of the
// state catalogue. Every flip is then classified: competed on an audited element (a real change, unless the value is the same), same
// property and value (no effect), or never competing on an audited element (only the pixel run can confirm those).
import fs from 'node:fs'
import os from 'node:os'
import path from 'node:path'
import { createRequire } from 'node:module'
import { fileURLToPath } from 'node:url'

const here = path.dirname(fileURLToPath(import.meta.url))
const FRONTEND = path.resolve(here, '..', '..', '..', 'frontend')
export const DIST_DIR = path.resolve(here, '..', '.pixel', 'dist')

let lightning
function lightningcss() {
  if (!lightning) lightning = createRequire(path.join(FRONTEND, 'package.json'))('lightningcss')
  return lightning
}

export function resolveDist(name) {
  const dir = path.isAbsolute(name) ? name : path.join(DIST_DIR, name)
  if (!fs.existsSync(path.join(dir, 'index.html'))) throw new Error(`csseq: ${dir} is not a dist (no index.html)`)
  return dir
}

// ── CSS files of a dist in runtime order ───────────────────────────────────────────────────────────────────────────────────────
export function distCssFiles(distDir) {
  const html = fs.readFileSync(path.join(distDir, 'index.html'), 'utf8')
  const files = []
  const seen = new Set()
  const add = (rel, kind) => {
    const clean = rel.replace(/^\.?\//, '')
    if (seen.has(clean)) return
    seen.add(clean)
    files.push({ file: clean, kind })
  }
  for (const m of html.matchAll(/<link\b[^>]*rel="stylesheet"[^>]*>/g)) {
    const href = /href="([^"]+)"/.exec(m[0])?.[1]
    if (href) add(href, 'entry')
  }
  const scripts = [...html.matchAll(/<script\b[^>]*type="module"[^>]*src="([^"]+)"/g)].map((m) => m[1].replace(/^\.?\//, ''))
  for (const s of scripts) {
    const js = fs.readFileSync(path.join(distDir, s), 'utf8')
    for (const m of js.matchAll(/["'`](?:\.\/|\/)?(assets\/[^"'`]+?\.css)["'`]/g)) add(m[1], 'lazy')
  }
  const assets = path.join(distDir, 'assets')
  if (fs.existsSync(assets)) {
    for (const f of fs.readdirSync(assets).sort()) if (f.endsWith('.css')) add(`assets/${f}`, 'unreferenced')
  }
  return files
}

// ── specificity and subject of a selector (Lightning CSS AST) ───────────────────────────────────────────────────────────────
function specOf(components) {
  let a = 0, b = 0, c = 0
  const maxOf = (lists) => {
    let best = [0, 0, 0]
    for (const sel of lists || []) {
      const s = specOf(sel)
      if (cmpSpec(s, best) > 0) best = s
    }
    return best
  }
  components.forEach((comp, i) => {
    switch (comp.type) {
      case 'id': a++; break
      case 'class': case 'attribute': b++; break
      case 'type': c++; break
      case 'pseudo-element': c++; break
      case 'pseudo-class': {
        const k = comp.kind
        if (k === 'where') break
        if (k === 'is' || k === 'not' || k === 'has' || k === 'any' || k === 'matches') {
          const s = maxOf(comp.selectors); a += s[0]; b += s[1]; c += s[2]; break
        }
        if (k === 'scope' && i === 0) break // implicit anchor of a relative selector inside :has()
        if ((k === 'nth-child' || k === 'nth-last-child') && comp.of) {
          const s = maxOf(comp.of); a += s[0]; b += s[1] + 1; c += s[2]; break
        }
        b++; break
      }
      default: break // universal, combinator, namespace, nesting
    }
  })
  return [a, b, c]
}
export function cmpSpec(x, y) { return x[0] - y[0] || x[1] - y[1] || x[2] - y[2] }

// The compound after the last combinator: what the rule styles
// requiresClassOrId / requiresClass: the element must carry a class or an id / a class (directly or in every branch of an :is()/:matches() in the compound);
// root: the element is <html> (type html or :root)
function subjectOf(components) {
  let start = 0
  components.forEach((comp, i) => { if (comp.type === 'combinator') start = i + 1 })
  const subj = { type: null, id: null, pseudo: null, requiresClassOrId: false, requiresClass: false, root: false, hasClass: false, groups: [] }
  for (const comp of components.slice(start)) {
    if (comp.type === 'type') subj.type = comp.name.toLowerCase()
    else if (comp.type === 'id') { subj.id = comp.name; subj.requiresClassOrId = true }
    else if (comp.type === 'class') { subj.requiresClassOrId = true; subj.requiresClass = true; subj.hasClass = true }
    else if (comp.type === 'pseudo-element') subj.pseudo = comp.kind === 'custom' ? `custom:${comp.name}` : comp.kind + (comp.value ? `:${comp.value}` : '')
    else if (comp.type === 'pseudo-class' && comp.kind === 'root') subj.root = true
    else if (comp.type === 'pseudo-class' && ['is', 'matches', 'any', 'where'].includes(comp.kind) && comp.selectors?.length) {
      const branches = comp.selectors.map((s) => subjectOf(s))
      subj.groups.push(branches)
      if (branches.every((b) => b.requiresClassOrId)) subj.requiresClassOrId = true
      if (branches.every((b) => b.requiresClass)) subj.requiresClass = true
    }
  }
  if (subj.type === 'html') subj.root = true
  return subj
}

// ── flatten one stylesheet ─────────────────────────────────────────────────────────────────────────────────────────────────────
const WRAPPERS = new Set(['media', 'supports', 'container', 'starting-style', 'scope', 'document', '-moz-document'])

// The text of the built CSS is parsed into its rule tree here (strings, escapes and parentheses respected); Lightning CSS parses the same
// file once and supplies the selector lists in document order, from which specificity and subject come. Both must agree on the number of
// style rules and selectors, otherwise the file is refused.
export function flattenCss(code, file) {
  const { transform } = lightningcss()
  const astSelectors = []
  const res = transform({
    filename: file, code: Buffer.from(code), minify: false, errorRecovery: true,
    visitor: { Rule: { style(rule) { astSelectors.push(rule.value.selectors) } } },
  })
  const problems = (res.warnings || []).map((w) => `${file}: Lightning CSS: ${w.message} (line ${w.loc?.line})`)
  const entries = []
  let anon = 0
  let styleNo = 0
  const walk = (text, ctx, layer) => {
    for (const node of parseRules(text, file)) {
      if (node.at) {
        const name = node.at.toLowerCase()
        if (name === 'layer' && node.body === null) {
          entries.push({ kind: 'layer-statement', ctx: [...ctx], layer, selector: `@layer ${node.prelude.split(',').map((s) => s.trim()).join(', ')}`, spec: null, decls: [], file })
        } else if (name === 'layer') {
          const n = node.prelude.trim() || `<anonymous ${++anon}>`
          walk(node.body, ctx, layer ? `${layer}.${n}` : n)
        } else if (WRAPPERS.has(name)) {
          walk(node.body, [...ctx, norm(`@${node.at} ${node.prelude}`)], layer)
        } else if (name === 'charset') {
          // encoding only
        } else {
          const text = norm(node.body === null ? `@${node.at} ${node.prelude};` : `@${node.at} ${node.prelude}{${node.body}}`)
          entries.push({ kind: 'at', atType: name.replace(/^-\w+-/, ''), ctx: [...ctx], layer, selector: norm(`@${node.at} ${node.prelude}`), spec: null, decls: [text], file })
        }
        continue
      }
      const sels = splitTop(node.prelude, ',').map(norm)
      const ast = astSelectors[styleNo++]
      if (!ast) throw new Error(`csseq: ${file}: Lightning CSS saw fewer style rules than the text parser (at "${node.prelude.slice(0, 80)}")`)
      if (ast.length !== sels.length) throw new Error(`csseq: ${file}: selector count differs for "${node.prelude.slice(0, 120)}" (text ${sels.length}, Lightning CSS ${ast.length})`)
      if (/[{}]/.test(stripStrings(node.body))) problems.push(`${file}: nested rules inside "${node.prelude.slice(0, 80)}" are not flattened`)
      const decls = splitTop(node.body, ';').map(normDecl).filter(Boolean)
      sels.forEach((selector, i) => entries.push({ kind: 'style', ctx: [...ctx], layer, selector, spec: specOf(ast[i]), subject: subjectOf(ast[i]), decls, file }))
    }
  }
  walk(code, [], null)
  if (styleNo !== astSelectors.length) throw new Error(`csseq: ${file}: text parser found ${styleNo} style rules, Lightning CSS ${astSelectors.length}`)
  return { entries, problems }
}

// One level of a rule list: [{ at: name|null, prelude, body: string|null }]
function parseRules(text, file) {
  const nodes = []
  let i = 0
  const n = text.length
  while (i < n) {
    while (i < n && /\s/.test(text[i])) i++
    if (i >= n) break
    if (text.startsWith('/*', i)) { const e = text.indexOf('*/', i + 2); i = e < 0 ? n : e + 2; continue }
    const start = i
    let at = null
    if (text[i] === '@') {
      const m = /^@([-\w]+)/.exec(text.slice(i, i + 64))
      at = m[1]
      i += m[0].length
    }
    // prelude up to a top-level "{" or ";"
    const preStart = i
    let paren = 0, quote = null, end = -1, kind = null
    for (; i < n; i++) {
      const ch = text[i]
      if (quote) { if (ch === '\\') i++; else if (ch === quote) quote = null; continue }
      if (ch === '"' || ch === "'") quote = ch
      else if (ch === '\\') i++
      else if (ch === '(' || ch === '[') paren++
      else if (ch === ')' || ch === ']') paren--
      else if (paren === 0 && (ch === '{' || ch === ';')) { end = i; kind = ch; break }
    }
    if (end < 0) throw new Error(`csseq: ${file}: unterminated rule at offset ${start}: "${text.slice(start, start + 80)}"`)
    const prelude = text.slice(preStart, end).trim()
    if (kind === ';') {
      if (!at) throw new Error(`csseq: ${file}: stray declaration at top level: "${text.slice(start, end + 1)}"`)
      nodes.push({ at, prelude, body: null })
      i = end + 1
      continue
    }
    // matching "}"
    let depth = 0
    quote = null
    let close = -1
    for (let j = end; j < n; j++) {
      const ch = text[j]
      if (quote) { if (ch === '\\') j++; else if (ch === quote) quote = null; continue }
      if (ch === '"' || ch === "'") quote = ch
      else if (ch === '\\') j++
      else if (ch === '{') depth++
      else if (ch === '}') { depth--; if (depth === 0) { close = j; break } }
    }
    if (close < 0) throw new Error(`csseq: ${file}: unbalanced braces after "${text.slice(start, start + 80)}"`)
    nodes.push({ at, prelude, body: text.slice(end + 1, close) })
    i = close + 1
  }
  return nodes
}

// Merge consecutive entries with the same ctx, layer and selector (cascade-equivalent)
function coalesce(entries) {
  const out = []
  for (const e of entries) {
    const prev = out[out.length - 1]
    if (prev && e.kind === 'style' && prev.kind === 'style' && prev.layer === e.layer && prev.selector === e.selector && prev.ctx.join('\u0000') === e.ctx.join('\u0000')) {
      prev.decls = [...prev.decls, ...e.decls]
      prev.merged = (prev.merged || 1) + 1
    } else out.push({ ...e })
  }
  return out
}

// foldColorMix: undo Tailwind's color-mix() polyfill before flattening (see unpolyfillColorMix) and put the declarations of every entry
// into a canonical order (stable sort by property family), because Lightning CSS orders the split parts of a rule differently.
export function flattenDist(name, { foldColorMix = false, foldVariants = false } = {}) {
  const dir = resolveDist(name)
  const files = distCssFiles(dir)
  const all = []
  const problems = []
  let folded = 0
  for (const f of files) {
    let code = fs.readFileSync(path.join(dir, f.file), 'utf8')
    if (foldColorMix) {
      const u = unpolyfillColorMix(code, f.file)
      code = u.code
      folded += u.folded.length
      f.folded = u.folded
      problems.push(...u.problems)
    }
    const r = flattenCss(code, f.file)
    f.entries = r.entries.length
    all.push(...r.entries)
    problems.push(...r.problems)
    if (f.kind === 'unreferenced') problems.push(`${f.file}: CSS file not referenced by index.html or the entry script (appended at the end)`)
  }
  const variantsFolded = foldVariants ? foldVariantForms(all) : 0
  const entries = coalesce(all)
  if (foldColorMix) for (const e of entries) if (e.kind === 'style') e.decls = canonicalDecls(e.decls)
  entries.forEach((e, i) => { e.index = i })
  return { name, dir, files, entries, problems, folded, variantsFolded }
}

// "X:is(html[data-design=leicht] *)" (the @variant leicht form) -> "html[data-design=leicht] X" (the written form it replaces).
// Equivalent: <html> is the root and an ancestor of every other element, so ":is(html[data-design=leicht] *)" on any compound only asks
// "does the root carry data-design=leicht", the same global condition as the leading "html[data-design=leicht] " compound; no selector of
// the app styles <html> itself through a class (it never has one). Specificity is identical: :is() counts its argument, html[…] * = (0,1,1),
// exactly what the leading compound adds. Specificity and subject are taken from the original selector, so nothing else changes.
const LEICHT_VARIANT = ':is(html[data-design=leicht] *)'
function foldVariantForms(entries) {
  let n = 0
  for (const e of entries) {
    if (e.kind !== 'style' || !e.selector.includes(LEICHT_VARIANT)) continue
    e.selector = `html[data-design=leicht] ${e.selector.split(LEICHT_VARIANT).join('')}`
    n++
  }
  return n
}

// ── Tailwind's color-mix() polyfill, undone ────────────────────────────────────────────────────────────────────────────────────
// Tailwind 4 (core, independent of its "optimize" option) rewrites every declaration whose value contains color-mix() into a fallback
// plus an @supports copy: `.x{border:1px solid var(--c-info);@supports (color: color-mix(in lab, red, red)){border:1px solid color-mix(…)}}`.
// Lightning CSS then lowers the nesting by splitting the rule: `.x{…border:<fallback>}@supports (…){.x{border:<color-mix>}}.x{<rest>}`.
// In every browser that supports color-mix() the @supports copy wins (same selector, same layer, later), so the result is the original
// declaration. This fold reverses exactly that pattern and nothing else: the @supports rule must hold one style rule with the same selector
// text as the rule right before it, every declaration must contain color-mix(), and the rule before must hold a declaration of the same
// property whose value is Tailwind's fallback (each color-mix() replaced by its first colour argument). A following rule with the same
// selector text (the rest of the split rule) is merged back. Anything that does not match is left alone (and then shows up in the diff).
const SUPPORTS_COLOR_MIX = '(color:color-mix(inlab,red,red))'
export function unpolyfillColorMix(code, file) {
  const folded = []
  const problems = []
  const squash = (s) => s.replace(/\s+/g, '')
  const walk = (text) => {
    const out = []
    for (const node of parseRules(text, file)) {
      if (node.at && node.body !== null && WRAPPERS_AND_LAYER.has(node.at.toLowerCase())) {
        const isPolyfill = node.at.toLowerCase() === 'supports' && squash(node.prelude) === SUPPORTS_COLOR_MIX
        if (isPolyfill) {
          const inner = parseRules(node.body, file)
          const prev = out[out.length - 1]
          if (inner.length === 1 && !inner[0].at && prev && !prev.at && squash(prev.prelude) === squash(inner[0].prelude)) {
            const decls = splitTop(inner[0].body, ';').map((d) => d.trim()).filter(Boolean)
            const prevDecls = splitTop(prev.body, ';').map((d) => d.trim()).filter(Boolean)
            let ok = decls.length > 0
            for (const d of decls) {
              const i = d.indexOf(':')
              const prop = d.slice(0, i).trim().toLowerCase()
              const value = d.slice(i + 1)
              if (!value.includes('color-mix(')) { ok = false; break }
              const fb = squash(colorMixFallback(value))
              let k = -1
              for (let j = prevDecls.length - 1; j >= 0; j--) {
                const pj = prevDecls[j]
                const pi = pj.indexOf(':')
                if (pj.slice(0, pi).trim().toLowerCase() === prop && squash(pj.slice(pi + 1)) === fb) { k = j; break }
              }
              if (k < 0) { ok = false; break }
              prevDecls[k] = d
            }
            if (ok) {
              prev.body = prevDecls.join(';')
              prev.folded = true
              folded.push({ selector: norm(prev.prelude), decls: decls.map(normDecl) })
              continue
            }
            problems.push(`${file}: @supports color-mix block after "${prev.prelude.slice(0, 80)}" does not match Tailwind's polyfill pattern; left as is`)
          }
        }
        out.push({ ...node, body: walk(node.body) })
        continue
      }
      const prev = out[out.length - 1]
      if (!node.at && prev && !prev.at && prev.folded && squash(prev.prelude) === squash(node.prelude)) {
        prev.body = [prev.body, node.body].filter((b) => b.trim()).join(';')
        continue
      }
      out.push({ ...node })
    }
    return out.map((n) => (n.at ? (n.body === null ? `@${n.at} ${n.prelude};` : `@${n.at} ${n.prelude}{${n.body}}`) : `${n.prelude}{${n.body}}`)).join('')
  }
  return { code: walk(code), folded, problems }
}
const WRAPPERS_AND_LAYER = new Set([...WRAPPERS, 'layer'])
// Tailwind's fallback: every color-mix(in <space>, A [p%], B [q%]) becomes A without its percentage
function colorMixFallback(value) {
  let out = ''
  let i = 0
  while (i < value.length) {
    const at = value.indexOf('color-mix(', i)
    if (at < 0) { out += value.slice(i); break }
    out += value.slice(i, at)
    let depth = 0, j = at + 'color-mix'.length
    for (; j < value.length; j++) {
      if (value[j] === '(') depth++
      else if (value[j] === ')') { depth--; if (depth === 0) break }
    }
    const args = splitTop(value.slice(at + 'color-mix('.length, j), ',')
    out += (args[1] ?? '').trim().replace(/\s*[\d.]+%$/, '')
    i = j + 1
  }
  return out
}
// Stable sort by property family: declarations of one family (shorthand, longhands, vendor forms, logical forms) keep their order, the
// families are ordered by name. Declarations of different families never override each other, so the cascade is unchanged.
function family(prop) {
  if (prop.startsWith('--')) return prop
  const p = prop.replace(/^-(webkit|moz|ms)-/, '')
  if (/^(top|right|bottom|left|inset)(-|$)/.test(p)) return 'inset'
  if (p === 'line-height' || /^font(-|$)/.test(p)) return 'font'
  if (/^(align|justify|place)-/.test(p)) return 'place'
  if (/^(row-gap|column-gap|gap|grid-gap|grid-row-gap|grid-column-gap)$/.test(p)) return 'gap'
  if (/^(width|height|inline-size|block-size|min-|max-)/.test(p)) return 'size'
  return p.split('-')[0]
}
function canonicalDecls(decls) {
  if (decls.some((d) => /^all:/.test(d))) return decls
  return decls.map((d, i) => ({ d, i, f: family(d.slice(0, d.indexOf(':')).trim()) }))
    .sort((a, b) => (a.f < b.f ? -1 : a.f > b.f ? 1 : a.i - b.i)).map((x) => x.d)
}

// ── text helpers ─────────────────────────────────────────────────────────────────────────────────────────────────────────────────
function splitTop(text, sep) {
  const parts = []
  let paren = 0, quote = null, start = 0
  for (let i = 0; i < text.length; i++) {
    const ch = text[i]
    if (quote) { if (ch === '\\') i++; else if (ch === quote) quote = null; continue }
    if (ch === '"' || ch === "'") quote = ch
    else if (ch === '\\') i++
    else if (ch === '(' || ch === '[' || ch === '{') paren++
    else if (ch === ')' || ch === ']' || ch === '}') paren--
    else if (ch === sep && paren === 0) { parts.push(text.slice(start, i)); start = i + 1 }
  }
  parts.push(text.slice(start))
  return parts
}
const stripStrings = (s) => s.replace(/"(?:\\.|[^"\\])*"|'(?:\\.|[^'\\])*'/g, '""')
const norm = (s) => s.replace(/\s+/g, ' ').trim()
function normDecl(d) {
  const t = d.trim()
  if (!t) return ''
  const i = t.indexOf(':')
  if (i < 0) return norm(t)
  let value = norm(t.slice(i + 1))
  const imp = /\s*!\s*important$/i.test(value)
  if (imp) value = value.replace(/\s*!\s*important$/i, '')
  return `${t.slice(0, i).trim().toLowerCase()}: ${value}${imp ? ' !important' : ''}`
}

// ── diff ──────────────────────────────────────────────────────────────────────────────────────────────────────────────────────
const SEP = ' ¦ '
function entryKey(e, ignoreLayers) {
  return [e.ctx.join(' » '), ignoreLayers ? '' : (e.layer ?? '<unlayered>'), e.selector, e.decls.join('; ')].join(SEP)
}
function placeKey(e, ignoreLayers) {
  return [e.ctx.join(' » '), ignoreLayers ? '' : (e.layer ?? '<unlayered>'), e.selector].join(SEP)
}
export function describe(e) {
  const ctx = e.ctx.length ? `${e.ctx.join(' » ')} › ` : ''
  const layer = e.layer ? `[${e.layer}] ` : '[unlayered] '
  const spec = e.spec ? ` (${e.spec.join(',')})` : ''
  return `#${e.index} ${layer}${ctx}${e.selector}${spec} { ${e.decls.join('; ')} }`
}

// Myers diff on two key arrays; returns ops [{op:'eq'|'del'|'ins', a?, b?}]
function myers(A, B) {
  const n = A.length, m = B.length
  let pre = 0
  while (pre < n && pre < m && A[pre] === B[pre]) pre++
  let suf = 0
  while (suf < n - pre && suf < m - pre && A[n - 1 - suf] === B[m - 1 - suf]) suf++
  const a = A.slice(pre, n - suf), b = B.slice(pre, m - suf)
  const N = a.length, M = b.length, MAX = N + M
  const ops = []
  for (let i = 0; i < pre; i++) ops.push({ op: 'eq', a: i, b: i })
  const mid = []
  if (N === 0) for (let j = 0; j < M; j++) mid.push({ op: 'ins', b: pre + j })
  else if (M === 0) for (let i = 0; i < N; i++) mid.push({ op: 'del', a: pre + i })
  else {
    const off = MAX + 1
    let v = new Int32Array(2 * MAX + 3)
    const trace = []
    let found = -1
    for (let d = 0; d <= MAX && found < 0; d++) {
      trace.push(v.slice(off - d - 1, off + d + 2))
      for (let k = -d; k <= d; k += 2) {
        let x = (k === -d || (k !== d && v[off + k - 1] < v[off + k + 1])) ? v[off + k + 1] : v[off + k - 1] + 1
        let y = x - k
        while (x < N && y < M && a[x] === b[y]) { x++; y++ }
        v[off + k] = x
        if (x >= N && y >= M) { found = d; break }
      }
    }
    // backtrack
    let x = N, y = M
    const rev = []
    for (let d = found; d > 0; d--) {
      const vp = trace[d] // v before step d, window [-d-1 .. d+1]
      const get = (k) => vp[k + d + 1]
      const k = x - y
      const prevK = (k === -d || (k !== d && get(k - 1) < get(k + 1))) ? k + 1 : k - 1
      const prevX = get(prevK)
      const prevY = prevX - prevK
      while (x > prevX && y > prevY) { rev.push({ op: 'eq', a: pre + x - 1, b: pre + y - 1 }); x--; y-- }
      if (x === prevX) rev.push({ op: 'ins', b: pre + y - 1 })
      else rev.push({ op: 'del', a: pre + x - 1 })
      x = prevX; y = prevY
    }
    while (x > 0 && y > 0) { rev.push({ op: 'eq', a: pre + x - 1, b: pre + y - 1 }); x--; y-- }
    mid.push(...rev.reverse())
  }
  ops.push(...mid)
  for (let i = 0; i < suf; i++) ops.push({ op: 'eq', a: n - suf + i, b: m - suf + i })
  return ops
}

export function diffDists(A, B, { ignoreLayers = false } = {}) {
  const keep = (e) => !(ignoreLayers && e.kind === 'layer-statement')
  const ea = A.entries.filter(keep), eb = B.entries.filter(keep)
  const ka = ea.map((e) => entryKey(e, ignoreLayers)), kb = eb.map((e) => entryKey(e, ignoreLayers))
  const ops = myers(ka, kb)
  let equal = 0
  const dels = [], inss = []
  // group into hunks so that a removed and an added entry at the same place become "changed"
  const changed = []
  let hunk = { del: [], ins: [] }
  const flush = () => {
    const insByPlace = new Map()
    for (const j of hunk.ins) {
      const p = placeKey(eb[j], ignoreLayers)
      if (!insByPlace.has(p)) insByPlace.set(p, [])
      insByPlace.get(p).push(j)
    }
    const usedIns = new Set()
    for (const i of hunk.del) {
      const list = insByPlace.get(placeKey(ea[i], ignoreLayers))
      const j = list?.find((x) => !usedIns.has(x))
      if (j !== undefined) {
        usedIns.add(j)
        const da = ea[i].decls, db = eb[j].decls
        const removedDecls = da.filter((d) => !db.includes(d))
        const addedDecls = db.filter((d) => !da.includes(d))
        changed.push({ a: ea[i], b: eb[j], removedDecls, addedDecls, reordered: !removedDecls.length && !addedDecls.length })
      } else dels.push(i)
    }
    for (const j of hunk.ins) if (!usedIns.has(j)) inss.push(j)
    hunk = { del: [], ins: [] }
  }
  for (const o of ops) {
    if (o.op === 'eq') { if (hunk.del.length || hunk.ins.length) flush(); equal++ }
    else if (o.op === 'del') hunk.del.push(o.a)
    else hunk.ins.push(o.b)
  }
  flush()
  // moved: an identical entry removed in one place and added in another
  const insByKey = new Map()
  for (const j of inss) {
    if (!insByKey.has(kb[j])) insByKey.set(kb[j], [])
    insByKey.get(kb[j]).push(j)
  }
  const moved = [], removed = []
  const usedMoved = new Set()
  for (const i of dels) {
    const j = insByKey.get(ka[i])?.find((x) => !usedMoved.has(x))
    if (j !== undefined) { usedMoved.add(j); moved.push({ a: ea[i], b: eb[j] }) } else removed.push(ea[i])
  }
  let added = inss.filter((j) => !usedMoved.has(j)).map((j) => eb[j])
  // relayered (full mode only): the same entry, but in another layer (or moved out of / into a layer); position may differ too
  const relayered = []
  let stillRemoved = removed
  if (!ignoreLayers) {
    const addByKey = new Map()
    for (const e of added) {
      const k = entryKey(e, true)
      if (!addByKey.has(k)) addByKey.set(k, [])
      addByKey.get(k).push(e)
    }
    const used = new Set()
    stillRemoved = []
    for (const e of removed) {
      const m = addByKey.get(entryKey(e, true))?.find((x) => !used.has(x))
      if (m) { used.add(m); relayered.push({ a: e, b: m }) } else stillRemoved.push(e)
    }
    added = added.filter((e) => !used.has(e))
  }
  // several A rules with the same selector that the minifier merged into one B rule after a move made them adjacent
  // (full mode: relayered when the layer changed, else moved; --ignore-layers: moved)
  {
    const used = new Set()
    const gone = new Set()
    for (const b of added) {
      const cands = stillRemoved.filter((e) => !gone.has(e) && e.kind === 'style' && b.kind === 'style' && e.selector === b.selector && e.ctx.join('\u0000') === b.ctx.join('\u0000'))
      let hit = null
      for (let i = 0; i < cands.length && !hit; i++) {
        const decls = []
        for (let j = i; j < cands.length && decls.length < b.decls.length; j++) {
          decls.push(...cands[j].decls)
          if (j > i && decls.length === b.decls.length && decls.every((d, k) => d === b.decls[k])) hit = cands.slice(i, j + 1)
        }
      }
      if (hit) {
        for (const e of hit) gone.add(e)
        used.add(b)
        const m = { a: hit[0], b, merged: hit }
        if (!ignoreLayers && hit.some((e) => e.layer !== b.layer)) relayered.push(m)
        else moved.push(m)
      }
    }
    stillRemoved = stillRemoved.filter((e) => !gone.has(e))
    added = added.filter((e) => !used.has(e))
  }
  const layerStatements = { a: A.entries.length - ea.length, b: B.entries.length - eb.length }
  const identical = !changed.length && !moved.length && !stillRemoved.length && !added.length && !relayered.length
  return {
    mode: ignoreLayers ? 'ignore-layers' : 'full', identical,
    counts: { a: ea.length, b: eb.length, equal, changed: changed.length, moved: moved.length, relayered: relayered.length, removed: stillRemoved.length, added: added.length, ignoredLayerStatements: layerStatements },
    changed, moved, relayered, removed: stillRemoved, added,
  }
}

export function layerSummary(D) {
  const s = {}
  for (const e of D.entries) {
    const k = e.layer ?? '<unlayered>'
    s[k] = (s[k] || 0) + 1
  }
  return s
}

export function formatDiff(A, B, r, limit = 200) {
  const lines = []
  lines.push(`[csseq] A = ${A.name}: ${A.entries.length} entries from ${A.files.map((f) => `${f.file} (${f.kind}, ${f.entries})`).join(', ')}`)
  lines.push(`[csseq] B = ${B.name}: ${B.entries.length} entries from ${B.files.map((f) => `${f.file} (${f.kind}, ${f.entries})`).join(', ')}`)
  lines.push(`[csseq] layers A ${JSON.stringify(layerSummary(A))}, B ${JSON.stringify(layerSummary(B))}`)
  for (const p of [...A.problems.map((x) => `A ${x}`), ...B.problems.map((x) => `B ${x}`)]) lines.push(`[csseq] note: ${p}`)
  const c = r.counts
  lines.push(`[csseq] mode ${r.mode}: ${c.equal} equal, ${c.changed} changed, ${c.moved} moved, ${c.relayered ?? 0} relayered, ${c.removed} removed, ${c.added} added` +
    (r.mode === 'ignore-layers' ? ` (ignored @layer statements: A ${c.ignoredLayerStatements.a}, B ${c.ignoredLayerStatements.b})` : ''))
  let n = 0
  const out = (s) => { if (n++ < limit) lines.push(s) }
  for (const ch of r.changed) {
    out(`  changed  A${describe(ch.a)}`)
    out(`        -> B${describe(ch.b)}`)
    for (const d of ch.removedDecls) out(`           - ${d}`)
    for (const d of ch.addedDecls) out(`           + ${d}`)
    if (ch.reordered) out('           (same declarations, other order)')
  }
  for (const m of r.moved) out(`  moved    A${m.merged ? m.merged.map((e) => describe(e)).join(' + A') : describe(m.a)}  ->  B#${m.b.index}${m.merged ? ` (${m.merged.length} rules merged into one)` : ''}`)
  if (r.relayered?.length) {
    const byMove = {}
    for (const m of r.relayered) { const k = `${m.a.layer ?? '<unlayered>'} -> ${m.b.layer ?? '<unlayered>'}`; byMove[k] = (byMove[k] || 0) + 1 }
    lines.push(`[csseq] relayered: ${JSON.stringify(byMove)}`)
    for (const m of r.relayered) out(`  relayer  A${m.merged ? m.merged.map((e) => describe(e)).join(' + A') : describe(m.a)}  ->  B#${m.b.index} [${m.b.layer ?? 'unlayered'}]${m.merged ? ` (${m.merged.length} rules merged into one)` : ''}`)
  }
  for (const e of r.removed) out(`  removed  A${describe(e)}`)
  for (const e of r.added) out(`  added    B${describe(e)}`)
  if (n > limit) lines.push(`  … ${n - limit} more lines (raise --limit)`)
  lines.push(`[csseq] ${r.identical ? 'IDENTICAL' : 'DIFFERENT'}`)
  return lines.join('\n')
}

// ── precedence flips (layer moves) ─────────────────────────────────────────────────────────────────────────────────────────────
// Longhand families: a declaration of the shorthand and one of its longhands interact
const SHORTHAND_EXTRA = {
  inset: ['top', 'right', 'bottom', 'left'], font: ['line-height', 'font-size', 'font-family', 'font-weight', 'font-style', 'font-variant', 'font-stretch'],
  'place-items': ['align-items', 'justify-items'], 'place-content': ['align-content', 'justify-content'], 'place-self': ['align-self', 'justify-self'],
  gap: ['row-gap', 'column-gap'], overflow: ['overflow-x', 'overflow-y'], 'text-decoration': ['text-decoration-line', 'text-decoration-color', 'text-decoration-style', 'text-decoration-thickness'],
  flex: ['flex-grow', 'flex-shrink', 'flex-basis'], 'flex-flow': ['flex-direction', 'flex-wrap'], all: ['*'],
  'grid-area': ['grid-row-start', 'grid-row-end', 'grid-column-start', 'grid-column-end'], columns: ['column-width', 'column-count'],
}
// Shorthands whose longhands do not carry their name as a prefix (border-color -> border-top-color …), and the logical properties with
// their physical twins (the app is left-to-right and horizontal: inline = left/right, block = top/bottom)
const SIDES = { top: 'block-start', right: 'inline-end', bottom: 'block-end', left: 'inline-start' }
for (const kind of ['color', 'width', 'style']) SHORTHAND_EXTRA[`border-${kind}`] = Object.keys(SIDES).map((s) => `border-${s}-${kind}`)
SHORTHAND_EXTRA['border-radius'] = ['border-top-left-radius', 'border-top-right-radius', 'border-bottom-right-radius', 'border-bottom-left-radius']
for (const [phys, logical] of Object.entries(SIDES)) {
  for (const base of ['margin', 'padding', 'scroll-margin', 'scroll-padding']) (SHORTHAND_EXTRA[`${base}-${logical}`] ??= []).push(`${base}-${phys}`)
  ;(SHORTHAND_EXTRA[`inset-${logical}`] ??= []).push(phys)
  ;(SHORTHAND_EXTRA[`border-${logical}`] ??= []).push(`border-${phys}`, ...['color', 'width', 'style'].map((k) => `border-${phys}-${k}`))
  for (const k of ['color', 'width', 'style']) (SHORTHAND_EXTRA[`border-${logical}-${k}`] ??= []).push(`border-${phys}-${k}`)
}
for (const [axis, sides] of [['inline', ['left', 'right']], ['block', ['top', 'bottom']]]) {
  for (const base of ['margin', 'padding', 'scroll-margin', 'scroll-padding']) SHORTHAND_EXTRA[`${base}-${axis}`] = sides.map((s) => `${base}-${s}`)
  SHORTHAND_EXTRA[`inset-${axis}`] = [...sides]
  SHORTHAND_EXTRA[`border-${axis}`] = sides.flatMap((s) => [`border-${s}`, ...['color', 'width', 'style'].map((k) => `border-${s}-${k}`)])
  for (const k of ['color', 'width', 'style']) SHORTHAND_EXTRA[`border-${axis}-${k}`] = sides.map((s) => `border-${s}-${k}`)
}
// Same prefix, but not shorthand and longhand of each other
const NOT_LONGHAND = new Set(['color|color-scheme', 'outline|outline-offset', 'overflow|overflow-wrap', 'overflow|overflow-anchor', 'border|border-collapse',
  'border|border-spacing', 'content|content-visibility', 'column|columns', 'font|font-feature-settings', 'font|font-variation-settings',
  // "flex" sets only grow, shrink and basis; text-decoration, background, mask and overflow do not reset these longhands of their prefix
  'flex|flex-direction', 'flex|flex-wrap', 'flex|flex-flow', 'text-decoration|text-decoration-skip-ink', 'background|background-blend-mode',
  'mask|mask-type', 'overflow|overflow-clip-margin'])
export function propsOverlap(p, q) {
  if (p === q) return true
  if (p.startsWith('--') || q.startsWith('--')) return false
  const strip = (x) => x.replace(/^-(webkit|moz|ms)-/, '')
  const a = strip(p), b = strip(q)
  if (a === b) return true
  if (NOT_LONGHAND.has(`${a}|${b}`) || NOT_LONGHAND.has(`${b}|${a}`)) return false
  // the radius properties share the "border" prefix but are no longhands of border, border-top …: only radius meets radius
  if (/radius/.test(a) !== /radius/.test(b)) return false
  if (b.startsWith(`${a}-`) || a.startsWith(`${b}-`)) return true
  if (SHORTHAND_EXTRA[a]?.includes(b) || SHORTHAND_EXTRA[b]?.includes(a)) return true
  if (a === 'all' || b === 'all') return true
  return false
}
// One atom per declaration: what the cascade actually compares. Matching atoms (not rules) between A and B makes merged or split rules
// irrelevant: an atom is the same when its ctx, selector and declaration text are the same (the layer is ignored), counted by ordinal.
function atomsOf(D) {
  const atoms = []
  for (const e of D.entries) {
    if (e.kind !== 'style') continue
    e.decls.forEach((d, i) => {
      const c = d.indexOf(':')
      atoms.push({ e, prop: d.slice(0, c).trim(), important: /!important\s*$/.test(d), text: d, layer: e.layer, spec: e.spec, subject: e.subject, order: e.index * 10000 + i,
        key: [e.ctx.join(' » '), e.selector, d].join(SEP) })
    })
  }
  return atoms
}
function layerRanks(D) {
  const order = []
  const push = (name) => { if (name && !order.includes(name)) order.push(name) }
  for (const e of D.entries) {
    if (e.kind === 'layer-statement') for (const n of e.selector.replace(/^@layer /, '').split(', ')) push(e.layer ? `${e.layer}.${n}` : n)
    else push(e.layer)
  }
  return new Map(order.map((n, i) => [n, i]))
}
// >0: atom x wins over atom y (overlapping properties, both apply)
function wins(x, y, ranks) {
  if (x.important !== y.important) return x.important ? 1 : -1
  const rx = x.layer === null ? Infinity : ranks.get(x.layer), ry = y.layer === null ? Infinity : ranks.get(y.layer)
  if (rx !== ry) return x.important ? (rx < ry ? 1 : -1) : (rx > ry ? 1 : -1)
  const s = cmpSpec(x.spec, y.spec)
  if (s) return s
  return x.order > y.order ? 1 : -1
}
function compatible(s, t) {
  if (!s || !t) return false
  if ((s.pseudo || null) !== (t.pseudo || null)) return false
  if (s.type && t.type && s.type !== t.type) return false
  if (s.id && t.id && s.id !== t.id) return false
  // <html>, <body> and <div id="root"> never carry a class in this app (index.html: <html lang>, <body>, <div id="root">; the code only
  // sets lang, data-theme and data-design on <html> and nothing on <body> or #root), and <html> has no id
  if ((s.root && t.requiresClassOrId) || (t.root && s.requiresClassOrId)) return false
  if ((s.root && t.type && t.type !== 'html') || (t.root && s.type && s.type !== 'html')) return false
  const fs = fixedElement(s), ft = fixedElement(t)
  if (fs && !canBe(t, fs)) return false
  if (ft && !canBe(s, ft)) return false
  return true
}
// The three elements of index.html that never carry a class: <html>, <body>, <div id="root">
function fixedElement(u) {
  if (u.root || u.type === 'html') return { type: 'html', id: null }
  if (u.type === 'body') return { type: 'body', id: null }
  if (u.id === 'root') return { type: 'div', id: 'root' }
  return null
}
// Can a subject match that fixed element? Every :is()/:where() group needs at least one branch that can.
function canBe(u, el) {
  if (u.type && u.type !== el.type) return false
  if (u.id && u.id !== el.id) return false
  if (u.hasClass) return false
  if (u.root && el.type !== 'html') return false
  return (u.groups || []).every((g) => g.some((b) => canBe(b, el)))
}
export function precedenceFlips(A, B) {
  const ord = (atoms) => {
    const count = new Map()
    const out = new Map()
    for (const a of atoms) {
      const n = (count.get(a.key) || 0) + 1
      count.set(a.key, n)
      out.set(`${a.key}#${n}`, a)
    }
    return out
  }
  const ma = ord(atomsOf(A)), mb = ord(atomsOf(B))
  const pairs = []
  for (const [k, b] of mb) if (ma.has(k)) pairs.push({ a: ma.get(k), b })
  const unmatched = { a: [...ma.keys()].filter((k) => !mb.has(k)).length, b: [...mb.keys()].filter((k) => !ma.has(k)).length }
  const rA = layerRanks(A), rB = layerRanks(B)
  // bucket by property family root to avoid the full n² scan
  const root = (p) => (p.startsWith('--') ? p : p.replace(/^-(webkit|moz|ms)-/, '').split('-')[0])
  const buckets = new Map()
  pairs.forEach((p, i) => {
    const r = root(p.a.prop)
    if (!buckets.has(r)) buckets.set(r, [])
    buckets.get(r).push(i)
  })
  // families whose shorthand root differs from the longhand root
  const joinRoots = [['inset', 'top', 'right', 'bottom', 'left'], ['font', 'line'], ['place', 'align', 'justify'], ['gap', 'row', 'column', 'columns'], ['flex'], ['all']]
  const flips = []
  const seen = new Set()
  const check = (i, j) => {
    const key = i < j ? `${i}:${j}` : `${j}:${i}`
    if (i === j || seen.has(key)) return
    seen.add(key)
    const x = pairs[i], y = pairs[j]
    if (x.a.e === y.a.e) return // same rule in A: order inside it is kept
    if (!propsOverlap(x.a.prop, y.a.prop) || !compatible(x.a.subject, y.a.subject)) return
    const wa = wins(x.a, y.a, rA) > 0
    const wb = wins(x.b, y.b, rB) > 0
    if (wa !== wb) flips.push({ winnerA: (wa ? x : y).a.e, winnerB: (wb ? x : y).b.e, declA: (wa ? x : y).a.text, declB: (wb ? x : y).b.text })
  }
  for (const list of buckets.values()) for (let p = 0; p < list.length; p++) for (let q = p + 1; q < list.length; q++) check(list[p], list[q])
  for (const group of joinRoots) {
    const idx = [...new Set(group.flatMap((r) => buckets.get(r) || []))]
    for (let p = 0; p < idx.length; p++) for (let q = p + 1; q < idx.length; q++) check(idx[p], idx[q])
  }
  // name-defining at-rules that exist more than once (the layer decides which one counts)
  const names = new Map()
  for (const e of B.entries) {
    if (e.kind !== 'at') continue
    let key = null
    if (e.atType === 'keyframes') key = `@keyframes ${e.selector.replace(/^@(-\w+-)?keyframes\s+/, '')}`
    else if (e.atType === 'property') key = e.selector
    else if (e.atType === 'font-face') {
      const t = e.decls[0]
      key = `@font-face ${/font-family:\s*([^;]+)/.exec(t)?.[1]} ${/font-weight:\s*([^;]+)/.exec(t)?.[1] ?? ''} ${/font-style:\s*([^;]+)/.exec(t)?.[1] ?? ''} ${/unicode-range:\s*([^;]+)/.exec(t)?.[1] ?? ''}`
    }
    if (!key) continue
    if (!names.has(key)) names.set(key, [])
    names.get(key).push(e)
  }
  const duplicateNames = [...names].filter(([, l]) => l.length > 1 && new Set(l.map((e) => e.layer)).size > 1).map(([k, l]) => ({ name: k, entries: l }))
  return { pairsCompared: pairs.length, unmatched, flips, duplicateNames }
}

// Audit evidence for flips (see the head of this file). raw: the raw.json of "node pixel/run.mjs audit" for dist A.
export function classifyFlips(r, raw) {
  const ctxNorm = (list) => list.map((c) => c.replace(/\s+/g, '')).join(' » ')
  const ctxOf = (rule) => [...(rule.media || []).filter((m) => m.source === 'mediaRule').map((m) => `@media ${m.text}`), ...(rule.supports || []).map((t) => `@supports ${t}`)]
  const keys = (id, sel) => {
    const rule = raw.rules[id]
    const ctx = ctxOf(rule)
    const variants = [ctxNorm(ctx), ctxNorm(ctx.slice().reverse())]
    return (sel?.length ? sel : rule.selectors.map((_, i) => i)).flatMap((i) => variants.map((c) => `${c} ¦ ${rule.selectors[i].text}`))
  }
  const competed = new Map()
  for (const o of raw.overrides) {
    for (const a of keys(o.w, o.wSel)) for (const b of keys(o.l, o.lSel)) {
      for (const k of [`${a} ‖ ${b}`, `${b} ‖ ${a}`]) { if (!competed.has(k)) competed.set(k, new Set()); competed.get(k).add(o.pseudo + o.prop) }
    }
  }
  const keyOf = (e) => `${ctxNorm(e.ctx)} ¦ ${e.selector}`
  const split = (t) => { const i = t.indexOf(':'); return [t.slice(0, i).trim(), t.slice(i + 1).trim()] }
  const out = { competed: [], sameValue: [], never: [] }
  for (const f of r.flips) {
    const [pa, va] = split(f.declA), [pb, vb] = split(f.declB)
    const seen = competed.get(`${keyOf(f.winnerA)} ‖ ${keyOf(f.winnerB)}`)
    const item = { ...f, evidence: seen ? [...seen] : [] }
    if (pa === pb && va === vb) out.sameValue.push(item)
    else if (seen) out.competed.push(item)
    else out.never.push(item)
  }
  return out
}

export function formatFlips(r, limit = 200) {
  const lines = [`[csseq] flips: ${r.pairsCompared} matched declarations (unmatched: A ${r.unmatched.a}, B ${r.unmatched.b}), ${r.flips.length} declaration pairs whose winner changes, ${r.duplicateNames.length} name-defining at-rules in more than one layer`]
  for (const f of r.flips.slice(0, limit)) {
    lines.push(`  A winner: ${f.declA}  in ${describe(f.winnerA)}`)
    lines.push(`  B winner: ${f.declB}  in ${describe(f.winnerB)}`)
  }
  if (r.flips.length > limit) lines.push(`  … ${r.flips.length - limit} more`)
  if (r.audit) {
    const a = r.audit
    lines.push(`[csseq] audit evidence: ${a.competed.length} competed on an audited element with another value, ${a.sameValue.length} same property and value, ${a.never.length} never competing on an audited element`)
    for (const f of a.competed.slice(0, 200)) lines.push(`  COMPETED ${f.declA} in ${describe(f.winnerA)}  ->  ${f.declB} in ${describe(f.winnerB)}  (audit: ${f.evidence.slice(0, 4).join(', ')})`)
  }
  for (const d of r.duplicateNames) lines.push(`  duplicate ${d.name}: ${d.entries.map((e) => `#${e.index} [${e.layer ?? 'unlayered'}]`).join(', ')}`)
  return lines.join('\n')
}

export function formatDump(D) {
  return D.entries.map((e) => `${describe(e)}   ← ${e.file}`).join('\n')
}

// ── self-test ────────────────────────────────────────────────────────────────────────────────────────────────────────────────
// 1) pre-tailwind against itself is identical in both modes; 2) a copy with exactly one declaration changed reports exactly that one;
// 3) a copy whose index CSS is wrapped in @layer is identical with --ignore-layers and different without it.
export function selfTest(baseName = 'pre-tailwind') {
  const results = []
  const ok = (name, cond, detail = '') => { results.push({ name, ok: !!cond, detail }); return cond }
  const A = flattenDist(baseName)
  for (const ignoreLayers of [false, true]) {
    const r = diffDists(A, flattenDist(baseName), { ignoreLayers })
    ok(`${baseName} vs itself (${r.mode}) identical`, r.identical, JSON.stringify(r.counts))
  }
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'csseq-selftest-'))
  try {
    const copy = (dir) => {
      fs.mkdirSync(path.join(dir, 'assets'), { recursive: true })
      fs.copyFileSync(path.join(A.dir, 'index.html'), path.join(dir, 'index.html'))
      for (const f of fs.readdirSync(path.join(A.dir, 'assets'))) if (/\.(css|js)$/.test(f)) fs.copyFileSync(path.join(A.dir, 'assets', f), path.join(dir, 'assets', f))
    }
    const entryCss = A.files.find((f) => f.kind === 'entry').file
    // one changed declaration: the first "font-weight:600" of the entry CSS becomes 500
    const one = path.join(tmp, 'one')
    copy(one)
    const file = path.join(one, entryCss)
    const css = fs.readFileSync(file, 'utf8')
    const at = css.indexOf('font-weight:600')
    ok('probe declaration found', at >= 0)
    fs.writeFileSync(file, css.slice(0, at) + 'font-weight:500' + css.slice(at + 'font-weight:600'.length))
    const r1 = diffDists(A, flattenDist(one))
    const c = r1.changed[0]
    ok('one changed declaration: exactly one entry differs', r1.counts.changed === 1 && !r1.counts.moved && !r1.counts.removed && !r1.counts.added, JSON.stringify(r1.counts))
    ok('one changed declaration: exactly that declaration is reported', c && c.removedDecls.join() === 'font-weight: 600' && c.addedDecls.join() === 'font-weight: 500', c ? `${c.a.selector}: -${c.removedDecls} +${c.addedDecls}` : 'none')
    // layer wrapper only
    const lay = path.join(tmp, 'layer')
    copy(lay)
    const lf = path.join(lay, entryCss)
    fs.writeFileSync(lf, `@layer components{${stripCharset(fs.readFileSync(lf, 'utf8'))}}`)
    const L = flattenDist(lay)
    const r2 = diffDists(A, L, { ignoreLayers: true })
    const r3 = diffDists(A, L)
    ok('entry CSS wrapped in @layer: identical with --ignore-layers', r2.identical, JSON.stringify(r2.counts))
    // Tailwind's color-mix polyfill pattern written into one rule: different as is, identical with --fold-color-mix
    const cm = path.join(tmp, 'colormix')
    copy(cm)
    const cf = path.join(cm, entryCss)
    const cmCss = fs.readFileSync(cf, 'utf8')
    const rule = /\.cl-msg-success\{background:(color-mix\([^;{}]*\));([^{}]*)\}/.exec(cmCss)
    ok('probe color-mix rule found', rule)
    if (rule) {
      const poly = `.cl-msg-success{background:${colorMixFallback(rule[1])}}@supports (color:color-mix(in lab, red, red)){.cl-msg-success{background:${rule[1]}}}.cl-msg-success{${rule[2]}}`
      fs.writeFileSync(cf, cmCss.replace(rule[0], poly))
      const r4 = diffDists(A, flattenDist(cm))
      const r5 = diffDists(flattenDist(A.dir, { foldColorMix: true }), flattenDist(cm, { foldColorMix: true }))
      ok('color-mix polyfill pattern: reported without folding', !r4.identical, JSON.stringify(r4.counts))
      ok('color-mix polyfill pattern: identical with --fold-color-mix', r5.identical, JSON.stringify(r5.counts))
    }
    // flips: a layer move that lets a less specific rule win is found, an order-preserving one is not
    const mini = (name, css) => {
      const dir = path.join(tmp, name)
      fs.mkdirSync(path.join(dir, 'assets'), { recursive: true })
      fs.writeFileSync(path.join(dir, 'index.html'), '<html><head><link rel="stylesheet" href="/assets/a.css"></head></html>')
      fs.writeFileSync(path.join(dir, 'assets', 'a.css'), css)
      return flattenDist(dir)
    }
    const fa = mini('fa', '.x .y{color:red}.y{color:blue}.z{margin:0}')
    const fSafe = precedenceFlips(fa, mini('fs', '@layer l1,l2;@layer l1{.z{margin:0}}@layer l2{.x .y{color:red}.y{color:blue}}'))
    const fFlip = precedenceFlips(fa, mini('ff', '@layer l1,l2;@layer l1{.x .y{color:red}}@layer l2{.y{color:blue}.z{margin:0}}'))
    ok('flips: order-preserving layer move has no flip', fSafe.flips.length === 0, `${fSafe.flips.length} flips`)
    ok('flips: a layer move that beats specificity is reported exactly once', fFlip.flips.length === 1 && fFlip.flips[0].declA === 'color: red' && fFlip.flips[0].declB === 'color: blue', `${fFlip.flips.length} flips`)
    // --fold-variants: the @variant leicht form is a different selector as is and the same entry after the fold
    const va = mini('va', '.y{color:red}html[data-design=leicht] .x:hover{color:blue}')
    const vb = mini('vb', '.y{color:red}.x:hover:is(html[data-design=leicht] *){color:blue}')
    const vbf = (() => { const D = flattenDist(path.join(tmp, 'vb'), { foldVariants: true }); return D })()
    ok('fold-variants: the variant form differs without the fold', !diffDists(va, vb).identical)
    ok('fold-variants: identical with the fold, same specificity', diffDists(va, vbf).identical && vbf.variantsFolded === 1 && vbf.entries[1].spec.join() === va.entries[1].spec.join(), `${vbf.entries[1]?.selector} ${vbf.entries[1]?.spec}`)
    // --audit: one flip between .a and .b, classified by the evidence it is given
    const xa = mini('xa', '.a{color:red}.b{color:blue}')
    const xb = mini('xb', '.b{color:blue}.a{color:red}')
    const xf = precedenceFlips(xa, xb)
    const rawOf = (overrides) => ({ rules: { r1: { selectors: [{ text: '.a' }], media: [] }, r2: { selectors: [{ text: '.b' }], media: [] } }, overrides })
    const seen = classifyFlips(xf, rawOf([{ w: 'r2', wSel: [0], l: 'r1', lSel: [0], pseudo: '', prop: 'color' }]))
    const never = classifyFlips(xf, rawOf([]))
    const same = classifyFlips(precedenceFlips(mini('xs', '.a{color:red}.b{color:red}'), mini('xt', '.b{color:red}.a{color:red}')), rawOf([]))
    ok('audit: a flip whose rules competed on an audited element is "competed"', xf.flips.length === 1 && seen.competed.length === 1 && !seen.never.length)
    ok('audit: without evidence the same flip is "never competing"', never.never.length === 1 && !never.competed.length)
    ok('audit: a flip between equal declarations is "same value"', same.sameValue.length === 1 && !same.competed.length)
    // property overlap: shorthand and longhand yes, a same-prefix property that is not a longhand no
    ok('overlap: border / border-top-color yes, border / border-radius and border-top / border-top-left-radius no',
      propsOverlap('border', 'border-top-color') && !propsOverlap('border', 'border-radius') && !propsOverlap('border-top', 'border-top-left-radius') && propsOverlap('border-radius', 'border-top-left-radius'))
    ok('overlap: shorthands without a common prefix and logical twins (border-color / border-left-color, margin-inline / margin-left, padding-block-start / padding-top)', propsOverlap('border-color', 'border-left-color') && propsOverlap('margin-inline', 'margin-left') && propsOverlap('padding-block-start', 'padding-top') && !propsOverlap('margin-inline', 'margin-top'))
    ok('overlap: flex / flex-grow yes, flex / flex-direction and flex / flex-wrap no', propsOverlap('flex', 'flex-grow') && !propsOverlap('flex', 'flex-direction') && !propsOverlap('flex', 'flex-wrap'))
    const wrapped = L.entries.filter((e) => e.layer === 'components').length
    ok('entry CSS wrapped in @layer: without --ignore-layers every entry of it is reported as relayered, nothing else',
      !r3.identical && r3.counts.relayered === wrapped && !r3.counts.removed && !r3.counts.added && !r3.counts.changed, JSON.stringify(r3.counts))
  } finally {
    fs.rmSync(tmp, { recursive: true, force: true })
  }
  return results
}
const stripCharset = (css) => css.replace(/^@charset "[^"]*";/, '')
