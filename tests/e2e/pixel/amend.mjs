// Pixel harness: change a (protected) baseline set in a controlled, logged way: replace the files of some states, or add new states. Everything else in
// the set stays byte for byte as it is. The files come from a second set captured from the same frozen dist.
//
//   node pixel/amend.mjs <targetSet> <sourceSet> --states <regex> --replace|--add|--fill [--note "why"]
//
//   --replace   every state matching the regex must exist in the target and in the source; its files in the target are replaced
//   --add       every state matching the regex must be missing in the target; its files are added
//   --fill      only for an unprotected capture set that lost pictures to capture failures: files of the matching states that are missing in the target are
//               added; every file that exists in both must be byte-identical (otherwise nothing is written)
//
// Checks before anything is written: the source set has no capture failures and comes from the same dist (and development dist) as the target.
// Protection (read-only files, PROTECTED.json) is lifted for the files that change and the manifest, then set again for the whole set; the old and the new
// manifest sha256 are printed and recorded in the manifest ("amendments"). The CSS coverage data of the source is merged into the target's.
import fs from 'node:fs'
import path from 'node:path'
import crypto from 'node:crypto'
import { fileURLToPath } from 'node:url'

const here = path.dirname(fileURLToPath(import.meta.url))
const SETS = path.resolve(here, '..', '.pixel', 'sets')
const args = process.argv.slice(2)
const flag = (name) => { const i = args.indexOf(`--${name}`); return i < 0 ? null : (args[i + 1]?.startsWith('--') || args[i + 1] === undefined ? true : args[i + 1]) }
const [targetName, sourceName] = args.filter((a) => !a.startsWith('--')).slice(0, 2)
const statesRe = flag('states')
const mode = flag('replace') ? 'replace' : flag('add') ? 'add' : flag('fill') ? 'fill' : null
const note = flag('note') && flag('note') !== true ? flag('note') : ''
const die = (m) => { console.error(`[amend] ${m}`); process.exit(2) }
if (!targetName || !sourceName || typeof statesRe !== 'string' || !mode) die('usage: amend <targetSet> <sourceSet> --states <regex> --replace|--add|--fill [--note text]')

const sha256 = (b) => crypto.createHash('sha256').update(b).digest('hex')
const target = path.join(SETS, targetName)
const source = path.join(SETS, sourceName)
const manPath = (d) => path.join(d, 'manifest.json')
for (const d of [target, source]) if (!fs.existsSync(manPath(d))) die(`no manifest in ${d}`)
const tMan = JSON.parse(fs.readFileSync(manPath(target), 'utf8'))
const sMan = JSON.parse(fs.readFileSync(manPath(source), 'utf8'))
if (sMan.failures?.length) die(`source ${sourceName} has ${sMan.failures.length} capture failures`)
const same = (a, b) => JSON.stringify(a) === JSON.stringify(b)
if (!same(tMan.dist?.build?.srcTreeSha256, sMan.dist?.build?.srcTreeSha256) || tMan.dist?.name !== sMan.dist?.name) die('source and target were captured from different dists')
if (!same(tMan.devDist?.build?.srcTreeSha256, sMan.devDist?.build?.srcTreeSha256)) die('source and target were captured from different development dists')

const re = new RegExp(`^(${statesRe})$`)
const stateOf = (rel) => rel.split('/')[1]
const pick = (obj) => Object.keys(obj ?? {}).filter((k) => re.test(stateOf(k)))
const sKeys = [...pick(sMan.images), ...pick(sMan.styles)]
const tKeys = [...pick(tMan.images), ...pick(tMan.styles)]
if (!sKeys.length) die('the regex matches no file of the source set')
if (mode === 'add' && tKeys.length) die(`--add: ${tKeys.length} file(s) of these states already exist in ${targetName}, e.g. ${tKeys[0]}`)
if (mode === 'replace') {
  const missing = tKeys.filter((k) => !sKeys.includes(k))
  const extra = sKeys.filter((k) => !tKeys.includes(k))
  if (missing.length || extra.length) die(`--replace: the state files differ (only in target: ${missing.slice(0, 3).join(', ') || '-'}; only in source: ${extra.slice(0, 3).join(', ') || '-'})`)
}

if (mode === 'fill') {
  if (fs.existsSync(path.join(target, 'PROTECTED.json'))) die('--fill is not allowed on a protected set')
  for (const k of tKeys) {
    const kind = k.startsWith('px/') ? 'images' : 'styles'
    if (sKeys.includes(k) && tMan[kind][k].sha256 !== sMan[kind][k].sha256) die(`--fill: ${k} exists in both sets and differs`)
  }
}

// lift protection: manifest, marker and the files that are replaced (new files have no read-only copy)
const protectedMarker = path.join(target, 'PROTECTED.json')
const wasProtected = fs.existsSync(protectedMarker)
const oldSha = sha256(fs.readFileSync(manPath(target)))
const writable = (f) => { if (fs.existsSync(f)) fs.chmodSync(f, 0o666) }
writable(manPath(target))
writable(protectedMarker)
for (const rel of tKeys) writable(path.join(target, rel))
for (const f of ['coverage-pixels.json', 'coverage-styles.json']) writable(path.join(target, f))

for (const rel of sKeys) {
  if (mode === 'fill' && tKeys.includes(rel)) continue
  const to = path.join(target, rel)
  fs.mkdirSync(path.dirname(to), { recursive: true })
  fs.copyFileSync(path.join(source, rel), to)
  const kind = rel.startsWith('px/') ? 'images' : 'styles'
  tMan[kind][rel] = sMan[kind][rel]
}
// states list (compare's scope of a later subset capture does not need it, a reader of the manifest does)
const known = new Set((tMan.states ?? []).map((s) => s.id))
for (const s of sMan.states ?? []) if (re.test(s.id) && !known.has(s.id)) (tMan.states ??= []).push(s)

// merge CSS coverage (union of the used ranges of the same stylesheet)
const mergeRanges = (list) => {
  const out = []
  for (const r of list.slice().sort((a, b) => a[0] - b[0])) { const l = out[out.length - 1]; if (l && r[0] <= l[1]) l[1] = Math.max(l[1], r[1]); else out.push([r[0], r[1]]) }
  return out
}
for (const f of ['coverage-pixels.json', 'coverage-styles.json']) {
  const sf = path.join(source, f)
  if (!fs.existsSync(sf)) continue
  const tf = path.join(target, f)
  const s = JSON.parse(fs.readFileSync(sf, 'utf8'))
  const t = fs.existsSync(tf) ? JSON.parse(fs.readFileSync(tf, 'utf8')) : { sheets: [] }
  for (const sheet of s.sheets) {
    const cur = t.sheets.find((x) => x.url === sheet.url)
    if (cur && cur.text !== sheet.text) die(`coverage: stylesheet ${sheet.url} differs between the sets`)
    if (cur) cur.ranges = mergeRanges([...cur.ranges, ...sheet.ranges])
    else t.sheets.push(sheet)
  }
  fs.writeFileSync(tf, JSON.stringify(t))
}

(tMan.amendments ??= []).push({
  at: new Date().toISOString(), mode, states: statesRe, from: sourceName, files: sKeys.length, note,
  oldManifestSha256: oldSha, dist: sMan.dist?.name, devDist: sMan.devDist?.name ?? null,
})
fs.writeFileSync(manPath(target), JSON.stringify(tMan, null, 1))
const newSha = sha256(fs.readFileSync(manPath(target)))

if (wasProtected) {
  const marker = { protectedAt: new Date().toISOString(), manifestSha256: newSha, images: Object.keys(tMan.images).length, styles: Object.keys(tMan.styles ?? {}).length, dist: tMan.dist, amendedFrom: oldSha }
  fs.writeFileSync(protectedMarker, JSON.stringify(marker, null, 1))
  const walk = (d) => { for (const e of fs.readdirSync(d, { withFileTypes: true })) { const p = path.join(d, e.name); if (e.isDirectory()) walk(p); else fs.chmodSync(p, 0o444) } }
  walk(target)
}
console.log(`[amend] ${targetName}: ${mode} ${sKeys.length} file(s) of states /${statesRe}/ from ${sourceName}`)
console.log(`[amend] manifest sha256 old ${oldSha}`)
console.log(`[amend] manifest sha256 new ${newSha}${wasProtected ? ' (protected again)' : ' (set was not protected)'}`)
