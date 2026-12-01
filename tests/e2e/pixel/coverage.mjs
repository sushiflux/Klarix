// CSS rule coverage of a captured set: which style rules of the built CSS matched an element in at least one state (pixel capture and the
// computed-style channel with forced :hover/:focus-visible both count). Every unmatched rule is classified:
//   dead       a class of its selector appears in no .ts/.tsx file of frontend/src (also not as the prefix of a built class name)
//   uncovered  all its classes exist in the code, so some state of the app would show it; the catalogue does not reach that state yet
// Each rule is traced back to the source files whose selectors contain its classes.
import fs from 'node:fs'
import path from 'node:path'

/** Splits minified CSS into style rules with their offsets and at-rule context. */
export function parseRules(text) {
  const rules = []
  let i = 0
  const n = text.length
  const skipWs = () => {
    for (;;) {
      while (i < n && /\s/.test(text[i])) i++
      if (text.startsWith('/*', i)) { const e = text.indexOf('*/', i + 2); i = e < 0 ? n : e + 2 } else break
    }
  }
  // reads up to (not including) one of the stop characters at depth 0, honouring strings, comments and brackets
  const readUntil = (stops) => {
    const start = i
    let depth = 0
    while (i < n) {
      const c = text[i]
      if (c === '"' || c === "'") { i++; while (i < n && text[i] !== c) { if (text[i] === '\\') i++; i++ } i++; continue }
      if (c === '/' && text[i + 1] === '*') { const e = text.indexOf('*/', i + 2); i = e < 0 ? n : e + 2; continue }
      if (c === '(' || c === '[') depth++
      else if (c === ')' || c === ']') depth--
      else if (depth === 0 && stops.includes(c)) break
      i++
    }
    return text.slice(start, i)
  }
  // skips a {...} block (i at '{'), returns the end offset after '}'
  const skipBlock = () => {
    let depth = 0
    while (i < n) {
      const c = text[i]
      if (c === '"' || c === "'") { i++; while (i < n && text[i] !== c) { if (text[i] === '\\') i++; i++ } i++; continue }
      if (c === '{') depth++
      else if (c === '}') { depth--; if (depth === 0) { i++; return i } }
      i++
    }
    return i
  }
  const GROUPING = /^@(media|supports|container|layer|scope|document|starting-style)\b/i
  const block = (context) => {
    for (;;) {
      skipWs()
      if (i >= n) return
      if (text[i] === '}') { i++; return }
      const start = i
      if (text[i] === '@') {
        const prelude = readUntil(['{', ';', '}'])
        if (text[i] === ';') { i++; continue }
        if (text[i] === '}') continue
        if (GROUPING.test(prelude.trim())) { i++; block([...context, prelude.trim()]); continue }
        skipBlock() // @keyframes, @font-face, @property, @page: no style rules
        continue
      }
      const selector = readUntil(['{', '}'])
      if (text[i] !== '{') { i++; continue }
      const end = skipBlock()
      rules.push({ start, end, selector: selector.trim(), context, text: text.slice(start, Math.min(end, start + 400)) })
    }
  }
  block([])
  return rules
}

const classesOf = (selector) => [...new Set([...selector.replace(/\[[^\]]*\]/g, '').matchAll(/\.(-?[_a-zA-Z][\w-]*)/g)].map((m) => m[1]))]

export function analyseCoverage({ setDir, repo, outDir, name }) {
  const sheets = new Map()
  for (const channel of ['pixels', 'styles']) {
    const f = path.join(setDir, `coverage-${channel}.json`)
    if (!fs.existsSync(f)) continue
    for (const s of JSON.parse(fs.readFileSync(f, 'utf8')).sheets) {
      // the development build links the very same stylesheet file as the main build: one sheet, a rule counts when either build matched it
      const key = s.url.replace(/^(main|dev):/, '')
      const cur = sheets.get(key)
      if (cur && cur.text !== s.text) throw new Error(`coverage: stylesheet ${s.url} differs between channels or builds`)
      sheets.set(key, { url: cur?.url.startsWith('main:') ? cur.url : s.url, text: s.text, ranges: [...(cur?.ranges ?? []), ...s.ranges] })
    }
  }
  if (!sheets.size) throw new Error(`coverage: no coverage-*.json in ${setDir} (capture with --coverage)`)

  // Source index: class -> CSS files whose selectors name it; all string literals of the TS/TSX code for the dead-class test
  const src = path.join(repo, 'frontend', 'src')
  const files = []
  const walk = (d) => { for (const e of fs.readdirSync(d, { withFileTypes: true })) { const p = path.join(d, e.name); if (e.isDirectory()) walk(p); else files.push(p) } }
  walk(src)
  const cssIndex = new Map()
  for (const f of files.filter((x) => x.endsWith('.css'))) {
    const rel = path.relative(repo, f).replace(/\\/g, '/')
    for (const r of parseRules(fs.readFileSync(f, 'utf8'))) for (const c of classesOf(r.selector)) { if (!cssIndex.has(c)) cssIndex.set(c, new Set()); cssIndex.get(c).add(rel) }
  }
  const code = files.filter((x) => /\.(ts|tsx)$/.test(x) && !/\.test\.tsx?$/.test(x)).map((f) => fs.readFileSync(f, 'utf8')).join('\n')
  // class names built from a template (`cl-dialog--${size}`): the literal prefix before ${ counts for every class that starts with it
  const dynamicPrefixes = [...code.matchAll(/(cl-[\w-]*?)\$\{/g)].map((m) => m[1]).filter((p) => p.length > 3)
  const inCode = (c) => new RegExp(`(^|[^\\w-])${c.replace(/[-]/g, '\\-')}($|[^\\w-])`).test(code) || dynamicPrefixes.some((p) => c.startsWith(p))

  const all = []
  for (const sheet of sheets.values()) {
    // the ranges of the two channels (and of the builds) overlap: merge them first, the binary search below needs disjoint sorted ranges
    const ranges = []
    for (const r of sheet.ranges.slice().sort((x, y) => x[0] - y[0])) {
      const last = ranges[ranges.length - 1]
      if (last && r[0] <= last[1]) last[1] = Math.max(last[1], r[1])
      else ranges.push([r[0], r[1]])
    }
    for (const r of parseRules(sheet.text)) {
      // used when a coverage range starts inside the rule (ranges cover the rule text from its selector to its closing brace)
      let lo = 0, hi = ranges.length - 1, used = false
      while (lo <= hi) {
        const mid = (lo + hi) >> 1
        const [s, e] = ranges[mid]
        if (e <= r.start) lo = mid + 1
        else if (s >= r.end) hi = mid - 1
        else { used = true; break }
      }
      all.push({ sheet: sheet.url, ...r, used })
    }
  }
  const unmatched = all.filter((r) => !r.used).map((r) => {
    const classes = classesOf(r.selector)
    const missing = classes.filter((c) => !inCode(c))
    const sources = [...new Set(classes.flatMap((c) => [...(cssIndex.get(c) ?? [])]))]
    return { sheet: r.sheet, selector: r.selector, context: r.context, verdict: missing.length ? 'dead' : 'uncovered', missingInCode: missing, sources, css: r.text }
  })
  const summary = { rules: all.length, matched: all.length - unmatched.length, unmatched: unmatched.length, dead: unmatched.filter((u) => u.verdict === 'dead').length, uncovered: unmatched.filter((u) => u.verdict === 'uncovered').length, sheets: [...sheets.keys()] }
  fs.mkdirSync(outDir, { recursive: true })
  const jsonFile = path.join(outDir, `coverage-${name}.json`)
  const textFile = path.join(outDir, `coverage-${name}.txt`)
  fs.writeFileSync(jsonFile, JSON.stringify({ summary, unmatched }, null, 1))
  const lines = [`CSS rule coverage of set ${name}`, `rules ${summary.rules}, matched ${summary.matched}, unmatched ${summary.unmatched} (dead candidates ${summary.dead}, uncovered ${summary.uncovered})`, '']
  for (const verdict of ['dead', 'uncovered']) {
    lines.push(`== ${verdict} ==`)
    for (const u of unmatched.filter((x) => x.verdict === verdict)) {
      lines.push(`${u.context.length ? u.context.join(' > ') + ' > ' : ''}${u.selector}`)
      lines.push(`    ${u.sources.join(', ') || '(no source file names the classes)'}${u.missingInCode.length ? `; not in code: ${u.missingInCode.join(' ')}` : ''}`)
    }
    lines.push('')
  }
  fs.writeFileSync(textFile, lines.join('\n'))
  return { summary, jsonFile, textFile, unmatched }
}
