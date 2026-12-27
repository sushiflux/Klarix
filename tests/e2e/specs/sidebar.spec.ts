// The sidebar is one flat list: every page its own entry, no group "Finanzen"; the personal settings live in the user menu at the top
// and the About page is reached from the settings page.
import type { Locator, Page } from '@playwright/test'
import { createAccount } from '../support/api.ts'
import { expect, test } from '../support/test.ts'

test.describe('sidebar', () => {
  test('flat list without a group, without "Mein Konto" and "Über Klarix"; the light/dark button is in its place', async ({ page, asNewUser }) => {
    await asNewUser({ path: '/' })
    const nav = page.getByRole('navigation', { name: 'Hauptnavigation' })
    await expect(nav.getByRole('link', { name: 'Dashboard' })).toBeVisible()
    await expect(nav.getByRole('link', { name: 'Konten', exact: true })).toBeVisible()
    // without an account the pages behind it are locked rows, still listed one below the other
    for (const name of ['Transaktionen', 'Kategorien', 'Auffälligkeiten']) {
      await expect(nav.getByRole('link', { name })).toBeVisible()
    }
    await expect(page.getByRole('button', { name: 'Finanzen' })).toHaveCount(0)
    const sidebar = page.getByRole('complementary', { name: 'Seitenleiste' })
    await expect(sidebar.getByRole('link', { name: 'Einstellungen' })).toHaveCount(0)
    await expect(sidebar.getByRole('link', { name: 'Mein Konto' })).toHaveCount(0)
    await expect(sidebar.getByRole('link', { name: 'Über Klarix' })).toHaveCount(0)
    await expect(sidebar.getByRole('button', { name: 'Dunkles Design', exact: true })).toBeVisible()
  })

  test('the About content stays reachable for every user: tab "Hilfe und Info" of the settings, and the old /about address leads there', async ({ page, asNewUser }) => {
    await asNewUser({ path: '/profile' })
    // no extra button in the help section any more: the content is the tab itself
    await expect(page.getByRole('link', { name: 'Über Klarix' })).toHaveCount(0)
    await page.getByRole('radio', { name: 'Hilfe und Info' }).click()
    await expect(page).toHaveURL(/\/profile\?tab=help$/)
    await expect(page.getByRole('heading', { name: 'Über Klarix', level: 2 })).toBeVisible()
    await page.goto('/about')
    await expect(page).toHaveURL(/\/profile\?tab=help$/)
  })

  test('the user menu opens "Einstellungen" and holds the language switch', async ({ page, asNewUser }) => {
    const { user } = await asNewUser({ path: '/' })
    await page.getByRole('button', { name: new RegExp(user.username) }).click()
    await expect(page.getByRole('radiogroup', { name: 'Sprache' })).toBeVisible()
    await page.getByRole('banner').getByRole('link', { name: 'Einstellungen' }).click()
    await expect(page.getByRole('heading', { name: 'Einstellungen', level: 1 })).toBeVisible()
  })
})

// The light/dark row is an action, but it looks exactly like a navigation entry (same height, icon x, label x), never carries the
// active accent line, and switching the theme moves nothing.
const settled = (page: Page) => page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))

test.describe('sidebar: the light/dark row', () => {
  const rowGeometry = (row: Locator) => row.evaluate((el) => {
    const r = el.getBoundingClientRect()
    const icon = el.querySelector('.cl-nav-icon')!.getBoundingClientRect()
    const label = el.querySelector('.cl-nav-label')
    const l = label ? label.getBoundingClientRect() : null
    return { x: r.x, y: r.y, w: r.width, h: r.height, iconX: icon.x, iconY: icon.y, iconCx: icon.x + icon.width / 2, labelX: l && l.width > 0 ? l.x : 0 }
  })
  const noAccent = (row: Locator) => row.evaluate((el) => ({
    active: el.classList.contains('active'), before: getComputedStyle(el, '::before').content, current: el.getAttribute('aria-current'),
  }))

  for (const design of ['klassisch', 'leicht'] as const) {
    test(`full sidebar (${design}): label names the click, geometry equals a navigation entry, nothing shifts on toggle`, async ({ page, asNewUser }) => {
      await page.addInitScript((d) => localStorage.setItem('klarix_design', d), design)
      await asNewUser({ path: '/accounts' })
      const sidebar = page.getByRole('complementary', { name: 'Seitenleiste' })
      const row = sidebar.getByRole('button', { name: 'Dunkles Design', exact: true })
      await expect(row).toBeVisible()
      await expect(row.locator('.cl-nav-label')).toHaveText('Dunkles Design')
      await settled(page)
      const e = await rowGeometry(sidebar.getByRole('link', { name: 'Dashboard' }))
      const a = await rowGeometry(row)
      expect(a.h, 'row height equals a navigation entry').toBeCloseTo(e.h, 1)
      expect(a.x).toBeCloseTo(e.x, 1)
      expect(a.w).toBeCloseTo(e.w, 1)
      expect(a.iconX, 'icon x equals the navigation icons').toBeCloseTo(e.iconX, 1)
      expect(a.labelX, 'label x equals the navigation labels').toBeCloseTo(e.labelX, 1)
      expect(await noAccent(row), 'an action never carries the accent line').toEqual({ active: false, before: 'none', current: null })

      await row.click()
      const other = sidebar.getByRole('button', { name: 'Helles Design', exact: true })
      await expect(other).toBeVisible()
      await expect(other.locator('.cl-nav-label')).toHaveText('Helles Design')
      const b = await rowGeometry(other)
      for (const k of ['x', 'y', 'w', 'h', 'iconX', 'iconY', 'labelX'] as const) expect(b[k], `${k} after the toggle`).toBeCloseTo(a[k], 1)
      expect(await noAccent(other)).toEqual({ active: false, before: 'none', current: null })
    })
  }

  test('rail: icon only, centred like the other icons, with tooltip and accessible name', async ({ page, asNewUser }) => {
    await asNewUser({ path: '/accounts' })
    const sidebar = page.getByRole('complementary', { name: 'Seitenleiste' })
    await sidebar.getByRole('button', { name: 'Seitenleiste einklappen' }).click()
    await expect(sidebar).toHaveClass(/cl-sidebar--rail/)
    const row = sidebar.getByRole('button', { name: 'Dunkle Darstellung einschalten' })
    await expect(row).toBeVisible()
    await expect(row.locator('.cl-nav-label')).toBeHidden()
    await settled(page)
    const e = await rowGeometry(sidebar.getByRole('link', { name: 'Dashboard' }))
    const a = await rowGeometry(row)
    expect(a.iconCx, 'icon centred on the rail axis').toBeCloseTo(e.iconCx, 1)
    expect(a.h).toBeCloseTo(e.h, 1)
    await row.hover()
    await expect(page.locator('.cl-tip', { hasText: 'Dunkles Design' })).toBeVisible()
    await row.click()
    const other = sidebar.getByRole('button', { name: 'Helle Darstellung einschalten' })
    await expect(other).toBeVisible()
    const b = await rowGeometry(other)
    expect(b.iconCx).toBeCloseTo(a.iconCx, 1)
    expect(b.y).toBeCloseTo(a.y, 1)
  })

  test('phone drawer: the row shows its label like the other entries', async ({ page, asNewUser }) => {
    await page.setViewportSize({ width: 360, height: 740 })
    await asNewUser({ path: '/accounts' })
    await page.getByRole('button', { name: 'Menü öffnen' }).click()
    const sidebar = page.getByRole('complementary', { name: 'Seitenleiste' })
    const row = sidebar.getByRole('button', { name: 'Dunkles Design', exact: true })
    await expect(row).toBeVisible()
    await expect(row.locator('.cl-nav-label')).toBeVisible()
    await settled(page)
    const e = await rowGeometry(sidebar.getByRole('link', { name: 'Dashboard' }))
    const a = await rowGeometry(row)
    expect(a.iconX).toBeCloseTo(e.iconX, 1)
    expect(a.labelX).toBeCloseTo(e.labelX, 1)
    expect(a.h).toBeCloseTo(e.h, 1)
    await row.click()
    await expect(sidebar.getByRole('button', { name: 'Helles Design', exact: true })).toBeVisible()
  })
})

// Every section icon has its own colour and keeps it on hover and when active; the neutral row (light/dark) still follows the row's colour.
test.describe('sidebar: icon colours', () => {
  const colour = (row: Locator) => row.locator('.cl-nav-icon').evaluate((el) => getComputedStyle(el).color)

  test('each section its own colour, unchanged on hover and active; labels and the light/dark row stay neutral', async ({ page, asNewUser, api }) => {
    await asNewUser({ path: '/' })
    await createAccount(api)
    await page.goto('/')
    const sidebar = page.getByRole('complementary', { name: 'Seitenleiste' })
    const links = page.getByRole('navigation', { name: 'Hauptnavigation' }).getByRole('link')
    await expect(links).toHaveCount(8)
    await expect(sidebar.locator('.cl-nav-item--disabled')).toHaveCount(0)
    await page.mouse.move(600, 300)
    await settled(page)
    const rest: string[] = []
    for (const link of await links.all()) rest.push(await colour(link))
    expect(new Set(rest).size, 'eight different colours').toBe(8)
    const labels = await links.locator('.cl-nav-label').evaluateAll((els) => els.slice(1).map((el) => getComputedStyle(el).color))
    expect(new Set(labels).size, 'the labels of the inactive entries share one neutral colour').toBe(1)

    const accounts = sidebar.getByRole('link', { name: 'Konten', exact: true })
    await accounts.hover()
    await settled(page)
    expect(await colour(accounts), 'hover keeps the icon colour').toBe(rest[1])
    await accounts.click()
    await expect(accounts).toHaveClass(/active/)
    await settled(page)
    expect(await colour(accounts), 'active keeps the icon colour').toBe(rest[1])

    const theme = sidebar.getByRole('button', { name: 'Dunkles Design', exact: true })
    await page.mouse.move(600, 300)
    await settled(page)
    const neutral = await colour(theme)
    expect(rest).not.toContain(neutral)
    await theme.hover()
    await expect.poll(() => colour(theme), { message: 'the neutral row switches on hover' }).not.toBe(neutral)
  })
})
