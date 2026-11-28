// Generates the HTML manual that the app serves (frontend/public/handbuch/<lang>/) from the single source in docs/handbuch.
// Pure Node, no Docker and no browser: the Markdown parser (marked) and the Inter font files come from frontend/node_modules
// (devDependencies of the frontend). The PDFs are not rebuilt, they are copied from docs/handbuch (built by docs.ps1 build).
// frontend/public/handbuch is generated output and git-ignored. It runs before "vite build" and "vite" (npm scripts prebuild/predev),
// so a fresh clone, the dev start and the Docker build all get the manual.
//
//   node scripts/docs/build-web.mjs [de|en ...]
import { readFileSync } from 'node:fs'
import { createRequire } from 'node:module'
import { dirname, join } from 'node:path'
import { fileURLToPath, pathToFileURL } from 'node:url'
import { createRenderer, writeWebManual } from './manual-lib.mjs'

const root = join(dirname(fileURLToPath(import.meta.url)), '..', '..')
const want = process.argv.slice(2)
const frontendRequire = createRequire(join(root, 'frontend', 'package.json'))

let Marked
let fontDir
try {
  ;({ Marked } = await import(pathToFileURL(frontendRequire.resolve('marked')).href))
  fontDir = join(dirname(frontendRequire.resolve('@fontsource/inter/package.json')), 'files')
} catch (error) {
  console.error(`Das Handbuch braucht "marked" und "@fontsource/inter" aus frontend/node_modules (npm ci im Ordner frontend): ${error.message}`)
  process.exit(1)
}

const versionLine = readFileSync(join(root, 'version.txt'), 'utf8').split(/\r?\n/)[0].trim()
const render = createRenderer({ Marked, versionLine })
const fontFile = (file) => join(fontDir, file)

const manuals = [
  { lang: 'de', mdPath: 'docs/handbuch/de/HANDBUCH.md', pdfFile: 'Klarix-Handbuch.pdf', otherLang: 'en', otherLabel: 'English' },
  { lang: 'en', mdPath: 'docs/handbuch/en/HANDBOOK.md', pdfFile: 'Klarix-Handbook.pdf', otherLang: 'de', otherLabel: 'Deutsch' },
]
for (const manual of manuals) {
  if (want.length === 0 || want.includes(manual.lang)) writeWebManual({ root, render, fontFile, ...manual })
}
