// "Einstellungen" (route /profile), layout A1: a tab bar and, inside a tab, sections stacked vertically, each with ONE full-width panel.
// Checked here: the tab lives in the URL (F5, unknown value, old /about address), nothing is wider than the window at 1440 and 360 px,
// every panel of every tab has the same left and right edge, the controls of all rows start at the same x, a save keeps tab and scroll
// position, a password message appears without moving anything, and the licence list expands.
import { expectNothingMoved, snapshot } from '../support/layout.ts'
import { expect, test } from '../support/test.ts'
import { fieldMessage, securityTabLoaded, successMessage, typeInto } from '../support/ui.ts'
import { filler } from '../support/secrets.ts'
import { CHANGED_PASSWORD, USER_PASSWORD } from '../support/api.ts'

const TABS = ['profile', 'appearance', 'security', 'help'] as const
const TAB_LABEL = { profile: 'Profil', appearance: 'Darstellung', security: 'Sicherheit', help: 'Hilfe und Info' } as const
const urlTab = (page: import('@playwright/test').Page) => new URL(page.url()).searchParams.get('tab')
const EDGE = 0.5

test.describe('settings page: the tab lives in the URL', () => {
  test('every tab survives F5; the default tab leaves the address clean; an unknown value falls back to "Profil"', async ({ page, asNewUser }) => {
    await asNewUser({ path: '/profile' })
    await expect(page.getByRole('heading', { name: 'Einstellungen', level: 1 })).toBeVisible()
    expect(urlTab(page)).toBeNull()
    await expect(page.getByRole('radio', { name: 'Profil' })).toBeChecked()

    for (const tab of ['appearance', 'security', 'help'] as const) {
      await page.getByRole('radio', { name: TAB_LABEL[tab] }).click()
      await expect.poll(() => urlTab(page)).toBe(tab)
      await expect(page.getByRole('radio', { name: TAB_LABEL[tab] })).toBeChecked()
      await page.reload()
      await expect(page.getByRole('heading', { name: 'Einstellungen', level: 1 })).toBeVisible()
      expect(urlTab(page)).toBe(tab)
      await expect(page.getByRole('radio', { name: TAB_LABEL[tab] })).toBeChecked()
    }

    await page.getByRole('radio', { name: 'Profil' }).click()
    await expect.poll(() => new URL(page.url()).search).toBe('')

    await page.goto('/profile?tab=gibt-es-nicht')
    await expect(page.getByRole('radio', { name: 'Profil' })).toBeChecked()
    await expect(page.getByLabel('Anzeigename')).toBeVisible()
  })

  test('the old /about address lands on the tab "Hilfe und Info" and keeps an open licence list', async ({ page, asNewUser }) => {
    await asNewUser({ path: '/about' })
    await expect(page).toHaveURL(/\/profile\?tab=help$/)
    await expect(page.getByRole('radio', { name: 'Hilfe und Info' })).toBeChecked()
    await expect(page.getByRole('heading', { name: 'Über Klarix', level: 2 })).toBeVisible()

    await page.goto('/about?licenses=1')
    await expect(page).toHaveURL(/\/profile\?tab=help&licenses=1$/)
    await expect(page.getByRole('button', { name: 'Lizenzliste ausblenden' })).toBeVisible()
  })

  test('the licence list is collapsed at first with its count and expands on request', async ({ page, asNewUser }) => {
    await asNewUser({ path: '/profile?tab=help' })
    const toggle = page.getByRole('button', { name: 'Lizenzliste anzeigen' })
    await expect(toggle).toHaveAttribute('aria-expanded', 'false')
    // the count of components is shown while the list is closed
    await expect(page.getByText(/^\d+ Komponenten? mit Lizenz und Lizenztext/)).toBeVisible()
    await expect(page.locator('.cl-lic')).toHaveCount(0)

    await toggle.click()
    await expect(page.getByRole('button', { name: 'Lizenzliste ausblenden' })).toHaveAttribute('aria-expanded', 'true')
    await expect(page.locator('.cl-lic').first()).toBeVisible()
    expect(new URL(page.url()).searchParams.get('licenses')).toBe('1')
    // a component row opens to its licence text
    await page.locator('.cl-lic-sum').first().click()
    await expect(page.locator('.cl-lic-pre').first()).toBeVisible()

    await page.getByRole('button', { name: 'Lizenzliste ausblenden' }).click()
    await expect(page.locator('.cl-lic')).toHaveCount(0)
    expect(urlTab(page)).toBe('help')
  })
})

for (const [width, height, name] of [[1440, 900, '1440 px'], [360, 740, '360 px']] as const) {
  test.describe(`settings page at ${name}`, () => {
    test.use({ viewport: { width, height } })

    test('no tab is wider than the window; all panels of a tab share the left and right edge', async ({ page, asNewUser }) => {
      await asNewUser({ path: '/profile' })
      await expect(page.getByRole('heading', { name: 'Einstellungen', level: 1 })).toBeVisible()
      const edges: Record<string, { left: number; right: number }[]> = {}

      for (const tab of TABS) {
        await page.goto(tab === 'profile' ? '/profile' : `/profile?tab=${tab}`)
        await expect(page.locator('.cl-set-panel').first()).toBeVisible()
        await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
        const widths = await page.evaluate(() => ({
          doc: document.documentElement.scrollWidth, client: document.documentElement.clientWidth,
          main: (document.querySelector('main') as HTMLElement).scrollWidth, mainClient: (document.querySelector('main') as HTMLElement).clientWidth,
        }))
        expect(widths.doc, `${tab}: document wider than the window`).toBeLessThanOrEqual(widths.client)
        expect(widths.main, `${tab}: main wider than itself`).toBeLessThanOrEqual(widths.mainClient)

        edges[tab] = await page.locator('.cl-set-panel').evaluateAll((els) => els.map((el) => {
          const r = el.getBoundingClientRect()
          return { left: r.left, right: r.right }
        }))
        expect(edges[tab].length, `${tab}: has panels`).toBeGreaterThan(0)
      }

      // the same left and right edge: within a tab AND across the tabs, and no page-wide max-width (the panels fill the content width)
      const all = Object.values(edges).flat()
      const first = all[0]
      for (const e of all) {
        expect(Math.abs(e.left - first.left), `left edge ${e.left} vs ${first.left}`).toBeLessThanOrEqual(EDGE)
        expect(Math.abs(e.right - first.right), `right edge ${e.right} vs ${first.right}`).toBeLessThanOrEqual(EDGE)
      }
      const content = await page.evaluate(() => {
        const page = document.querySelector('main .cl-page') as HTMLElement
        const cs = getComputedStyle(page)
        const r = page.getBoundingClientRect()
        return { left: r.left + parseFloat(cs.paddingLeft), right: r.right - parseFloat(cs.paddingRight) }
      })
      expect(Math.abs(first.left - content.left)).toBeLessThanOrEqual(EDGE)
      expect(Math.abs(first.right - content.right)).toBeLessThanOrEqual(EDGE)
    })

    test('"Hilfe und Info" for an administrator: the section Updates comes first, its card has the edges of the panels and nothing is wider than the window', async ({ page, asNewUser }) => {
      await asNewUser({ role: 'Administrator', path: '/' })
      for (const key of ['available', 'rolled-back']) {
        await page.goto(`/profile?tab=help&updateDemo=${key}`)
        await expect(page.locator('html')).toHaveAttribute('klarix-update-demo', key)
        await expect(page.locator('.cl-update-slot')).toBeVisible()
        await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
        // sections in order: Updates (slot), Hilfe, Über Klarix, Lizenzen von Drittanbietern
        await expect(page.locator('main h2')).toHaveText(['Updates', 'Hilfe', 'Über Klarix', 'Lizenzen von Drittanbietern'])
        const geometry = await page.evaluate(() => {
          const rect = (el: Element) => { const r = el.getBoundingClientRect(); return { left: r.left, right: r.right } }
          return {
            slot: rect(document.querySelector('.cl-update-slot')!),
            panels: Array.from(document.querySelectorAll('.cl-set-panel')).map(rect),
            doc: [document.documentElement.scrollWidth, document.documentElement.clientWidth],
          }
        })
        expect(geometry.doc[0], `${key}: the page is not wider than the window`).toBeLessThanOrEqual(geometry.doc[1])
        expect(geometry.panels.length).toBeGreaterThan(0)
        for (const panel of geometry.panels) {
          expect(Math.abs(geometry.slot.left - panel.left), `${key}: left edge of the slot and a panel`).toBeLessThanOrEqual(EDGE)
          expect(Math.abs(geometry.slot.right - panel.right), `${key}: right edge of the slot and a panel`).toBeLessThanOrEqual(EDGE)
        }
      }
    })

    test('"Hilfe und Info" for a normal user has no Updates section and starts with the help', async ({ page, asNewUser }) => {
      await asNewUser({ path: '/profile?tab=help' })
      await expect(page.locator('main h2')).toHaveText(['Hilfe', 'Über Klarix', 'Lizenzen von Drittanbietern'])
      await expect(page.locator('.cl-update-slot')).toHaveCount(0)
    })

    test(width >= 1000 ? 'the controls of every row start at the same x in every tab' : 'on a narrow screen the label sits above the control and the tab bar becomes the vertical list', async ({ page, asNewUser }) => {
      await asNewUser({ path: '/profile' })
      const starts: number[] = []
      const labels: number[] = []
      for (const tab of TABS) {
        await page.goto(tab === 'profile' ? '/profile' : `/profile?tab=${tab}`)
        await expect(page.locator('.cl-set-panel').first()).toBeVisible()
        const rows = await page.locator('.cl-set-row').evaluateAll((els) => els.map((el) => {
          const l = el.querySelector('.cl-set-row-l')!.getBoundingClientRect()
          const c = el.querySelector('.cl-set-row-c')!.getBoundingClientRect()
          return { labelLeft: l.left, labelBottom: l.bottom, controlLeft: c.left, controlTop: c.top }
        }))
        expect(rows.length, `${tab}: has rows`).toBeGreaterThan(0)
        for (const r of rows) {
          starts.push(r.controlLeft)
          labels.push(r.labelLeft)
          // narrow: label and explanation above the control; wide: the control sits right of the label
          if (width < 1000) expect(r.controlTop, `${tab}: control below its label`).toBeGreaterThanOrEqual(r.labelBottom - EDGE)
          else expect(r.controlLeft, `${tab}: control right of its label`).toBeGreaterThan(r.labelLeft + 100)
        }
      }
      const spread = (xs: number[]) => Math.max(...xs) - Math.min(...xs)
      expect(spread(starts), 'controls start at one x').toBeLessThanOrEqual(EDGE)
      expect(spread(labels), 'labels start at one x').toBeLessThanOrEqual(EDGE)
      // about 40 % of the panel for the label: the control starts between a third and a half of the panel width
      if (width >= 1000) {
        const panel = await page.locator('.cl-set-panel').first().boundingBox()
        const share = (starts[0] - panel!.x) / panel!.width
        expect(share).toBeGreaterThan(0.33)
        expect(share).toBeLessThan(0.5)
      } else {
        await page.goto('/profile')
        await expect(page.locator('.cl-seg[data-stacked]').first()).toBeVisible()
      }
    })
  })
}

/** After a successful save the emptied form is calm again: no field shows a message and none is marked invalid. */
async function expectFormCalm(scope: import('@playwright/test').Locator) {
  for (const name of ['current', 'next', 'repeat']) {
    await expect(fieldMessage(scope, name), `${name}: no message`).toBeEmpty()
  }
  await expect(scope.locator('[aria-invalid="true"]'), 'no field is marked invalid').toHaveCount(0)
  await expect(scope.locator('.cl-field--invalid'), 'no field is shown red').toHaveCount(0)
}

test.describe('settings page: section footers on a phone', () => {
  test.use({ viewport: { width: 360, height: 740 } })

  test('the confirmation slot has its own full-width line above the button; the button sits at the right and nothing moves when the message appears', async ({ page, asNewUser }) => {
    await asNewUser({ path: '/profile?tab=security' })
    const panel = page.getByRole('region', { name: 'Passwort ändern' })
    await expect(panel).toBeVisible()
    // the two-factor and passkey sections load after the password section and push it down: measure when the tab is complete
    await securityTabLoaded(page)
    const foot = panel.locator('.cl-set-foot')
    const geometry = () => foot.evaluate((el) => {
      const f = el.getBoundingClientRect()
      const slot = el.querySelector('.cl-reserved')!.getBoundingClientRect()
      const btn = el.querySelector('button')!.getBoundingClientRect()
      const y = f.top // relative to the footer: the page may have scrolled
      return { f: { l: f.left, r: f.right, h: f.height }, slot: { l: slot.left, r: slot.right, t: slot.top - y, b: slot.bottom - y }, btn: { l: btn.left, r: btn.right, t: btn.top - y, b: btn.bottom - y } }
    })

    await panel.getByLabel('Aktuelles Passwort').fill(USER_PASSWORD)
    await panel.getByLabel('Neues Passwort', { exact: true }).fill(CHANGED_PASSWORD)
    await panel.getByLabel('Neues Passwort wiederholen').fill(CHANGED_PASSWORD)
    const idle = await geometry()
    // the slot spans the inner width of the footer on its own line, the button is below it at the right edge
    expect(idle.slot.r - idle.slot.l, 'slot spans the footer width').toBeGreaterThan(idle.f.r - idle.f.l - 40)
    expect(idle.btn.t, 'button below the slot').toBeGreaterThanOrEqual(idle.slot.b - EDGE)
    expect(idle.f.r - idle.btn.r, 'button at the right padding').toBeLessThanOrEqual(17)
    const before = await snapshot(page)

    await panel.getByRole('button', { name: 'Passwort ändern' }).click()
    const message = successMessage(panel, 'Passwort geändert.')
    await expect(message).toBeVisible()
    const after = await geometry()
    expect(after).toEqual(idle)
    const m = (await message.boundingBox())!
    const fy = (await foot.boundingBox())!.y
    expect(m.y - fy + m.height, 'message and button do not overlap').toBeLessThanOrEqual(after.btn.t + EDGE)
    expect(m.x + m.width).toBeLessThanOrEqual(after.f.r + EDGE)
    expectNothingMoved(before, await snapshot(page), 'password confirmation in the phone footer')
    await expectFormCalm(panel)
  })

  test('every footer with a confirmation slot behaves alike: slot as wide as the footer, button below it', async ({ page, asNewUser }) => {
    await asNewUser({ path: '/profile' })
    for (const tab of ['profile', 'appearance', 'security'] as const) {
      await page.goto(tab === 'profile' ? '/profile' : `/profile?tab=${tab}`)
      await expect(page.locator('.cl-set-foot').first()).toBeVisible()
      const feet = await page.locator('.cl-set-foot').evaluateAll((els) => els.filter((el) => el.querySelector('.cl-reserved')).map((el) => {
        const f = el.getBoundingClientRect()
        const s = el.querySelector('.cl-reserved')!.getBoundingClientRect()
        const b = el.querySelector('button')?.getBoundingClientRect()
        return { fw: f.width, sw: s.width, below: b ? b.top >= s.bottom - 0.5 : true }
      }))
      for (const g of feet) {
        expect(g.sw, `${tab}: slot spans the footer`).toBeGreaterThan(g.fw - 40)
        expect(g.below, `${tab}: button below the slot`).toBe(true)
      }
    }
  })
})

test.describe('settings page: saving and messages', () => {
  test('a save keeps the tab and the scroll position and moves nothing', async ({ page, asNewUser }) => {
    // low window: the tab "Darstellung" has to scroll, the save button is at the bottom of it
    await page.setViewportSize({ width: 1280, height: 520 })
    await asNewUser({ path: '/profile?tab=appearance' })
    await expect(page.getByRole('heading', { name: 'Einstellungen', level: 1 })).toBeVisible()
    const save = page.getByRole('button', { name: 'Speichern' })
    await save.scrollIntoViewIfNeeded()
    // the icon fonts of the "Icon-Stil" cards arrive late and make their row taller: measure the scroll position only afterwards
    await page.evaluate(() => document.fonts.ready)
    const scrolled = await page.evaluate(() => {
      const main = document.querySelector('.cl-main') as HTMLElement
      main.scrollTop = main.scrollHeight
      return main.scrollTop
    })
    expect(scrolled, 'the tab is taller than the window').toBeGreaterThan(0)

    await page.getByRole('switch', { name: /Dashboard-Animationen/ }).click()
    const before = await snapshot(page)
    await save.click()
    await expect(successMessage(page, 'Gespeichert.')).toBeVisible()
    expect(urlTab(page)).toBe('appearance')
    expect(new URL(page.url()).pathname).toBe('/profile')
    expect(await page.evaluate(() => (document.querySelector('.cl-main') as HTMLElement).scrollTop)).toBe(scrolled)
    expectNothingMoved(before, await snapshot(page), 'saved line under the account section')
    // the other tabs' values were not sent along: the profile tab still holds its own data
    await page.getByRole('radio', { name: 'Profil' }).click()
    await expect(page.getByLabel('Anzeigename')).not.toHaveValue('')
  })

  test('saving the profile on its tab keeps the tab', async ({ page, asNewUser }) => {
    await asNewUser({ path: '/profile' })
    // typing before the stored values have arrived would be overwritten by them
    await expect(page.getByLabel('Anzeigename')).not.toHaveValue('')
    await page.getByLabel('Anzeigename').fill('Erika E2E')
    await page.getByRole('button', { name: 'Speichern' }).click()
    await expect(successMessage(page, 'Gespeichert.')).toBeVisible()
    expect(new URL(page.url()).search).toBe('')
    await expect(page.getByLabel('Anzeigename')).toHaveValue('Erika E2E')
  })

  test('a password message appears before any blur or click and moves nothing', async ({ page, asNewUser }) => {
    await asNewUser({ path: '/profile?tab=security' })
    const panel = page.getByRole('region', { name: 'Passwort ändern' })
    await expect(panel).toBeVisible()
    // the sections below the form grow once their data is in: measure the finished page, not a half-drawn one
    await securityTabLoaded(page)
    const idle = await snapshot(page)

    await typeInto(panel.getByLabel('Neues Passwort', { exact: true }), filler(3))
    await expect(fieldMessage(panel, 'next')).toContainText('Zu kurz')
    expectNothingMoved(idle, await snapshot(page), 'rule message under the new password')

    await typeInto(panel.getByLabel('Neues Passwort wiederholen'), 'x')
    await expect(fieldMessage(panel, 'repeat')).toContainText('Stimmt nicht')
    expectNothingMoved(idle, await snapshot(page), 'mismatch message under the repeat field')
  })

  test('after a successful password change the emptied fields stay calm (desktop)', async ({ page, asNewUser }) => {
    await asNewUser({ path: '/profile?tab=security' })
    const panel = page.getByRole('region', { name: 'Passwort ändern' })
    await typeInto(panel.getByLabel('Aktuelles Passwort'), USER_PASSWORD)
    await typeInto(panel.getByLabel('Neues Passwort', { exact: true }), CHANGED_PASSWORD)
    await typeInto(panel.getByLabel('Neues Passwort wiederholen'), CHANGED_PASSWORD)
    await panel.getByRole('button', { name: 'Passwort ändern' }).click()
    await expect(successMessage(panel, 'Passwort geändert.')).toBeVisible()
    await expect(panel.getByLabel('Aktuelles Passwort')).toHaveValue('')
    await expectFormCalm(panel)
    // typing again works as before: an emptied field is flagged once the user touches it
    await typeInto(panel.getByLabel('Aktuelles Passwort'), 'x')
    await panel.getByLabel('Aktuelles Passwort').fill('')
    await expect(fieldMessage(panel, 'current')).not.toBeEmpty()
  })

  test('the tab bar has its live helper hint and the hint list only points at controls of the current tab', async ({ page, asNewUser }) => {
    await asNewUser({ path: '/profile?tab=security' })
    await expect(page.locator('[data-hint="account-tabs"]')).toBeVisible()
    await expect(page.locator('[data-hint="account-password"]')).toBeVisible()
    await expect(page.locator('[data-hint="account-twofa"]')).toBeVisible()
    await expect(page.locator('[data-hint="account-passkeys"]')).toBeVisible()
    // controls of the other tabs are not on the page: the helper skips them
    await expect(page.locator('[data-hint="account-profile"]')).toHaveCount(0)
    await expect(page.locator('[data-hint="account-appearance"]')).toHaveCount(0)
    await expect(page.locator('[data-hint="account-helper"]')).toHaveCount(0)
  })
})
