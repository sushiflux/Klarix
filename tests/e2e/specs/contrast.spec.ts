// Contrast (WCAG 2.2) read from the live CSS in every theme and every design: light and dark, each in "Klassisch" and "Leicht".
// 4.5:1 for body text, 3:1 for large text and meaningful UI parts. Three layers: the token pairs of the design system, real elements against the
// background really behind them, and a sweep over every visible text of the main screens.
import { createAccount } from '../support/api.ts'
import { seedTransactions } from '../support/db.ts'
import { measureOnGlass, type GlassCheck } from '../support/glass.ts'
import { fontsLoaded } from '../support/layout.ts'
import { measureElements, measureTokenPairs, sweepText, type ElementCheck, type Measured, type TokenPair } from '../support/contrast.ts'
import { expect, test } from '../support/test.ts'

const THEMES = ['light', 'dark'] as const
const DESIGNS = ['klassisch', 'leicht'] as const

const TEXT = 4.5
const UI = 3

/** The section icons of the sidebar: on the sidebar itself and on the hover / active fill of its rows. */
const NAV_SECTIONS = ['dashboard', 'accounts', 'transactions', 'budget', 'goals', 'debts', 'categories', 'anomalies'] as const
const NAV_ICON_PAIRS: TokenPair[] = NAV_SECTIONS.flatMap((section) => ['--c-sidebar-bg', '--c-sidebar-hover@--c-sidebar-bg', '--c-sidebar-active@--c-sidebar-bg']
  .map((bg) => ({ name: `sidebar icon ${section} on ${bg} (UI)`, fg: `--c-nav-${section}`, bg, min: UI })))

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
  { name: 'delete button: text on fill', fg: '--c-on-danger', bg: '--c-danger', min: TEXT },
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
  ...NAV_ICON_PAIRS,
  { name: 'sidebar accent line (UI)', fg: '--c-sidebar-accent', bg: '--c-sidebar-bg', min: UI },
  { name: 'top bar text', fg: '--c-text', bg: '--c-topbar-bg', min: TEXT },
  { name: 'top bar muted text', fg: '--c-text-3', bg: '--c-topbar-bg', min: TEXT },
  { name: 'heart in the credit line on the sidebar (UI)', fg: '--c-heart', bg: '--c-sidebar-bg', min: UI },
  // The small tinted buttons of a transaction row ("recurring?", repeat, menu, dismiss); their fills are opaque, so the row behind does not matter
  { name: 'tinted row button: text', fg: '--c-primary-text', bg: '--c-act-primary', min: TEXT },
  { name: 'tinted row button hover: text', fg: '--c-primary-text', bg: '--c-act-primary-h', min: TEXT },
  { name: 'red row button: icon (UI)', fg: '--c-danger-text', bg: '--c-act-danger', min: UI },
  { name: 'red row button hover: icon (UI)', fg: '--c-danger-text', bg: '--c-act-danger-h', min: UI },
  { name: 'tinted button (calendar): text on card', fg: '--c-primary-text', bg: '--c-primary-l@--c-surface', min: TEXT },
  { name: 'tinted button (calendar) hover: text on card', fg: '--c-primary-text', bg: '--c-primary-hover@--c-surface', min: TEXT },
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

/** Real elements of "Einstellungen" (signed in): what every tab shares, plus what only some tabs show. */
const SETTINGS_COMMON: ElementCheck[] = [
  { name: 'page title', selector: '.cl-page-title', min: TEXT, kind: 'text' },
  { name: 'page subtitle', selector: '.cl-page-sub', min: TEXT, kind: 'text' },
  { name: 'section heading', selector: '.cl-set-h', min: TEXT, kind: 'text' },
  { name: 'section heading icon (UI)', selector: '.cl-set-h svg', min: UI, kind: 'text' },
  { name: 'row label', selector: '.cl-set-row-t', min: TEXT, kind: 'text' },
  { name: 'row explanation', selector: '.cl-set-row-d', min: TEXT, kind: 'text' },
  { name: 'segment text (not selected)', selector: '[role="radio"][aria-checked="false"]', min: TEXT, kind: 'text' },
  { name: 'segment text (selected)', selector: '[role="radio"][aria-checked="true"]', min: TEXT, kind: 'text' },
  { name: 'sidebar entry', selector: '.cl-sidebar .cl-nav-item:not(.active)', min: TEXT, kind: 'text' },
  { name: 'user name in the top bar', selector: '.cl-usergroup-display', min: TEXT, kind: 'text' },
  { name: 'sign-out button at rest, icon (UI)', selector: '.cl-usergroup-logout', min: UI, kind: 'text' },
  { name: 'light/dark row in the sidebar, icon (UI)', selector: '.cl-sidebar .cl-nav-item--action .cl-nav-icon', min: UI, kind: 'text' },
  { name: 'light/dark row in the sidebar, label', selector: '.cl-sidebar .cl-nav-item--action .cl-nav-label', min: TEXT, kind: 'text' },
]
const FIELDS: ElementCheck[] = [
  { name: 'field text', selector: '.cl-set-panel .cl-field-control:not(:disabled)', min: TEXT, kind: 'text' },
  { name: 'field border', selector: '.cl-set-panel .cl-field-control:not(:disabled)', min: UI, kind: 'border' },
]
const SETTINGS_TABS: { tab: string; extra: ElementCheck[] }[] = [
  { tab: 'profile', extra: [...FIELDS, { name: 'primary button text', selector: '.cl-set-panel .cl-btn-primary', min: TEXT, kind: 'text' }] },
  { tab: 'appearance', extra: [
    { name: 'primary button text', selector: '.cl-set-panel .cl-btn-primary', min: TEXT, kind: 'text' },
    { name: 'footer note', selector: '.cl-set-foot-note', min: TEXT, kind: 'text' },
    { name: 'section note', selector: '.cl-set-note', min: TEXT, kind: 'text' },
    { name: 'icon style tile text', selector: '.cl-icon-pack-tile-label', min: TEXT, kind: 'text' },
  ] },
  { tab: 'security', extra: [
    ...FIELDS,
    { name: 'primary button text', selector: '.cl-set-panel .cl-btn-primary', min: TEXT, kind: 'text' },
    { name: 'create button text', selector: '.cl-set-panel .cl-add-accent', min: TEXT, kind: 'text' },
    { name: 'status chip', selector: '.cl-set-chip', min: TEXT, kind: 'text' },
  ] },
  { tab: 'help', extra: [
    { name: 'neutral button text', selector: '.cl-set-panel .cl-btn-ghost', min: TEXT, kind: 'text' },
    { name: 'neutral button border (UI)', selector: '.cl-set-panel .cl-btn-ghost', min: UI, kind: 'border' },
    { name: 'credit line', selector: '.cl-set-credit .cl-credit', min: TEXT, kind: 'text' },
  ] },
]

/** The settings page has no entry of its own in the sidebar any more, so the current-page entry is measured on a page that has one. */
const CURRENT_ENTRY: ElementCheck[] = [
  { name: 'sidebar entry (current page)', selector: '.cl-sidebar .cl-nav-item.active', min: TEXT, kind: 'text' },
  { name: 'sidebar entry', selector: '.cl-sidebar .cl-nav-item:not(.active)', min: TEXT, kind: 'text' },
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

        // every tab of the settings page, with the elements that only that tab shows
        for (const { tab, extra } of SETTINGS_TABS) {
          await page.goto(`/profile?tab=${tab}`)
          await expect(page.getByRole('heading', { name: 'Einstellungen', level: 1 })).toBeVisible()
          // The tabs load their data (passkeys, two-factor state, ...) after the heading is there: wait for every element that is measured below
          for (const check of [...SETTINGS_COMMON, ...extra]) {
            await expect(page.locator(check.selector).filter({ visible: true }).first(), `${check.name} on the settings tab ${tab}`).toBeVisible()
          }
          await fontsLoaded(page)
          await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
          const rows = await measureElements(page, [...SETTINGS_COMMON, ...extra])
          expect(report('element', rows), `contrast of the settings tab ${tab} in ${theme} / ${design}`).toEqual([])
        }

        await page.goto('/accounts')
        await expect(page.getByRole('heading', { name: 'Konten', level: 1 })).toBeVisible()
        await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
        expect(report('element', await measureElements(page, CURRENT_ENTRY)), `contrast of the sidebar in ${theme} / ${design}`).toEqual([])

        const problems: string[] = []
        for (const path of ['/', '/profile', '/profile?tab=appearance', '/profile?tab=security', '/profile?tab=help&licenses=1', '/accounts', '/transactions', '/budget', '/goals', '/debts', '/categories']) {
          await page.goto(path)
          await expect(page.locator('main .cl-page-title').first()).toBeVisible()
          await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
          const sweep = await sweepText(page)
          for (const o of sweep.offenders) problems.push(`${path}: "${o.text}" ${o.selector} ${o.ratio}:1 < ${o.min}:1 (${o.fg} on ${o.bg})`)
        }
        expect(problems, `text below the required contrast in ${theme} / ${design}`).toEqual([])
      })

      test('transactions: calendar button and the tinted row buttons on a normal, selected, hovered and expanded row', async ({ page, asNewUser, api }) => {
        const { user } = await asNewUser({ path: '/' })
        const account = await createAccount(api)
        await seedTransactions(user.userId, account.id, ['Musikdienst', 'Bäckerei', 'Kiosk'].map((description, i) => ({ description, amount: 9.99, type: 'Expense' as const, daysAgo: i })))
        await page.route('**/api/recurring-transactions/suggestions', (route) => route.fulfill({ json: [{
          pattern: 'musikdienst', description: 'Musikdienst', amount: 9.99, type: 'Expense', categoryId: null, categoryName: null, categoryColor: null,
          accountId: account.id, occurrences: 4, suggestedDayOfMonth: 5, lastDate: '2026-01-05',
        }] }))
        await page.goto('/transactions')
        const row = page.locator('tr.cl-row-clickable', { hasText: 'Musikdienst' })
        await expect(row.locator('.cl-tx-act--danger')).toBeVisible()
        await fontsLoaded(page)

        const checks: ElementCheck[] = [
          { name: 'calendar button text', selector: '.cl-cal-fold', min: TEXT, kind: 'text' },
          { name: 'calendar button outline (UI)', selector: '.cl-cal-fold', min: UI, kind: 'border' },
          { name: '"recurring?" text', selector: '.cl-recurring-suggest-badge', min: TEXT, kind: 'text' },
          { name: 'more icon in the row with the suggestion (UI)', selector: 'tr:has(.cl-tx-act--danger) .cl-tx-act--primary', min: UI, kind: 'text' },
          { name: 'dismiss icon (UI)', selector: '.cl-tx-act--danger', min: UI, kind: 'text' },
        ]
        const measure = async (state: string) => {
          await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
          expect(report(state, await measureElements(page, checks)), `contrast of the row buttons, ${state}, in ${theme} / ${design}`).toEqual([])
        }
        await measure('row at rest')
        // One form for all buttons of the group: same height, none framed
        const forms = await row.locator('.cl-tx-actions button').evaluateAll((els) => els.map((el) => {
          const cs = getComputedStyle(el)
          return `${Math.round(el.getBoundingClientRect().height)} ${cs.borderTopWidth} ${cs.borderRadius}`
        }))
        expect(new Set(forms).size, forms.join(' | ')).toBe(1)
        await row.locator('.cl-tx-c-date').hover()
        await measure('row hovered')
        await row.locator('.cl-tx-c-date').click()
        await expect(page.locator('.cl-tx-detail-row')).toBeVisible()
        await measure('row expanded')
        await row.locator('.cl-tx-c-date').click()
        await row.getByRole('checkbox').check()
        await measure('row selected')
        await row.locator('.cl-tx-act--danger').hover()
        await measure('dismiss button hovered on a selected row')

        // The button of an open menu is filled, so it is clear which row the menu belongs to
        const more = row.locator('button[aria-haspopup="menu"]')
        await more.click()
        await expect(more).toHaveAttribute('aria-expanded', 'true')
        await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
        expect(report('open menu', await measureElements(page, [{ name: 'icon of the open menu button (UI)', selector: 'button[aria-haspopup="menu"][aria-expanded="true"]', min: UI, kind: 'text' }]))).toEqual([])
      })

      // The administration has its own pages and style sheet (user list, activity log, settings); every tab is swept like the main screens.
      test('administration: a sweep over every tab (users, activity log, settings)', async ({ page, asAdmin }) => {
        await asAdmin('/admin')
        const problems: string[] = []
        for (const tab of ['general', 'security', 'system', 'server', 'users', 'log']) {
          await page.goto(`/admin?tab=${tab}`)
          await expect(page.locator('main .cl-page-title').first()).toBeVisible()
          await expect(page.getByRole('radiogroup', { name: 'Bereiche der App-Administration' }).getByRole('radio', { checked: true })).toBeVisible()
          // wait for the tab's data: no spinner left
          await expect(page.locator('main .cl-spinner')).toHaveCount(0)
          await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
          const sweep = await sweepText(page)
          expect(sweep.checked, `texts measured on /admin?tab=${tab}`).toBeGreaterThan(5)
          for (const o of sweep.offenders) problems.push(`/admin?tab=${tab}: "${o.text}" ${o.selector} ${o.ratio}:1 < ${o.min}:1 (${o.fg} on ${o.bg})`)
        }
        expect(problems, `administration text below the required contrast in ${theme} / ${design}`).toEqual([])
      })
    })
  }
}

// The sign-in page is a fixed dark brand surface with a frosted glass card in both themes and both designs; contrast there is measured
// against the real composite (see support/glass.ts). The three widths put the card over different parts of the gradient and the glows.
const GLASS_STATES = [
  { name: 'empty fields', fill: false },
  { name: 'filled fields', fill: true },
] as const

for (const theme of THEMES) {
  for (const design of DESIGNS) {
    test.describe(`glass ${theme} / ${design}`, () => {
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

      for (const [width, height] of [[1470, 900], [360, 740], [1920, 1080]] as const) {
        test(`sign-in on the glass at ${width} px: text, buttons, fields, borders and focus against the real composite`, async ({ page }, testInfo) => {
          await page.setViewportSize({ width, height })
          await page.goto('/login')
          await expect(page.locator('.cl-login-box h2')).toBeVisible()
          await page.waitForFunction(() => [...document.images].every((i) => i.complete && i.naturalWidth > 0))

          const rows: Measured[] = []
          const add = async (state: string, checks: GlassCheck[]) => {
            for (const r of await measureOnGlass(page, checks)) rows.push({ ...r, name: `${state}: ${r.name}` })
          }
          const common: GlassCheck[] = [
            { name: 'claim', selector: '.cl-login-claim', min: TEXT, kind: 'text' },
            { name: 'version', selector: '.cl-login-footer .cl-version-text', min: TEXT, kind: 'text' },
            { name: 'card title', selector: '.cl-login-box h2', min: TEXT, kind: 'text' },
            { name: 'description', selector: '.cl-login-desc', min: TEXT, kind: 'text' },
            { name: 'field label', selector: '.cl-login-box label', min: TEXT, kind: 'text' },
            { name: 'field border', selector: '.cl-login-box .cl-field-control', min: UI, kind: 'border' },
            { name: 'passkey button text', selector: '.cl-login-secondary', min: TEXT, kind: 'text' },
            { name: 'passkey button border', selector: '.cl-login-secondary', min: UI, kind: 'border' },
            { name: 'language switch frame', selector: '.cl-login-lang .cl-seg', min: UI, kind: 'border' },
            { name: 'language switch text (not selected)', selector: '.cl-login-lang [role="radio"][aria-checked="false"]', min: TEXT, kind: 'text' },
            { name: 'language switch text (selected)', selector: '.cl-login-lang [role="radio"][aria-checked="true"]', min: TEXT, kind: 'text' },
          ]
          const submit: GlassCheck[] = [
            { name: 'sign-in button text', selector: '.cl-submit', min: TEXT, kind: 'text' },
            { name: 'sign-in button border', selector: '.cl-submit', min: UI, kind: 'border' },
            { name: 'sign-in button fill vs glass (information: the frame is what marks the edge)', selector: '.cl-submit', min: 1, kind: 'fill' },
          ]
          for (const state of GLASS_STATES) {
            if (state.fill) {
              await page.getByRole('textbox').first().fill('some.user')
              await page.locator('input[type=password]').first().fill('a-long-password-1')
              await expect(page.locator('.cl-submit')).toBeEnabled()
              await add(state.name, [{ name: 'field text', selector: '.cl-login-box .cl-field-control', min: TEXT, kind: 'text' }])
              await page.getByRole('textbox').first().focus()
              await add(state.name, [{ name: 'focus ring of the focused field', selector: '.cl-login-box .cl-field-control:focus', min: UI, kind: 'border' }])
              await page.locator('body').click({ position: { x: 2, y: 2 } })
            } else {
              await expect(page.locator('.cl-submit')).toBeDisabled()
            }
            await add(state.name, [...common, ...submit])
          }
          console.log(`glass ${theme}/${design} ${width}px\n` + rows.map((r) => `  ${r.ratio.toFixed(2).padStart(6)} (min ${r.min})  ${r.name}${r.ratio < r.min ? "  <= " + r.detail : ""}`).join('\n'))
          await testInfo.attach(`glass-${theme}-${design}-${width}.json`, { body: JSON.stringify(rows, null, 1), contentType: 'application/json' })
          expect(report('glass', rows), `contrast on the sign-in glass in ${theme} / ${design} at ${width} px`).toEqual([])
        })
      }
    })
  }
}
