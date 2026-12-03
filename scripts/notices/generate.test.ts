// Run with: node --test scripts/notices/
import test from 'node:test'
import assert from 'node:assert/strict'
import { classify } from './generate.ts'

test('plain permissive licences are fine', () => {
  for (const l of ['MIT', 'ISC', 'BSD-3-Clause', 'Apache-2.0', '0BSD', 'PostgreSQL', 'CC0-1.0']) assert.equal(classify(l), 'ok', l)
})

test('OR takes the best alternative, AND needs every part', () => {
  assert.equal(classify('(MIT OR GPL-3.0-only)'), 'ok')
  assert.equal(classify('MIT OR Apache-2.0'), 'ok')
  assert.equal(classify('(MIT AND GPL-3.0-only)'), 'disallowed')
  assert.equal(classify('MIT AND LGPL-3.0-or-later'), 'disallowed')
})

test('copyleft and unusual licences are not silently accepted', () => {
  assert.equal(classify('GPL-3.0-or-later'), 'disallowed')
  assert.equal(classify('GPL-2.0+'), 'disallowed')
  assert.equal(classify('AGPL-3.0-only'), 'disallowed')
  assert.equal(classify('LGPL-3.0-or-later'), 'disallowed')
  assert.equal(classify('MPL-2.0'), 'review')
  assert.equal(classify('SSPL-1.0'), 'disallowed')
})

test('missing or unknown licences fail', () => {
  assert.equal(classify(''), 'unknown')
  assert.equal(classify('SEE LICENSE IN LICENSE'), 'unknown')
  assert.equal(classify('UNLICENSED'), 'unknown')
})

test('an exception clause does not change the verdict', () => {
  assert.equal(classify('Apache-2.0 WITH LLVM-exception'), 'ok')
})

// Fonts that ship inside the app, the HTML manual and the manual PDFs must be listed with their OFL text; build-time tools must not be.
test('extra.json lists every shipped font and no build-time manual tool', async () => {
  const { readFileSync, existsSync } = await import('node:fs')
  const extra = JSON.parse(readFileSync(new URL('./extra.json', import.meta.url), 'utf-8')) as { components: Array<{ name: string; license: string }> }
  const names = extra.components.map((c) => c.name)
  for (const font of ['Inter', 'JetBrains Mono']) {
    const entry = extra.components.find((c) => c.name.startsWith(font))
    assert.ok(entry, `${font} is shipped (manual) but missing in extra.json`)
    assert.equal(entry.license, 'OFL-1.1')
  }
  assert.ok(existsSync(new URL('./licenses/OFL-1.1.txt', import.meta.url)), 'OFL-1.1 licence text missing')
  assert.ok(!names.some((n) => /^marked$/i.test(n)), 'marked is build-time only and must not be listed as shipped')
})

// ---- the updater image (scripts/notices/updater-image.json, texts in updater/licenses/)

test('the updater image list is complete: every licence outside the allowed list has a decision, every text exists', async () => {
  const { checkUpdaterImage } = await import('./generate.ts')
  const result = checkUpdaterImage()
  assert.deepEqual(result.errors, [])
})

test('a GPL program of the updater image without a decision key is refused', async () => {
  const { checkUpdaterImage } = await import('./generate.ts')
  const img = {
    components: [],
    alpine: { release: '3.24', observed: '3.24.0', sources: 'x', packages: [{ name: 'busybox', version: '1.0', license: 'GPL-2.0-only', url: 'https://busybox.net/' }] },
  }
  const result = checkUpdaterImage(img, {})
  assert.ok(result.errors.some((e) => e.includes('busybox') && e.includes('not on the allowed list')), result.errors.join('\n'))
})

test('a decision key that does not exist, an unneeded one and a missing licence text are refused', async () => {
  const { checkUpdaterImage } = await import('./generate.ts')
  const pkg = (license: string, decision?: string) => ({ name: 'p', version: '1', license, url: 'https://example.invalid/', ...(decision ? { decision } : {}) })
  const run = (p: ReturnType<typeof pkg>) => checkUpdaterImage({ components: [], alpine: { release: '3', observed: '3', sources: 'x', packages: [p] } }, {}).errors.join('\n')
  assert.match(run(pkg('GPL-2.0-only', 'nope')), /decision "nope" is not in policy\.json/)
  assert.match(run(pkg('MIT', 'updater-image-mpl')), /remove "updater-image-mpl"/)
  assert.match(run(pkg('MIT AND Imaginary-1.0')), /no text for Imaginary-1\.0/)
})

test('SPDX expressions split into licence ids and exceptions', async () => {
  const { licenseIds } = await import('./generate.ts')
  assert.deepEqual(licenseIds('MIT AND BSD-2-Clause AND GPL-2.0-or-later'), ['MIT', 'BSD-2-Clause', 'GPL-2.0-or-later'])
  assert.deepEqual(licenseIds('(BSD-3-Clause OR GPL-2.0-only)'), ['BSD-3-Clause', 'GPL-2.0-only'])
  assert.deepEqual(licenseIds('GPL-3.0-or-later WITH GCC-exception-3.1'), ['GPL-3.0-or-later'])
})

// The Go modules linked into the Docker programs: no GPL or LGPL among them, and the one MPL-2.0 module is the one the decision covers.
test('the Go modules of the Docker CLI and the Compose plugin carry no copyleft other than the covered MPL-2.0 module', async () => {
  const { readFileSync } = await import('node:fs')
  for (const name of ['go-modules-docker-cli', 'go-modules-docker-compose']) {
    const rows = readFileSync(new URL(`../../updater/licenses/${name}.tsv`, import.meta.url), 'utf-8').trim().split('\n').map((l) => l.split('\t'))
    assert.ok(rows.length > 50, `${name}.tsv lists ${rows.length} rows`)
    const byModule = new Map<string, string[]>()
    for (const [mod, , id] of rows) byModule.set(mod, [...(byModule.get(mod) ?? []), id])
    for (const [mod, ids] of byModule) {
      const real = ids.filter((id) => id !== 'NOTICE')
      assert.ok(real.length > 0, `${name}: ${mod} has no licence text`)
      for (const id of real) {
        if (id === 'MPL-2.0') assert.equal(mod, 'github.com/hashicorp/go-version', `${name}: unexpected MPL-2.0 module ${mod}`)
        else assert.ok(['Apache-2.0', 'MIT', 'BSD-2-Clause', 'BSD-3-Clause'].includes(id), `${name}: ${mod} has licence "${id}"`)
      }
    }
  }
})

// ---- the source code of the GPL, LGPL and MPL packages in the container images (published by the release workflow)

test('the owner decisions for the updater image are recorded as accepted and name where the source code is', async () => {
  const { readFileSync } = await import('node:fs')
  const policy = JSON.parse(readFileSync(new URL('./policy.json', import.meta.url), 'utf-8')) as {
    decisions: Record<string, { status: string; reason: string; notice?: string; date: string }>
  }
  const keys = ['updater-image-gnu-system-tools', 'updater-image-gnu-libraries', 'updater-image-gcc-runtime', 'updater-image-mpl', 'updater-image-other-licences']
  for (const key of keys) {
    const d = policy.decisions[key]
    assert.equal(d.status, 'accepted', key)
    assert.match(d.reason, /Accepted by the owner on 2026-12-01: unmodified, separate programs and shared libraries of the Alpine base system/, key)
    assert.doesNotMatch(d.notice ?? '', /available from Alpine Linux/, `${key}: the notice must not leave the source to a third party`)
  }
  // the licences under GNU or Mozilla terms point to the section that says where the source code is
  for (const key of keys.filter((k) => k !== 'updater-image-other-licences')) {
    assert.match(policy.decisions[key].notice ?? '', /Source code of the container images/, key)
  }
})

test('the generated notices say where the source code of each image version is, with generic text only', async () => {
  const { sourceCodeSection } = await import('./generate.ts')
  const text = sourceCodeSection().join('\n')
  assert.match(text, /^## Source code of the container images$/m)
  assert.match(text, /klarix-<release tag>-sources\.tar\.gz/)
  assert.match(text, /klarix-updater-<release tag>-sources\.tar\.gz/)
  assert.match(text, /SOURCES\.md/)
  assert.doesNotMatch(text, /[A-Za-z]:\|\/home\/|\/Users\//, 'no machine paths')
})

// The pre-built Rust programs that Velopack puts into the Windows program, and the WebView2 SDK.
test('needsOnly follows AND and OR of an SPDX expression', async () => {
  const { needsOnly } = await import('./generate.ts')
  assert.equal(needsOnly('MIT OR Apache-2.0', (id) => id === 'MIT'), true)
  assert.equal(needsOnly('MIT AND Apache-2.0', (id) => id === 'MIT'), false)
  assert.equal(needsOnly('(MIT OR GPL-2.0-only) AND Zlib', (id) => id === 'MIT' || id === 'Zlib'), true)
})

test('the Velopack programs list is complete and every licence it needs is allowed and has a text', async () => {
  const { checkVelopackPrograms } = await import('./generate.ts')
  assert.deepEqual(checkVelopackPrograms().errors, [])
})

test('a crate without a licence, with a disallowed licence, listed twice or without a text is refused', async () => {
  const { checkVelopackPrograms } = await import('./generate.ts')
  const base = {
    velopack: { name: 'Velopack programs', version: '1.2.161', license: 'MIT', url: 'https://example.invalid/v', copyright: 'c', source: 's' },
    native: [],
  }
  const crate = (license: string, name = 'a') => ({ name, version: '1.0.0', license, url: 'https://example.invalid/' + name })
  assert.match(checkVelopackPrograms({ ...base, crates: [crate('')] }).errors.join('\n'), /required/)
  assert.match(checkVelopackPrograms({ ...base, crates: [crate('GPL-3.0-only')] }).errors.join('\n'), /not on the allowed list/)
  assert.match(checkVelopackPrograms({ ...base, crates: [crate('MIT'), crate('MIT')] }).errors.join('\n'), /listed twice/)
  assert.match(checkVelopackPrograms({ ...base, crates: [] }).errors.join('\n'), /no crates/)
  assert.deepEqual(checkVelopackPrograms({ ...base, crates: [crate('MIT OR GPL-3.0-only')] }).errors, [])
})

test('the WebView2 SDK and Velopack are in the generated notices with the Microsoft licence of the SDK', async () => {
  const { readFileSync } = await import('node:fs')
  const text = readFileSync(new URL('../../THIRD-PARTY-NOTICES.md', import.meta.url), 'utf-8')
  assert.match(text, /### Microsoft\.Web\.WebView2 \d/)
  assert.match(text, /### Velopack \d/)
  assert.match(text, /## Windows program/)
  assert.match(text, /WebView2 Runtime, which draws the window, is not part of Klarix/)
  assert.doesNotMatch(text, /Inno Setup|Hosting Bundle|\bIIS\b/)
})
