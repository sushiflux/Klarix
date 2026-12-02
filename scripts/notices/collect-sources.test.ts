// Run with: node --test scripts/notices/
// The parsers and the index of scripts/notices/collect-sources.ts. The fetching itself needs Docker and the network; it is exercised by
// running the script against an image (see the header of that file).
import test from 'node:test'
import assert from 'node:assert/strict'
import { createHash } from 'node:crypto'
import {
  aportsArchiveArgs,
  aportsFetchArgs,
  aportsGitArgs,
  debCopyleft,
  goModuleHash,
  goProxyEscape,
  isCopyleftLicense,
  parseApkInstalled,
  parseDpkgStatus,
  parseDscSha256,
  parseGoBuildInfo,
  parseGoLicenseTable,
  readZip,
  renderIndex,
} from './collect-sources.ts'

test('the Alpine package database gives name, version, licence, origin and the build commit', () => {
  const db = [
    'C:Q1abc',
    'P:busybox',
    'V:1.37.0-r32',
    'U:https://busybox.net/',
    'L:GPL-2.0-only',
    'o:busybox',
    'c:b52cea3aa8201f39769a614bd1a3d422eafc8a1c',
    'D:so:libc.musl-x86_64.so.1',
    '',
    'P:libstdc++',
    'V:15.2.0-r5',
    'L:GPL-2.0-or-later AND LGPL-2.1-or-later',
    'o:gcc',
    'c:423a8ad043d0',
    '',
  ].join('\n')
  const p = parseApkInstalled(db)
  assert.equal(p.length, 2)
  assert.deepEqual(p[0], { name: 'busybox', version: '1.37.0-r32', license: 'GPL-2.0-only', origin: 'busybox', commit: 'b52cea3aa8201f39769a614bd1a3d422eafc8a1c', url: 'https://busybox.net/' })
  assert.equal(p[1].origin, 'gcc')
})

test('the dpkg status gives the source package and its version, and skips what is not installed', () => {
  const status = [
    'Package: libc6',
    'Status: install ok installed',
    'Architecture: amd64',
    'Source: glibc',
    'Version: 2.43-2ubuntu2.4',
    'Description: GNU C Library',
    ' continuation line',
    '',
    'Package: bsdutils',
    'Status: install ok installed',
    'Version: 1:2.41.3-3ubuntu2.2',
    'Source: util-linux (2.41.3-3ubuntu2.2)',
    '',
    'Package: bash',
    'Status: install ok installed',
    'Version: 5.3-2ubuntu1',
    '',
    'Package: gone',
    'Status: deinstall ok config-files',
    'Version: 1',
    '',
  ].join('\n')
  const p = parseDpkgStatus(status)
  assert.deepEqual(
    p.map((x) => [x.name, x.source, x.sourceVersion]),
    [
      ['libc6', 'glibc', '2.43-2ubuntu2.4'],
      ['bsdutils', 'util-linux', '2.41.3-3ubuntu2.2'],
      ['bash', 'bash', '5.3-2ubuntu1'],
    ],
  )
})

test('GNU and Mozilla licences are recognised in an SPDX expression', () => {
  for (const l of ['GPL-2.0-only', 'GPL-2.0-or-later AND LGPL-2.1-or-later', 'MPL-2.0 AND MIT', 'BSD-3-Clause OR GPL-2.0-or-later', 'AGPL-3.0-only', 'LGPL-2.0-or-later']) {
    assert.ok(isCopyleftLicense(l), l)
  }
  for (const l of ['MIT', 'Apache-2.0', 'BSD-2-Clause', 'Zlib', 'OLDAP-2.8', 'X11', '']) assert.ok(!isCopyleftLicense(l), l)
})

test('a Debian copyright file is classified by the GNU and Mozilla licences it names', () => {
  assert.deepEqual(debCopyleft('Files: *\nLicense: GPL-2+\n\nLicense: GPL-2+\n On Debian systems, the full text of the GNU General Public License...\n'), ['GPL-2+'])
  assert.deepEqual(debCopyleft('License: LGPL-2.1+\nLicense: MPL-2.0'), ['LGPL-2.1+', 'MPL-2.0'])
  // words only
  assert.deepEqual(debCopyleft('This library is free software under the GNU Lesser General Public License.'), ['LGPL'])
  assert.deepEqual(debCopyleft('This program is under the GNU General Public License.'), ['GPL'])
  assert.deepEqual(debCopyleft('Mozilla Public License, version 2.0'), ['MPL'])
  // permissive only
  assert.deepEqual(debCopyleft('License: MIT\nPermission is hereby granted, free of charge'), [])
  assert.deepEqual(debCopyleft('License: BSD-3-clause'), [])
})

/** A Go binary's build information (inline strings, Go 1.18 and later) around some padding. */
function fakeGoBinary(modinfo: string): Buffer {
  const varint = (n: number) => {
    const out: number[] = []
    while (n >= 0x80) {
      out.push((n & 0x7f) | 0x80)
      n >>= 7
    }
    out.push(n)
    return Buffer.from(out)
  }
  const start = Buffer.from('3077af0c9274080241e1c107e6d618e6', 'hex')
  const end = Buffer.from('f932433186182072008242104116d8f2', 'hex')
  const mod = Buffer.concat([start, Buffer.from(modinfo), end])
  const version = Buffer.from('go1.27.4')
  const header = Buffer.concat([Buffer.from('\xff Go buildinf:', 'latin1'), Buffer.from([8, 2]), Buffer.alloc(16)])
  return Buffer.concat([Buffer.alloc(64), header, varint(version.length), version, varint(mod.length), mod, Buffer.alloc(32)])
}

test('the modules of a Go binary are read from its build information, replacements included', () => {
  const info = [
    'path\tgithub.com/docker/compose/v5/cmd',
    'mod\tgithub.com/docker/compose/v5\t(devel)\t',
    'dep\tgithub.com/hashicorp/go-version\tv1.9.0\th1:CeOIz6k+LoN3qX9Z0tyQrPtiB1DFYRPfCIBtaXPSCnA=',
    'dep\tgithub.com/old/module\tv1.0.0\th1:old=',
    '=>\tgithub.com/new/module\tv2.0.0\th1:new=',
    'build\t-buildmode=exe',
    '',
  ].join('\n')
  const { main, modules } = parseGoBuildInfo(fakeGoBinary(info))
  assert.equal(main, 'github.com/docker/compose/v5/cmd')
  assert.deepEqual(modules, [
    { path: 'github.com/hashicorp/go-version', version: 'v1.9.0', sum: 'h1:CeOIz6k+LoN3qX9Z0tyQrPtiB1DFYRPfCIBtaXPSCnA=' },
    { path: 'github.com/new/module', version: 'v2.0.0', sum: 'h1:new=' },
  ])
  assert.throws(() => parseGoBuildInfo(Buffer.alloc(100)), /no Go build information/)
})

/** A zip archive with stored (uncompressed) files. */
function storedZip(files: Record<string, string>): Buffer {
  const parts: Buffer[] = []
  const central: Buffer[] = []
  let offset = 0
  for (const [name, content] of Object.entries(files)) {
    const n = Buffer.from(name)
    const data = Buffer.from(content)
    const local = Buffer.alloc(30)
    local.writeUInt32LE(0x04034b50, 0)
    local.writeUInt32LE(data.length, 18)
    local.writeUInt32LE(data.length, 22)
    local.writeUInt16LE(n.length, 26)
    parts.push(local, n, data)
    const c = Buffer.alloc(46)
    c.writeUInt32LE(0x02014b50, 0)
    c.writeUInt32LE(data.length, 20)
    c.writeUInt32LE(data.length, 24)
    c.writeUInt16LE(n.length, 28)
    c.writeUInt32LE(offset, 42)
    central.push(c, n)
    offset += 30 + n.length + data.length
  }
  const cd = Buffer.concat(central)
  const eocd = Buffer.alloc(22)
  eocd.writeUInt32LE(0x06054b50, 0)
  eocd.writeUInt16LE(Object.keys(files).length, 10)
  eocd.writeUInt32LE(cd.length, 12)
  eocd.writeUInt32LE(offset, 16)
  return Buffer.concat([...parts, cd, eocd])
}

test('a module zip is read and hashed like go.sum does (sorted "sha256  name" lines, hashed again, base64)', () => {
  const zip = storedZip({ 'm@v1.0.0/b.go': 'package b\n', 'm@v1.0.0/a.go': 'package a\n', 'm@v1.0.0/dir/': '' })
  assert.deepEqual([...readZip(zip).keys()].sort(), ['m@v1.0.0/a.go', 'm@v1.0.0/b.go'])
  const line = (name: string, content: string) => `${createHash('sha256').update(content).digest('hex')}  ${name}\n`
  const summary = line('m@v1.0.0/a.go', 'package a\n') + line('m@v1.0.0/b.go', 'package b\n')
  assert.equal(goModuleHash(zip), 'h1:' + createHash('sha256').update(summary).digest('base64'))
  assert.throws(() => readZip(Buffer.from('nothing')), /not a zip/)
})

test('the module proxy escapes upper-case letters', () => {
  assert.equal(goProxyEscape('github.com/Azure/go-ansiterm'), 'github.com/!azure/go-ansiterm')
  assert.equal(goProxyEscape('github.com/hashicorp/go-version'), 'github.com/hashicorp/go-version')
})

test('the checksums of a .dsc are read', () => {
  const dsc = [
    'Format: 3.0 (quilt)',
    'Source: bash',
    'Checksums-Sha1:',
    ' aaaa 10 bash_5.3.orig.tar.xz',
    'Checksums-Sha256:',
    ' 1111 10 bash_5.3.orig.tar.xz',
    ' 2222 20 bash_5.3-2.debian.tar.xz',
    'Files:',
    ' ffff 10 bash_5.3.orig.tar.xz',
  ].join('\n')
  assert.deepEqual([...parseDscSha256(dsc)], [
    ['bash_5.3.orig.tar.xz', '1111'],
    ['bash_5.3-2.debian.tar.xz', '2222'],
  ])
})

test('the licence table of a Go binary groups the licence ids per module and ignores NOTICE rows', () => {
  const t = parseGoLicenseTable('a/b\tv1\tApache-2.0\tLICENSE\na/b\tv1\tNOTICE\tNOTICE\nc/d\tv2\tMPL-2.0\tLICENSE\n')
  assert.deepEqual(t.get('a/b'), { version: 'v1', licenses: ['Apache-2.0'] })
  assert.deepEqual(t.get('c/d'), { version: 'v2', licenses: ['MPL-2.0'] })
})

test('the real licence tables of the updater image list MPL-2.0 for go-version only, so that is the one Go module whose source is shipped', async () => {
  const { readFileSync } = await import('node:fs')
  for (const name of ['go-modules-docker-cli', 'go-modules-docker-compose']) {
    const table = parseGoLicenseTable(readFileSync(new URL(`../../updater/licenses/${name}.tsv`, import.meta.url), 'utf-8'))
    const copyleft = [...table].filter(([, e]) => e.licenses.some(isCopyleftLicense)).map(([m]) => m)
    assert.deepEqual(copyleft, name.endsWith('compose') ? ['github.com/hashicorp/go-version'] : [], name)
  }
})

test('the index lists every file with its sum and origin, and the packages without GNU licence', () => {
  const text = renderIndex({
    name: 'klarix-updater',
    tag: 'v2026.12.9.0.6-nightly',
    image: 'ghcr.io/example/klarix-updater',
    platforms: ['linux/amd64', 'linux/arm64'],
    base: 'Alpine Linux 3.24.4',
    entries: [
      {
        kind: 'alpine',
        source: 'busybox',
        version: '1.37.0-r32',
        installed: ['busybox', 'busybox-binsh'],
        license: 'GPL-2.0-only',
        page: 'https://example.invalid/aports/busybox',
        how: 'abuild verify',
        files: [{ path: 'alpine/busybox-1.37.0-r32/recipe/APKBUILD', sha256: 'ab'.repeat(32), size: 1, origin: 'aports main/busybox' }],
      },
    ],
    notCovered: ['zlib'],
  })
  assert.match(text, /^# Source code of klarix-updater v2026\.12\.9\.0\.6-nightly/m)
  assert.match(text, /\| busybox, busybox-binsh \| 1\.37\.0-r32 \| GPL-2\.0-only \| `alpine\/busybox-1\.37\.0-r32\/recipe\/APKBUILD` \| `(ab){32}` \| aports main\/busybox \|/)
  assert.match(text, /Installed packages without GPL, LGPL or MPL licence[\s\S]*zlib/)
  assert.doesNotMatch(text, /[A-Za-z]:\\/, 'no machine paths in the index')
})

test('the NuGet packages of a deps.json under a prefix are listed with their assembly', async () => {
  const { parseDepsPackages } = await import('./collect-sources.ts')
  const deps = JSON.stringify({
    targets: {
      'net10.0': {
        'libfintx.FinTS/1.5.0': { runtime: { 'lib/net10.0/libfintx.FinTS.dll': { localPath: 'libfintx.FinTS.dll' } } },
        'Other.Package/2.0.0': { runtime: { 'lib/net10.0/Other.dll': {} } },
      },
    },
    libraries: { 'libfintx.FinTS/1.5.0': { type: 'package' }, 'Other.Package/2.0.0': { type: 'package' }, 'libfintx.Local/1.0.0': { type: 'project' } },
  })
  assert.deepEqual(parseDepsPackages(deps, 'libfintx.'), [{ id: 'libfintx.FinTS', version: '1.5.0', asset: 'lib/net10.0/libfintx.FinTS.dll', localPath: 'libfintx.FinTS.dll' }])
})

test('a .nuspec gives the repository, the commit and the licence; a package without a commit is recognisable', async () => {
  const { parseNuspecRepository } = await import('./collect-sources.ts')
  const nuspec = '<package><metadata>\r\n<license type="expression">LGPL-3.0-or-later</license>\r\n<repository type="git" url="https://github.com/libfintx/libfintx" commit="47bd39f1461bae842a7115f72e9b8c78b4a20e95" />\r\n</metadata></package>'
  assert.deepEqual(parseNuspecRepository(nuspec), { url: 'https://github.com/libfintx/libfintx', commit: '47bd39f1461bae842a7115f72e9b8c78b4a20e95', license: 'LGPL-3.0-or-later' })
  assert.equal(parseNuspecRepository('<package><metadata><license type="expression">MIT</license></metadata></package>').commit, '')
})

test('a git archive tarball is matched to its commit by the pax header', async () => {
  const { tarballIsCommit } = await import('./collect-sources.ts')
  const { gzipSync } = await import('node:zlib')
  const commit = '47bd39f1461bae842a7115f72e9b8c78b4a20e95'
  const block = Buffer.alloc(1024)
  block.write('pax_global_header', 0)
  block.write(`52 comment=${commit}\n`, 512)
  assert.ok(tarballIsCommit(gzipSync(block), commit))
  assert.ok(!tarballIsCommit(gzipSync(block), '0'.repeat(40)))
})

// Delta pentest 2026-12-01: every download stays on https, also after a redirect (the recipes, .dsc files and git tarballs are the
// trust roots of the checksum checks, so a redirect to plain http must not reach them).
test('downloads are https only, also after a redirect', async () => {
  const { curlArgs } = await import('./collect-sources.ts')
  const args = curlArgs('https://proxy.golang.org/x/@v/v1.0.0.zip', '/tmp/data')
  const after = (flag: string) => args[args.indexOf(flag) + 1]
  assert.equal(after('--proto'), '=https')
  assert.equal(after('--proto-redir'), '=https')
  assert.equal(args.at(-1), 'https://proxy.golang.org/x/@v/v1.0.0.zip')
  assert.throws(() => curlArgs('http://distfiles.example/x.tar.gz', '/tmp/data'), /only https/)
})

const COMMIT = '60a7585bbab2fa0f762504eb617dbca90216e31f'

test('aports git arguments: shallow blobless fetch of one commit, no line-ending conversion', () => {
  assert.deepEqual(aportsFetchArgs(COMMIT), ['fetch', '-q', '--depth', '1', '--filter=blob:none', 'origin', COMMIT])
  assert.deepEqual(aportsGitArgs('/w/a.git', ['cat-file', '-e', 'x']), ['-c', 'core.autocrlf=false', '-c', 'core.eol=lf', '--git-dir', '/w/a.git', 'cat-file', '-e', 'x'])
  assert.deepEqual(aportsArchiveArgs(COMMIT, 'main', 'alpine-baselayout', '/w/a.tar'), ['archive', '--format=tar', '-o', '/w/a.tar', COMMIT, 'main/alpine-baselayout'])
})

test('aports git arguments reject anything but a full commit id and a plain origin name', () => {
  assert.throws(() => aportsFetchArgs('--upload-pack=x'), /not a full git commit id/)
  assert.throws(() => aportsFetchArgs('60a7585'), /not a full git commit id/)
  assert.throws(() => aportsArchiveArgs(COMMIT, 'main', '../x', 'f'), /not a valid aports origin/)
  assert.throws(() => aportsArchiveArgs(COMMIT, 'main', '-x', 'f'), /not a valid aports origin/)
})
