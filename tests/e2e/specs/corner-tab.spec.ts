// The corner tab ("Eck-Lasche") of confirm dialogs: it forms the top-right corner, is at least 48x48 px with an accessible name and
// its bottom edge sits exactly on the header separator (0 px gap). Also the label contrast of the filled danger button on hover
// (dark "Leicht" keeps its fill and adds a ring), computed from the real styles.
import type { Page } from '@playwright/test'
import { createAccount } from '../support/api.ts'
import { expect, test } from '../support/test.ts'

/** sRGB colour string ("rgb(...)" / "rgba(...)" / "color(srgb ...)") to linear luminance. */
function luminance(css: string): number {
  const nums = css.match(/-?\d*\.?\d+/g)!.map(Number)
  const srgb = css.startsWith('color(') ? nums.slice(0, 3).map((v) => v * 255) : nums.slice(0, 3)
  const [r, g, b] = srgb.map((v) => { const c = v / 255; return c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4 })
  return 0.2126 * r + 0.7152 * g + 0.0722 * b
}
const ratio = (a: string, b: string) => { const [x, y] = [luminance(a), luminance(b)].sort((p, q) => q - p); return (x + 0.05) / (y + 0.05) }

async function openConfirm(page: Page, name: string) {
  await page.goto('/accounts')
  await page.getByRole('button', { name: `Konto „${name}“ löschen` }).click()
  const confirm = page.getByRole('alertdialog')
  await expect(confirm).toBeVisible()
  // the dialog fades in: measure when every finite animation is done
  await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running' || a.effect?.getTiming().iterations === Infinity))
  return confirm
}

for (const [theme, design] of [['light', 'klassisch'], ['dark', 'klassisch'], ['light', 'leicht'], ['dark', 'leicht']] as const) {
  test.describe(`${theme} / ${design}`, () => {
    test.beforeEach(async ({ page }) => {
      await page.addInitScript(([t, d]) => {
        try { localStorage.setItem('klarix_theme', t); localStorage.setItem('klarix_design', d) } catch { /* no storage */ }
      }, [theme, design] as const)
    })

    test('confirm dialog: the corner tab ends exactly on the header line and is a 48 px target with a name', async ({ page, asNewUser, api }) => {
      await asNewUser({ path: '/' })
      await createAccount(api, 'Lasche E2E')
      const confirm = await openConfirm(page, 'Lasche E2E')
      const tab = confirm.locator('.cl-corner-action')
      await expect(tab).toHaveAttribute('aria-label', /\S/)
      const m = await page.evaluate(() => {
        const dlg = document.querySelector('[role="alertdialog"]')!
        const t = dlg.querySelector('.cl-corner-action')!.getBoundingClientRect()
        const h = dlg.querySelector('.cl-dialog-header')!
        const hr = h.getBoundingClientRect()
        const line = parseFloat(getComputedStyle(h).borderBottomWidth)
        const d = dlg.getBoundingClientRect()
        return { tabBottom: t.bottom, tabW: t.width, tabH: t.height, tabRight: t.right, tabTop: t.top, lineTop: hr.bottom - line, dlgRight: d.right, dlgTop: d.top, line }
      })
      expect(m.line, 'the header has a separator line').toBeGreaterThan(0)
      expect(Math.abs(m.tabBottom - m.lineTop), 'gap between tab bottom and separator').toBeLessThanOrEqual(0.5)
      expect(m.tabW).toBeGreaterThanOrEqual(48)
      expect(m.tabH).toBeGreaterThanOrEqual(48)
      // forms the top-right corner: inside the border, flush with it
      expect(m.dlgRight - m.tabRight).toBeLessThanOrEqual(1.5)
      expect(m.tabTop - m.dlgTop).toBeLessThanOrEqual(1.5)
    })

    test('danger button: label contrast at rest and on hover is at least 4.5:1', async ({ page, asNewUser, api }) => {
      await asNewUser({ path: '/' })
      await createAccount(api, 'Kontrast Lasche E2E')
      const confirm = await openConfirm(page, 'Kontrast Lasche E2E')
      const btn = confirm.getByRole('button', { name: 'Löschen' })
      const read = () => btn.evaluate((el) => { const s = getComputedStyle(el); return { fg: s.color, bg: s.backgroundColor } })
      const rest = await read()
      expect(ratio(rest.fg, rest.bg), `rest ${rest.fg} on ${rest.bg}`).toBeGreaterThanOrEqual(4.5)
      await btn.hover()
      // the fill transitions: poll until the hover state is settled, every polled value must hold the ratio at the end
      await expect.poll(async () => { const h = await read(); return ratio(h.fg, h.bg) }, { message: 'hover label contrast' }).toBeGreaterThanOrEqual(4.5)
      await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
      const hover = await read()
      expect(ratio(hover.fg, hover.bg), `hover ${hover.fg} on ${hover.bg}`).toBeGreaterThanOrEqual(4.5)
    })
  })
}
