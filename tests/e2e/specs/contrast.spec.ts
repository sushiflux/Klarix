// Contrast (WCAG 2.2) read from the live CSS in every theme and every design: light and dark, each in "Klassisch" and "Leicht".
// 4.5:1 for body text, 3:1 for large text and meaningful UI parts. Three layers: the token pairs of the design system, real elements against the
// background really behind them, and a sweep over every visible text of the main screens.
import { createAccount } from '../support/api.ts'
import { seedTransactions } from '../support/db.ts'
import { measureElements, measureTokenPairs, sweepText, type ElementCheck, type Measured, type TokenPair } from '../support/contrast.ts'
import { expect, test } from '../support/test.ts'

const THEMES = ['light', 'dark'] as const
const DESIGNS = ['klassisch', 'leicht'] as const

const TEXT = 4.5
const UI = 3

/** Pairs that exist in both designs (a token has the same name but another value in every theme and design). */
const COMMON: TokenPair[] = [
  { name: 'text on page', fg: '--c-text', bg: '--c-bg', min: TEXT },
  { name: 'text on card', fg: '--c-text', bg: '--c-surface', min: TEXT },
  { name: 'text on inset', fg: '--c-text', bg: '--c-surface-2', min: TEXT },
  { name: 'heading on card', fg: '--c-heading', bg: '--c-surface', min: TEXT },
  { name: 'secondary text on card', fg: '--c-text-2', bg: '--c-surface', min: TEXT },
  { name: 'secondary text on inset', fg: '--c-text-2', bg: '--c-surface-2', min: TEXT },
  { name: 'muted text on page', fg: '--c-text-3', bg: '--c-bg', min: TEXT },
  { name: 'muted text on card', fg: '--c-text-3', bg: '--c-surface', min: TEXT },
  { name: 'muted text on inset', fg: '--c-text-3', bg: '--c-surface-2', min: TEXT },
  { name: 'icon colour on card (UI)', fg: '--c-text-4', bg: '--c-surface', min: UI },
  { name: 'link / primary text on card', fg: '--c-primary-text', bg: '--c-surface', min: TEXT },
  { name: 'link / primary text on page', fg: '--c-primary-text', bg: '--c-bg', min: TEXT },
  { name: 'primary button: text on fill', fg: '--c-on-primary', bg: '--c-primary', min: TEXT },
  { name: 'primary button hover: text on fill', fg: '--c-on-primary', bg: '--c-primary-d', min: TEXT },
  { name: 'delete button: text on fill', fg: '--c-on-accent', bg: '--c-danger', min: TEXT },
  { name: 'delete fill vs card (UI)', fg: '--c-danger', bg: '--c-surface', min: UI },
  { name: 'income on card', fg: '--c-income', bg: '--c-surface', min: TEXT },
  { name: 'income on income tint', fg: '--c-income', bg: '--c-income-bg', min: TEXT },
  { name: 'expense on card', fg: '--c-expense', bg: '--c-surface', min: TEXT },
  { name: 'expense on expense tint', fg: '--c-expense', bg: '--c-expense-bg', min: TEXT },
  { name: 'body text on the error tint (error notice)', fg: '--c-text', bg: '--c-expense-bg', min: TEXT },
  { name: 'warning on warning tint', fg: '--c-warning', bg: '--c-warning-bg', min: TEXT },
  { name: 'info on info tint', fg: '--c-info', bg: '--c-info-bg', min: TEXT },
  { name: 'input / segment border vs card (UI)', fg: '--c-border-strong', bg: '--c-surface', min: UI },
  { name: 'input border vs page (UI)', fg: '--c-border-strong', bg: '--c-bg', min: UI },
  { name: 'input border vs inset (UI)', fg: '--c-border-strong', bg: '--c-surface-2', min: UI },
  { name: 'focus ring vs card (UI)', fg: '--c-focus', bg: '--c-surface', min: UI },
  { name: 'focus ring vs page (UI)', fg: '--c-focus', bg: '--c-bg', min: UI },
  { name: 'accent line / fill vs card (UI)', fg: '--c-primary', bg: '--c-surface', min: UI },
  { name: 'accent line vs page (UI)', fg: '--c-primary', bg: '--c-bg', min: UI },
  { name: 'toggle on vs card (UI)', fg: '--c-toggle-on', bg: '--c-surface', min: UI },
  { name: 'toggle off vs card (UI)', fg: '--c-toggle-off', bg: '--c-surface', min: UI },
  { name: 'toggle knob vs track on (UI)', fg: '--c-knob', bg: '--c-toggle-on', min: UI },
  { name: 'toggle knob vs track off (UI)', fg: '--c-knob', bg: '--c-toggle-off', min: UI },
  { name: 'sidebar text', fg: '--c-sidebar-text', bg: '--c-sidebar-bg', min: TEXT },
  { name: 'sidebar hover / active text', fg: '--c-sidebar-text-h', bg: '--c-sidebar-bg', min: TEXT },
  { name: 'sidebar group label', fg: '--c-sidebar-section', bg: '--c-sidebar-bg', min: TEXT },
  { name: 'sidebar logo name', fg: '--c-sidebar-name', bg: '--c-sidebar-bg', min: TEXT },
  { name: 'sidebar icons (UI)', fg: '--c-sidebar-icon', bg: '--c-sidebar-bg', min: UI },
  { name: 'sidebar accent line (UI)', fg: '--c-sidebar-accent', bg: '--c-sidebar-bg', min: UI },
  { name: 'top bar text', fg: '--c-text', bg: '--c-topbar-bg', min: TEXT },
  { name: 'top bar muted text', fg: '--c-text-3', bg: '--c-topbar-bg', min: TEXT },
  { name: 'heart in the credit line on the sidebar (UI)', fg: '--c-heart', bg: '--c-sidebar-bg', min: UI },
  { name: 'login brand: text on panel', fg: '--c-brand-text', bg: '--c-brand-bg', min: TEXT },
  { name: 'login brand: secondary text on panel', fg: '--c-brand-text-2', bg: '--c-brand-bg', min: TEXT },
  { name: 'login brand: icon on panel (UI)', fg: '--c-brand-icon', bg: '--c-brand-bg', min: UI },
  { name: 'login brand: heart on panel (UI)', fg: '--c-brand-heart', bg: '--c-brand-bg-2', min: UI },
  { name: 'channel badge dev', fg: '--c-ch-dev-fg', bg: '--c-ch-dev-bg', min: TEXT },
  { name: 'channel badge nightly', fg: '--c-ch-nightly-fg', bg: '--c-ch-nightly-bg', min: TEXT },
  { name: 'channel badge beta', fg: '--c-ch-beta-fg', bg: '--c-ch-beta-bg', min: TEXT },
]

const KLASSISCH_ONLY: TokenPair[] = [
  { name: 'create button: text on fill', fg: '--c-on-accent', bg: '--c-create', min: TEXT },
]

const LEICHT_ONLY: TokenPair[] = [
  { name: 'text on input / neutral button', fg: '--c-text', bg: '--c-input-bg', min: TEXT },
  { name: 'inactive segment text on the bar', fg: '--c-text-3', bg: '--c-input-bg', min: TEXT },
  { name: 'input border vs input fill (UI)', fg: '--c-border-strong', bg: '--c-input-bg', min: UI },
  { name: 'focus ring vs input (UI)', fg: '--c-focus', bg: '--c-input-bg', min: UI },
  { name: 'selected segment text on its tint', fg: '--c-accent-text', bg: '--c-primary-l@--c-input-bg', min: TEXT },
  { name: 'create button: text on fill', fg: '--c-create-fg', bg: '--c-create', min: TEXT },
  { name: 'create button hover: text on fill', fg: '--c-create-fg', bg: '--c-create-d', min: TEXT },
  { name: 'create button frame vs card (UI)', fg: '--c-create-bd', bg: '--c-surface', min: UI },
  { name: 'avatar initials', fg: '--c-avatar-fg', bg: '--c-avatar-bg', min: TEXT },
  { name: 'primary text on a selected row tint', fg: '--c-primary-text', bg: '--c-primary-l@--c-surface', min: TEXT },
  { name: 'accent line vs segment tint (UI)', fg: '--c-primary', bg: '--c-primary-l@--c-input-bg', min: UI },
]

/** Real elements of the sign-in page (no session needed). */
const LOGIN_ELEMENTS: ElementCheck[] = [
  { name: 'sign-in title', selector: '.cl-login-box h2', min: TEXT, kind: 'text' },
  { name: 'sign-in description', selector: '.cl-login-desc', min: TEXT, kind: 'text' },
  { name: 'field label', selector: '.cl-login-box label', min: TEXT, kind: 'text' },
  { name: 'field text', selector: '.cl-login-box .cl-field-control', min: TEXT, kind: 'text' },
  { name: 'field border', selector: '.cl-login-box .cl-field-control', min: UI, kind: 'border' },
  { name: 'primary button text', selector: '.cl-login-box .cl-submit', min: TEXT, kind: 'text' },
]

/** Real elements of "Mein Konto" (signed in). */
const PROFILE_ELEMENTS: ElementCheck[] = [
  { name: 'page title', selector: '.cl-page-title', min: TEXT, kind: 'text' },
  { name: 'page subtitle', selector: '.cl-page-sub', min: TEXT, kind: 'text' },
  { name: 'card heading', selector: '.cl-card-header', min: TEXT, kind: 'text' },
  { name: 'card text', selector: '.cl-card-text', min: TEXT, kind: 'text' },
  { name: 'field label', selector: '.cl-card label', min: TEXT, kind: 'text' },
  { name: 'field text', selector: '.cl-card .cl-field-control:not(:disabled)', min: TEXT, kind: 'text' },
  { name: 'field border', selector: '.cl-card .cl-field-control:not(:disabled)', min: UI, kind: 'border' },
  { name: 'primary button text', selector: '.cl-card .cl-btn-primary', min: TEXT, kind: 'text' },
  { name: 'segment text (not selected)', selector: '[role="radio"][aria-checked="false"]', min: TEXT, kind: 'text' },
  { name: 'segment text (selected)', selector: '[role="radio"][aria-checked="true"]', min: TEXT, kind: 'text' },
  { name: 'sidebar entry', selector: '.cl-sidebar .cl-nav-item:not(.active)', min: TEXT, kind: 'text' },
  { name: 'sidebar entry (current page)', selector: '.cl-sidebar .cl-nav-item.active', min: TEXT, kind: 'text' },
  { name: 'user name in the top bar', selector: '.cl-usergroup-display', min: TEXT, kind: 'text' },
]

function report(title: string, rows: Measured[]) {
  return rows.filter((r) => r.ratio < r.min).map((r) => `${title}: ${r.name}: ${r.ratio}:1 < ${r.min}:1 (${r.detail})`)
}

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

      test('token pairs of the design system', async ({ page }, testInfo) => {
        await page.goto('/login')
        await expect(page.locator('html')).toHaveAttribute('data-theme', theme)
        await expect(page.locator('html')).toHaveAttribute('data-design', design)
        const rows = await measureTokenPairs(page, [...COMMON, ...(design === 'leicht' ? LEICHT_ONLY : KLASSISCH_ONLY)])
        await testInfo.attach(`token-pairs-${theme}-${design}.json`, { body: JSON.stringify(rows, null, 1), contentType: 'application/json' })
        expect(report('token', rows), `contrast of the token pairs in ${theme} / ${design}`).toEqual([])
      })

      test('real elements of the sign-in page', async ({ page }) => {
        await page.goto('/login')
        await expect(page.getByRole('heading', { name: 'Willkommen bei Klarix' }).or(page.getByRole('heading', { name: 'Willkommen zurück' }))).toBeVisible()
        const rows = await measureElements(page, LOGIN_ELEMENTS)
        expect(report('element', rows), `contrast of the sign-in page in ${theme} / ${design}`).toEqual([])
        const sweep = await sweepText(page)
        expect(sweep.checked).toBeGreaterThan(5)
        expect(sweep.offenders, `text below the required contrast on the sign-in page in ${theme} / ${design}`).toEqual([])
      })

      test('real elements of my account and a sweep over the main screens', async ({ page, asNewUser, api }) => {
        const { user } = await asNewUser({ path: '/' })
        const account = await createAccount(api)
        await seedTransactions(user.userId, account.id, [
          { description: 'Kontrast Ausgabe', amount: 12.34, type: 'Expense' },
          { description: 'Kontrast Einnahme', amount: 99, type: 'Income' },
        ])
        await api.ok('POST', '/goals', { name: 'Kontrast Ziel', targetAmount: 500, currentAmount: 125, deadline: null, color: '#6366f1', icon: 'savings', notes: '' })
        await api.ok('POST', '/debts', {
          name: 'Kontrast Kredit', originalAmount: 5000, remainingAmount: 4000, interestRate: 3.5, introInterestRate: null, introMonths: null,
          monthlyPayment: 150, startDate: '2026-01-01', notes: '', color: '#6366f1', lenderId: null,
        })

        await page.goto('/profile')
        await expect(page.getByRole('heading', { name: 'Mein Konto', level: 1 })).toBeVisible()
        await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
        const rows = await measureElements(page, PROFILE_ELEMENTS)
        expect(report('element', rows), `contrast of my account in ${theme} / ${design}`).toEqual([])

        const problems: string[] = []
        for (const path of ['/', '/profile', '/accounts', '/transactions', '/budget', '/goals', '/debts', '/categories', '/about']) {
          await page.goto(path)
          await expect(page.locator('main .cl-page-title').first()).toBeVisible()
          await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
          const sweep = await sweepText(page)
          for (const o of sweep.offenders) problems.push(`${path}: "${o.text}" ${o.selector} ${o.ratio}:1 < ${o.min}:1 (${o.fg} on ${o.bg})`)
        }
        expect(problems, `text below the required contrast in ${theme} / ${design}`).toEqual([])
      })
    })
  }
}
