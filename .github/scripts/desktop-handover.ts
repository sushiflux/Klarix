// The hand-over of the Windows program between the two halves of its build: the build half (npm, NuGet, self test) writes a manifest of its
// publish folder, the pack half (signing, Velopack) accepts exactly those files. In the release workflow the halves are two jobs, and only
// the second one knows the signing certificate; the hash of the manifest travels outside the artifact, as a job output.
//
//   node .github/scripts/desktop-handover.ts write  <publish folder> <manifest.json> <tag>
//   node .github/scripts/desktop-handover.ts verify <publish folder> <manifest.json> <tag> [<SHA-256 of the manifest>]
//
// "write" prints the SHA-256 of the manifest. "verify" fails (exit code 1, every problem named) on a missing, additional or changed file, on
// a link, on another tag, and on a manifest whose hash is not the expected one. Both refuse a file name with unexpected characters.
//
// Only erasable TypeScript syntax is used, so the file runs with plain `node` (type stripping).

import { readdirSync, readFileSync, statSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { pathToFileURL } from 'node:url'
import { sha256File } from './desktop-release.ts'

export interface HandoverFile {
  /** Path below the publish folder, with "/" on every system. */
  path: string
  size: number
  sha256: string
}

export interface HandoverManifest {
  tag: string
  files: HandoverFile[]
}

/**
 * What a file or folder name may consist of: the build makes no others. The pack half puts the names of the build half into the command line of the
 * signing tool (vpk runs it through cmd.exe, which replaces %NAME% even inside quotes), so nothing with a meaning there may come through.
 */
const SAFE_NAME = /^[A-Za-z0-9._][A-Za-z0-9._ +-]*$/

/** Every file below the folder, sorted by path; a link or another special entry and an unexpected name are errors. */
function listFiles(dir: string, prefix = ''): string[] {
  const out: string[] = []
  for (const entry of readdirSync(join(dir, prefix), { withFileTypes: true })) {
    const path = prefix ? `${prefix}/${entry.name}` : entry.name
    if (!SAFE_NAME.test(entry.name)) throw new Error(`${JSON.stringify(path)} has unexpected characters in its name`)
    if (entry.isDirectory()) out.push(...listFiles(dir, path))
    else if (entry.isFile()) out.push(path)
    else throw new Error(`${path} is neither a file nor a folder`)
  }
  return out.sort()
}

export function createManifest(dir: string, tag: string): HandoverManifest {
  const files = listFiles(dir).map((path) => ({ path, size: statSync(join(dir, path)).size, sha256: sha256File(join(dir, path)) }))
  if (files.length === 0) throw new Error(`${dir} is empty: nothing to hand over`)
  return { tag, files }
}

/** Compares the folder with the manifest and returns every problem (empty = exactly the files that were handed over). */
export function verifyHandover(dir: string, manifestPath: string, tag: string, expectedHash?: string): string[] {
  if (expectedHash !== undefined) {
    if (!/^[0-9a-f]{64}$/.test(expectedHash)) return ['the expected hash of the manifest is not a SHA-256']
    const actual = sha256File(manifestPath)
    // a foreign manifest proves nothing about the files, so nothing else is looked at
    if (actual !== expectedHash) return [`the manifest has SHA-256 ${actual}, expected ${expectedHash}`]
  }
  const manifest = JSON.parse(readFileSync(manifestPath, 'utf-8')) as HandoverManifest
  if (!Array.isArray(manifest.files) || manifest.files.length === 0) return ['the manifest lists no files']
  const problems: string[] = []
  if (manifest.tag !== tag) problems.push(`the files were built for ${JSON.stringify(manifest.tag)}, not for "${tag}"`)
  const expected = new Map(manifest.files.map((f) => [f.path, f]))
  const present = listFiles(dir)
  for (const path of present) {
    const file = expected.get(path)
    if (!file) problems.push(`${path} was not handed over`)
    else if (statSync(join(dir, path)).size !== file.size || sha256File(join(dir, path)) !== file.sha256) problems.push(`${path} was changed`)
  }
  const found = new Set(present)
  for (const path of expected.keys()) if (!found.has(path)) problems.push(`${path} is missing`)
  return problems
}

function main(argv: string[]): number {
  const [command, dir, manifestPath, tag, expectedHash, ...rest] = argv
  if (!dir || !manifestPath || !tag || rest.length > 0 || !(command === 'verify' || (command === 'write' && expectedHash === undefined))) {
    console.error('usage: desktop-handover.ts write <publish folder> <manifest.json> <tag> | verify <publish folder> <manifest.json> <tag> [<SHA-256 of the manifest>]')
    return 2
  }
  try {
    if (command === 'write') {
      writeFileSync(manifestPath, JSON.stringify(createManifest(dir, tag), null, 2) + '\n')
      console.log(sha256File(manifestPath))
      return 0
    }
    const problems = verifyHandover(dir, manifestPath, tag, expectedHash)
    if (problems.length > 0) {
      for (const p of problems) console.error(`::error::Hand-over of the Windows program: ${p}`)
      return 1
    }
    console.log(`OK: ${dir} holds exactly the files that were built for ${tag}.`)
    return 0
  } catch (e) {
    console.error(`::error::Hand-over of the Windows program: ${(e as Error).message}`)
    return 1
  }
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  process.exit(main(process.argv.slice(2)))
}
