// Cascade audit (WP-C b): which source files style which classes, and where a declaration wins over one of another file or only by order.
//
//   node pixel/run.mjs audit [--dist pre-tailwind] [--grep <re>] [--workers 6] [--commit <git ref of the dist's sources>]
//
// Two halves in this file:
//   inside the Playwright container (started by run.mjs like a capture: network "none", no host ports, the frozen mock, the state catalogue)
//     every state is opened in the same way capture.mjs opens it, and for every element (and its pseudo-elements) the DevTools protocol call
//     CSS.getMatchedStylesForNode lists the author rules that match it, in cascade order. Per element and longhand property the winning
//     declaration is computed (importance first, then the protocol's order) and every other matching declaration of the same property is
//     recorded as a loser of that winner. Inherited values, user-agent rules and custom properties are left out; a property set inline is
//     skipped (the inline style wins).
//   on the host
//     every matched rule of the built CSS is joined to its source file and line: the source CSS of the commit the dist was built from is
//     minified with the Lightning CSS of frontend/node_modules and Vite's own settings (minify, the "baseline-widely-available" targets), so
//     its at-rule contexts and selectors are the same strings as in the built file; the line comes from Lightning's source map. Where a
//     context and selector exist in more than one file, the declarations decide.
//
// Output: tests/e2e/.pixel/reports/audit-<dist>.json (per class: files, cross-file overrides with winner and losers by property,
// order-dependent wins; file pairs; Leicht rules that win only by order) and audit-<dist>.md (summary with the numbers).
// Raw protocol results: tests/e2e/.pixel/audit/<dist>/raw.json. A run with --grep is partial and writes <dist>.partial instead; --shots keeps
// a screenshot of every failed page in tests/e2e/.pixel/audit/<name>/failed/.
import fs from 'node:fs'
import path from 'node:path'
import http from 'node:http'
import crypto from 'node:crypto'
import { spawnSync, execFileSync } from 'node:child_process'
import { fileURLToPath, pathToFileURL } from 'node:url'

const here = path.dirname(fileURLToPath(import.meta.url))
const ALL_SEEN = ['dashboard', 'accounts', 'bank-setup', 'transactions', 'budget', 'goals', 'debts', 'categories', 'anomalies', 'countdown', 'account', 'admin', 'about']
const LEICHT_FILE = 'frontend/src/styles/design-leicht.css'
const BASE_FILE = 'frontend/src/styles/base.css'

/** Combinations per state: the four looks at 1280 px (German) and both designs at 360 px; sweep and motion states keep their own. */
function pickCombos(state) {
  if (state.kind === 'sweep' || state.kind === 'motion') return state.combos
  const picked = state.combos.filter((c) => c.endsWith('-de-1280') || c === 'light-klassisch-de-360' || c === 'light-leicht-de-360')
  return picked.length ? picked : state.combos
}

// ══ host side ══════════════════════════════════════════════════════════════════════════════════════════════════════════════════
export async function runAudit({ image, pixelDir, e2eDir, repo, dist = 'pre-tailwind', grep = null, workers = 6, commit = null, shots = false }) {
  const distDir = path.join(pixelDir, 'dist', dist)
  if (!fs.existsSync(path.join(distDir, 'index.html'))) throw new Error(`audit: no dist ${distDir}`)
  const build = readJson(path.join(pixelDir, 'dist', `${dist}.build.json`))
  const ref = commit || build?.source?.commit
  if (!ref) throw new Error(`audit: no --commit and no source commit in ${dist}.build.json`)
  if (build?.source?.ref === 'working tree' && !commit) console.log(`[audit] note: ${dist} was built from the working tree on ${ref.slice(0, 7)}; sources are read from that commit`)
  const name = grep ? `${dist}.partial` : dist
  const rawDir = path.join(pixelDir, 'audit', name)
  fs.mkdirSync(rawDir, { recursive: true })
  const container = `klarix-audit-${crypto.randomBytes(4).toString('hex')}`
  const mount = (host, inner, ro) => ['-v', `${host}:${inner}${ro ? ':ro' : ''}`]
  const dockerArgs = ['run', '--rm', '--name', container, '--network', 'none', '--ipc=host', '--init',
    ...mount(here, '/h/pixel', true), ...mount(path.join(e2eDir, 'node_modules'), '/h/node_modules', true), ...mount(distDir, '/dist', true), ...mount(rawDir, '/out', false)]
  const inner = ['node', '/h/pixel/audit.mjs', '--inner', '--dist', '/dist', '--out', '/out/raw.json', '--workers', String(workers)]
  if (grep) inner.push('--grep', grep)
  if (shots) inner.push('--shots')
  console.log(`[audit] ${dist} in container ${container} (${image}, network none)`)
  const started = Date.now()
  const r = spawnSync('docker', [...dockerArgs, image, ...inner], { stdio: 'inherit' })
  const rawFile = path.join(rawDir, 'raw.json')
  if (r.status !== 0 && !fs.existsSync(rawFile)) throw new Error(`audit: container failed (exit ${r.status}) and wrote no result`)
  const raw = readJson(rawFile)
  raw.meta.hostSeconds = Math.round((Date.now() - started) / 1000)
  const index = await buildSourceIndex(repo, ref)
  const report = analyse(raw, index, { dist, ref })
  const outDir = path.join(pixelDir, 'reports')
  fs.mkdirSync(outDir, { recursive: true })
  const jsonFile = path.join(outDir, `audit-${name}.json`)
  const mdFile = path.join(outDir, `audit-${name}.md`)
  fs.writeFileSync(jsonFile, JSON.stringify(report, null, 1))
  fs.writeFileSync(mdFile, summaryMd(report))
  return { report, jsonFile, mdFile, failures: raw.failures.length }
}

const readJson = (f) => (fs.existsSync(f) ? JSON.parse(fs.readFileSync(f, 'utf8')) : null)
const TARGETS = { chrome: 111 << 16, edge: 111 << 16, firefox: 114 << 16, safari: (16 << 16) | (4 << 8), ios_saf: (16 << 16) | (4 << 8) } // Vite 8 cssTarget default

/** Source index: "<context> ¦ <selector>" -> [{ file, line, decls, spec }] for every CSS file of frontend/src at the given commit. */
export async function buildSourceIndex(repo, ref) {
  const q = await import('./csseq.mjs')
  const { createRequire } = await import('node:module')
  const L = createRequire(path.join(repo, 'frontend', 'package.json'))('lightningcss')
  const files = execFileSync('git', ['ls-tree', '-r', '--name-only', ref, 'frontend/src'], { cwd: repo, encoding: 'utf8' }).split('\n').filter((f) => f.endsWith('.css'))
  const index = new Map()
  let entries = 0
  for (const file of files) {
    const code = execFileSync('git', ['show', `${ref}:${file}`], { cwd: repo, encoding: 'utf8', maxBuffer: 1 << 26 })
    const res = L.transform({ filename: file, code: Buffer.from(code), minify: true, targets: TARGETS, sourceMap: true })
    const out = res.code.toString()
    const lineAt = columnToLine(JSON.parse(res.map.toString()))
    let cursor = 0
    for (const e of q.flattenCss(out, file).entries) {
      if (e.kind !== 'style') continue
      const at = out.indexOf(e.selector, cursor)
      if (at >= 0) cursor = at
      const key = ruleKey(e.ctx, e.selector)
      if (!index.has(key)) index.set(key, [])
      index.get(key).push({ file, line: at >= 0 ? lineAt(at) : null, decls: e.decls, spec: e.spec })
      entries++
    }
  }
  return { files, entries, index, ref }
}
const ruleKey = (ctx, selector) => `${ctx.map((c) => c.replace(/\s+/g, '')).join(' » ')} ¦ ${selector}`

/** Source map (one generated line) -> function(column) => original line (1-based) */
function columnToLine(map) {
  const B64 = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/'
  const segs = []
  let col = 0, src = 0, line = 0
  const first = (map.mappings || '').split(';')[0]
  for (const seg of first.split(',')) {
    if (!seg) continue
    const vals = []
    let shift = 0, value = 0
    for (const ch of seg) {
      const d = B64.indexOf(ch)
      value += (d & 31) << shift
      if (d & 32) shift += 5
      else { vals.push(value & 1 ? -(value >> 1) : value >> 1); value = 0; shift = 0 }
    }
    col += vals[0]
    if (vals.length >= 4) { src += vals[1]; line += vals[2] }
    segs.push([col, line + 1])
  }
  return (c) => {
    let lo = 0, hi = segs.length - 1, best = null
    while (lo <= hi) { const mid = (lo + hi) >> 1; if (segs[mid][0] <= c) { best = segs[mid][1]; lo = mid + 1 } else hi = mid - 1 }
    return best
  }
}

const normDecl = (d) => {
  const t = d.trim()
  const i = t.indexOf(':')
  if (i < 0) return t.replace(/\s+/g, ' ')
  let v = t.slice(i + 1).replace(/\s+/g, ' ').trim()
  const imp = /\s*!\s*important$/i.test(v)
  if (imp) v = v.replace(/\s*!\s*important$/i, '')
  return `${t.slice(0, i).trim().toLowerCase()}: ${v}${imp ? ' !important' : ''}`
}
function splitDecls(text) {
  const out = []
  let depth = 0, quote = null, start = 0
  for (let i = 0; i < text.length; i++) {
    const ch = text[i]
    if (quote) { if (ch === '\\') i++; else if (ch === quote) quote = null; continue }
    if (ch === '"' || ch === "'") quote = ch
    else if (ch === '(') depth++
    else if (ch === ')') depth--
    else if (ch === ';' && depth === 0) { out.push(text.slice(start, i)); start = i + 1 }
  }
  out.push(text.slice(start))
  return out.map((d) => d.trim()).filter(Boolean).map(normDecl)
}

/** Joins every recorded rule to its source and evaluates the overrides. */
export function analyse(raw, src, { dist, ref }) {
  // 1. rule -> source per selector
  const unresolved = []
  const ambiguous = []
  const where = {} // rule id -> [ { file, line, spec } per selector ]
  for (const [id, r] of Object.entries(raw.rules)) {
    const decls = splitDecls(r.cssText || '').sort().join('; ')
    const ctxOptions = contextOrders(r)
    where[id] = r.selectors.map((s) => {
      let cands = null
      for (const ctx of ctxOptions) { cands = src.index.get(ruleKey(ctx, s.text)); if (cands) break }
      if (!cands) { unresolved.push(`${r.sheet} ${ctxOptions[0].join(' » ')} ${s.text}`); return null }
      if (cands.length === 1) return cands[0]
      const same = cands.filter((c) => [...c.decls].sort().join('; ') === decls)
      if (same.length === 1) return same[0]
      const files = new Set((same.length ? same : cands).map((c) => c.file))
      if (files.size > 1) ambiguous.push(`${s.text} in ${[...files].join(', ')}`)
      return (same.length ? same : cands)[0]
    })
  }
  const loc = (id, matchIdx) => {
    const list = where[id] || []
    const i = (matchIdx && matchIdx.length ? matchIdx : list.map((_, k) => k)).find((k) => list[k]) ?? -1
    return i >= 0 ? list[i] : null
  }
  const shortFile = (f) => (f ? f.replace(/^frontend\/src\//, '') : '?')
  const ref_ = (id, matchIdx) => {
    const r = raw.rules[id]
    const l = loc(id, matchIdx)
    const sel = (matchIdx && matchIdx.length ? matchIdx : [0]).map((k) => r.selectors[k]?.text).join(', ')
    const ctx = contextOrders(r)[0]
    return `${shortFile(l?.file)}:${l?.line ?? '?'} ${ctx.length ? ctx.join(' » ') + ' › ' : ''}${sel}`
  }
  const specOf = (o, side) => o[`${side}Spec`] || loc(o[side], o[`${side}Sel`])?.spec || null

  // 2. overrides
  const cmp = (x, y) => (x && y ? x[0] - y[0] || x[1] - y[1] || x[2] - y[2] : null)
  const overrides = raw.overrides.map((o) => {
    const wf = loc(o.w, o.wSel)?.file ?? null
    const lf = loc(o.l, o.lSel)?.file ?? null
    const ws = specOf(o, 'w'), ls = specOf(o, 'l')
    const orderOnly = o.wImp === o.lImp && cmp(ws, ls) === 0
    return { ...o, wFile: wf, lFile: lf, crossFile: !!(wf && lf && wf !== lf), orderOnly, sameValue: o.wv === o.lv, wSpec: ws, lSpec: ls, winner: ref_(o.w, o.wSel), loser: ref_(o.l, o.lSel) }
  })
  const cross = overrides.filter((o) => o.crossFile)
  const orderCross = cross.filter((o) => o.orderOnly)
  const orderSame = overrides.filter((o) => !o.crossFile && o.orderOnly && o.wFile && o.lFile)
  // The Leicht rules lived in one file; a source tree without that file (the Tailwind migration moved them into the building blocks) has no such figure
  const leichtApplicable = src.files.includes(LEICHT_FILE)
  const leicht = leichtApplicable ? cross.filter((o) => o.orderOnly && o.wFile === LEICHT_FILE) : []

  // 3. per class
  const classes = {}
  for (const [cls, ids] of Object.entries(raw.classRules)) {
    const files = {}
    for (const id of ids) { const f = shortFile(loc(id)?.file); files[f] = (files[f] || 0) + 1 }
    classes[cls] = { elements: raw.classCounts[cls] || 0, files: Object.entries(files).sort((a, b) => b[1] - a[1]).map(([f, n]) => ({ file: f, rules: n })), crossFileOverrides: [], orderDependentWins: [] }
  }
  const brief = (o) => ({ prop: (o.pseudo || '') + o.prop, winner: o.winner, winnerValue: o.wv, loser: o.loser, loserValue: o.lv, sameValue: o.sameValue, important: o.wImp || o.lImp || undefined,
    specificity: `${(o.wSpec || []).join(',')} vs ${(o.lSpec || []).join(',')}`, states: o.states })
  for (const o of overrides) {
    if (!o.crossFile && !o.orderOnly) continue
    for (const cls of o.classes) {
      const c = classes[cls] || (classes[cls] = { elements: raw.classCounts[cls] || 0, files: [], crossFileOverrides: [], orderDependentWins: [] })
      if (o.crossFile) c.crossFileOverrides.push(brief(o))
      if (o.orderOnly && o.wFile && o.lFile) c.orderDependentWins.push({ ...brief(o), crossFile: o.crossFile })
    }
  }
  const pairCount = (list) => {
    const m = new Map()
    for (const o of list) { const k = `${shortFile(o.wFile)} <- ${shortFile(o.lFile)}`; m.set(k, (m.get(k) || 0) + 1) }
    return [...m].sort((a, b) => b[1] - a[1]).map(([pair, n]) => ({ pair, n }))
  }
  const fileCount = (list) => {
    const m = new Map()
    for (const o of list) for (const f of new Set([o.wFile, o.lFile])) m.set(shortFile(f), (m.get(shortFile(f)) || 0) + 1)
    return [...m].sort((a, b) => b[1] - a[1]).map(([file, n]) => ({ file, n }))
  }
  return {
    meta: { dist, sourceCommit: ref, ...raw.meta, sourceFiles: src.files.length, sourceEntries: src.entries, rules: Object.keys(raw.rules).length,
      unresolvedSelectors: unresolved.length, ambiguousSelectors: [...new Set(ambiguous)].length },
    totals: {
      overridePairs: overrides.length,
      crossFile: cross.length, crossFileDifferentValue: cross.filter((o) => !o.sameValue).length,
      // the reset and element defaults of base.css lose to almost everything; without them the overrides between component and page files remain
      crossFileWithoutBaseLosers: cross.filter((o) => o.lFile !== BASE_FILE).length, crossFileWithoutBaseLosersDifferentValue: cross.filter((o) => o.lFile !== BASE_FILE && !o.sameValue).length,
      orderDependentCrossFile: orderCross.length, orderDependentCrossFileDifferentValue: orderCross.filter((o) => !o.sameValue).length,
      orderDependentSameFile: orderSame.length, orderDependentSameFileDifferentValue: orderSame.filter((o) => !o.sameValue).length,
      leichtByOrder: leichtApplicable ? leicht.length : null, leichtByOrderDifferentValue: leichtApplicable ? leicht.filter((o) => !o.sameValue).length : null,
      classes: Object.keys(classes).length,
    },
    filePairs: { crossFile: pairCount(cross), orderDependentCrossFile: pairCount(orderCross), orderDependentCrossFileDifferentValue: pairCount(orderCross.filter((o) => !o.sameValue)) },
    files: { crossFile: fileCount(cross), orderDependentCrossFile: fileCount(orderCross) },
    leichtByOrder: leicht.map(brief),
    orderDependentCrossFile: orderCross.map(brief),
    classes,
    unresolved: [...new Set(unresolved)].slice(0, 200),
    ambiguous: [...new Set(ambiguous)],
    failures: raw.failures,
  }
}

// The protocol lists a rule's grouping rules separately (media, supports, container); csseq writes them outer to inner. Every plausible order is
// tried against the index; the first is the one used for display.
function contextOrders(r) {
  const media = (r.media || []).filter((m) => m.source === 'mediaRule').map((m) => `@media ${m.text}`)
  const sup = (r.supports || []).map((t) => `@supports ${t}`)
  const cont = (r.container || []).map((t) => `@container ${t}`)
  const rev = (a) => a.slice().reverse()
  const out = []
  for (const m of [rev(media), media]) for (const s of [rev(sup), sup]) out.push([...m, ...s], [...s, ...m])
  if (cont.length) for (const o of out.slice()) out.push([...o, ...cont], [...cont, ...o])
  return out
}

export function summaryMd(r) {
  const t = r.totals
  const m = r.meta
  const lines = []
  lines.push(`# Cascade audit of \`${m.dist}\``, '')
  lines.push(`Sources: \`frontend/src/**/*.css\` at ${m.sourceCommit.slice(0, 7)} (${m.sourceFiles} files, ${m.sourceEntries} selector entries). Run: ${m.jobs} state/combination pages, ${m.elements} elements (+ ${m.pseudoTargets} pseudo-elements), ${m.rules} distinct matched rules, ${m.seconds} s in the container, ${m.failures} failed pages. Unresolved selectors: ${m.unresolvedSelectors}, ambiguous: ${m.ambiguousSelectors}.`, '')
  lines.push('Counted are distinct pairs (winning declaration, losing declaration, longhand property) over all states; custom properties, inherited values and user-agent rules are left out.', '')
  lines.push('| What | Pairs | With a different value |', '|---|---|---|')
  lines.push(`| All overrides (a matching declaration loses to another) | ${t.overridePairs} | |`)
  lines.push(`| Cross-file overrides | ${t.crossFile} | ${t.crossFileDifferentValue} |`)
  lines.push(`| Cross-file overrides without a loser in base.css (reset, element defaults) | ${t.crossFileWithoutBaseLosers} | ${t.crossFileWithoutBaseLosersDifferentValue} |`)
  lines.push(`| Order-dependent wins across files (equal specificity and importance) | ${t.orderDependentCrossFile} | ${t.orderDependentCrossFileDifferentValue} |`)
  lines.push(`| Order-dependent wins inside one file | ${t.orderDependentSameFile} | ${t.orderDependentSameFileDifferentValue} |`)
  lines.push(`| Leicht rules that win only by order | ${t.leichtByOrder ?? 'n/a (no ' + LEICHT_FILE + ' in this source tree)'} | ${t.leichtByOrderDifferentValue ?? 'n/a'} |`, '')
  const table = (title, list, n = 15) => {
    lines.push(`## ${title}`, '', '| Winner file <- loser file | Pairs |', '|---|---|')
    for (const p of list.slice(0, n)) lines.push(`| ${p.pair} | ${p.n} |`)
    lines.push('')
  }
  table('Cross-file overrides by file pair, losers in base.css left out (top 15)', r.filePairs.crossFile.filter((p) => !p.pair.endsWith('<- styles/base.css')))
  table('Order-dependent cross-file wins with a different value, by file pair (top 15)', r.filePairs.orderDependentCrossFileDifferentValue)
  lines.push('## Files most involved in order-dependent cross-file wins', '', '| File | Pairs |', '|---|---|')
  for (const f of r.files.orderDependentCrossFile.slice(0, 12)) lines.push(`| ${f.file} | ${f.n} |`)
  lines.push('')
  const classesByOrder = Object.entries(r.classes).map(([c, v]) => [c, v.orderDependentWins.filter((o) => o.crossFile && !o.sameValue).length]).filter(([, n]) => n).sort((a, b) => b[1] - a[1])
  lines.push(`## Classes with order-dependent cross-file wins (different value): ${classesByOrder.length}`, '')
  lines.push(classesByOrder.slice(0, 40).map(([c, n]) => `\`${c}\` ${n}`).join(', '), '')
  lines.push(`## Leicht rules that win only by order, different value (${t.leichtByOrderDifferentValue ?? 'n/a'}; first 25)`, '')
  for (const o of r.leichtByOrder.filter((o) => !o.sameValue).slice(0, 25)) lines.push(`- \`${o.prop}\`: ${o.winner} (${o.winnerValue}) over ${o.loser} (${o.loserValue})`)
  lines.push('', 'Details per class (files, cross-file overrides with winner and loser per property, order-dependent wins): the JSON next to this file.', '')
  return lines.join('\n')
}

// ══ container side ═══════════════════════════════════════════════════════════════════════════════════════════════════════════
async function inner() {
  const args = {}
  const list = process.argv.slice(2)
  for (let i = 0; i < list.length; i++) {
    if (!list[i].startsWith('--')) continue
    const k = list[i].slice(2), next = list[i + 1]
    if (next === undefined || next.startsWith('--')) args[k] = true
    else { args[k] = next; i++ }
  }
  const { chromium } = await import('playwright')
  const { mockApi } = await import('./mock/demo-data.mjs')
  const { mockExtensions } = await import('./mock/extensions.mjs')
  const { NOW, parseCombo, selectStates } = await import('./catalog.mjs')

  const MIME = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.css': 'text/css', '.svg': 'image/svg+xml', '.woff2': 'font/woff2', '.woff': 'font/woff',
    '.ttf': 'font/ttf', '.json': 'application/json', '.png': 'image/png', '.ico': 'image/x-icon', '.webp': 'image/webp', '.pdf': 'application/pdf', '.md': 'text/markdown' }
  const root = args.dist
  const server = http.createServer((req, res) => {
    const url = new URL(req.url, 'http://x')
    let file = path.join(root, decodeURIComponent(url.pathname))
    if (!file.startsWith(root) || !fs.existsSync(file) || fs.statSync(file).isDirectory()) file = path.join(root, 'index.html')
    res.writeHead(200, { 'content-type': MIME[path.extname(file)] ?? 'application/octet-stream', 'cache-control': 'no-store' })
    fs.createReadStream(file).pipe(res)
  })
  await new Promise((r) => server.listen(5611, '127.0.0.1', r))

  const jobs = []
  for (const state of selectStates(args.grep, { dev: false })) for (const combo of pickCombos(state)) jobs.push({ state, combo: parseCombo(combo) })
  const browser = await chromium.launch({ args: ['--font-render-hinting=none', '--disable-skia-runtime-opts', '--disable-lcd-text'] })

  const rules = new Map()
  const classRules = new Map()
  const classCounts = new Map()
  const overrides = new Map()
  const failures = []
  let elements = 0, pseudoTargets = 0, done = 0, next = 0
  const t0 = Date.now()

  const runJob = async ({ state, combo }) => {
    const ctx = await browser.newContext({
      viewport: { width: combo.width, height: combo.height }, deviceScaleFactor: 1, colorScheme: 'light', timezoneId: 'Europe/Berlin', locale: combo.lang === 'de' ? 'de-DE' : 'en-GB',
      reducedMotion: state.motion ? 'no-preference' : 'reduce', serviceWorkers: 'block', permissions: ['clipboard-read', 'clipboard-write'],
    })
    const page = await ctx.newPage()
    const net = { pending: 0 }
    page.on('request', () => net.pending++)
    page.on('requestfinished', () => net.pending--)
    page.on('requestfailed', () => net.pending--)
    try {
      // page setup exactly as capture.mjs runJob does it
      if (state.clock === 'install') await page.clock.install({ time: new Date(NOW) })
      else await page.clock.setFixedTime(new Date(NOW))
      const user = { userId: 1, username: 'mia', displayName: 'Mia Berger', role: 'Administrator', mustChangePassword: false, mustSetup2FA: false, showCountdown: false, ...(state.user ?? {}) }
      const helper = state.helper ?? { intro: true, screens: ALL_SEEN }
      await page.addInitScript(([c, guest, user, helper, storage, session]) => {
        Error.prepareStackTrace = (err) => `${err.name}: ${err.message}\n    at frozen (pixel-harness)`
        const pre = 'klarix_'
        localStorage.setItem(pre + 'theme', c.theme)
        localStorage.setItem(pre + 'design', c.design)
        localStorage.setItem(pre + 'lang', c.lang)
        localStorage.setItem(pre + 'helper_seen', JSON.stringify(helper))
        if (!guest) {
          localStorage.setItem(pre + 'token', 'pixel-harness-token')
          localStorage.setItem(pre + 'user', JSON.stringify(user))
        }
        for (const [k, v] of Object.entries(storage)) localStorage.setItem(pre + k, v)
        if (!sessionStorage.getItem('__pixel_seeded')) {
          for (const [k, v] of Object.entries(session)) sessionStorage.setItem(pre + k, v)
          sessionStorage.setItem('__pixel_seeded', '1')
        }
      }, [{ theme: combo.theme, design: combo.design, lang: combo.lang }, !!state.guest, user, helper, state.storage ?? {}, state.session ?? {}])
      await mockApi(page, combo.lang, state.mock ?? {})
      await mockExtensions(page, combo.lang, state.mock ?? {})
      // a protocol session only where capture.mjs opens one before the page loads (emulated media); otherwise after the page is ready
      let cdp = null
      if (state.media) {
        cdp = await ctx.newCDPSession(page)
        await cdp.send('Emulation.setEmulatedMedia', { features: [{ name: 'prefers-color-scheme', value: 'light' }, { name: 'prefers-reduced-motion', value: state.motion ? 'no-preference' : 'reduce' }, ...state.media] })
      }
      await page.goto(`http://127.0.0.1:5611${state.url}`, { waitUntil: 'load' })
      await settle(page, net, state)
      if (state.ready) await page.locator(state.ready).first().waitFor({ state: 'visible', timeout: 15000 })
      const h = helpers(page, net, state, { width: combo.width, height: combo.height })
      if (state.act) await state.act(page, h)
      if (!h.keepMouse && h.mouseMoved) await page.mouse.move(-1, -1)
      await settle(page, net, state)
      // settle alone can return between the app shell and the lazily loaded page (no request open for a moment): wait for a stable DOM
      // without the page-loading placeholder (unless the state is a loading state on purpose)
      await waitForDom(page, state)
      await settle(page, net, state)
      cdp ??= await ctx.newCDPSession(page)
      await record(cdp, `${state.id}/${combo.id}`)
      await cdp.detach().catch(() => {})
    } catch (e) {
      // --shots: a screenshot of every failed page next to the raw result, to see where the state's act() stopped
      if (args.shots) {
        const dir = path.join(path.dirname(args.out), 'failed')
        fs.mkdirSync(dir, { recursive: true })
        await page.screenshot({ path: path.join(dir, `${state.id}__${combo.id}.png`) }).catch(() => {})
      }
      throw e
    } finally {
      await ctx.close()
    }
  }

  const record = async (cdp, label) => {
    const sheets = new Map()
    cdp.on('CSS.styleSheetAdded', ({ header }) => sheets.set(header.styleSheetId, header.sourceURL))
    await cdp.send('DOM.enable')
    await cdp.send('CSS.enable')
    const { root } = await cdp.send('DOM.getDocument', { depth: -1 })
    const nodes = []
    const visit = (n, inBody) => {
      if (n.nodeType === 1) {
        const tag = n.nodeName.toLowerCase()
        if (['head', 'script', 'style', 'template', 'noscript'].includes(tag)) return
        const attrs = n.attributes || []
        let cls = ''
        for (let i = 0; i < attrs.length; i += 2) if (attrs[i] === 'class') cls = attrs[i + 1]
        nodes.push({ id: n.nodeId, tag, classes: cls.trim().split(/\s+/).filter(Boolean) })
      }
      for (const c of n.children || []) visit(c, inBody)
    }
    visit(root, false)
    for (const n of nodes) {
      let res
      try { res = await cdp.send('CSS.getMatchedStylesForNode', { nodeId: n.id }) } catch { continue }
      elements++
      const keys = n.classes.length ? n.classes : [`<${n.tag}>`]
      for (const k of keys) classCounts.set(k, (classCounts.get(k) || 0) + 1)
      const inline = new Set()
      for (const p of res.inlineStyle?.cssProperties || []) {
        if (p.disabled || p.parsedOk === false) continue
        if (p.longhandProperties?.length) for (const lh of p.longhandProperties) inline.add(lh.name)
        else inline.add(p.name)
      }
      evaluate(res.matchedCSSRules || [], '', keys, inline, sheets, label)
      for (const pe of res.pseudoElements || []) { if ((pe.matches || []).some((m) => m.rule.origin === 'regular')) pseudoTargets++; evaluate(pe.matches || [], `::${pe.pseudoType}`, keys, new Set(), sheets, label) }
    }
  }

  const specOf = (sel) => (sel?.specificity ? [sel.specificity.a, sel.specificity.b, sel.specificity.c] : null)
  const evaluate = (matches, pseudo, keys, inline, sheets, label) => {
    const list = []
    for (const m of matches) {
      const r = m.rule
      if (r.origin !== 'regular') continue
      let sheet = sheets.get(r.styleSheetId) || '?'
      try { sheet = new URL(sheet).pathname } catch { /* keep */ }
      const range = r.style?.range
      const id = `${sheet}@${range ? `${range.startLine}:${range.startColumn}` : r.selectorList.text}`
      if (!rules.has(id)) {
        rules.set(id, {
          sheet, selectors: r.selectorList.selectors.map((s) => ({ text: s.text, spec: specOf(s) })), cssText: r.style?.cssText ?? '',
          media: (r.media || []).map((x) => ({ text: x.text, source: x.source })), supports: (r.supports || []).map((x) => x.text),
          container: (r.containerQueries || []).map((x) => x.text), layers: (r.layers || []).map((x) => x.text),
        })
      }
      for (const k of keys) { if (!classRules.has(k)) classRules.set(k, new Set()); classRules.get(k).add(id) }
      const sel = m.matchingSelectors || []
      let spec = null
      // the rule counts with its most specific matching selector
      for (const i of sel) { const s = specOf(r.selectorList.selectors[i]); if (s && (!spec || (s[0] - spec[0] || s[1] - spec[1] || s[2] - spec[2]) > 0)) spec = s }
      const decl = new Map()
      for (const p of r.style?.cssProperties || []) {
        if (p.disabled || p.parsedOk === false || p.name.startsWith('--')) continue
        if (p.longhandProperties?.length) for (const lh of p.longhandProperties) decl.set(lh.name, { v: lh.value, imp: !!p.important })
        else if (p.range || !decl.has(p.name)) decl.set(p.name, { v: p.value, imp: !!p.important })
      }
      list.push({ id, sel, spec, decl })
    }
    const props = new Set()
    for (const x of list) for (const p of x.decl.keys()) props.add(p)
    for (const prop of props) {
      if (inline.has(prop)) continue
      const decls = []
      list.forEach((x, order) => { const d = x.decl.get(prop); if (d) decls.push({ ...d, x, order }) })
      if (decls.length < 2) continue
      // winner: important first, then the later one in the protocol's cascade order
      let w = decls[0]
      for (const d of decls) if ((d.imp && !w.imp) || (d.imp === w.imp && d.order > w.order)) w = d
      for (const l of decls) {
        if (l === w || l.x.id === w.x.id) continue
        const key = `${pseudo}|${prop}|${w.x.id}|${w.x.sel.join(',')}|${l.x.id}|${l.x.sel.join(',')}`
        let o = overrides.get(key)
        if (!o) {
          o = { pseudo, prop, w: w.x.id, wSel: w.x.sel, wSpec: w.x.spec, wImp: w.imp, wv: w.v, l: l.x.id, lSel: l.x.sel, lSpec: l.x.spec, lImp: l.imp, lv: l.v, count: 0, states: [], classes: new Set() }
          overrides.set(key, o)
        }
        o.count++
        if (o.states.length < 3 && !o.states.includes(label)) o.states.push(label)
        for (const k of keys) o.classes.add(k)
      }
    }
  }

  const worker = async () => {
    while (next < jobs.length) {
      const job = jobs[next++]
      try { await runJob(job) } catch (e) { failures.push({ state: job.state.id, combo: job.combo.id, error: String(e?.message ?? e).split('\n').slice(0, 3).join(' | ') }) }
      done++
      if (done % 25 === 0 || done === jobs.length) console.log(`[audit] ${done}/${jobs.length} (${Math.round((Date.now() - t0) / 1000)} s), ${elements} elements, ${rules.size} rules, ${overrides.size} override pairs`)
    }
  }
  await Promise.all(Array.from({ length: Math.min(Number(args.workers || 6), jobs.length) }, worker))
  await browser.close()
  server.close()
  const out = {
    meta: { jobs: jobs.length, elements, pseudoTargets, seconds: Math.round((Date.now() - t0) / 1000), failures: failures.length, grep: args.grep || null, browser: browser.version() },
    rules: Object.fromEntries(rules),
    classRules: Object.fromEntries([...classRules].map(([k, v]) => [k, [...v]])),
    classCounts: Object.fromEntries(classCounts),
    overrides: [...overrides.values()].map((o) => ({ ...o, classes: [...o.classes] })),
    failures,
  }
  fs.writeFileSync(args.out, JSON.stringify(out))
  console.log(`[audit] ${jobs.length} pages, ${elements} elements, ${rules.size} rules, ${overrides.size} override pairs, ${failures.length} failures, ${out.meta.seconds} s`)
  for (const f of failures) console.log(`[audit] FAIL ${f.state}/${f.combo}: ${f.error}`)
}

// The helpers and the settle wait of capture.mjs (same behaviour, so every state reaches the same look before it is read)
function helpers(page, net, state, viewport) {
  const h = {
    clockInstalled: state.clock === 'install',
    /** Sets the window height for the rest of the state, as in capture.mjs. */
    async windowHeight(height) { viewport.height = height; await page.setViewportSize(viewport); await settle(page, net, state); await realFrame(state) },
    keepMouse: false,
    mouseMoved: false,
    async click(locator) { await locator.click({ timeout: 15000 }); h.mouseMoved = true; await settle(page, net, state) },
    async hover(locator) { await locator.hover({ timeout: 15000 }); h.mouseMoved = true; h.keepMouse = true; await settle(page, net, state) },
    async focusVisible(locator) {
      await page.keyboard.press('Shift')
      await locator.focus({ timeout: 15000 })
      const ok = await locator.evaluate((el) => el.matches(':focus-visible'))
      if (!ok) throw new Error('focusVisible: element did not get :focus-visible')
      await settle(page, net, state)
    },
    async visible(p, sel) { await p.locator(sel).first().waitFor({ state: 'visible', timeout: 15000 }); await settle(page, net, state) },
  }
  return h
}
/** A short real-time wait when the fake clock is installed (as in capture.mjs). */
async function realFrame(state) {
  if (state.clock === 'install') await new Promise((r) => setTimeout(r, 150))
}
async function waitForDom(page, state) {
  let last = null, same = 0
  const deadline = Date.now() + 15000
  while (Date.now() < deadline) {
    const now = await page.evaluate(() => `${document.querySelectorAll('*').length}:${document.body.innerHTML.length}:${document.querySelector('.cl-page-loading') ? 1 : 0}`)
    const loading = now.endsWith(':1') && !state.pending
    same = now === last && !loading ? same + 1 : 0
    last = now
    if (same >= 3) return
    await new Promise((r) => setTimeout(r, 100))
  }
  throw new Error(`audit: DOM did not settle (${last})`)
}
async function settle(page, net, state) {
  const deadline = Date.now() + 20000
  for (;;) {
    if (state.pending || net.pending <= 0) {
      const quiet = await page.evaluate(async (installed) => {
        const frame = () => new Promise((r) => { if (installed) { const ch = new MessageChannel(); ch.port1.onmessage = () => r(); ch.port2.postMessage(0) } else requestAnimationFrame(() => r()) })
        await document.fonts.ready
        const faces = [...document.fonts]
        await Promise.all(faces.map((f) => f.load().catch(() => null)))
        await Promise.all([...document.images].map((img) => (img.complete ? null : img.decode().catch(() => null))))
        for (let i = 0; i < 120; i++) {
          if (!document.getAnimations().some((a) => a.playState === 'running' && a.effect?.getComputedTiming().iterations !== Infinity)) break
          await frame()
        }
        await frame(); await frame()
        return true
      }, state.clock === 'install')
      if (quiet && (state.pending || net.pending <= 0)) return
    }
    if (Date.now() > deadline) throw new Error(`settle: ${net.pending} request(s) still open`)
    await new Promise((r) => setTimeout(r, 25))
  }
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href && process.argv.includes('--inner')) await inner()
