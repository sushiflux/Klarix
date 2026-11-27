import { describe, expect, it } from 'vitest'
import { MANUAL_BASE, MANUAL_START_ANCHOR, manualHref } from './helperConfig'

// Every manual anchor the app can link to must exist in both built manuals (public/handbuch/<lang>/index.html). The anchors are the
// screen keys of the live helper (`screen: '...'` in the pages' ScreenHints) plus the first page "start". A page that gets hints but
// no chapter in the manual fails here, and so does a German or English manual that lacks a chapter the other one has.
// The files are read as text through Vite's glob import, so the test needs no Node types.

const sources = import.meta.glob<string>(['../../**/*.tsx', '../../**/*.ts', '!../../**/*.test.ts'], { query: '?raw', import: 'default', eager: true })
const built = import.meta.glob<string>('../../../public/handbuch/*/index.html', { query: '?raw', import: 'default', eager: true })
const markdown = import.meta.glob<string>('../../../../docs/handbuch/*/*.md', { query: '?raw', import: 'default', eager: true })

const byLang = (files: Record<string, string>, lang: 'de' | 'en'): string => {
  const hit = Object.entries(files).find(([path]) => path.includes(`/${lang}/`))
  if (!hit) throw new Error(`no file for language ${lang}`)
  return hit[1]
}

/** Screen keys registered through ScreenHints in the app's source. */
function appScreens(): string[] {
  const keys = new Set<string>()
  for (const text of Object.values(sources)) {
    if (!text.includes('ScreenHints')) continue
    for (const m of text.matchAll(/\bscreen:\s*'([a-z][a-z0-9-]*)'/g)) keys.add(m[1])
  }
  return [...keys].sort()
}

const ids = (html: string) => new Set([...html.matchAll(/\bid="([^"]+)"/g)].map((m) => m[1]))
const explicitAnchors = (md: string) => [...md.matchAll(/\{#([\w-]+)\}\s*$/gm)].map((m) => m[1]).sort()
const figureFiles = (md: string) => [...md.matchAll(/^!\[[^\]]*\]\(([^)\s]+)/gm)].map((m) => m[1]).sort()

describe('manual anchors', () => {
  const screens = appScreens()

  it('finds the screens of the app', () => {
    // 12 screens with hints at the time of writing; a drop means the pattern no longer matches the source
    expect(screens.length).toBeGreaterThanOrEqual(12)
    expect(screens).toContain('dashboard')
    expect(screens).toContain('admin')
  })

  for (const lang of ['de', 'en'] as const) {
    it(`the ${lang} manual has a chapter for every screen and for "start"`, () => {
      const present = ids(byLang(built, lang))
      expect([MANUAL_START_ANCHOR, ...screens].filter((key) => !present.has(key))).toEqual([])
    })
  }

  it('both manuals have the same chapters (explicit anchors) and the same pictures', () => {
    const de = byLang(markdown, 'de')
    const en = byLang(markdown, 'en')
    expect(explicitAnchors(de)).toEqual(explicitAnchors(en))
    expect(figureFiles(de)).toEqual(figureFiles(en))
  })

  it('builds the link of the UI language at the screen anchor, start without a screen', () => {
    expect(MANUAL_BASE).toBe('/handbuch/')
    expect(manualHref('budget', 'de')).toBe('/handbuch/de/index.html#budget')
    expect(manualHref('goals', 'en')).toBe('/handbuch/en/index.html#goals')
    expect(manualHref(null, 'en')).toBe('/handbuch/en/index.html#start')
  })
})
