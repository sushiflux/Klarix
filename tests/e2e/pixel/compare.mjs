// Pixel harness, compare side (host). Compares a captured set against the baseline: same states, same image sizes, every RGBA byte equal,
// plus the computed-style channel. Writes three-panel diff images and report-<run>.json / .html. Exit code 1 when anything differs.
//
//   node pixel/compare.mjs <baselineSet> <currentSet> [--baseline-dir <abs path of a sets folder>] [--run <name>] [--workers 8]
//
// A set name is a folder below tests/e2e/.pixel/sets (or below --baseline-dir for the baseline). When the current set was captured with --grep
// (a subset), only the states it lists are compared; everything else of the baseline is out of scope, not "missing".
import fs from 'node:fs'
import path from 'node:path'
import os from 'node:os'
import zlib from 'node:zlib'
import crypto from 'node:crypto'
import { Worker } from 'node:worker_threads'
import { fileURLToPath } from 'node:url'
import { PROPS, normalise, NORMALISE, CAPTURE_NORMALISATION } from './styles.mjs'
import { utilityClassesOfSet, identityKey } from './utilities.mjs'

const here = path.dirname(fileURLToPath(import.meta.url))
export const PIXEL_DIR = path.resolve(here, '..', '.pixel')

export async function compareSets({ baseline, current, baselineDir, run, workers }) {
  const started = Date.now()
  const baseRoot = path.resolve(baselineDir || path.join(PIXEL_DIR, 'sets'), baseline)
  const curRoot = path.resolve(PIXEL_DIR, 'sets', current)
  const runName = run || `${current}-vs-${baseline}-${new Date().toISOString().replace(/[:.]/g, '-')}`
  const diffRoot = path.join(PIXEL_DIR, 'diff', runName)
  const baseMan = readManifest(baseRoot)
  const curMan = readManifest(curRoot)

  // the baseline must be exactly what its manifest says (nothing regenerated, nothing touched)
  const tampered = verifyHashes(baseRoot, baseMan)
  if (tampered.length) throw new Error(`baseline ${baseline} does not match its manifest (${tampered.length} file(s), e.g. ${tampered.slice(0, 3).join(', ')}); refusing to compare`)
  const curTampered = verifyHashes(curRoot, curMan)
  if (curTampered.length) throw new Error(`current set ${current} does not match its manifest: ${curTampered.slice(0, 3).join(', ')}`)

  const scope = new Set(curMan.states.map((s) => s.id))
  const inScope = (rel) => scope.has(rel.split('/')[1])
  const report = {
    run: runName, baseline, current, baselineDir: baseRoot, started: new Date(started).toISOString(),
    subset: !!curMan.grep, grep: curMan.grep, canary: curMan.canary,
    captureFailures: curMan.failures,
    skipped: curMan.skipped ?? [],
    images: { compared: 0, identical: 0, differing: [], missing: [], extra: [] },
    styles: { compared: 0, identical: 0, differing: [], missing: [], extra: [] },
    normalisation: [...NORMALISE, ...CAPTURE_NORMALISATION].map((n) => ({ prop: n.prop, why: n.why })),
  }

  // ── images ──
  const baseImgs = Object.keys(baseMan.images).filter(inScope)
  const curImgs = new Set(Object.keys(curMan.images))
  report.images.missing = baseImgs.filter((k) => !curImgs.has(k))
  report.images.extra = [...curImgs].filter((k) => !baseMan.images[k])
  const pairs = baseImgs.filter((k) => curImgs.has(k))
  report.images.compared = pairs.length
  const toDecode = []
  for (const k of pairs) {
    if (baseMan.images[k].sha256 === curMan.images[k].sha256) report.images.identical++
    else toDecode.push(k)
  }
  const results = await runPool(toDecode.map((k, i) => ({ id: i, key: k, base: path.join(baseRoot, k), cur: path.join(curRoot, k), diffFile: path.join(diffRoot, k.replace(/^px\//, '')) })), workers || Math.max(2, os.cpus().length - 2))
  for (const r of results) {
    if (r.error) report.images.differing.push({ key: r.key, error: r.error })
    else if (r.pixels === 0 && r.sameSize) report.images.identical++ // same pixels, different PNG encoding
    else report.images.differing.push({ key: r.key, pixels: r.pixels, sameSize: r.sameSize, base: r.base, cur: r.cur, bbox: r.bbox, diff: path.relative(PIXEL_DIR, path.join(diffRoot, r.key.replace(/^px\//, ''))).replace(/\\/g, '/') })
  }
  report.images.differing.sort((a, b) => (b.pixels ?? Infinity) - (a.pixels ?? Infinity))

  // ── computed styles ──
  // utility classes of the two builds (ignored in the element identity, see utilities.mjs); app classes, class changes of any other kind and tag changes are still reported
  const utils = { base: utilityClassesOfSet(baseMan), cur: utilityClassesOfSet(curMan) }
  report.utilityClasses = { baseline: utils.base.size, current: utils.cur.size }
  const baseSt = Object.keys(baseMan.styles ?? {}).filter(inScope)
  const curSt = new Set(Object.keys(curMan.styles ?? {}))
  if (curSt.size || !curMan.channels?.includes('styles')) {
    report.styles.missing = curMan.channels?.includes('styles') ? baseSt.filter((k) => !curSt.has(k)) : []
    report.styles.extra = [...curSt].filter((k) => !baseMan.styles?.[k])
    for (const k of baseSt.filter((x) => curSt.has(x))) {
      report.styles.compared++
      if (baseMan.styles[k].sha256 === curMan.styles[k].sha256) { report.styles.identical++; continue }
      const diffs = compareStyles(readGz(path.join(baseRoot, k)), readGz(path.join(curRoot, k)), utils)
      if (diffs.length) report.styles.differing.push({ key: k, count: diffs.length, first: diffs.slice(0, 40) })
      else report.styles.identical++
    }
  }

  report.seconds = Math.round((Date.now() - started) / 10) / 100
  report.ok = !report.images.differing.length && !report.images.missing.length && !report.images.extra.length &&
    !report.styles.differing.length && !report.styles.missing.length && !report.styles.extra.length && !curMan.failures.length
  fs.mkdirSync(path.join(PIXEL_DIR, 'reports'), { recursive: true })
  const jsonFile = path.join(PIXEL_DIR, 'reports', `report-${runName}.json`)
  const htmlFile = path.join(PIXEL_DIR, 'reports', `report-${runName}.html`)
  fs.writeFileSync(jsonFile, JSON.stringify(report, null, 1))
  fs.writeFileSync(htmlFile, html(report))
  return { report, jsonFile, htmlFile }
}

function readManifest(root) {
  const file = path.join(root, 'manifest.json')
  if (!fs.existsSync(file)) throw new Error(`no manifest: ${file}`)
  return JSON.parse(fs.readFileSync(file, 'utf8'))
}
function verifyHashes(root, man) {
  const bad = []
  for (const [rel, meta] of [...Object.entries(man.images), ...Object.entries(man.styles ?? {})]) {
    const file = path.join(root, rel)
    if (!fs.existsSync(file)) { bad.push(rel + ' (gone)'); continue }
    if (crypto.createHash('sha256').update(fs.readFileSync(file)).digest('hex') !== meta.sha256) bad.push(rel)
  }
  return bad
}
const readGz = (file) => JSON.parse(zlib.gunzipSync(fs.readFileSync(file)).toString('utf8'))

/** Element by element (document order): tag and classes, then every recorded property of the element and its pseudo-elements, then forced states. */
export function compareStyles(a, b, utils = { base: new Set(), cur: new Set() }) {
  const out = []
  const n = Math.max(a.elements.length, b.elements.length)
  for (let i = 0; i < n; i++) {
    const ea = a.elements[i]
    const eb = b.elements[i]
    if (!ea || !eb) { out.push({ i, what: 'element count', base: a.elements.length, cur: b.elements.length }); break }
    if (identityKey(ea.k, utils.base) !== identityKey(eb.k, utils.cur)) out.push({ i, what: 'element', base: identityKey(ea.k, utils.base), cur: identityKey(eb.k, utils.cur) })
    for (const part of ['s', 'b', 'a']) {
      const pa = ea[part] !== undefined ? a.sigs[ea[part]] : null
      const pb = eb[part] !== undefined ? b.sigs[eb[part]] : null
      if (!pa && !pb) continue
      if (!pa || !pb) { out.push({ i, el: ea.k, what: `${part === 's' ? '' : part === 'b' ? '::before' : '::after'} presence`, base: !!pa, cur: !!pb }); continue }
      for (const p of PROPS) {
        const va = normalise(p, pa[p] ?? '')
        const vb = normalise(p, pb[p] ?? '')
        if (va !== vb) out.push({ i, el: ea.k, pseudo: part === 's' ? '' : part === 'b' ? '::before' : '::after', prop: p, base: va, cur: vb })
      }
    }
    const fa = a.forced[i] ?? {}
    const fb = b.forced[i] ?? {}
    for (const st of new Set([...Object.keys(fa), ...Object.keys(fb)])) {
      const da = fa[st] ?? {}
      const db = fb[st] ?? {}
      for (const node of new Set([...Object.keys(da), ...Object.keys(db)])) {
        for (const p of new Set([...Object.keys(da[node] ?? {}), ...Object.keys(db[node] ?? {})])) {
          const va = da[node]?.[p] === undefined ? '(unchanged)' : normalise(p, da[node][p])
          const vb = db[node]?.[p] === undefined ? '(unchanged)' : normalise(p, db[node][p])
          if (va !== vb) out.push({ i, el: ea.k, forced: st, node, prop: p, base: va, cur: vb })
        }
      }
    }
  }
  return out
}

function runPool(jobs, size) {
  if (!jobs.length) return Promise.resolve([])
  return new Promise((resolve, reject) => {
    const results = []
    let next = 0
    let active = 0
    const pool = Array.from({ length: Math.min(size, jobs.length) }, () => new Worker(new URL('./compare-worker.mjs', import.meta.url)))
    const feed = (w) => {
      if (next >= jobs.length) { w.terminate(); if (--active === 0) resolve(results); return }
      const job = jobs[next++]
      w.once('message', (m) => { results.push({ ...m, key: job.key }); feed(w) })
      w.postMessage(job)
    }
    for (const w of pool) { active++; w.on('error', reject); feed(w) }
  })
}

const esc = (s) => String(s).replace(/[&<>"]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' })[c])
function html(r) {
  const rows = r.images.differing.map((d) => `<tr><td>${esc(d.key)}</td><td>${d.pixels ?? esc(d.error)}</td><td>${d.sameSize ? '' : esc(`${d.base} → ${d.cur}`)}</td><td>${esc(d.bbox ?? '')}</td><td>${d.diff ? `<a href="../${esc(d.diff)}"><img loading="lazy" src="../${esc(d.diff)}" style="max-width:600px;max-height:240px"></a>` : ''}</td></tr>`).join('\n')
  const st = r.styles.differing.map((d) => `<tr><td>${esc(d.key)}</td><td>${d.count}</td><td><pre>${esc(d.first.slice(0, 12).map((x) => JSON.stringify(x)).join('\n'))}</pre></td></tr>`).join('\n')
  const list = (t, a) => a.length ? `<h2>${t} (${a.length})</h2><pre>${esc(a.join('\n'))}</pre>` : ''
  return `<!doctype html><meta charset="utf-8"><title>Pixel compare ${esc(r.run)}</title>
<style>body{font:14px system-ui,sans-serif;margin:24px;color:#1b2230}table{border-collapse:collapse}td,th{border:1px solid #cdd3de;padding:4px 8px;vertical-align:top;text-align:left}.ok{color:#15803d}.bad{color:#b42318}pre{margin:0;white-space:pre-wrap}</style>
<h1 class="${r.ok ? 'ok' : 'bad'}">${r.ok ? 'Identical' : 'Differences'}: ${esc(r.current)} vs ${esc(r.baseline)}</h1>
<p>Images compared ${r.images.compared}, identical ${r.images.identical}, differing ${r.images.differing.length}, missing ${r.images.missing.length}, extra ${r.images.extra.length}.
Style files compared ${r.styles.compared}, identical ${r.styles.identical}, differing ${r.styles.differing.length}. Capture failures ${r.captureFailures.length}. ${r.subset ? `Subset (grep ${esc(r.grep)}).` : 'Full set.'} ${r.seconds} s.</p>
${r.captureFailures.length ? `<h2>Capture failures</h2><pre>${esc(r.captureFailures.map((f) => `${f.state}/${f.combo} ${f.channel}: ${f.error}`).join('\n'))}</pre>` : ''}
${rows ? `<h2>Differing images</h2><table><tr><th>Image</th><th>Pixels</th><th>Size</th><th>Box x,y,w,h</th><th>baseline | current | diff</th></tr>${rows}</table>` : ''}
${list('Skipped states (no development dist)', (r.skipped ?? []).map((s) => s.id))}${list('Missing images', r.images.missing)}${list('Extra images', r.images.extra)}
${st ? `<h2>Differing computed styles</h2><table><tr><th>File</th><th>Count</th><th>First differences</th></tr>${st}</table>` : ''}
${list('Missing style files', r.styles.missing)}${list('Extra style files', r.styles.extra)}
<h2>Normalisation</h2><pre>${esc(r.normalisation.map((n) => `${n.prop}: ${n.why}`).join('\n'))}</pre>`
}
