// "Schriftgröße" (settings, tab "Darstellung"): applies at once without saving, survives F5, is on the page before anything is drawn, and at every step
// the main pages stay whole: no sideways scrolling, no cut-off label, nothing smaller than 12 px, from a phone to a very wide monitor.
import type { Page } from '@playwright/test'
import { createAccount } from '../support/api.ts'
import { seedTransactions } from '../support/db.ts'
import { fontsLoaded } from '../support/layout.ts'
import { expect, test } from '../support/test.ts'

const STEPS = [
  { size: 'normal', label: 'Normal', factor: 1 },
  { size: 'large', label: 'Groß', factor: 1.15 },
  { size: 'xlarge', label: 'Sehr groß', factor: 1.3 },
  { size: 'huge', label: 'Riesig', factor: 1.5 },
] as const

const WINDOWS = [[390, 844], [1280, 800], [1920, 1080], [5120, 1440]] as const

const store = (page: Page, size: string) =>
  page.addInitScript((value) => {
    try {
      localStorage.setItem('klarix_text_size', value)
    } catch {
      /* documents without storage */
    }
  }, size)

/** Everything on the page that breaks the promise, as readable lines; with "dialog" only what is in the open dialog (a table behind it may scroll). */
function audit(page: Page, only?: 'dialog'): Promise<string[]> {
  return page.evaluate((dialogOnly) => {
    const problems: string[] = []
    const doc = document.documentElement
    if (doc.scrollWidth > doc.clientWidth) problems.push(`the page is ${doc.scrollWidth} px wide in a window of ${doc.clientWidth} px`)
    const main = document.querySelector('.cl-main')
    if (main && main.scrollWidth > main.clientWidth) problems.push(`the content is ${main.scrollWidth} px wide in ${main.clientWidth} px`)

    const name = (el: Element) => `${el.tagName.toLowerCase()}.${[...el.classList].filter((c) => c.startsWith('cl-')).join('.')} "${(el.textContent ?? '').trim().slice(0, 40)}"`
    const visible = (el: Element) => {
      if (dialogOnly && !el.closest('[role="dialog"]')) return false
      const r = el.getBoundingClientRect()
      // Not on the page: visually hidden texts (one pixel, enlarged at most by the factor) and the closed drawer beside the window
      return r.width > 2 && r.height > 2 && !el.closest('.cl-sidebar--drawer:not(.open)') && el.checkVisibility({ visibilityProperty: true, opacityProperty: true })
    }
    // Text: the computed size is the size before the factor, so the limit is the same at every step
    const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT)
    const seen = new Set<Element>()
    while (walker.nextNode()) {
      const el = walker.currentNode.parentElement
      if (!el || seen.has(el) || !walker.currentNode.textContent?.trim()) continue
      seen.add(el)
      if (el.closest('.cl-sr-only, .material-icons, script, style, noscript') || !visible(el)) continue
      const size = parseFloat(getComputedStyle(el).fontSize)
      if (size < 12) problems.push(`${size} px text: ${name(el)}`)
      const range = document.createRange()
      range.selectNodeContents(walker.currentNode)
      const r = range.getBoundingClientRect()
      if (r.right > innerWidth + 1 || r.left < -1) problems.push(`text leaves the window (${Math.round(r.left)} to ${Math.round(r.right)}): ${name(el)}`)
    }
    // Controls: the label fits into its own box
    for (const el of document.querySelectorAll('button, a[href], label, [role="radio"], [role="tab"], h1, h2, h3')) {
      if (!visible(el) || el.closest('.cl-sr-only')) continue
      const style = getComputedStyle(el)
      if (el.textContent?.trim() && el.scrollWidth > el.clientWidth + 1 && style.display !== 'inline') problems.push(`label wider than its control (${el.scrollWidth} > ${el.clientWidth}): ${name(el)}`)
      const r = el.getBoundingClientRect()
      if (r.right > innerWidth + 1 || r.left < -1) problems.push(`control leaves the window (${Math.round(r.left)} to ${Math.round(r.right)}): ${name(el)}`)
      const box = el.closest('[role="dialog"]')?.getBoundingClientRect()
      if (box && (r.left < box.left - 1 || r.right > box.right + 1)) problems.push(`control leaves its dialog (${Math.round(r.left)} to ${Math.round(r.right)} in ${Math.round(box.left)} to ${Math.round(box.right)}): ${name(el)}`)
    }
    return problems
  }, only === 'dialog')
}

const settled = async (page: Page) => {
  await expect(page.locator('main .cl-spinner')).toHaveCount(0)
  await fontsLoaded(page)
  await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
}

test('the setting applies at once, keeps its place under the pointer, and survives F5', async ({ page, asNewUser }) => {
  await asNewUser({ path: '/profile?tab=appearance' })
  const group = page.getByRole('radiogroup', { name: 'Schriftgröße' })
  await expect(group.getByRole('radio', { name: 'Normal', exact: true })).toBeChecked()
  const title = page.getByRole('heading', { name: 'Einstellungen', level: 1 })
  await settled(page)
  const height = (await title.boundingBox())!.height

  for (const { size, label, factor } of [...STEPS].reverse()) {
    await group.getByRole('radio', { name: label, exact: true }).click()
    await expect(page.locator('html')).toHaveAttribute('data-text-size', size)
    expect(await page.evaluate(() => localStorage.getItem('klarix_text_size'))).toBe(size)
    await expect.poll(async () => Math.abs((await title.boundingBox())!.height / height - factor), { message: `the title grows by ${factor}` }).toBeLessThan(0.03)
    await expect(group.getByRole('radio', { name: label, exact: true })).toBeInViewport()
  }

  await group.getByRole('radio', { name: 'Riesig' }).click()
  await page.reload()
  await expect(group.getByRole('radio', { name: 'Riesig' })).toBeChecked()
  await expect(page.locator('html')).toHaveAttribute('data-text-size', 'huge')
  // signing out does not change it: it belongs to the device
  await page.getByRole('button', { name: 'Abmelden' }).click()
  await expect(page).toHaveURL(/\/login/)
  await expect(page.locator('html')).toHaveAttribute('data-text-size', 'huge')
})

test('the stored size is there before the first paint; an unknown value counts as normal', async ({ page }) => {
  await store(page, 'xlarge')
  // Notes the state of <html> the moment the app puts its first element on the page
  await page.addInitScript(() => {
    const w = window as unknown as { __first?: string | null }
    new MutationObserver((_, observer) => {
      if (!document.getElementById('root')?.firstElementChild) return
      w.__first = document.documentElement.getAttribute('data-text-size')
      observer.disconnect()
    }).observe(document, { childList: true, subtree: true })
  })
  await page.goto('/login')
  await expect(page.locator('.cl-login-box h2')).toBeVisible()
  expect(await page.evaluate(() => (window as unknown as { __first?: string }).__first)).toBe('xlarge')

  await store(page, '150%')
  await page.reload()
  await expect(page.locator('.cl-login-box h2')).toBeVisible()
  await expect(page.locator('html')).toHaveAttribute('data-text-size', 'normal')
})

for (const { size, label } of STEPS) {
  test(`${label}: every main page is whole at 390, 1280, 1920 and 5120 px`, async ({ page, asAdmin, newUser, signIn }) => {
    test.setTimeout(120_000)
    await store(page, size)
    const problems: string[] = []
    const check = async (what: string) => {
      for (const [width, height] of WINDOWS) {
        await page.setViewportSize({ width, height })
        await settled(page)
        for (const p of await audit(page)) problems.push(`${what} at ${width} px: ${p}`)
      }
    }

    await page.goto('/login')
    await expect(page.locator('.cl-login-box h2')).toBeVisible()
    await check('sign-in')

    const user = await newUser()
    const { api } = await signIn(user, '/')
    const account = await createAccount(api)
    const food = (await api.ok<{ id: number; name: string; parentCategoryId: number | null }[]>('GET', '/categories')).find((c) => c.name === 'Lebensmittel')!
    await seedTransactions(user.userId, account.id, [
      { description: 'Wocheneinkauf im Supermarkt am Rathausplatz', amount: 1234.56, type: 'Expense', categoryId: food.id },
      { description: 'Gehalt', amount: 3250, type: 'Income', daysAgo: 2 },
      { description: 'Ohne Kategorie', amount: 9.9, type: 'Expense', daysAgo: 3 },
    ])
    const now = new Date()
    await api.ok('PUT', '/budgets', { categoryId: food.id, plannedAmount: 400, month: now.getMonth() + 1, year: now.getFullYear() })
    for (const path of ['/', '/transactions', '/budget', '/categories', '/profile?tab=appearance', '/categories?dialog=new']) {
      await page.goto(path)
      await expect(page.locator('main .cl-page-title').first()).toBeVisible()
      if (path.includes('dialog=')) await expect(page.getByRole('dialog').first()).toBeVisible()
      await check(path)
    }

    await asAdmin('/admin?tab=general')
    await expect(page.locator('main .cl-page-title').first()).toBeVisible()
    await check('administration')
    expect(problems, `the pages at the text size "${label}"`).toEqual([])
  })
}

for (const { size, label } of STEPS) {
  test(`${label}: on a phone every button of the dialogs stays inside its dialog`, async ({ page, asAdmin, newUser, signIn }) => {
    test.setTimeout(90_000)
    await page.setViewportSize({ width: 390, height: 844 })
    await store(page, size)
    const problems: string[] = []
    const check = async (path: string) => {
      await page.goto(path)
      await expect(page.getByRole('dialog').first()).toBeVisible()
      await settled(page)
      for (const p of await audit(page, 'dialog')) problems.push(`${path}: ${p}`)
    }
    const user = await newUser()
    const { api } = await signIn(user, '/')
    const account = await createAccount(api)
    await seedTransactions(user.userId, account.id, [{ description: 'Streaming', amount: 17.99, type: 'Expense' }])
    const booked = await api.ok<{ id: number }[]>('GET', '/transactions')
    await check(`/transactions?dialog=recurring&for=${booked[0].id}`)
    for (const path of ['/goals?dialog=new', '/debts?dialog=new', '/budget?dialog=new']) await check(path)
    await asAdmin('/admin?tab=users&dialog=create')
    await check('/admin?tab=users&dialog=create')
    expect(problems, `the dialogs at the text size "${label}"`).toEqual([])
  })
}
