// Contrast (WCAG 2.2) of the update display in every theme and every design: light and dark, each in "Klassisch" and "Leicht".
// Real elements against the background really behind them, read from the live CSS: the marks of the "i" in the top bar (dot, ring, warning
// triangle; 3:1 as meaningful UI parts) on a normal page and on the page on display (where the button has its own fill), the accent line and the
// icon colours of the top bar buttons, and everything of the update slot in every state (text 4.5:1, status icons, accent lines and the progress
// fill 3:1). Checked: light/klassisch, light/leicht, dark/klassisch, dark/leicht.
import type { Page } from '@playwright/test'
import { fontsLoaded } from '../support/layout.ts'
import { measureElements, measureTokenPairs, sweepText, type ElementCheck, type Measured } from '../support/contrast.ts'
import { DEMO_STATES, DESKTOP_GALLERY, demoPath } from '../support/update.ts'
import { expect, test } from '../support/test.ts'

const THEMES = ['light', 'dark'] as const
const DESIGNS = ['klassisch', 'leicht'] as const
const TEXT = 4.5
const UI = 3

const report = (title: string, rows: Measured[]) => rows.filter((r) => r.ratio < r.min).map((r) => `${title}: ${r.name}: ${r.ratio}:1 < ${r.min}:1 (${r.detail})`)

/** Marks of the info icon per demo state: what the state draws, as checks against what is behind it. */
const MARK_CHECKS: Record<string, ElementCheck[]> = {
  available: [{ name: 'update dot', selector: '[data-hint="info"] .cl-update-mark-dot', min: UI, kind: 'fill' }],
  installing: [
    { name: 'update dot (installing)', selector: '[data-hint="info"] .cl-update-mark-dot', min: UI, kind: 'fill' },
    { name: 'progress ring', selector: '[data-hint="info"] .cl-update-mark-prog', min: UI, kind: 'stroke' },
    { name: 'ring track', selector: '[data-hint="info"] .cl-update-mark-track', min: UI, kind: 'stroke' },
  ],
  restarting: [
    { name: 'update dot (restarting)', selector: '[data-hint="info"] .cl-update-mark-dot', min: UI, kind: 'fill' },
    { name: 'turning ring', selector: '[data-hint="info"] .cl-update-mark-prog', min: UI, kind: 'stroke' },
    { name: 'ring track (restarting)', selector: '[data-hint="info"] .cl-update-mark-track', min: UI, kind: 'stroke' },
  ],
  'check-failed': [{ name: 'warning triangle', selector: '[data-hint="info"] .cl-update-mark-tri', min: UI, kind: 'fill' }],
}

const TOPBAR_TOKENS = [
  { name: 'warning triangle vs top bar (UI)', fg: '--c-warning', bg: '--c-topbar-bg', min: UI },
  { name: 'exclamation mark on the warning triangle (UI)', fg: '--c-on-accent', bg: '--c-warning', min: UI },
  { name: 'update dot vs top bar (UI)', fg: '--c-primary', bg: '--c-topbar-bg', min: UI },
  { name: 'ring track vs top bar (UI)', fg: '--c-border-strong', bg: '--c-topbar-bg', min: UI },
  { name: 'top bar icon vs top bar (UI)', fg: '--c-text-2', bg: '--c-topbar-bg', min: UI },
  { name: 'current top bar button vs top bar', fg: '--c-primary-text', bg: '--c-topbar-bg', min: TEXT },
  { name: 'accent line vs top bar (UI)', fg: '--c-primary', bg: '--c-topbar-bg', min: UI },
]

const SLOT_TOKENS = [
  { name: 'slot accent "primary" vs card (UI)', fg: '--c-primary', bg: '--c-surface', min: UI },
  { name: 'slot accent "ok" vs card (UI)', fg: '--c-income', bg: '--c-surface', min: UI },
  { name: 'slot accent "warning" vs card (UI)', fg: '--c-warning', bg: '--c-surface', min: UI },
  { name: 'status icon "primary"', fg: '--c-primary-text', bg: '--c-primary-l', min: UI },
  { name: 'status icon "ok"', fg: '--c-income', bg: '--c-income-bg', min: UI },
  { name: 'status icon "warning"', fg: '--c-warning', bg: '--c-warning-bg', min: UI },
  { name: 'status icon "neutral"', fg: '--c-text-2', bg: '--c-surface-2', min: UI },
]

for (const theme of THEMES) {
  for (const design of DESIGNS) {
    test.describe(`${theme} / ${design}`, () => {
      test.beforeEach(async ({ page }) => {
        await page.addInitScript(([t, d]) => {
          try {
            localStorage.setItem('klarix_theme', t)
            localStorage.setItem('klarix_design', d)
          } catch {
            /* documents without storage */
          }
        }, [theme, design] as const)
      })

      const settled = async (page: Page, key: string) => {
        await expect(page.locator('html')).toHaveAttribute('klarix-update-demo', key)
        await expect(page.locator('html')).toHaveAttribute('data-theme', theme)
        await expect(page.locator('html')).toHaveAttribute('data-design', design)
        await fontsLoaded(page)
      }

      test('marks of the "i" and the top bar buttons: on a normal page and on the page on display', async ({ page, asNewUser }) => {
        await asNewUser({ role: 'Administrator', path: '/' })
        const problems: string[] = []
        for (const [where, path] of [['normal page', (key: string) => `/accounts?updateDemo=${key}`], ['page on display', (key: string) => demoPath(key)]] as const) {
          for (const [key, checks] of Object.entries(MARK_CHECKS)) {
            await page.goto(path(key))
            await settled(page, key)
            // the turning ring and the sliding bar never finish: measure colours, not animation frames
            problems.push(...report(`${where}, ${key}`, await measureElements(page, checks)))
          }
        }
        // the icon colour of every top bar button, the current one included (the page on display is the last one loaded)
        problems.push(...report('top bar icons', await measureElements(page, [
          { name: 'top bar icon (current page)', selector: '.cl-topbar [aria-current="page"]', min: UI, kind: 'text' },
          { name: 'top bar icon', selector: '.cl-topbar .cl-icon-btn:not([aria-current="page"]):not([aria-disabled="true"])', min: UI, kind: 'text' },
        ])))
        await page.goto('/admin')
        await expect(page.locator('[data-hint="admin"]')).toHaveAttribute('aria-current', 'page')
        problems.push(...report('gear (current page)', await measureElements(page, [{ name: 'gear icon (current page)', selector: '[data-hint="admin"]', min: UI, kind: 'text' }])))
        expect(problems, `contrast of the update marks in ${theme} / ${design}`).toEqual([])
      })

      test('the accent line, the mark tokens and the exclamation mark use the tokens that were measured', async ({ page, asNewUser }) => {
        await asNewUser({ role: 'Administrator', path: '/' })
        await page.goto(demoPath('check-failed'))
        await settled(page, 'check-failed')
        const rows = await measureTokenPairs(page, TOPBAR_TOKENS)
        expect(report('token', rows), `top bar token pairs in ${theme} / ${design}`).toEqual([])
        // the drawn marks carry exactly these tokens (so the token check above says something about the pixels)
        const used = await page.evaluate(() => {
          const resolve = (token: string) => {
            const probe = document.createElement('i')
            probe.style.color = `var(${token})`
            document.body.appendChild(probe)
            const c = getComputedStyle(probe).color
            probe.remove()
            return c
          }
          const style = (selector: string) => getComputedStyle(document.querySelector(`[data-hint="info"] ${selector}`)!)
          return {
            triangle: [style('.cl-update-mark-tri').fill, resolve('--c-warning')],
            exclamation: [style('.cl-update-mark-ex').fill, resolve('--c-on-accent')],
          }
        })
        expect(used.triangle[0], 'the warning triangle is filled with the warning colour').toBe(used.triangle[1])
        expect(used.exclamation[0], 'the exclamation mark has the colour for text on accent fills').toBe(used.exclamation[1])
      })

      test('the update slot: every text, status icon, accent line and the progress fill, in every state (gallery)', async ({ page, asNewUser }) => {
        await asNewUser({ role: 'Administrator', path: '/' })
        await page.goto(demoPath('gallery'))
        await settled(page, 'gallery')
        await expect(page.locator('[data-demo-state]')).toHaveCount(DEMO_STATES.length + DESKTOP_GALLERY.length)
        // the spinners of the cells are inert but run; their colours do not depend on the frame
        const sweep = await sweepText(page)
        expect(sweep.checked, 'the sweep looked at the texts of the gallery').toBeGreaterThan(40)
        const problems = sweep.offenders.map((o) => `"${o.text}" ${o.selector} ${o.ratio}:1 < ${o.min}:1 (${o.fg} on ${o.bg})`)
        problems.push(...report('slot', await measureElements(page, [
          { name: 'status icon', selector: '.cl-update-slot-ico', min: UI, kind: 'text' },
          { name: 'status line', selector: '.cl-update-slot-st', min: TEXT, kind: 'text' },
          { name: 'detail text', selector: '.cl-update-slot-dt', min: TEXT, kind: 'text' },
          { name: 'main action text', selector: '.cl-update-slot [data-act="main"]', min: TEXT, kind: 'text' },
          { name: 'check button text (filled or neutral, enabled)', selector: '.cl-update-slot [data-act="check"]:not([aria-disabled="true"])', min: TEXT, kind: 'text' },
          { name: 'check button border (neutral, enabled) (UI)', selector: '.cl-update-slot .cl-btn-ghost[data-act="check"]:not([aria-disabled="true"])', min: UI, kind: 'border' },
          { name: 'progress fill vs its track (UI)', selector: '.cl-update-slot .cl-update-bar i', min: UI, kind: 'fill' },
        ])))
        problems.push(...report('token', await measureTokenPairs(page, SLOT_TOKENS)))
        expect(problems, `contrast of the update slot in ${theme} / ${design}`).toEqual([])
      })

      test('the update window: texts, version strip, step list and the message of a failure', async ({ page, asNewUser }) => {
        await asNewUser({ role: 'Administrator', path: '/' })
        const problems: string[] = []
        for (const key of ['available', 'installing', 'succeeded', 'rolled-back', 'recovery-skipped', 'rollback-failed']) {
          await page.goto(demoPath(key, '&dialog=update'))
          await settled(page, key)
          await expect(page.getByRole('dialog')).toBeVisible()
          // the dialog and its scrim fade in: measure when every finite animation is done (the spinner of the demo run turns for ever)
          await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running' || a.effect?.getTiming().iterations === Infinity))
          // The notched window paints its surface with a pseudo-element (its own background is transparent), which the measurement does not see:
          // the real fill of that pseudo-element is copied onto the card, so the texts are measured on the surface the user sees.
          await page.locator('.cl-dialog').evaluateAll((cards) => cards.forEach((card) => { (card as HTMLElement).style.background = getComputedStyle(card, '::after').backgroundColor }))
          const sweep = await sweepText(page)
          for (const o of sweep.offenders) problems.push(`${key}: "${o.text}" ${o.selector} ${o.ratio}:1 < ${o.min}:1 (${o.fg} on ${o.bg})`)
        }
        expect(problems, `contrast of the update window in ${theme} / ${design}`).toEqual([])
      })
    })
  }
}
