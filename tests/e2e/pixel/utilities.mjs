// Tailwind utility classes of a dist, for the style channel: the element identity of a recorded element is its tag plus its classes, and a refactor to
// utilities adds classes that carry no meaning of their own (what they do shows in the computed styles). The set is read from the dist under test:
// every class selector token emitted in its utilities layer (also escaped variant tokens such as `to-600:hidden` and `leicht:[background:...]`), minus every class
// that also appears as a class selector outside that layer (an app class such as `cl-nav-item` that a variant only refers to is never a utility class).
import fs from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { parseRules } from './coverage.mjs'

const here = path.dirname(fileURLToPath(import.meta.url))
const DIST_DIR = path.resolve(here, '..', '.pixel', 'dist')

const CLASS_TOKEN = /\.((?:\\(?:[0-9a-fA-F]{1,6}[ \t\n]?|[^\n])|[\w\-\u0080-￿])+)/g
const unescapeCss = (s) => s.replace(/\\([0-9a-fA-F]{1,6})[ \t\n]?|\\([^\n])/g, (_m, hex, ch) => (hex ? String.fromCodePoint(parseInt(hex, 16)) : ch))
const tokensOf = (selector) => [...selector.matchAll(CLASS_TOKEN)].map((m) => unescapeCss(m[1]))
const isUtilities = (context) => context.some((c) => /^@layer\s+utilities$/i.test(c.trim()))

const cache = new Map()

/** Set of utility class names of one dist (empty for a build without a utilities layer). */
export function utilityClasses(distName) {
  if (!distName) return new Set()
  if (cache.has(distName)) return cache.get(distName)
  const assets = path.join(DIST_DIR, distName, 'assets')
  const util = new Set()
  const app = new Set()
  if (fs.existsSync(assets)) {
    for (const f of fs.readdirSync(assets).filter((x) => x.endsWith('.css'))) {
      for (const r of parseRules(fs.readFileSync(path.join(assets, f), 'utf8'))) {
        for (const t of tokensOf(r.selector)) (isUtilities(r.context) ? util : app).add(t)
      }
    }
  }
  for (const t of app) util.delete(t)
  cache.set(distName, util)
  return util
}

/** Union over the builds a set was captured from (main dist and development dist). */
export function utilityClassesOfSet(man) {
  const out = new Set()
  for (const name of [man?.dist?.name, man?.devDist?.name]) for (const t of utilityClasses(name)) out.add(t)
  return out
}

/**
 * Element key "tag.class.class" without its utility classes. Class names may contain dots themselves (`p-[0_0.5rem]`), so the key is split at every dot and
 * neighbouring pieces are joined again when they form a known utility class (longest first).
 */
export function identityKey(k, utils) {
  if (!utils.size) return k
  const segs = k.split('.')
  const keep = [segs[0]]
  for (let i = 1; i < segs.length;) {
    let hit = 0
    for (let len = Math.min(8, segs.length - i); len >= 1; len--) {
      if (utils.has(segs.slice(i, i + len).join('.'))) { hit = len; break }
    }
    if (hit) i += hit
    else keep.push(segs[i++])
  }
  return keep.join('.')
}
