// Pixel harness, host side: build a dist, capture a set in the Playwright container, compare two sets, protect a baseline, analyse rule coverage.
//
//   node pixel/run.mjs build    --name <dist> [--ref <git ref>] [--mode development]
//   node pixel/run.mjs capture  --dist <dist> --set <name> [--dev-dist <dist>] [--grep <re>] [--workers 6] [--channels pixels,styles]
//                               [--coverage] [--canary <state id> [--canary-selector <css>]] [--replace]
//   node pixel/run.mjs compare  <baselineSet> <currentSet> [--baseline-dir <abs sets folder>] [--run <name>] [--workers n]
//   node pixel/run.mjs protect  <set>
//   node pixel/run.mjs coverage <set> [--baseline-dir <abs sets folder>]
//   node pixel/run.mjs list     [--grep <re>]          (states and image counts of the catalogue)
//   node pixel/run.mjs csseq    <distA> <distB> [--ignore-layers] [--fold-color-mix] [--fold-variants] [--json <file>] [--limit n]   (static cascade diff, see csseq.mjs)
//   node pixel/run.mjs csseq-flips <distA> <distB> [--fold-color-mix] [--fold-variants] [--audit <raw.json>] [--json <file>] [--limit n]   (winners that change)
//   node pixel/run.mjs csseq-dump <dist> [--out <file>]
//   node pixel/run.mjs csseq-selftest [--dist pre-tailwind]
//   node pixel/run.mjs utilcheck <dist> [--src <frontend/src folder>] [--verbose]   (utilities layer = class tokens of the @source files, see utilcheck.mjs)
//   node pixel/run.mjs valuecheck <old dist> <new dist> [--src <frontend/src folder>] [--json <file>] [--verbose]   (replaced rules: same value on their elements, see valuecheck.mjs)
//   node pixel/run.mjs keep-classes                     (fails if a class of pixel/keep-classes.json is gone from frontend/src)
//   node pixel/run.mjs audit [--dist pre-tailwind] [--grep <re>] [--workers 6] [--commit <ref>] [--shots]   (matched rules per element, see audit.mjs)
//
// Output lives in tests/e2e/.pixel/ (git-ignored): dist/<name>/ (+ <name>.build.json), sets/<name>/, diff/<run>/, reports/.
// No host ports: the container runs with network "none" and a random name, so several worktrees can capture at the same time.
import fs from 'node:fs'
import path from 'node:path'
import os from 'node:os'
import crypto from 'node:crypto'
import { spawnSync } from 'node:child_process'
import { fileURLToPath } from 'node:url'
import { compareSets, PIXEL_DIR } from './compare.mjs'
import { analyseCoverage } from './coverage.mjs'
import { STATES, selectStates } from './catalog.mjs'

const here = path.dirname(fileURLToPath(import.meta.url))
const E2E_DIR = path.resolve(here, '..')
const REPO = path.resolve(E2E_DIR, '..', '..')
const FRONTEND = path.join(REPO, 'frontend')
const IMAGE = 'mcr.microsoft.com/playwright:v1.65.1-noble'
// Fixed version for every harness build: version.txt changes with every commit and the build-time version shows in error details
const PINNED_VERSION = 'v2026.11.0\nv2026.11.0.0.0\n'

const [cmd, ...rest] = process.argv.slice(2)
const { args, positional } = parseArgs(rest)

function parseArgs(list) {
  const args = {}
  const positional = []
  for (let i = 0; i < list.length; i++) {
    const a = list[i]
    if (!a.startsWith('--')) { positional.push(a); continue }
    const k = a.slice(2)
    const next = list[i + 1]
    if (next === undefined || next.startsWith('--')) args[k] = true
    else { args[k] = next; i++ }
  }
  return { args, positional }
}
const die = (msg) => { console.error(`[pixel] ${msg}`); process.exit(2) }
const sha256 = (buf) => crypto.createHash('sha256').update(buf).digest('hex')
const git = (...a) => {
  const r = spawnSync('git', a, { cwd: REPO, encoding: 'utf8' })
  if (r.status !== 0) throw new Error(`git ${a.join(' ')}: ${r.stderr}`)
  return r.stdout.trim()
}
function walk(dir, out = [], base = dir) {
  for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
    const p = path.join(dir, e.name)
    if (e.isDirectory()) walk(p, out, base)
    else out.push(path.relative(base, p).replace(/\\/g, '/'))
  }
  return out.sort()
}

switch (cmd) {
  case 'build': build(); break
  case 'capture': capture(); break
  case 'compare': await compare(); break
  case 'protect': protect(); break
  case 'coverage': coverage(); break
  case 'list': list(); break
  case 'csseq': await csseq(); break
  case 'csseq-flips': await csseqFlips(); break
  case 'csseq-dump': await csseqDump(); break
  case 'csseq-selftest': await csseqSelftest(); break
  case 'keep-classes': keepClasses(); break
  case 'utilcheck': await utilcheck(); break
  case 'valuecheck': await valuecheck(); break
  case 'audit': await audit(); break
  default: die('usage: node pixel/run.mjs build|capture|compare|protect|coverage|list|csseq|csseq-flips|csseq-dump|csseq-selftest|utilcheck|valuecheck|keep-classes|audit (see the header of run.mjs)')
}

// ── build ──────────────────────────────────────────────────────────────────────────────────────────────────────────────────
function build() {
  const name = args.name || die('build: --name is required')
  const dev = args.mode === 'development'
  const out = path.join(PIXEL_DIR, 'dist', name)
  if (fs.existsSync(out)) die(`build: ${out} exists; pick another name (dists are never overwritten)`)
  const vite = path.join(FRONTEND, 'node_modules', 'vite', 'bin', 'vite.js')
  if (!fs.existsSync(vite)) die('build: frontend/node_modules is missing (npm ci in frontend/ first)')

  // Staging copy: frontend sources from the working tree or from a git ref, a pinned version.txt next to it, node_modules as a junction
  const stage = path.join(PIXEL_DIR, 'build', name)
  fs.rmSync(stage, { recursive: true, force: true })
  fs.mkdirSync(stage, { recursive: true })
  const ref = args.ref || null
  if (ref) {
    const tar = path.join(stage, 'src.tar')
    const r = spawnSync('git', ['archive', '--format=tar', '-o', tar, ref, 'frontend', 'branding/branding.json'], { cwd: REPO, encoding: 'utf8' })
    if (r.status !== 0) die(`build: git archive ${ref} failed: ${r.stderr}`)
    const x = spawnSync('tar', ['-xf', 'src.tar'], { cwd: stage, encoding: 'utf8' }) // relative: GNU tar reads "G:..." as a remote host
    if (x.status !== 0) die(`build: tar failed: ${x.stderr}`)
    fs.rmSync(tar)
  } else {
    for (const entry of fs.readdirSync(FRONTEND)) {
      if (['node_modules', 'dist'].includes(entry)) continue
      fs.cpSync(path.join(FRONTEND, entry), path.join(stage, 'frontend', entry), { recursive: true })
    }
    fs.mkdirSync(path.join(stage, 'branding'), { recursive: true })
    fs.copyFileSync(path.join(REPO, 'branding', 'branding.json'), path.join(stage, 'branding', 'branding.json'))
  }
  // the generated HTML manual (git-ignored) is not part of a ref; the app only links to it
  const manual = path.join(FRONTEND, 'public', 'handbuch')
  if (fs.existsSync(manual) && !fs.existsSync(path.join(stage, 'frontend', 'public', 'handbuch'))) fs.cpSync(manual, path.join(stage, 'frontend', 'public', 'handbuch'), { recursive: true })
  fs.writeFileSync(path.join(stage, 'version.txt'), PINNED_VERSION)
  fs.symlinkSync(path.join(FRONTEND, 'node_modules'), path.join(stage, 'frontend', 'node_modules'), 'junction')

  const env = { ...process.env, KLARIX_CHANNEL: dev ? 'dev' : 'release', ...(dev ? { NODE_ENV: 'development' } : {}) }
  const viteArgs = [vite, 'build', '--outDir', out, '--emptyOutDir', ...(dev ? ['--mode', 'development'] : [])]
  const started = Date.now()
  const r = spawnSync(process.execPath, viteArgs, { cwd: path.join(stage, 'frontend'), env, stdio: 'inherit' })
  if (r.status !== 0) die('build: vite build failed')

  // What the dist was built from: commit, state of the working tree, sha256 of every source file, lockfile, tools
  const srcRoot = path.join(stage, 'frontend', 'src')
  const srcHashes = Object.fromEntries(walk(srcRoot).map((rel) => [`frontend/src/${rel}`, sha256(fs.readFileSync(path.join(srcRoot, rel)))]))
  const meta = {
    name, created: new Date().toISOString(), seconds: Math.round((Date.now() - started) / 1000),
    source: ref ? { ref, commit: git('rev-parse', `${ref}^{commit}`) } : { ref: 'working tree', commit: git('rev-parse', 'HEAD'), frontendStatus: git('status', '--porcelain', '--', 'frontend') || '(clean)' },
    mode: dev ? 'development' : 'production', channel: env.KLARIX_CHANNEL, pinnedVersion: PINNED_VERSION.trim().split('\n'),
    node: process.version, vite: JSON.parse(fs.readFileSync(path.join(FRONTEND, 'node_modules', 'vite', 'package.json'), 'utf8')).version,
    lockfileSha256: sha256(fs.readFileSync(path.join(stage, 'frontend', 'package-lock.json'))),
    command: `KLARIX_CHANNEL=${env.KLARIX_CHANNEL}${dev ? ' NODE_ENV=development' : ''} node vite.js ${viteArgs.slice(1).map((a) => (a === out ? '<out>' : a)).join(' ')}`,
    srcFiles: Object.keys(srcHashes).length,
    srcTreeSha256: sha256(Object.entries(srcHashes).map(([k, v]) => `${v}  ${k}\n`).join('')),
    srcHashes,
    distFiles: Object.fromEntries(walk(out).filter((f) => !f.startsWith('handbuch/')).map((rel) => [rel, sha256(fs.readFileSync(path.join(out, rel)))])),
  }
  fs.writeFileSync(path.join(PIXEL_DIR, 'dist', `${name}.build.json`), JSON.stringify(meta, null, 1))
  fs.rmSync(path.join(stage, 'frontend', 'node_modules'))
  fs.rmSync(stage, { recursive: true, force: true })
  console.log(`[pixel] built ${name} (${meta.mode}, ${meta.source.ref} ${meta.source.commit.slice(0, 7)}, ${meta.srcFiles} source files, tree ${meta.srcTreeSha256.slice(0, 12)}) in ${meta.seconds} s`)
}

// ── capture ────────────────────────────────────────────────────────────────────────────────────────────────────────────────
function capture() {
  const dist = args.dist || die('capture: --dist is required')
  const set = args.set || die('capture: --set is required')
  const distDir = path.join(PIXEL_DIR, 'dist', dist)
  if (!fs.existsSync(distDir)) die(`capture: no dist ${distDir} (run "build" first)`)
  const setsDir = path.join(PIXEL_DIR, 'sets')
  const setDir = path.join(setsDir, set)
  if (fs.existsSync(setDir)) {
    if (fs.existsSync(path.join(setDir, 'PROTECTED.json'))) die(`capture: ${set} is a protected baseline; it is never written again`)
    if (!args.replace) die(`capture: set ${set} exists; pick a new name or pass --replace (never for a baseline)`)
    fs.rmSync(setDir, { recursive: true, force: true })
  }
  fs.mkdirSync(setsDir, { recursive: true })
  const container = `klarix-pixel-${crypto.randomBytes(4).toString('hex')}`
  const mount = (host, inner, ro) => ['-v', `${host}:${inner}${ro ? ':ro' : ''}`]
  const dockerArgs = ['run', '--rm', '--name', container, '--network', 'none', '--ipc=host', '--init',
    ...mount(here, '/h/pixel', true), ...mount(path.join(E2E_DIR, 'node_modules'), '/h/node_modules', true), ...mount(distDir, '/dist', true), ...mount(setsDir, '/sets', false)]
  const inner = ['node', '/h/pixel/capture.mjs', '--dist', '/dist', '--out', `/sets/${set}`, '--workers', String(args.workers || 6)]
  if (args['dev-dist']) {
    const devDir = path.join(PIXEL_DIR, 'dist', args['dev-dist'])
    if (!fs.existsSync(devDir)) die(`capture: no dev dist ${devDir}`)
    dockerArgs.push(...mount(devDir, '/dist-dev', true))
    inner.push('--dev-dist', '/dist-dev')
  }
  for (const k of ['grep', 'channels', 'canary', 'canary-selector']) if (args[k]) inner.push(`--${k}`, String(args[k]))
  if (args.coverage) inner.push('--coverage')
  console.log(`[pixel] capture ${set} from ${dist} in container ${container} (${IMAGE}, network none)`)
  const started = Date.now()
  const r = spawnSync('docker', [...dockerArgs, IMAGE, ...inner], { stdio: 'inherit' })
  const seconds = Math.round((Date.now() - started) / 1000)
  const manFile = path.join(setDir, 'manifest.json')
  if (!fs.existsSync(manFile)) die(`capture: no manifest written (docker exit ${r.status})`)
  const man = JSON.parse(fs.readFileSync(manFile, 'utf8'))
  man.image = IMAGE
  man.container = container
  man.hostSeconds = seconds
  man.dist = { name: dist, build: readBuild(dist) }
  if (args['dev-dist']) man.devDist = { name: args['dev-dist'], build: readBuild(args['dev-dist']) }
  fs.writeFileSync(manFile, JSON.stringify(man, null, 1))
  console.log(`[pixel] ${set}: ${Object.keys(man.images).length} images, ${Object.keys(man.styles).length} style files, ${man.failures.length} failures, ${seconds} s`)
  process.exit(r.status === 0 ? 0 : 1)
}
function readBuild(name) {
  const f = path.join(PIXEL_DIR, 'dist', `${name}.build.json`)
  if (!fs.existsSync(f)) return null
  const b = JSON.parse(fs.readFileSync(f, 'utf8'))
  return { source: b.source, mode: b.mode, srcTreeSha256: b.srcTreeSha256, pinnedVersion: b.pinnedVersion, lockfileSha256: b.lockfileSha256 }
}

// ── compare ────────────────────────────────────────────────────────────────────────────────────────────────────────────────
async function compare() {
  const [baseline, current] = positional
  if (!baseline || !current) die('compare: <baselineSet> <currentSet> are required')
  const { report, htmlFile, jsonFile } = await compareSets({ baseline, current, baselineDir: args['baseline-dir'], run: args.run, workers: args.workers ? Number(args.workers) : undefined })
  const i = report.images
  const s = report.styles
  console.log(`[pixel] images: ${i.compared} compared, ${i.identical} identical, ${i.differing.length} differing, ${i.missing.length} missing, ${i.extra.length} extra`)
  console.log(`[pixel] styles: ${s.compared} compared, ${s.identical} identical, ${s.differing.length} differing, ${s.missing.length} missing, ${s.extra.length} extra`)
  if (report.captureFailures.length) console.log(`[pixel] capture failures in ${current}: ${report.captureFailures.length}`)
  if (report.skipped?.length) console.log(`[pixel] SKIPPED ${report.skipped.length} state(s) of ${current} (${report.skipped[0].reason}): ${report.skipped.map((s) => s.id).join(', ')}`)
  for (const d of i.differing.slice(0, 30)) console.log(`[pixel]   ${d.key}: ${d.pixels ?? d.error} px${d.sameSize === false ? ` size ${d.base} -> ${d.cur}` : ''}${d.bbox ? ` box ${d.bbox}` : ''}`)
  for (const d of s.differing.slice(0, 30)) console.log(`[pixel]   ${d.key}: ${d.count} style differences, e.g. ${JSON.stringify(d.first[0])}`)
  console.log(`[pixel] ${report.ok ? 'IDENTICAL' : 'DIFFERENT'} (${report.seconds} s). Report: ${htmlFile}`)
  console.log(`[pixel] JSON: ${jsonFile}`)
  process.exit(report.ok ? 0 : 1)
}

// ── protect ────────────────────────────────────────────────────────────────────────────────────────────────────────────────
function protect() {
  const set = positional[0] || die('protect: <set> is required')
  const dir = path.join(PIXEL_DIR, 'sets', set)
  const manFile = path.join(dir, 'manifest.json')
  if (!fs.existsSync(manFile)) die(`protect: no manifest in ${dir}`)
  const man = JSON.parse(fs.readFileSync(manFile, 'utf8'))
  if (man.failures?.length) die(`protect: ${set} has ${man.failures.length} capture failures; a baseline must be complete`)
  const marker = { protectedAt: new Date().toISOString(), manifestSha256: sha256(fs.readFileSync(manFile)), images: Object.keys(man.images).length, styles: Object.keys(man.styles ?? {}).length, dist: man.dist }
  fs.writeFileSync(path.join(dir, 'PROTECTED.json'), JSON.stringify(marker, null, 1))
  let n = 0
  for (const rel of walk(dir)) { fs.chmodSync(path.join(dir, rel), 0o444); n++ }
  console.log(`[pixel] ${set} protected: ${n} files read-only, manifest sha256 ${marker.manifestSha256}`)
}

// ── coverage ───────────────────────────────────────────────────────────────────────────────────────────────────────────────
function coverage() {
  const set = positional[0] || die('coverage: <set> is required')
  const dir = path.resolve(args['baseline-dir'] || path.join(PIXEL_DIR, 'sets'), set)
  const { summary, jsonFile, textFile } = analyseCoverage({ setDir: dir, repo: REPO, outDir: path.join(PIXEL_DIR, 'reports'), name: set })
  console.log(`[pixel] coverage ${set}: ${summary.rules} rules, ${summary.matched} matched, ${summary.unmatched} unmatched (${summary.dead} dead candidates, ${summary.uncovered} uncovered)`)
  console.log(`[pixel] ${textFile}`)
  console.log(`[pixel] ${jsonFile}`)
}

// ── list ───────────────────────────────────────────────────────────────────────────────────────────────────────────────────
function list() {
  const states = selectStates(args.grep, { dev: true })
  const byKind = {}
  let images = 0
  for (const s of states) { byKind[s.kind] = (byKind[s.kind] ?? 0) + s.combos.length; images += s.combos.length }
  for (const s of states) console.log(`${s.id.padEnd(36)} ${s.kind.padEnd(12)} ${String(s.combos.length).padStart(3)}  ${s.tags.join(' ')}`)
  console.log(`[pixel] ${states.length} of ${STATES.length} states, ${images} images (${Object.entries(byKind).map(([k, v]) => `${k} ${v}`).join(', ')}); cpus ${os.cpus().length}`)
}

// ── csseq (static cascade comparison) ─────────────────────────────────────────────────────────────────────────────────────────
async function csseq() {
  const [a, b] = positional
  if (!a || !b) die('csseq: <distA> <distB> are required')
  const q = await import('./csseq.mjs')
  const opts = { foldColorMix: !!args['fold-color-mix'], foldVariants: !!args['fold-variants'] }
  const A = q.flattenDist(a, opts), B = q.flattenDist(b, opts)
  const r = q.diffDists(A, B, { ignoreLayers: !!args['ignore-layers'] })
  if (opts.foldColorMix) console.log(`[csseq] fold-color-mix: folded Tailwind color-mix polyfills A ${A.folded}, B ${B.folded}`)
  if (opts.foldVariants) console.log(`[csseq] fold-variants: folded @variant leicht selectors A ${A.variantsFolded}, B ${B.variantsFolded}`)
  console.log(q.formatDiff(A, B, r, args.limit ? Number(args.limit) : 200))
  if (args.json) fs.writeFileSync(path.resolve(args.json), JSON.stringify({ a: { name: a, files: A.files }, b: { name: b, files: B.files }, ...r }, null, 1))
  process.exit(r.identical ? 0 : 1)
}
async function csseqFlips() {
  const [a, b] = positional
  if (!a || !b) die('csseq-flips: <distA> <distB> are required')
  const q = await import('./csseq.mjs')
  const opts = { foldColorMix: !!args['fold-color-mix'], foldVariants: !!args['fold-variants'] }
  const r = q.precedenceFlips(q.flattenDist(a, opts), q.flattenDist(b, opts))
  // --audit: the raw result of "audit" for dist A; only the flips that competed on an audited element are listed then
  if (args.audit) r.audit = q.classifyFlips(r, JSON.parse(fs.readFileSync(path.resolve(String(args.audit)), 'utf8')))
  console.log(q.formatFlips(r, args.limit ? Number(args.limit) : (args.audit ? 0 : 200)))
  if (args.json) fs.writeFileSync(path.resolve(args.json), JSON.stringify(r, null, 1))
  const blocking = args.audit ? r.audit.competed.length : r.flips.length
  process.exit(blocking || r.duplicateNames.length ? 1 : 0)
}
async function csseqDump() {
  const name = positional[0] || die('csseq-dump: <dist> is required')
  const q = await import('./csseq.mjs')
  const text = q.formatDump(q.flattenDist(name))
  if (args.out) fs.writeFileSync(path.resolve(args.out), `${text}\n`)
  else console.log(text)
}
async function csseqSelftest() {
  const q = await import('./csseq.mjs')
  const results = q.selfTest(args.dist || 'pre-tailwind')
  for (const r of results) console.log(`[csseq] ${r.ok ? 'ok  ' : 'FAIL'} ${r.name}${r.detail ? `  ${r.detail}` : ''}`)
  process.exit(results.every((r) => r.ok) ? 0 : 1)
}

async function utilcheck() {
  const name = positional[0] || die('utilcheck: <dist> is required')
  const u = await import('./utilcheck.mjs')
  const r = u.utilCheck(name, args.src ? { src: path.resolve(String(args.src)) } : {})
  console.log(u.formatUtilCheck(r, !!args.verbose))
  process.exit(u.utilCheckStatus(r))
}

async function valuecheck() {
  const [a, b] = positional
  if (!a || !b) die('valuecheck: <old dist> <new dist> are required')
  const v = await import('./valuecheck.mjs')
  const r = v.valueCheck(a, b, args.src ? { src: path.resolve(String(args.src)) } : {})
  if (args.json) fs.writeFileSync(String(args.json), JSON.stringify(r, null, 1))
  console.log(v.formatValueCheck(r, !!args.verbose))
  process.exit(v.valueCheckStatus(r))
}

// ── keep-classes (hooks that must survive the move) ───────────────────────────────────────────────────────────────────────────
function keepClasses() {
  const spec = JSON.parse(fs.readFileSync(path.join(here, 'keep-classes.json'), 'utf8'))
  const files = walk(path.join(FRONTEND, 'src')).filter((f) => /\.(ts|tsx)$/.test(f) && !/\.test\.tsx?$/.test(f))
  const text = files.map((f) => fs.readFileSync(path.join(FRONTEND, 'src', f), 'utf8')).join('\n')
  const missing = []
  const prefixOk = new Map()
  for (const p of spec.dynamicPrefixes) {
    const ok = text.includes(p.literal)
    prefixOk.set(p.prefix, ok)
    if (!ok) missing.push(`dynamic prefix ${p.literal}…} (${p.where})`)
  }
  let literal = 0, dynamic = 0
  for (const [cls, sources] of Object.entries(spec.classes)) {
    // whole class token: not preceded or followed by a word character or a hyphen (cl-seg must not match cl-seg-item)
    const re = new RegExp(`(?<![\\w-])${cls}(?![\\w-])`)
    if (re.test(text)) { literal++; continue }
    const p = spec.dynamicPrefixes.find((d) => cls.startsWith(d.prefix) && prefixOk.get(d.prefix))
    if (p) { dynamic++; continue }
    missing.push(`${cls} (used by: ${sources.join('; ')})`)
  }
  console.log(`[pixel] keep-classes: ${Object.keys(spec.classes).length} classes (${literal} literal, ${dynamic} through a dynamic prefix), ${spec.dynamicPrefixes.length} dynamic prefixes, ${files.length} source files`)
  for (const m of missing) console.log(`[pixel]   MISSING ${m}`)
  console.log(`[pixel] keep-classes ${missing.length ? 'FAILED' : 'ok'}`)
  process.exit(missing.length ? 1 : 0)
}

// ── audit (matched rules per element in the container, joined to the source files) ─────────────────────────────────────────────
async function audit() {
  const { runAudit } = await import('./audit.mjs')
  const r = await runAudit({ image: IMAGE, pixelDir: PIXEL_DIR, e2eDir: E2E_DIR, repo: REPO, dist: args.dist || 'pre-tailwind', grep: args.grep || null,
    workers: Number(args.workers || 6), commit: args.commit || null, shots: !!args.shots })
  const t = r.report.totals
  console.log(`[audit] ${t.crossFile} cross-file overrides (${t.crossFileDifferentValue} with another value), ${t.orderDependentCrossFile} order-dependent cross-file wins (${t.orderDependentCrossFileDifferentValue}), ${t.leichtByOrder ?? 'n/a'} Leicht wins by order (${t.leichtByOrderDifferentValue ?? 'n/a'})`)
  console.log(`[audit] ${r.mdFile}`)
  console.log(`[audit] ${r.jsonFile}`)
  process.exit(r.failures ? 1 : 0)
}
