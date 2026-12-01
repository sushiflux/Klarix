// utilcheck: does a dist contain exactly the utilities its converted markup asks for, no more and no less?
//
//   node pixel/run.mjs utilcheck <dist> [--src <frontend/src folder>] [--verbose]
//
// The utilities layer of the frontend is generated from the files that styles/index.css names with @source (index.css loads Tailwind with
// source(none), so nothing else is scanned). Two things can go wrong: a class in the markup gets no rule (a bare word excluded by
// "@source not inline(…)", a typo, a class string Tailwind cannot see), or a plain word of the code becomes a stray utility. This check
// compares two sets exactly:
//
//   U  every utility class of the dist: the class token of each rule in the utilities layer, unescaped. A variant rule such as
//      "li[data-active] .\[li\[data-active\]_\&\]\:text-primary-text" or ".data-active\:text-text[data-active]" yields the full class
//      name, not a fragment: the utility is the class token outside parentheses, the one carrying an escaped ":" when there are several.
//   T  every class token of a class string in the @source files: className="…", the string literals inside className={…} (template parts
//      next to a ${…} are dropped as partial), the string constants a className expression refers to (const NAME = '…', or the values of
//      a const map), plus "@source inline(…)". Tokens starting with "cl-" are hook classes and do not count.
//
// U and T must be equal, except for the hook words in HOOK_WORDS below (classes the markup carries for its own CSS or for JavaScript,
// which are no utilities). A word of "@source not inline(…)" in T is reported too: it never gets a rule.
//
// The file set and the file contents are those the dist was built from: the @source globs are expanded against the source list in
// <dist>.build.json and every file read is checked against its sha256 there. By default the files are read from frontend/src; for an older
// dist whose sources have changed since, --src points at a folder with the old versions (missing files and hash mismatches are reported).
// Exit code: 0 equal, 1 mismatch, 2 the check could not run (missing dist, sources differ from the dist's).
import fs from 'node:fs'
import path from 'node:path'
import crypto from 'node:crypto'
import { fileURLToPath } from 'node:url'
import { flattenDist, resolveDist } from './csseq.mjs'

const here = path.dirname(fileURLToPath(import.meta.url))
const FRONTEND_SRC = path.resolve(here, '..', '..', '..', 'frontend', 'src')

// Class tokens of the converted markup that are not utilities (no rule in the utilities layer is expected). Each with where it is used.
export const HOOK_WORDS = {
  'material-icons': 'icon font class (styles/base.css), dashboard card titles and empty states',
  open: 'state class of the sidebar drawer, the section chevron and the user group (components/Layout/*.tsx, styled in frame.css)',
  active: 'state class of the admin button in the top bar (components/Layout/TopBar.tsx, .cl-topbar .cl-icon-btn.active in frame.css)',
  income: 'tone class of the dashboard amounts (pages/dashboard/txClasses.ts)',
  expense: 'tone class of the dashboard amounts (pages/dashboard/txClasses.ts)',
  green: 'colour modifier of the stat tile icon (.cl-stat-icon.green in components/shared/card.css; pages/Goals.tsx, pages/Debts.tsx)',
  blue: 'colour modifier of the stat tile icon (.cl-stat-icon.blue in components/shared/card.css; pages/Goals.tsx, pages/Debts.tsx)',
  amber: 'colour modifier of the stat tile icon (.cl-stat-icon.amber in components/shared/card.css; pages/Goals.tsx, pages/Debts.tsx)',
  red: 'colour modifier of the stat tile icon (.cl-stat-icon.red in components/shared/card.css; pages/Debts.tsx)',
}

const sha256 = (buf) => crypto.createHash('sha256').update(buf).digest('hex')

// "{a,b}x" -> ["ax", "bx"]; one level of braces, as Tailwind's brace expansion is used in this project
function expandBraces(s) {
  const m = s.match(/\{([^{}]*)\}/)
  if (!m) return [s]
  return m[1].split(',').flatMap((alt) => expandBraces(s.replace(m[0], alt)))
}

function globToRegExp(glob) {
  let re = ''
  for (let i = 0; i < glob.length; i++) {
    const c = glob[i]
    if (c === '*' && glob[i + 1] === '*') { re += '.*'; i++; if (glob[i + 1] === '/') i++ }
    else if (c === '*') re += '[^/]*'
    else if (c === '?') re += '[^/]'
    else re += c.replace(/[.+^$()|[\]\\]/g, '\\$&')
  }
  return new RegExp(`^${re}$`)
}

// ── a small JavaScript lexer: string literals and identifiers of an expression ─────────────────────────────────────────────────────
// Returns the index after the expression that starts at `start` with an opening bracket, collecting { strings, idents } on the way.
// strings: [{ text, partialStart, partialEnd }] where partial* says that a ${…} touches that end of the text (template literal parts).
function scanBalanced(src, start, out) {
  const open = src[start]
  const close = { '{': '}', '(': ')', '[': ']' }[open]
  let depth = 0
  let i = start
  while (i < src.length) {
    const c = src[i]
    if (c === '\'' || c === '"') {
      const end = scanQuoted(src, i, out)
      // an operand of a comparison (tx.type === 'Income' ? A : B) is no class string
      if (/[=!]=$/.test(src.slice(0, i).trimEnd()) || /^[=!]=/.test(src.slice(end).trimStart())) out.strings.pop()
      i = end
      continue
    }
    if (c === '`') { i = scanTemplate(src, i, out); continue }
    if (c === '/' && src[i + 1] === '/') { while (i < src.length && src[i] !== '\n') i++; continue }
    if (c === '/' && src[i + 1] === '*') { i = src.indexOf('*/', i + 2) + 2; continue }
    if (c === '{' || c === '(' || c === '[') depth++
    else if (c === '}' || c === ')' || c === ']') { depth--; if (depth === 0 && c === close) return i + 1 }
    else if (/[A-Za-z_$]/.test(c) && !/[\w$]/.test(src[i - 1] ?? '')) {
      const m = src.slice(i).match(/^[A-Za-z_$][\w$]*/)
      out.idents.push(m[0])
      i += m[0].length
      continue
    }
    i++
  }
  throw new Error(`unbalanced expression at ${start}`)
}
function scanQuoted(src, i, out) {
  const q = src[i]
  let j = i + 1
  let text = ''
  while (j < src.length && src[j] !== q) { if (src[j] === '\\') { text += src[j + 1]; j += 2 } else text += src[j++] }
  out.strings.push({ text, partialStart: false, partialEnd: false })
  return j + 1
}
function scanTemplate(src, i, out) {
  let j = i + 1
  let text = ''
  let partialStart = false
  while (j < src.length && src[j] !== '`') {
    if (src[j] === '\\') { text += src[j + 1]; j += 2; continue }
    if (src[j] === '$' && src[j + 1] === '{') {
      out.strings.push({ text, partialStart, partialEnd: true })
      j = scanBalanced(src, j + 1, out)
      text = ''
      partialStart = true
      continue
    }
    text += src[j++]
  }
  out.strings.push({ text, partialStart, partialEnd: false })
  return j + 1
}

// Whitespace tokens of the class strings; a token glued to a ${…} is only part of a class and is skipped
function tokensOf(strings) {
  const tokens = []
  for (const s of strings) {
    const parts = s.text.split(/\s+/)
    parts.forEach((t, k) => {
      if (!t) return
      if (k === 0 && s.partialStart && !/^\s/.test(s.text)) return
      if (k === parts.length - 1 && s.partialEnd && !/\s$/.test(s.text)) return
      tokens.push(t)
    })
  }
  return tokens
}

// className="…", className={…} and the module constants (const NAME = …) of one file
export function scanFile(src) {
  const classStrings = []
  const referenced = new Set()
  for (const m of src.matchAll(/\bclassName=/g)) {
    const at = m.index + m[0].length
    const out = { strings: [], idents: [] }
    if (src[at] === '"' || src[at] === '\'') scanQuoted(src, at, out)
    else if (src[at] === '{') scanBalanced(src, at, out)
    else continue
    classStrings.push(...out.strings)
    for (const id of out.idents) referenced.add(id)
  }
  const imports = new Map() // imported name -> module
  for (const m of src.matchAll(/^import\s+(?:type\s+)?\{([^}]*)\}\s+from\s+'([^']+)'/gm)) {
    for (const n of m[1].split(',')) { const name = n.trim().split(/\s+as\s+/).pop(); if (name) imports.set(name, m[2]) }
  }
  const constants = new Map()
  for (const m of src.matchAll(/^[ \t]*(?:export )?const ([A-Za-z_$][\w$]*)(?:\s*:[^=\n]+)?\s*=\s*/gm)) {
    const at = m.index + m[0].length
    const out = { strings: [], idents: [] }
    const c = src[at]
    if (c === '\'' || c === '"') {
      // a string, possibly concatenated with more strings or constants on the same line
      let i = scanQuoted(src, at, out)
      for (;;) {
        const rest = src.slice(i).match(/^\s*\+\s*/)
        if (!rest) break
        i += rest[0].length
        if (src[i] === '\'' || src[i] === '"') i = scanQuoted(src, i, out)
        else if (src[i] === '`') i = scanTemplate(src, i, out)
        else { const id = src.slice(i).match(/^[A-Za-z_$][\w$]*/); if (!id) break; out.idents.push(id[0]); i += id[0].length }
      }
    } else if (c === '`') scanTemplate(src, at, out)
    else if (c === '{') {
      // a map of class strings: only the values count (the keys are names)
      const end = scanBalanced(src, at, { strings: [], idents: [] })
      const body = src.slice(at, end)
      for (const v of body.matchAll(/:\s*(['"`])((?:\\.|(?!\1).)*)\1/g)) out.strings.push({ text: v[2], partialStart: false, partialEnd: false })
    } else continue
    // the same name declared again in another function of the file: both values count
    const prev = constants.get(m[1])
    if (prev) { prev.strings.push(...out.strings); prev.idents.push(...out.idents) } else constants.set(m[1], out)
  }
  return { classStrings, referenced, constants, imports }
}

// ── the utility class of a rule in the utilities layer ─────────────────────────────────────────────────────────────────────────────
// Class tokens outside parentheses, with their escaped text kept to tell a variant (escaped ":") from a parent class it names.
function classTokens(selector) {
  const found = []
  let depth = 0
  for (let i = 0; i < selector.length; i++) {
    const c = selector[i]
    if (c === '\\') { i++; continue }
    if (c === '(') depth++
    else if (c === ')') depth--
    else if (c === '[' && depth === 0) {
      // attribute selector: skip to its end (strings inside are quoted or plain)
      while (i < selector.length && selector[i] !== ']') { if (selector[i] === '\\') i++; i++ }
    } else if (c === '.' && depth === 0) {
      let j = i + 1
      let raw = ''
      while (j < selector.length) {
        const d = selector[j]
        if (d === '\\') {
          const hex = selector.slice(j + 1).match(/^[0-9a-fA-F]{1,6} ?/)
          if (hex) { raw += selector.slice(j, j + 1 + hex[0].length); j += 1 + hex[0].length; continue }
          raw += selector.slice(j, j + 2); j += 2; continue
        }
        if (/[\w-]/.test(d) || d.charCodeAt(0) > 127) { raw += d; j++; continue }
        break
      }
      found.push(raw)
      i = j - 1
    }
  }
  return found
}
function unescapeIdent(raw) {
  return raw.replace(/\\([0-9a-fA-F]{1,6}) ?|\\(.)/g, (_, hex, ch) => (hex ? String.fromCodePoint(parseInt(hex, 16)) : ch))
}
export function utilityClassOf(selector) {
  const tokens = classTokens(selector)
  if (tokens.length === 1) return unescapeIdent(tokens[0])
  const variant = tokens.filter((t) => t.includes('\\:'))
  if (variant.length === 1) return unescapeIdent(variant[0])
  return null
}

// ── the check ──────────────────────────────────────────────────────────────────────────────────────────────────────────────────
export function utilCheck(dist, { src = FRONTEND_SRC } = {}) {
  const dir = resolveDist(dist)
  const metaFile = path.join(path.dirname(dir), `${path.basename(dir)}.build.json`)
  if (!fs.existsSync(metaFile)) throw new Error(`${metaFile} is missing (the source list of the dist)`)
  const hashes = JSON.parse(fs.readFileSync(metaFile, 'utf8')).srcHashes
  const known = Object.keys(hashes).filter((k) => k.startsWith('frontend/src/')).map((k) => k.slice('frontend/src/'.length))
  const problems = []
  const sourceProblems = [] // the check cannot run on these sources
  const read = (rel) => {
    const file = path.join(src, rel)
    if (!fs.existsSync(file)) { sourceProblems.push(`${rel}: missing in ${src}`); return null }
    const buf = fs.readFileSync(file)
    if (sha256(buf) !== hashes[`frontend/src/${rel}`]) { sourceProblems.push(`${rel}: differs from the source of ${dist} (use --src with the old version)`); return null }
    return buf.toString('utf8')
  }

  const indexCss = read('styles/index.css')
  if (indexCss === null) return { dist, problems, sourceProblems }
  const sources = []
  const inline = new Set()
  const excluded = new Set()
  for (const m of indexCss.matchAll(/^@source\s+(not\s+)?(inline\()?\s*"([^"]+)"\s*\)?\s*;/gm)) {
    const [, not, isInline, value] = m
    if (isInline) { for (const w of expandBraces(value)) (not ? excluded : inline).add(w); continue }
    if (not) { problems.push(`@source not "${value}": file exclusions are not supported by this check`); continue }
    const files = new Set()
    for (const pattern of expandBraces(value)) {
      const rel = path.posix.normalize(path.posix.join('styles', pattern))
      const re = globToRegExp(rel)
      const hit = known.filter((k) => re.test(k))
      if (!hit.length) problems.push(`@source "${value}": no source file of ${dist} matches ${rel}`)
      hit.forEach((h) => files.add(h))
    }
    sources.push({ value, files: [...files].sort() })
  }

  // T: class tokens of the @source files
  const scanned = new Map()
  for (const s of sources) for (const f of s.files) if (!scanned.has(f)) {
    const text = read(f)
    if (text !== null) scanned.set(f, scanFile(text))
  }
  const T = new Map() // token -> first file
  const add = (tokens, file) => { for (const t of tokens) if (!t.startsWith('cl-') && !T.has(t)) T.set(t, file) }
  // An identifier of a class expression: a constant of the same file, else the constant it imports from another source file
  const resolveImport = (from, spec) => {
    if (!spec.startsWith('.')) return null
    const base = path.posix.normalize(path.posix.join(path.posix.dirname(from), spec))
    return [base, `${base}.ts`, `${base}.tsx`, `${base}/index.ts`, `${base}/index.tsx`].find((k) => known.includes(k)) ?? null
  }
  const seen = new Set()
  const useConstant = (name, from) => {
    const r = scanned.get(from)
    let file = from
    let c = r.constants.get(name)
    if (!c && r.imports.has(name)) {
      const target = resolveImport(from, r.imports.get(name))
      if (target && scanned.has(target)) { file = target; c = scanned.get(target).constants.get(name) }
      else if (target && /^[A-Z][A-Z0-9_]*$/.test(name)) {
        // a constant whose file is not scanned: Tailwind never sees its classes, so neither set would show them
        problems.push(`constant ${name} (used in ${from}) comes from ${target}, which no @source line names`)
        return
      }
    }
    if (!c || seen.has(`${file}#${name}`)) return
    seen.add(`${file}#${name}`)
    add(tokensOf(c.strings), file)
    for (const id of c.idents) useConstant(id, file)
  }
  for (const [f, r] of scanned) {
    add(tokensOf(r.classStrings), f)
    for (const id of r.referenced) useConstant(id, f)
  }
  for (const w of inline) if (!T.has(w)) T.set(w, '@source inline')

  // U: utility classes of the dist
  const D = flattenDist(dist)
  const U = new Map() // class -> selector
  for (const e of D.entries) {
    if (e.kind !== 'style' || e.layer !== 'utilities') continue
    const cls = utilityClassOf(e.selector)
    if (cls === null) { problems.push(`utilities: cannot tell the utility class of "${e.selector}"`); continue }
    if (!U.has(cls)) U.set(cls, e.selector)
  }

  const missing = [...T].filter(([t]) => !U.has(t) && !(t in HOOK_WORDS) && !excluded.has(t)).map(([t, f]) => `${t}  (${f})`)
  const excludedUsed = [...T].filter(([t]) => excluded.has(t) && !(t in HOOK_WORDS)).map(([t, f]) => `${t}  (${f})`)
  const extra = [...U].filter(([c]) => !T.has(c)).map(([c, sel]) => `${c}  (${sel})`)
  const hookAsUtility = Object.keys(HOOK_WORDS).filter((w) => U.has(w))
  const hookUnused = Object.keys(HOOK_WORDS).filter((w) => !T.has(w))
  return {
    dist, src, sources, files: scanned.size, utilities: U.size, tokens: T.size, excluded: excluded.size,
    missing, excludedUsed, extra, hookAsUtility, hookUnused, problems, sourceProblems,
  }
}

export function formatUtilCheck(r, verbose = false) {
  const lines = []
  // with sources that are not the dist's, the comparison would only list the difference of the sources
  if (r.sources && !r.sourceProblems.length) {
    lines.push(`[utilcheck] ${r.dist}: ${r.sources.length} @source lines, ${r.files} files, ${r.tokens} class tokens, ${r.utilities} utilities, ${r.excluded} excluded words`)
    if (verbose) for (const s of r.sources) lines.push(`  @source "${s.value}": ${s.files.join(', ')}`)
    for (const m of r.missing) lines.push(`  MISSING  no rule for ${m}`)
    for (const m of r.excludedUsed) lines.push(`  EXCLUDED used as a class but excluded by @source not inline: ${m}`)
    for (const m of r.extra) lines.push(`  EXTRA    utility no class string asks for: ${m}`)
    for (const w of r.hookAsUtility) lines.push(`  HOOK     "${w}" is listed as a hook word but has a utility rule`)
    for (const w of r.hookUnused) lines.push(`  note     hook word "${w}" is not used by ${r.dist}`)
  }
  for (const p of r.problems) lines.push(`  PROBLEM  ${p}`)
  for (const p of r.sourceProblems) lines.push(`  SOURCE   ${p}`)
  lines.push(`[utilcheck] ${r.dist} ${utilCheckStatus(r) === 0 ? 'ok' : utilCheckStatus(r) === 1 ? 'FAILED' : 'could not run'}`)
  return lines.join('\n')
}

export function utilCheckStatus(r) {
  if (r.sourceProblems.length) return 2
  if (r.problems.length) return 1
  return r.missing.length || r.excludedUsed.length || r.extra.length || r.hookAsUtility.length ? 1 : 0
}
