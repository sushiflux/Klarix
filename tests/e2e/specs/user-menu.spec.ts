// The user menu under the name in the top bar: complete (nothing cut off by the menu or the window, language switch fully inside), flush under the
// name group, opening it moves nothing, and the sign-out button is neutral at rest
// and red on hover only. German and English, 1440 px and the narrowest width (360 px).
import { expectNothingMoved, fontsLoaded, snapshot } from '../support/layout.ts'
import { expect, test } from '../support/test.ts'

const TEXTS = {
  de: { locale: 'de-DE', settings: 'Einstellungen', language: 'Sprache', logout: 'Abmelden' },
  en: { locale: 'en-GB', settings: 'Settings', language: 'Language', logout: 'Sign out' },
} as const

for (const language of ['de', 'en'] as const) {
  for (const width of [1440, 360]) {
    const t = TEXTS[language]

    test.describe(`user menu, ${language} at ${width} px`, () => {
      test.use({ locale: t.locale, viewport: { width, height: width === 360 ? 740 : 900 } })

      test('the menu is complete inside the window and the panel, hangs flush under the group, and opening it moves nothing', async ({ page, asNewUser }) => {
        await asNewUser({ path: '/' })
        await expect(page.locator('.cl-statcard, .cl-page-title').first()).toBeVisible()
        await fontsLoaded(page)
        await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
        const before = await snapshot(page)

        // At 360 px the name is hidden; the button is then reached through its avatar (its accessible name still holds the user name)
        const group = page.locator('.cl-usergroup')
        await group.locator('.cl-usergroup-name').click()
        const menu = page.locator('.cl-usermenu')
        await expect(menu).toBeVisible()
        await expect(menu.getByRole('link', { name: t.settings })).toBeVisible()
        const languageSwitch = menu.getByRole('radiogroup', { name: t.language })
        await expect(languageSwitch).toBeVisible()
        await expect(languageSwitch.getByRole('radio')).toHaveText(['DE', 'EN'])

        const geometry = await page.evaluate(() => {
          const rect = (el: Element) => el.getBoundingClientRect()
          const g = rect(document.querySelector('.cl-usergroup')!)
          const m = document.querySelector('.cl-usermenu')!
          const mr = rect(m)
          // everything inside the panel lies inside the panel (nothing is cut off at an edge)
          const outside: string[] = []
          for (const el of Array.from(m.querySelectorAll('*'))) {
            const r = rect(el)
            if (r.width === 0 || r.height === 0) continue
            if (r.left < mr.left - 0.5 || r.right > mr.right + 0.5 || r.top < mr.top - 0.5 || r.bottom > mr.bottom + 0.5) outside.push(`${el.tagName} ${el.className} ${JSON.stringify(r)}`)
          }
          // what is really on top at the centre of every item (an ancestor that clips or covers the menu would show up here)
          const covered: string[] = []
          for (const el of Array.from(m.querySelectorAll('a, [role="radio"]'))) {
            const r = rect(el)
            const hit = document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2)
            if (!hit || !el.contains(hit)) covered.push(`${el.textContent} covered by ${hit?.tagName}.${hit?.className}`)
          }
          return {
            group: { left: g.left, right: g.right, bottom: g.bottom },
            menu: { left: mr.left, right: mr.right, top: mr.top, bottom: mr.bottom, width: mr.width },
            viewport: { width: document.documentElement.clientWidth, height: window.innerHeight },
            panelOverflow: m.scrollWidth - m.clientWidth,
            outside,
            covered,
          }
        })
        expect(geometry.menu.left, 'the menu starts inside the window').toBeGreaterThanOrEqual(0)
        expect(geometry.menu.right, 'the menu ends inside the window').toBeLessThanOrEqual(geometry.viewport.width)
        expect(geometry.menu.bottom, 'the menu ends inside the window (bottom)').toBeLessThanOrEqual(geometry.viewport.height)
        expect(geometry.menu.right, 'the right edge of the menu is the right edge of the group').toBeCloseTo(geometry.group.right, 0)
        // the panel covers the group's lower 1px border (the border turns surface-coloured while open): one continuous outline
        expect(geometry.menu.top, 'the menu hangs directly under the group').toBeCloseTo(geometry.group.bottom - 1, 0)
        expect(geometry.menu.width, 'the menu is at least as wide as the group').toBeGreaterThanOrEqual(geometry.group.right - geometry.group.left)
        // with names shown the panel is exactly as wide as the group (on the phone the group is narrower than the content)
        if (width === 1440) expect(geometry.menu.width, 'the panel is as wide as the group').toBeCloseTo(geometry.group.right - geometry.group.left, 0)
        // the language sits in one row: label, DE and EN side by side
        const label = (await menu.locator('.cl-usermenu-row > span').boundingBox())!
        for (const radio of await languageSwitch.getByRole('radio').all()) {
          const b = (await radio.boundingBox())!
          expect(Math.abs(b.y + b.height / 2 - (label.y + label.height / 2)), 'language choice on the line of its label').toBeLessThan(2)
          expect(b.height, 'target height').toBeGreaterThanOrEqual(47.5)
        }
        expect(geometry.panelOverflow, 'the panel holds all its content without scrolling').toBeLessThanOrEqual(0)
        expect(geometry.outside, 'content of the menu lies outside its panel').toEqual([])
        expect(geometry.covered, 'an item of the menu is covered or clipped').toEqual([])

        expectNothingMoved(before, await snapshot(page), 'the user menu opens')

        // the language switch works from the menu, Escape closes it
        await languageSwitch.getByRole('radio', { name: language === 'de' ? 'EN' : 'DE' }).click()
        await expect(page.locator('html')).toHaveAttribute('lang', language === 'de' ? 'en' : 'de')
        await page.keyboard.press('Escape')
        await expect(menu).toHaveCount(0)
      })

      test('the sign-out button is neutral at rest, red on hover, and signs out', async ({ page, asNewUser }) => {
        await asNewUser({ path: '/' })
        const logout = page.getByRole('button', { name: t.logout, exact: true })
        await expect(logout).toBeVisible()
        const fill = () => logout.evaluate((el) => getComputedStyle(el).backgroundColor)
        expect(await fill(), 'no fill at rest').toBe('rgba(0, 0, 0, 0)')
        await logout.hover()
        await expect.poll(fill, { message: 'tinted on hover' }).not.toBe('rgba(0, 0, 0, 0)')
        await logout.click()
        await expect(page).toHaveURL(/\/login/)
      })
    })
  }
}
