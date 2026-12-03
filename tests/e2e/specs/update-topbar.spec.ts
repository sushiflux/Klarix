// The top bar after the owner's choice "K1": three separate 48 px buttons "?" | manual | "i", then the gear (administrators only) and the user group.
// The "i" carries the update mark; the button of the page on display gets aria-current and a thin accent line. On the phone "?" and "i" stand side
// by side and the manual stays hidden. The mark never changes the size or place of anything ("nothing moves"), in both languages and at 360 px.
import type { Page } from '@playwright/test'
import { fontsLoaded } from '../support/layout.ts'
import { DEMO_STATES, TEXTS, demoPath } from '../support/update.ts'
import { expect, test } from '../support/test.ts'

const bar = (page: Page) => page.locator('header.cl-topbar')
const helper = (page: Page) => bar(page).locator('[data-hint="helper"]')
const manual = (page: Page) => bar(page).locator('[data-hint="manual"]')
const infoButton = (page: Page) => bar(page).locator('[data-hint="info"]')
const gear = (page: Page) => bar(page).locator('[data-hint="admin"]')
const group = (page: Page) => bar(page).locator('.cl-usergroup')

interface Box { x: number; y: number; w: number; h: number }
const boxOf = async (locator: ReturnType<Page['locator']>): Promise<Box> => {
  // The buttons sit to the left of the user group, which the bar draws only once the signed-in user is known: measure with the group in place and in the
  // final font (the places of the buttons depend on the width of the user name)
  await expect(group(locator.page())).toBeVisible()
  await fontsLoaded(locator.page())
  const b = await locator.boundingBox()
  if (!b) throw new Error('not visible')
  return { x: b.x, y: b.y, w: b.width, h: b.height }
}

const LABELS = {
  de: { helper: 'Live-Hilfe: Hinweise zu dieser Seite', manual: 'Handbuch', gear: 'App-Administration' },
  en: { helper: 'Live help: hints for this page', manual: 'Manual', gear: 'App administration' },
} as const

for (const language of ['de', 'en'] as const) {
  const t = TEXTS[language]
  const labels = LABELS[language]

  test.describe(`top bar, ${language}`, () => {
    test.use({ locale: t.locale })

    test('administrator: "?", manual, "i" and the gear are separate 48 px buttons in a row, then the user group', async ({ page, asNewUser }) => {
      await asNewUser({ role: 'Administrator', path: '/accounts' })
      await expect(helper(page)).toHaveAttribute('aria-label', labels.helper)
      await expect(manual(page)).toHaveAttribute('aria-label', labels.manual)
      await expect(infoButton(page)).toHaveAttribute('aria-label', t.infoPlain)
      await expect(gear(page)).toHaveAttribute('aria-label', labels.gear)

      const [h, m, i, g, u] = [await boxOf(helper(page)), await boxOf(manual(page)), await boxOf(infoButton(page)), await boxOf(gear(page)), await boxOf(group(page))]
      for (const [name, box] of [['?', h], ['manual', m], ['i', i], ['gear', g]] as const) {
        expect(box.w, `${name} is 48 px wide`).toBe(48)
        expect(box.h, `${name} is 48 px high`).toBe(48)
        expect(box.y, `${name} sits on the line of the others`).toBe(h.y)
      }
      // in this order, left to right, each its own button with a gap (never merged into one)
      expect(m.x).toBeGreaterThan(h.x + h.w)
      expect(i.x).toBeGreaterThan(m.x + m.w)
      expect(g.x).toBeGreaterThan(i.x + i.w)
      expect(u.x).toBeGreaterThan(g.x + g.w)
      // three different elements: a button, a link to the manual, a link to the page of the "i"
      expect(await helper(page).evaluate((e) => e.tagName)).toBe('BUTTON')
      expect(await manual(page).evaluate((e) => e.tagName)).toBe('A')
      await expect(manual(page)).toHaveAttribute('target', '_blank')
      await expect(infoButton(page)).toHaveAttribute('href', '/profile?tab=help')
      // the bar is no taller than before and holds everything inside the window
      expect(u.x + u.w).toBeLessThanOrEqual(1280)
    })

    test('a normal user gets "?", manual and "i" but no gear and no update mark', async ({ page, asNewUser }) => {
      await asNewUser({ path: '/accounts' })
      await expect(infoButton(page)).toBeVisible()
      await expect(helper(page)).toBeVisible()
      await expect(manual(page)).toBeVisible()
      await expect(gear(page)).toHaveCount(0)
      await expect(infoButton(page)).toHaveAttribute('data-mark', 'plain')
      await expect(infoButton(page)).toHaveAttribute('aria-label', t.infoPlain)
      const [h, m, i] = [await boxOf(helper(page)), await boxOf(manual(page)), await boxOf(infoButton(page))]
      expect([h.w, m.w, i.w, h.h, m.h, i.h]).toEqual([48, 48, 48, 48, 48, 48])
      expect(m.x).toBeGreaterThan(h.x)
      expect(i.x).toBeGreaterThan(m.x)
    })

    test('the page on display marks its button: "i" on "Hilfe und Info", the gear in the administration, nothing elsewhere', async ({ page, asNewUser }) => {
      await asNewUser({ role: 'Administrator', path: '/profile?tab=help' })
      const current = async () => ({
        helper: await helper(page).getAttribute('aria-current'),
        manual: await manual(page).getAttribute('aria-current'),
        info: await infoButton(page).getAttribute('aria-current'),
        gear: await gear(page).getAttribute('aria-current'),
      })
      await expect(infoButton(page)).toHaveAttribute('aria-current', 'page')
      expect(await current()).toEqual({ helper: null, manual: null, info: 'page', gear: null })

      await page.goto('/admin')
      await expect(gear(page)).toHaveAttribute('aria-current', 'page')
      expect(await current()).toEqual({ helper: null, manual: null, info: null, gear: 'page' })
      await page.goto('/admin?tab=system')
      await expect(gear(page)).toHaveAttribute('aria-current', 'page')

      // the settings page on another tab, and any other page: the "i" is not the page on display
      for (const path of ['/profile?tab=security', '/profile', '/accounts']) {
        await page.goto(path)
        await expect(page.locator('main')).toBeVisible()
        await expect(infoButton(page), path).not.toHaveAttribute('aria-current', 'page')
        await expect(gear(page), path).not.toHaveAttribute('aria-current', 'page')
      }
    })

    test('the accent line of the current button is thin, as wide as the button, and changes nothing about its size', async ({ page, asNewUser }) => {
      await asNewUser({ role: 'Administrator', path: '/accounts' })
      const before = await boxOf(infoButton(page))
      await infoButton(page).click()
      await expect(infoButton(page)).toHaveAttribute('aria-current', 'page')
      await page.mouse.move(640, 600)
      const line = await infoButton(page).evaluate((e) => {
        const s = getComputedStyle(e, '::after')
        const probe = document.createElement('i')
        probe.style.color = 'var(--c-primary)'
        document.body.appendChild(probe)
        const primary = getComputedStyle(probe).color
        probe.remove()
        return { content: s.content, height: parseFloat(s.height), width: parseFloat(s.width), bottom: s.bottom, background: s.backgroundColor, primary, position: s.position }
      })
      expect(line.content).toBe('""')
      expect(line.height, 'a thin line').toBeGreaterThanOrEqual(2)
      expect(line.height, 'a thin line').toBeLessThanOrEqual(4)
      expect(line.width, 'over the full width of the button').toBe(48)
      expect(line.bottom, 'on the bottom edge').toBe('0px')
      expect(line.background, 'in the accent colour').toBe(line.primary)
      expect(await boxOf(infoButton(page)), 'the button keeps its size and place').toEqual(before)
      // a button that is not the current page has no line
      const none = await helper(page).evaluate((e) => getComputedStyle(e, '::after').content)
      expect(none === 'none' || none === 'normal', 'no line on the other buttons').toBe(true)
    })

    test('the "i" opens the page "Hilfe und Info" and nothing else; keyboard focus shows its tooltip', async ({ page, asNewUser }) => {
      await asNewUser({ role: 'Administrator', path: '/accounts' })
      await infoButton(page).click()
      await expect(page).toHaveURL(/\/profile\?tab=help$/)
      await expect(page.getByRole('radio', { name: 'Hilfe und Info' }).or(page.getByRole('radio', { name: 'Help and info' }))).toBeChecked()
      await expect(page.getByRole('dialog')).toHaveCount(0)

      await page.goto('/accounts')
      await infoButton(page).focus()
      await page.keyboard.press('Tab')
      await page.keyboard.press('Shift+Tab')
      await expect(infoButton(page)).toBeFocused()
      await expect(page.getByRole('tooltip')).toHaveText(t.infoPlain)
    })
  })
}

// ── The mark moves nothing ────────────────────────────────────────────────────────────────────────────────────────────

for (const language of ['de', 'en'] as const) {
  const t = TEXTS[language]
  for (const width of [1280, 360]) {
    test.describe(`top bar marks, ${language} at ${width} px`, () => {
      test.use({ locale: t.locale, viewport: { width, height: width === 360 ? 740 : 900 } })

      test('every state of the "i" leaves the size and place of all top bar buttons as they are, and the mark stays inside its button', async ({ page, asNewUser }) => {
        test.setTimeout(120_000)
        await asNewUser({ role: 'Administrator', path: '/' })
        const read = async () => {
          const out: Record<string, Box | null> = {}
          for (const [name, locator] of [['helper', helper(page)], ['manual', manual(page)], ['info', infoButton(page)], ['gear', gear(page)], ['group', group(page)], ['bar', bar(page)]] as const) {
            out[name] = (await locator.isVisible()) ? await boxOf(locator) : null
          }
          return out
        }
        let reference: Record<string, Box | null> | null = null
        const problems: string[] = []
        for (const d of DEMO_STATES) {
          await page.goto(demoPath(d.key))
          await expect(page.locator('html')).toHaveAttribute('klarix-update-demo', d.key)
          await expect(infoButton(page)).toHaveAttribute('data-mark', d.mark)
          const now = await read()
          if (!reference) reference = now
          for (const [name, box] of Object.entries(now)) {
            const ref = reference[name]
            if (!!box !== !!ref) problems.push(`${d.key}: ${name} ${ref ? 'vanished' : 'appeared'}`)
            else if (box && ref && (Math.abs(box.x - ref.x) > 0.5 || Math.abs(box.y - ref.y) > 0.5 || Math.abs(box.w - ref.w) > 0.5 || Math.abs(box.h - ref.h) > 0.5)) {
              problems.push(`${d.key}: ${name} ${JSON.stringify(ref)} -> ${JSON.stringify(box)}`)
            }
          }
          // the mark is laid over the top right corner of the button, never outside it
          const outside = await infoButton(page).evaluate((button) => {
            const b = button.getBoundingClientRect()
            return Array.from(button.querySelectorAll('.cl-update-mark, .cl-update-mark-ring')).flatMap((m) => {
              const r = m.getBoundingClientRect()
              return r.left < b.left - 0.5 || r.right > b.right + 0.5 || r.top < b.top - 0.5 || r.bottom > b.bottom + 0.5 ? [`${m.getAttribute('class')} ${JSON.stringify(r)} outside ${JSON.stringify(b)}`] : []
            })
          })
          for (const o of outside) problems.push(`${d.key}: mark outside its button: ${o}`)
          const wide = await page.evaluate(() => document.documentElement.scrollWidth > document.documentElement.clientWidth)
          if (wide) problems.push(`${d.key}: the page is wider than the window`)
        }
        expect(problems, `the top bar moved or the mark left its button (${language}, ${width} px)`).toEqual([])
      })
    })
  }
}

// ── The phone ─────────────────────────────────────────────────────────────────────────────────────────────────────────

test.describe('top bar on the phone', () => {
  test.use({ viewport: { width: 360, height: 740 } })

  test('"?" and "i" stand side by side, the manual stays hidden, everything fits the window', async ({ page, asNewUser }) => {
    await asNewUser({ role: 'Administrator', path: '/accounts' })
    await expect(helper(page)).toBeVisible()
    await expect(infoButton(page)).toBeVisible()
    await expect(manual(page)).toBeHidden()
    const [h, i, g, u] = [await boxOf(helper(page)), await boxOf(infoButton(page)), await boxOf(gear(page)), await boxOf(group(page))]
    expect([h.w, h.h, i.w, i.h], 'the buttons keep 48 px').toEqual([48, 48, 48, 48])
    expect(i.x, 'the "i" is right next to the "?"').toBe(h.x + h.w)
    expect(g.x).toBeGreaterThanOrEqual(i.x + i.w)
    expect(u.x + u.w, 'the user group ends inside the window').toBeLessThanOrEqual(360)
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth), 'no horizontal scrolling').toBe(true)

  })

  test('a normal user on the phone: "?" and "i" side by side', async ({ page, asNewUser }) => {
    await asNewUser({ path: '/accounts' })
    await expect(manual(page)).toBeHidden()
    const [h, i] = [await boxOf(helper(page)), await boxOf(infoButton(page))]
    expect(i.x).toBe(h.x + h.w)
    expect(await boxOf(group(page)).then((u) => u.x + u.w)).toBeLessThanOrEqual(360)
  })

  test('the manual is back on a wide window', async ({ page, asNewUser }) => {
    await asNewUser({ path: '/accounts' })
    await page.setViewportSize({ width: 1024, height: 740 })
    await expect(manual(page)).toBeVisible()
    await page.setViewportSize({ width: 360, height: 740 })
    await expect(manual(page)).toBeHidden()
  })
})
