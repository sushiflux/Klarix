// valuecheck: every declaration that a rule of the old dist had and the new dist no longer has (the rule was replaced by utilities, or a
// property was taken out of it) is looked up on the elements that carry the rule's class today. When a utility on such an element sets the
// same property, in the same context (@media, design "Leicht", state such as :hover or [data-active]), to another value, that is a finding:
// the cascade did not change (no rule competes), only the value did, so csseq and csseq-flips cannot see it (example: align-items:start
// written as items-start, which Tailwind 4 emits as align-items:flex-start).
//
//   node pixel/run.mjs valuecheck <old dist> <new dist> [--src <frontend/src folder>] [--json <file>] [--verbose]
//
// Old and new are dists as for csseq (both read with the color-mix fold and the "Leicht" variant fold). The new dist must be built from the
// source folder (default frontend/src): its utilities layer gives the declarations of every utility token.
//
// Elements: every string literal of the source (TypeScript AST: string literals, template literals with their static parts, JSX
// attribute strings, constants included) is one class string. A literal that holds all classes of the rule's subject compound is an
// element of that rule; the other tokens of the same literal are its utilities. The project writes the cl- class and the utilities of one
// element into one string (full strings per state, shared strings as constants), so this resolves them. Values are compared after the
// same text normalisation as csseq plus lowercase, "0px" -> "0", leading zero, transparent -> #0000 and short hex; shorthands are
// expanded to longhands on both sides (margin, padding, inset, gap, border*, border-radius, overflow, flex, outline, a one-token
// background), "start" and "flex-start" stay different.
//
// Not checked by machine, and listed as such: rules whose selector has a combinator (descendant, child, sibling: the ancestor cannot be
// resolved from a class string), rules without a class on the subject (type, attribute or * only), subject classes that occur only in a
// template literal with dynamic parts or not at all in the source, and literals that hold the class but end or start in a dynamic part.
import fs from 'node:fs'
import path from 'node:path'
import { createRequire } from 'node:module'
import { fileURLToPath } from 'node:url'
import { flattenDist } from './csseq.mjs'

const here = path.dirname(fileURLToPath(import.meta.url))
const FRONTEND = path.resolve(here, '..', '..', '..', 'frontend')
const FRONTEND_SRC = path.join(FRONTEND, 'src')

// ── values ────────────────────────────────────────────────────────────────────────────────────────────────────────────────────
function splitTopSpace(v) {
  const out = []
  let depth = 0, cur = ''
  for (const ch of v.trim()) {
    if (ch === '(') depth++
    if (ch === ')') depth--
    if (/\s/.test(ch) && depth === 0) { if (cur) out.push(cur); cur = ''; continue }
    cur += ch
  }
  if (cur) out.push(cur)
  return out
}
export function normValue(v) {
  let s = v.trim().replace(/\s*!important$/i, '').toLowerCase()
  s = s.replace(/\s+/g, ' ').replace(/\s*,\s*/g, ',').replace(/\(\s+/g, '(').replace(/\s+\)/g, ')')
  s = s.replace(/(^|[^\w.-])0+(\.\d)/g, '$1$2')
  s = s.replace(/(^|[^\w.-])-?0(px|rem|em)\b/g, '$10')
  s = s.replace(/\btransparent\b/g, '#0000')
  s = s.replace(/#([0-9a-f])\1([0-9a-f])\2([0-9a-f])\3\b/g, '#$1$2$3')
  s = s.replace(/#([0-9a-f])\1([0-9a-f])\2([0-9a-f])\3([0-9a-f])\4\b/g, '#$1$2$3$4')
  return s
}
const SIDES = ['top', 'right', 'bottom', 'left']
const four = (vals) => { const [a, b = a, c = a, d = b] = vals; return [a, b, c, d] }
const BORDER_STYLES = new Set(['none', 'hidden', 'dotted', 'dashed', 'solid', 'double', 'groove', 'ridge', 'inset', 'outset'])
const isWidth = (t) => /^-?[\d.]/.test(t) || ['thin', 'medium', 'thick'].includes(t) || /^calc\(/.test(t)
function borderParts(v) {
  const r = { width: 'medium', style: 'none', color: 'currentcolor' }
  for (const t of splitTopSpace(v)) {
    if (BORDER_STYLES.has(t)) r.style = t
    else if (isWidth(t)) r.width = t
    else r.color = t
  }
  return r
}
const COLORISH = (t) => /^(var\(|#|rgb|hsl|oklch|oklab|lab\(|lch\(|color-mix\(|currentcolor$|[a-z]+$)/.test(t)
// prop/value -> { longhand: value }
export function longhands(prop, value) {
  const v = normValue(value)
  const toks = splitTopSpace(v)
  const out = {}
  const box = (base, suffix = '') => four(toks).forEach((t, i) => { out[`${base}-${SIDES[i]}${suffix}`] = t })
  switch (prop) {
    case 'margin': case 'padding': case 'scroll-margin': case 'scroll-padding': box(prop); break
    case 'margin-inline': case 'padding-inline': { const [a, b = a] = toks; out[`${prop.split('-')[0]}-left`] = a; out[`${prop.split('-')[0]}-right`] = b; break }
    case 'margin-block': case 'padding-block': { const [a, b = a] = toks; out[`${prop.split('-')[0]}-top`] = a; out[`${prop.split('-')[0]}-bottom`] = b; break }
    case 'inset': four(toks).forEach((t, i) => { out[SIDES[i]] = t }); break
    case 'inset-inline': { const [a, b = a] = toks; out.left = a; out.right = b; break }
    case 'inset-block': { const [a, b = a] = toks; out.top = a; out.bottom = b; break }
    case 'gap': { const [a, b = a] = toks; out['row-gap'] = a; out['column-gap'] = b; break }
    case 'overflow': { const [a, b = a] = toks; out['overflow-x'] = a; out['overflow-y'] = b; break }
    case 'border-radius': {
      const [h] = v.split('/')
      const [a, b, c, d] = four(splitTopSpace(h))
      Object.assign(out, { 'border-top-left-radius': a, 'border-top-right-radius': b, 'border-bottom-right-radius': c, 'border-bottom-left-radius': d })
      break
    }
    case 'border': { const p = borderParts(v); for (const s of SIDES) for (const k of ['width', 'style', 'color']) out[`border-${s}-${k}`] = p[k]; break }
    case 'border-width': case 'border-style': case 'border-color': box('border', '-' + prop.split('-')[1]); break
    case 'border-inline': case 'border-block': {
      const p = borderParts(v)
      const ss = prop === 'border-inline' ? ['left', 'right'] : ['top', 'bottom']
      for (const s of ss) for (const k of ['width', 'style', 'color']) out[`border-${s}-${k}`] = p[k]
      break
    }
    case 'border-inline-width': case 'border-inline-style': case 'border-inline-color': case 'border-block-width': case 'border-block-style': case 'border-block-color': {
      const [, axis, k] = prop.split('-')
      const [a, b = a] = toks
      const ss = axis === 'inline' ? ['left', 'right'] : ['top', 'bottom']
      out[`border-${ss[0]}-${k}`] = a; out[`border-${ss[1]}-${k}`] = b
      break
    }
    case 'border-top': case 'border-right': case 'border-bottom': case 'border-left': { const p = borderParts(v); for (const k of ['width', 'style', 'color']) out[`${prop}-${k}`] = p[k]; break }
    case 'outline': { const p = borderParts(v); out['outline-width'] = p.width; out['outline-style'] = p.style; out['outline-color'] = p.color; break }
    case 'flex': {
      if (v === 'none') Object.assign(out, { 'flex-grow': '0', 'flex-shrink': '0', 'flex-basis': 'auto' })
      else if (v === 'auto') Object.assign(out, { 'flex-grow': '1', 'flex-shrink': '1', 'flex-basis': 'auto' })
      else if (v === 'initial') Object.assign(out, { 'flex-grow': '0', 'flex-shrink': '1', 'flex-basis': 'auto' })
      else {
        const nums = toks.filter((t) => /^[\d.]+$/.test(t))
        const basis = toks.find((t) => !/^[\d.]+$/.test(t))
        out['flex-grow'] = nums[0] ?? '1'
        out['flex-shrink'] = nums[1] ?? '1'
        out['flex-basis'] = basis ?? (nums.length ? '0%' : 'auto')
      }
      break
    }
    case 'background': if (toks.length === 1 && COLORISH(toks[0])) out['background-color'] = toks[0]; else out.background = v; break
    case 'place-items': { const [a, b = a] = toks; out['align-items'] = a; out['justify-items'] = b; break }
    case 'place-content': { const [a, b = a] = toks; out['align-content'] = a; out['justify-content'] = b; break }
    case 'place-self': { const [a, b = a] = toks; out['align-self'] = a; out['justify-self'] = b; break }
    default: out[prop] = v
  }
  return out
}
function declsToLonghands(decls) {
  const out = {}
  for (const d of decls) {
    const i = d.indexOf(':')
    if (i < 0) continue
    const prop = d.slice(0, i).trim()
    if (prop.startsWith('--')) continue
    Object.assign(out, longhands(prop, d.slice(i + 1)))
  }
  return out
}

// ── selectors ─────────────────────────────────────────────────────────────────────────────────────────────────────────────────
const LEICHT = 'html[data-design=leicht] '
function hasCombinator(sel) {
  let depth = 0
  for (let i = 0; i < sel.length; i++) {
    const c = sel[i]
    if (c === '\\') { i++; continue }
    if (c === '(' || c === '[') depth++
    else if (c === ')' || c === ']') depth--
    else if (depth === 0 && (c === ' ' || c === '>' || c === '+' || c === '~')) return true
  }
  return false
}
// Subject compound of a combinator-free selector: classes at depth 0 (unescaped), and the rest as the state text
function compound(sel) {
  const classes = []
  let state = '', depth = 0, i = 0, type = ''
  const m = /^[a-z][\w-]*|^\*/i.exec(sel)
  if (m) { type = m[0]; i = m[0].length }
  while (i < sel.length) {
    const c = sel[i]
    if (depth === 0 && c === '.') {
      let j = i + 1, raw = ''
      while (j < sel.length) {
        if (sel[j] === '\\') {
          const hex = sel.slice(j + 1).match(/^[0-9a-fA-F]{1,6} ?/)
          if (hex) { raw += String.fromCodePoint(parseInt(hex[0], 16)); j += 1 + hex[0].length; continue }
          raw += sel[j + 1]; j += 2; continue
        }
        if (/[\w-]/.test(sel[j]) || sel.charCodeAt(j) > 127) { raw += sel[j]; j++; continue }
        break
      }
      classes.push(raw)
      i = j
      continue
    }
    if (c === '(' || c === '[') depth++
    if (c === ')' || c === ']') depth--
    if (c === '\\') { state += sel.slice(i, i + 2); i += 2; continue }
    state += c
    i++
  }
  return { type, classes, state: state.replace(/\s+/g, '') }
}
// ":is(a,b)" as the whole subject (after the Leicht prefix) -> its alternatives
function expandIs(sel) {
  const m = /^:is\((.*)\)$/.exec(sel)
  if (!m) return [sel]
  const parts = []
  let depth = 0, cur = ''
  for (const ch of m[1]) {
    if (ch === '(' || ch === '[') depth++
    if (ch === ')' || ch === ']') depth--
    if (ch === ',' && depth === 0) { parts.push(cur.trim()); cur = ''; continue }
    cur += ch
  }
  parts.push(cur.trim())
  return parts
}
function parseRuleSelector(selector) {
  let s = selector.trim(), leicht = false
  if (s.startsWith(LEICHT)) { leicht = true; s = s.slice(LEICHT.length) }
  return expandIs(s).map((alt) => ({ alt, leicht, combinator: hasCombinator(alt) }))
}

// ── source: class strings with their tokens ────────────────────────────────────────────────────────────────────────────────────
function walkFiles(dir, out = []) {
  for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
    const p = path.join(dir, e.name)
    if (e.isDirectory()) walkFiles(p, out)
    else if (/\.(ts|tsx)$/.test(e.name) && !/\.test\.tsx?$/.test(e.name) && !e.name.endsWith('.d.ts')) out.push(p)
  }
  return out
}
export function classStrings(src = FRONTEND_SRC) {
  const ts = createRequire(path.join(FRONTEND, 'package.json'))('typescript')
  const out = []
  for (const file of walkFiles(src)) {
    const text = fs.readFileSync(file, 'utf8')
    const sf = ts.createSourceFile(file, text, ts.ScriptTarget.Latest, true, file.endsWith('.tsx') ? ts.ScriptKind.TSX : ts.ScriptKind.TS)
    const rel = path.relative(src, file).replace(/\\/g, '/')
    const add = (node, pieces, dynamic) => {
      const line = sf.getLineAndCharacterOfPosition(node.getStart(sf)).line + 1
      const tokens = pieces.join(' ').split(/\s+/).filter(Boolean)
      // a piece that touches a ${} without whitespace in between is partial (its first or last token may be completed at run time)
      const partial = dynamic && pieces.some((p, i) => (i > 0 && p && !/^\s/.test(p)) || (i < pieces.length - 1 && p && !/\s$/.test(p)))
      out.push({ file: rel, line, tokens: new Set(tokens), dynamic, partial, text: pieces.join('${…}') })
    }
    const visit = (node) => {
      if (ts.isStringLiteral(node) || ts.isNoSubstitutionTemplateLiteral(node)) add(node, [node.text], false)
      else if (ts.isTemplateExpression(node)) add(node, [node.head.text, ...node.templateSpans.map((s) => s.literal.text)], true)
      ts.forEachChild(node, visit)
    }
    visit(sf)
  }
  return out
}

// ── the check ──────────────────────────────────────────────────────────────────────────────────────────────────────────────────
const key = (e, d) => [e.ctx.join(' » '), e.selector, d].join(' ¦ ')
export function valueCheck(oldName, newName, { src = FRONTEND_SRC } = {}) {
  const A = flattenDist(oldName, { foldColorMix: true, foldVariants: true })
  const B = flattenDist(newName, { foldColorMix: true, foldVariants: true })
  const inB = new Set()
  for (const e of B.entries) if (e.kind === 'style') for (const d of e.decls) inB.add(key(e, d))
  // Utilities of the new dist: token -> [{ ctx, leicht, state, decls }]
  const utils = new Map()
  for (const e of B.entries) {
    if (e.kind !== 'style' || e.layer !== 'utilities') continue
    for (const p of parseRuleSelector(e.selector)) {
      if (p.combinator) {
        // a variant with an ancestor (rail:, nav-hover: …): the utility class is the subject, the ancestor part goes into the state
        const lastSpace = p.alt.lastIndexOf(' ')
        const c = compound(p.alt.slice(lastSpace + 1))
        const firstCls = c.classes[0]
        if (!firstCls) continue
        const rec = { ctx: e.ctx.join(' » '), leicht: p.leicht, state: p.alt.slice(0, lastSpace).replace(/\s+/g, '') + '|' + c.state, decls: e.decls }
        if (!utils.has(firstCls)) utils.set(firstCls, [])
        utils.get(firstCls).push(rec)
        continue
      }
      const c = compound(p.alt)
      const tok = c.classes[0]
      if (!tok) continue
      // ":is(.parent *)" variants stay part of the state text
      const rec = { ctx: e.ctx.join(' » '), leicht: p.leicht, state: c.state, decls: e.decls }
      if (!utils.has(tok)) utils.set(tok, [])
      utils.get(tok).push(rec)
    }
  }
  const strings = classStrings(src)
  const byToken = new Map()
  for (const s of strings) for (const t of s.tokens) { if (!byToken.has(t)) byToken.set(t, []); byToken.get(t).push(s) }

  // Old rules without a combinator, for the winner on one element: a removed declaration is compared only where it won in the old dist
  // (a modifier on the same element, such as .cl-x--warn after .cl-x, wins over its base, and the element's utilities follow the modifier)
  const oldRules = []
  for (const e of A.entries) {
    if (e.kind !== 'style' || e.layer === 'utilities') continue
    for (const p of parseRuleSelector(e.selector)) {
      if (p.combinator) continue
      const c = compound(p.alt)
      if (!c.classes.length) continue
      const lh = {}
      for (const d of e.decls) {
        const i = d.indexOf(':')
        if (i < 0 || d.startsWith('--')) continue
        const imp = /!important$/.test(d)
        for (const [k, v] of Object.entries(longhands(d.slice(0, i).trim(), d.slice(i + 1)))) lh[k] = { v, imp }
      }
      oldRules.push({ e, classes: c.classes, state: c.state, leicht: p.leicht, ctx: e.ctx.join(' » '), spec: e.spec, index: e.index, lh })
    }
  }
  const matchCache = new Map()
  const rulesOn = (s) => {
    if (!matchCache.has(s)) matchCache.set(s, oldRules.filter((r) => r.classes.every((k) => s.tokens.has(k))))
    return matchCache.get(s)
  }
  // Does rule `own` win longhand lp on element s in context (ctx, leicht, state)? Rules of a wider context (no @media, no state, not Leicht)
  // apply in the narrower one too.
  const wins = (s, own, lp) => {
    const mine = own.lh[lp]
    for (const r of rulesOn(s)) {
      if (r === own || !(lp in r.lh)) continue
      if (!(r.ctx === own.ctx || r.ctx === '')) continue
      if (!(r.state === own.state || r.state === '')) continue
      if (!(r.leicht === own.leicht || r.leicht === false)) continue
      const o = r.lh[lp]
      const beats = o.imp !== mine.imp ? o.imp : (r.spec[0] - own.spec[0] || r.spec[1] - own.spec[1] || r.spec[2] - own.spec[2] || r.index - own.index) > 0
      if (beats) return false
    }
    return true
  }
  // Old rules with an ancestor (descendant or child combinator), by their subject compound: such a rule may have set the value an element
  // shows in a state of its parent (.cl-card[data-status=over] .cl-x), which a state string of the element now carries as a utility. A
  // difference that one of them explains is listed for review, not as a finding.
  const ancestorRules = []
  for (const e of A.entries) {
    if (e.kind !== 'style' || e.layer === 'utilities') continue
    for (const p of parseRuleSelector(e.selector)) {
      if (!p.combinator) continue
      const m = /^(.*[ >+~])([^ >+~]+)$/.exec(p.alt)
      if (!m) continue
      const c = compound(m[2])
      if (!c.classes.length) continue
      const lh = {}
      for (const d of e.decls) { const i = d.indexOf(':'); if (i > 0 && !d.startsWith('--')) Object.assign(lh, longhands(d.slice(0, i).trim(), d.slice(i + 1))) }
      ancestorRules.push({ selector: (p.leicht ? LEICHT : '') + p.alt, classes: c.classes, state: c.state, leicht: p.leicht, ctx: e.ctx.join(' » '), lh })
    }
  }
  const explainedBy = (s, ctx, leicht, state, lp, value) => ancestorRules.find((a) => a.classes.every((k) => s.tokens.has(k)) && (a.ctx === ctx || a.ctx === '') &&
    a.leicht === leicht && a.state === state && a.lh[lp] === value)
  const explained = []
  const ruleOf = new Map()
  for (const r of oldRules) ruleOf.set(r.e.index + '|' + r.classes.join('.') + '|' + r.state + '|' + r.leicht, r)

  const findings = []
  const unchecked = { combinator: [], noClass: [], notInSource: [], dynamicOnly: [], partial: [] }
  let removedDecls = 0, checkedDecls = 0, elementsSeen = 0, sameValue = 0, noUtility = 0, lostBefore = 0
  const seenUnchecked = new Set()
  const note = (list, k, item) => { const id = list + '|' + k; if (!seenUnchecked.has(id)) { seenUnchecked.add(id); unchecked[list].push(item) } }

  for (const e of A.entries) {
    if (e.kind !== 'style' || e.layer === 'utilities') continue
    const removed = e.decls.filter((d) => !inB.has(key(e, d)) && !d.startsWith('--'))
    if (!removed.length) continue
    for (const p of parseRuleSelector(e.selector)) {
      // the alternative of an :is() group may live on in the new dist under its own selector
      const altSel = (p.leicht ? LEICHT : '') + p.alt
      const stillThere = removed.filter((d) => !inB.has([e.ctx.join(' » '), altSel, d].join(' ¦ ')))
      if (!stillThere.length) continue
      removedDecls += stillThere.length
      const where = `${e.ctx.length ? e.ctx.join(' » ') + ' › ' : ''}${altSel}`
      if (p.combinator) { note('combinator', where, { selector: where, decls: stillThere }); continue }
      const c = compound(p.alt)
      if (!c.classes.length) { note('noClass', where, { selector: where, decls: stillThere }); continue }
      const cands = (byToken.get(c.classes[0]) || []).filter((s) => c.classes.every((k) => s.tokens.has(k)))
      if (!cands.length) {
        const dyn = (byToken.get(c.classes[0]) || []).some((s) => s.dynamic)
        note(dyn ? 'dynamicOnly' : 'notInSource', where, { selector: where, decls: stillThere })
        continue
      }
      for (const s of cands) if (s.partial) note('partial', `${where}|${s.file}:${s.line}`, { selector: where, at: `${s.file}:${s.line}`, text: s.text })
      const ctx = e.ctx.join(' » ')
      const own = ruleOf.get(e.index + '|' + c.classes.join('.') + '|' + c.state + '|' + p.leicht)
      for (const d of stillThere) {
        checkedDecls++
        const i = d.indexOf(':')
        const want = longhands(d.slice(0, i).trim(), d.slice(i + 1))
        let anyUtility = false
        for (const s of cands) {
          elementsSeen++
          for (const tok of s.tokens) {
            for (const u of utils.get(tok) || []) {
              if (u.ctx !== ctx || u.leicht !== p.leicht || u.state !== c.state) continue
              const got = declsToLonghands(u.decls)
              for (const [lp, lv] of Object.entries(want)) {
                if (!(lp in got)) continue
                anyUtility = true
                if (own && own.lh[lp] && !wins(s, own, lp)) { lostBefore++; continue }
                if (got[lp] === lv) { sameValue++; continue }
                const f = { at: `${s.file}:${s.line}`, token: tok, selector: where, decl: d, longhand: lp, old: lv, now: got[lp] }
                const why = explainedBy(s, ctx, p.leicht, c.state, lp, got[lp])
                if (why) explained.push({ ...f, by: why.selector }); else findings.push(f)
              }
            }
          }
        }
        if (!anyUtility) noUtility++
      }
    }
  }
  // one finding per place, token and longhand
  const uniq = new Map()
  for (const f of findings) uniq.set([f.at, f.token, f.longhand, f.selector].join('|'), f)
  const uniqX = new Map()
  for (const f of explained) uniqX.set([f.at, f.token, f.longhand, f.selector].join('|'), f)
  return { old: oldName, new: newName, removedDecls, checkedDecls, sameValue, noUtility, lostBefore, findings: [...uniq.values()], explained: [...uniqX.values()], unchecked, problems: [...A.problems, ...B.problems] }
}

export function formatValueCheck(r, verbose = false) {
  const L = []
  L.push(`[valuecheck] ${r.old} -> ${r.new}: ${r.removedDecls} removed declarations, ${r.checkedDecls} resolved to elements; same value through a utility ${r.sameValue}, lost to another rule of the element in the old dist (not compared) ${r.lostBefore}, no utility for the property in the same context ${r.noUtility}`)
  L.push(`[valuecheck] findings (a utility sets another value): ${r.findings.length}`)
  for (const f of r.findings) L.push(`  ${f.at}  ${f.token}: ${f.longhand} ${f.now}  (was ${f.old} in ${f.selector} { ${f.decl} })`)
  L.push(`[valuecheck] explained by an old rule with an ancestor (review: the element string must be the one used inside that ancestor state): ${r.explained.length}`)
  for (const f of r.explained) L.push(`  ${f.at}  ${f.token}: ${f.longhand} ${f.now}  (base ${f.selector} had ${f.old}; ${f.by} sets ${f.now})`)
  const u = r.unchecked
  L.push(`[valuecheck] not checked by machine: combinator ${u.combinator.length}, no class on the subject ${u.noClass.length}, class only in a dynamic template ${u.dynamicOnly.length}, class not in the source ${u.notInSource.length}; literals with a dynamic edge ${u.partial.length}`)
  const show = (title, list, fmt) => { if (!list.length) return; L.push(`  ${title}:`); for (const x of (verbose ? list : list.slice(0, 400))) L.push('    ' + fmt(x)) }
  show('combinator (ancestor not resolved)', u.combinator, (x) => `${x.selector} { ${x.decls.join('; ')} }`)
  show('no class on the subject', u.noClass, (x) => `${x.selector} { ${x.decls.join('; ')} }`)
  show('class only in a dynamic template', u.dynamicOnly, (x) => `${x.selector} { ${x.decls.join('; ')} }`)
  show('class not in the source', u.notInSource, (x) => `${x.selector} { ${x.decls.join('; ')} }`)
  show('literal with a dynamic edge', u.partial, (x) => `${x.at} ${x.selector}  "${x.text.slice(0, 120)}"`)
  for (const p of r.problems) L.push(`[valuecheck] problem: ${p}`)
  L.push(`[valuecheck] ${r.findings.length ? 'FINDINGS' : 'ok'}`)
  return L.join('\n')
}
export const valueCheckStatus = (r) => (r.findings.length ? 1 : 0)
