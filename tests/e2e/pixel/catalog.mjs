// State catalogue of the pixel harness: every route of App.tsx, every ?dialog= state and the interaction, breakpoint, motion and
// dev-build states. capture.mjs walks it; compare.mjs only needs the ids. All data comes from the frozen mock (mock/), all of it invented.
//
// A state:
//   id        unique, stable (it is the folder name of its images)
//   kind      'page' | 'dialog' | 'interaction' | 'sweep' | 'motion' | 'dev'
//   tags      free tags for --grep (route:/x, block:x, kind:x, bp:x)
//   url       path and query, opened with one fresh page.goto
//   guest     no stored session (sign-in and forced screens without user)
//   user      overrides of the stored user (role, mustChangePassword, mustSetup2FA, showCountdown)
//   mock      options of mock/demo-data.mjs (setupRequired, update, tan, announcement, twofa, passkeys) and mock/extensions.mjs
//   storage   extra localStorage entries (key without the "klarix_" prefix), session: same for sessionStorage
//   helper    live-helper seen state ({ intro, screens }); default: everything seen
//   act       async (page, h) => {} after the page is ready (h: helpers of capture.mjs)
//   capture   'frame' (signed-in page: grow the window to the content) | 'full' (document full page) | 'viewport' (fixed window)
//   combos    list of combo ids; default: the 16 of the matrix
//   clock     'fixed' (default: Date frozen, timers run) | 'install' (timers frozen too; for states whose look depends on a timer)
//   styles    false to leave a state out of the computed-style channel (default: pages and dialogs are in it)
//   pending   true when a request is meant to stay open (loading states)
//   keepPageLoading  true when the router's loading fallback (a page chunk that never arrives) is the state itself; the capture then does not wait for it to vanish
//   media     emulated media features that Playwright has no option for, e.g. [{ name: 'prefers-reduced-transparency', value: 'reduce' }]

export const NOW = '2026-11-26T10:00:00'

export const THEMES = ['light', 'dark']
export const DESIGNS = ['klassisch', 'leicht']
export const LANGS = ['de', 'en']
export const WIDTHS = { 1280: { width: 1280, height: 900 }, 360: { width: 360, height: 740 } }

export const comboId = (theme, design, lang, width) => `${theme}-${design}-${lang}-${width}`
export function parseCombo(id) {
  const [theme, design, lang, w] = id.split('-')
  const width = Number(w)
  const size = WIDTHS[width] ?? { width, height: 900 }
  return { id, theme, design, lang, width: size.width, height: size.height }
}
export const ALL_COMBOS = THEMES.flatMap((t) => DESIGNS.flatMap((d) => LANGS.flatMap((l) => Object.keys(WIDTHS).map((w) => comboId(t, d, l, w)))))
const DESKTOP_DE_4 = THEMES.flatMap((t) => DESIGNS.map((d) => comboId(t, d, 'de', 1280)))
const DESKTOP_8 = THEMES.flatMap((t) => DESIGNS.flatMap((d) => LANGS.map((l) => comboId(t, d, l, 1280))))
const NARROW_8 = THEMES.flatMap((t) => DESIGNS.flatMap((d) => LANGS.map((l) => comboId(t, d, l, 360))))

const DIALOG = '.cl-modal, .cl-dialog'

// ── helpers for act() ─────────────────────────────────────────────────────────────────────────────────────────────────
const click = (sel, i = 0) => async (p, h) => { await h.click(p.locator(sel).nth(i)) }
const openFirst = (sel) => async (p, h) => { await h.click(p.locator(sel).first()); await h.visible(p, DIALOG) }
const rightClickRow = async (p, h) => { await h.click(p.locator('button[aria-haspopup="menu"]').nth(1)); await h.visible(p, '.cl-context-menu') }

const states = []
const add = (s) => states.push({ kind: 'page', tags: [], ...s, tags: [...(s.tags ?? []), `kind:${s.kind ?? 'page'}`] })

// ── Guest and auth screens ──────────────────────────────────────────────────────────────────────────────────────────────
const LOGIN = { guest: true, url: '/login', capture: 'full', tags: ['route:/login', 'auth'] }
add({ id: 'login', ...LOGIN })
add({ id: 'login-setup', ...LOGIN, mock: { setupRequired: true } })
add({ id: 'login-setup-invalid', ...LOGIN, kind: 'dialog', mock: { setupRequired: true },
  act: async (p, h) => {
    // live validation of the first-run form: values typed key by key, the messages are visible without a submit
    const inputs = p.locator('.cl-login-box input')
    await inputs.nth(0).pressSequentially('a')
    await inputs.nth(1).pressSequentially('kurz')
    await inputs.nth(2).pressSequentially('anders')
    await h.visible(p, '.cl-field--invalid')
  } })
add({ id: 'login-2fa', ...LOGIN, kind: 'dialog', mock: { login2fa: true },
  act: async (p, h) => {
    await p.locator('.cl-login-box input').nth(0).fill('mia')
    await p.locator('.cl-login-box input').nth(1).fill('pixel-passwort')
    await h.click(p.locator('.cl-login-box button[type="submit"]'))
    await h.visible(p, 'input[autocomplete="one-time-code"]')
  } })
add({ id: 'login-fail', ...LOGIN, kind: 'dialog', mock: { loginFail: true },
  act: async (p, h) => {
    await p.locator('.cl-login-box input').nth(0).fill('mia')
    await p.locator('.cl-login-box input').nth(1).fill('falsch-passwort')
    await h.click(p.locator('.cl-login-box button[type="submit"]'))
    await h.visible(p, '.cl-notice--error')
  } })
add({ id: 'login-fail-details', ...LOGIN, kind: 'dialog', mock: { loginFail: true }, tags: ['route:/login', 'block:notice'],
  act: async (p, h) => {
    await p.locator('.cl-login-box input').nth(0).fill('mia')
    await p.locator('.cl-login-box input').nth(1).fill('falsch-passwort')
    await h.click(p.locator('.cl-login-box button[type="submit"]'))
    await h.click(p.locator('.cl-notice-toggle'))
    await h.visible(p, '.cl-notice-details[data-open="true"]')
  } })
add({ id: 'login-session-notice', ...LOGIN, session: { session_notice: JSON.stringify({ code: 'auth.session_revoked', message: 'Deine Sitzung wurde beendet. Bitte melde dich neu an.' }) } })
// the glass sign-in page has its own path for "reduce transparency" (emulated through the DevTools protocol)
add({ id: 'login-reduced-transparency', ...LOGIN, combos: DESKTOP_8, media: [{ name: 'prefers-reduced-transparency', value: 'reduce' }] })
add({ id: 'change-password', url: '/change-password', capture: 'full', user: { mustChangePassword: true }, tags: ['route:/change-password', 'auth'] })
add({ id: 'setup-2fa', url: '/setup-2fa', capture: 'full', user: { mustSetup2FA: true }, tags: ['route:/setup-2fa', 'auth'] })
add({ id: 'countdown', url: '/countdown', capture: 'full', user: { showCountdown: true }, tags: ['route:/countdown'] })

// ── Signed-in pages ─────────────────────────────────────────────────────────────────────────────────────────────────────
const page = (id, url, extra = {}) => add({ id, url, capture: 'frame', tags: [`route:${url.split('?')[0]}`], ...extra })
page('dashboard', '/')
page('dashboard-empty', '/', { mock: { noAccount: true, empty: true } })
page('dashboard-range', '/?from=2026-09-01&to=2026-11-30')
page('dashboard-months12', '/?months=12')
page('accounts', '/accounts')
page('accounts-empty', '/accounts', { mock: { empty: true } })
page('transactions', '/transactions')
page('transactions-list', '/transactions?view=list')
page('transactions-detail', '/transactions?view=list&detail=107')
page('transactions-catedit', '/transactions?view=list&catedit=101')
page('transactions-filtered', '/transactions?view=list&type=Expense&months=11&cat=1')
page('transactions-selected', '/transactions?view=list', { session: { tx_selection: JSON.stringify([101, 103]) }, tags: ['route:/transactions', 'block:bulk'] })
page('transactions-pinned', '/transactions', { storage: { cal_pinned: 'true' } })
page('transactions-empty', '/transactions', { mock: { empty: true } })
page('budget', '/budget')
page('budget-empty', '/budget', { mock: { empty: true } })
page('anomalies', '/anomalies')
page('anomalies-empty', '/anomalies', { mock: { empty: true } })
page('goals', '/goals')
page('goals-empty', '/goals', { mock: { empty: true } })
page('debts', '/debts')
page('debts-empty', '/debts', { mock: { empty: true } })
page('categories', '/categories')
page('categories-parent', '/categories?parent=4')
page('categories-payment', '/categories?tab=payment-methods')
page('categories-lenders', '/categories?tab=lenders')
page('categories-empty', '/categories', { mock: { empty: true } })
page('settings-profile', '/profile?tab=profile')
page('settings-appearance', '/profile?tab=appearance')
page('settings-security', '/profile?tab=security')
page('settings-security-2fa', '/profile?tab=security', { mock: { twofa: true, passkeys: true } })
page('settings-help', '/profile?tab=help')
page('settings-help-licenses', '/profile?tab=help&licenses=1')
page('admin-general', '/admin?tab=general')
page('admin-security', '/admin?tab=security')
page('admin-system', '/admin?tab=system')
page('admin-server', '/admin?tab=server')
page('admin-users', '/admin?tab=users')
page('admin-log', '/admin?tab=log')
page('admin-log-filtered', '/admin?tab=log&category=Auth&action=LoginSuccess')
page('frame-rail', '/', { storage: { sidebar_collapsed: 'true' }, combos: DESKTOP_8, tags: ['route:/', 'block:frame'] })
page('frame-update', '/', { mock: { update: true }, tags: ['route:/', 'block:frame', 'block:update'] })
page('frame-announcement', '/', { mock: { announcement: true }, tags: ['route:/', 'block:frame'] })
page('status-404', '/gibt-es-nicht', { tags: ['status'] })
page('status-403', '/admin', { user: { role: 'Benutzer' }, tags: ['status', 'route:/admin'] })
page('dashboard-anim', '/', { storage: { anim_dashboard: 'true' }, tags: ['route:/'] })
page('icons-pack-alt', '/categories?parent=4', { storage: { icon_pack: 'phosphor' }, tags: ['route:/categories', 'block:icons'] })

// Status layer and crash page (fixed window: they cover the viewport)
add({ id: 'status-offline', url: '/', capture: 'viewport', mock: { offline: true }, tags: ['status'], styles: true, allowErrors: true })
add({ id: 'status-maintenance', url: '/', capture: 'viewport', mock: { maintenance: true }, tags: ['status'], allowErrors: true })
add({ id: 'crash', url: '/goals', capture: 'full', mock: { crash: true }, tags: ['crash'], allowErrors: true })
add({ id: 'crash-details', url: '/goals', capture: 'full', mock: { crash: true }, tags: ['crash'], allowErrors: true,
  act: async (p, h) => { await h.click(p.getByRole('button', { name: 'Show details' })) } })

// ── Dialogs and overlays (fixed window) ─────────────────────────────────────────────────────────────────────────────────
const dlg = (id, url, extra = {}) => add({ id, url, kind: 'dialog', capture: 'viewport', tags: [`route:${url.split('?')[0]}`, 'kind:dialog'], ready: DIALOG, ...extra })
dlg('dash-range', '/?dialog=range')
dlg('dash-balance', '/?dialog=balance')
dlg('dash-categories', '/?dialog=categories')
dlg('dash-subcategories', '/?dialog=subcategories&cat=4')
dlg('dash-income', '/?dialog=income')
dlg('dash-expense', '/?dialog=expense')
dlg('acc-add-bank', '/accounts?dialog=add&step=bank')
dlg('acc-add-access', '/accounts?dialog=add&step=access',
  { session: { bank_setup_draft: JSON.stringify({ bankName: 'Musterbank Beispielstadt', blz: '12345678', bic: 'MUSTDEFFXXX', url: 'https://banking.example.org/fints', accountName: 'Girokonto', color: '#2563eb' }) } })
dlg('acc-add-banklist', '/accounts?dialog=add&step=bank', { tags: ['route:/accounts', 'block:banksearch'],
  act: async (p, h) => { await h.click(p.locator('.cl-modal input, .cl-dialog input').first()); await h.visible(p, '.cl-bank-option') } })
dlg('acc-add-invalid', '/accounts?dialog=add&step=bank', { tags: ['route:/accounts', 'block:field'],
  act: async (p, h) => {
    await p.locator('[data-hint="bank-url"] input').first().pressSequentially('http://banking.example.org')
    await h.visible(p, '.cl-field--invalid')
  } })
dlg('acc-edit', '/accounts?dialog=edit&account=1')
dlg('acc-delete', '/accounts', { ready: null, act: openFirst('.cl-corner-action--delete') })
// quick sync of an account card (the icon button in .cl-account-actions); the bank asks for the confirmation in its app (mock: tan) or for a typed TAN (mock: tanManual)
const syncCard = async (p, h) => { await h.click(p.locator('.cl-account-actions button.cl-icon-btn[aria-label]').first()); await h.visible(p, DIALOG) }
dlg('acc-sync-tan', '/accounts', { ready: null, mock: { tan: true }, act: async (p, h) => { await syncCard(p, h); await h.visible(p, '.cl-bank-confirm-title') } })
dlg('acc-sync-tan-manual', '/accounts', { ready: null, mock: { tanManual: true }, act: async (p, h) => { await syncCard(p, h); await h.visible(p, '.cl-bank-confirm-title'); await h.visible(p, '.cl-modal input, .cl-dialog input') } })
dlg('tx-recurring', '/transactions?view=list&dialog=recurring&for=102')
dlg('tx-suggestion', '/transactions?view=list&dialog=suggestion&pattern=bio')
dlg('tx-debt', '/transactions?view=list&dialog=debt&for=102')
dlg('tx-menu', '/transactions?view=list', { ready: null, act: rightClickRow, tags: ['route:/transactions', 'block:menu'] })
// the type filter is a segmented control (not a popover): the state shows the second option selected
dlg('tx-filter-type', '/transactions?view=list', { ready: null, act: click('.cl-filter-bar [role="radio"]', 1), tags: ['route:/transactions', 'block:filter'] })
dlg('tx-filter-month', '/transactions?view=list', { ready: null, act: click('.cl-filter-trigger', 0), tags: ['route:/transactions', 'block:filter'] })
// the account filter is the segmented control above the list (AccountSelector): the second account selected
dlg('tx-filter-account', '/transactions?view=list', { ready: null, act: click('.cl-dash-accounts [role="radio"]', 1), tags: ['route:/transactions', 'block:filter'] })
dlg('tx-filter-category', '/transactions?view=list', { ready: null, act: async (p, h) => { await h.click(p.locator('.cl-filter-trigger').nth(1)); await h.visible(p, '.cl-filter-popover--scroll') }, tags: ['route:/transactions', 'block:filter'] })
dlg('tx-catsel-open', '/transactions?view=list&catedit=101', { ready: null, act: async (p, h) => { await h.visible(p, '.cl-tx-c-cat .cl-catsel-pop') }, tags: ['route:/transactions', 'block:catsel'] })
dlg('budget-new', '/budget?dialog=new')
dlg('budget-edit', '/budget?dialog=edit&id=1')
dlg('budget-delete', '/budget', { ready: null, act: openFirst('.cl-corner-action--delete') })
dlg('goal-new', '/goals?dialog=new')
dlg('goal-edit', '/goals?dialog=edit&goal=201')
dlg('goal-deposit', '/goals?dialog=deposit&goal=201')
dlg('goal-delete', '/goals', { ready: null, act: openFirst('.cl-corner-action--delete') })
dlg('debt-new', '/debts?dialog=new')
dlg('debt-edit', '/debts?dialog=edit&debt=301')
dlg('debt-pay', '/debts?dialog=pay&debt=301')
dlg('debt-delete', '/debts', { ready: null, act: openFirst('.cl-corner-action--delete') })
dlg('cat-new', '/categories?dialog=new')
dlg('cat-edit', '/categories?dialog=edit&id=6')
dlg('cat-new-sub', '/categories?parent=4&dialog=new&sub=4')
// the icon picker is part of the form (always open): the state shows it filtered by a typed search
dlg('cat-icons', '/categories?dialog=new', { act: async (p, h) => {
  await p.locator('.cl-icon-picker-input').pressSequentially('ho')
  await h.visible(p, '.cl-icon-picker-btn')
}, tags: ['route:/categories', 'block:iconpicker'] })
dlg('cat-delete', '/categories', { ready: null, act: openFirst('.cl-cm-act--danger') })
dlg('pm-new', '/categories?tab=payment-methods&dialog=new')
dlg('pm-edit', '/categories?tab=payment-methods&dialog=edit&id=1')
dlg('lender-new', '/categories?tab=lenders&dialog=new')
dlg('lender-edit', '/categories?tab=lenders&dialog=edit&id=1')
dlg('sec-2fa', '/profile?tab=security&dialog=2fa')
dlg('sec-2fa-replace', '/profile?tab=security&dialog=2fa-replace', { mock: { twofa: true } })
dlg('sec-passkey', '/profile?tab=security&dialog=passkey')
dlg('admin-user-create', '/admin?tab=users&dialog=create')
dlg('admin-user-edit', '/admin?tab=users&dialog=edit&user=2')
dlg('admin-user-password', '/admin?tab=users&dialog=password&user=2')
dlg('admin-threshold', '/admin?tab=server&threshold=cpu')
dlg('stepup', '/admin?tab=general', { ready: null, mock: { stepUp: true }, act: async (p, h) => { await h.click(p.locator('[data-hint="admin-save"]')); await h.visible(p, DIALOG) } })
dlg('whatsnew-auto', '/', { mock: { whatsNewAuto: true } })
dlg('whatsnew-history', '/profile?tab=help', { ready: null, act: async (p, h) => {
  await h.click(p.locator('.cl-page button').filter({ hasText: /Neuigkeiten|What.s new/i }).first()); await h.visible(p, DIALOG)
} })
dlg('update-dialog', '/', { ready: null, mock: { update: true }, act: async (p, h) => { await h.click(p.locator('.cl-update-trigger').first()); await h.visible(p, DIALOG) } })
dlg('session-warning', '/', { ready: null, clock: 'install', act: async (p, h) => {
  // jump past eight idle minutes and stop the clock there; then exactly two more fake seconds run (motion frames, the countdown at 1:58)
  await p.clock.pauseAt(new Date(Date.parse(NOW) + 8 * 60 * 1000 + 30 * 1000))
  await p.clock.runFor(2000)
  await h.visible(p, '.cl-session')
} })
dlg('helper-intro', '/', { ready: '.cl-helper-intro', helper: { intro: false, screens: [] }, tags: ['route:/', 'block:helper'] })
dlg('helper-intro-last', '/', { ready: '.cl-helper-intro', helper: { intro: false, screens: [] }, tags: ['route:/', 'block:helper'],
  act: async (p, h) => {
    // step through to the last page of the intro tour
    for (let i = 0; i < 12; i++) {
      const next = p.locator('.cl-helper-intro button').filter({ hasText: /Weiter|Next/ })
      if (await next.count() === 0) break
      await h.click(next.first())
    }
  } })
dlg('helper-hint', '/', { ready: '.cl-helper-card[data-ready]', helper: { intro: true, screens: [] }, tags: ['route:/', 'block:helper'] })
dlg('drawer-open', '/', { ready: null, combos: NARROW_8, act: async (p, h) => { await h.click(p.locator('.cl-topbar > button.cl-topbtn').first()); await h.visible(p, '.cl-sidebar--drawer.open') }, tags: ['route:/', 'block:frame'] })
dlg('usermenu-open', '/', { ready: null, act: async (p, h) => { await h.click(p.locator('.cl-usergroup-name')); await h.visible(p, '.cl-usermenu') }, tags: ['route:/', 'block:frame'] })
dlg('tooltip-rail', '/', { ready: null, combos: DESKTOP_8, storage: { sidebar_collapsed: 'true' }, tags: ['route:/', 'block:tip'],
  act: async (p, h) => { await h.focusVisible(p.locator('.cl-sidebar .cl-nav-item').nth(1)); await h.visible(p, '.cl-tip') } })
dlg('loading-button', '/admin?tab=general', { ready: null, pending: true, mock: { hang: ['^/app-settings$'] }, tags: ['route:/admin', 'block:loading'],
  act: async (p, h) => { await h.click(p.locator('[data-hint="admin-save"]')); await h.visible(p, '.cl-loading-btn[data-loading="true"], [aria-busy="true"]') } })
// The "copied" look lasts 1.8 s of real time. Pixels: taken in real time, quickly (no resize round trip), and `verify` fails the state when the look is already gone.
// Styles: the fake clock stands still, because recording takes longer than 1.8 s.
const copiedStill = async (p) => { if (!(await p.locator('.cl-notice .cl-copy-btn[data-state="copied"]').count())) throw new Error('copy-done: the copied look ended before the pictures were taken') }
dlg('copy-done', '/login', { guest: true, ready: null, clock: { pixels: 'fixed', styles: 'install' }, mock: { loginFail: true }, tags: ['route:/login', 'block:copy'], noWiggle: true, verify: copiedStill,
  act: async (p, h) => {
    // narrow window: tall enough for the whole page before anything is clicked, so the click scrolls nothing
    if (p.viewportSize().width < 600) await h.windowHeight(1100)
    await p.locator('.cl-login-box input').nth(0).fill('mia')
    await p.locator('.cl-login-box input').nth(1).fill('falsch-passwort')
    await h.click(p.locator('.cl-login-box button[type="submit"]'))
    if (h.clockInstalled) await p.clock.pauseAt(new Date(Date.parse(NOW) + 5 * 60 * 1000))
    await h.click(p.locator('.cl-notice .cl-copy-btn').first())
    if (h.clockInstalled) await p.clock.runFor(100)
    await h.visible(p, '.cl-notice .cl-copy-btn[data-state="copied"]')
  } })

// ── Interaction states: hover, focus-visible, disabled (desktop, de, the four looks) ──────────────────────────────────────
const inter = (id, url, act, extra = {}) => add({ id, url, kind: 'interaction', capture: 'viewport', combos: DESKTOP_DE_4, ready: null, styles: false, act, tags: [`route:${url.split('?')[0]}`, 'kind:interaction', ...(extra.tags ?? [])], ...extra })
const hov = (sel, i = 0) => async (p, h) => { await h.hover(p.locator(sel).nth(i)) }
const foc = (sel, i = 0) => async (p, h) => { await h.focusVisible(p.locator(sel).nth(i)) }
inter('hover-btn-primary', '/admin?tab=general', hov('[data-hint="admin-save"]'), { tags: ['block:btn'] })
inter('focus-btn-primary', '/admin?tab=general', foc('[data-hint="admin-save"]'), { tags: ['block:btn'] })
inter('hover-btn-ghost', '/goals?dialog=new', hov('.cl-modal .cl-btn-ghost'), { tags: ['block:btn'] })
inter('focus-btn-ghost', '/goals?dialog=new', foc('.cl-modal .cl-btn-ghost'), { tags: ['block:btn'] })
inter('hover-btn-danger', '/goals', async (p, h) => { await h.click(p.locator('.cl-corner-action--delete').first()); await h.hover(p.locator('.cl-dialog .cl-btn-danger, .cl-modal .cl-btn-danger').first()) }, { tags: ['block:btn'] })
inter('focus-btn-danger', '/goals', async (p, h) => { await h.click(p.locator('.cl-corner-action--delete').first()); await h.focusVisible(p.locator('.cl-dialog .cl-btn-danger, .cl-modal .cl-btn-danger').first()) }, { tags: ['block:btn'] })
inter('hover-add-accent', '/goals', hov('.cl-add-accent'), { tags: ['block:btn'] })
inter('focus-add-accent', '/goals', foc('.cl-add-accent'), { tags: ['block:btn'] })
inter('hover-icon-btn', '/accounts', hov('.cl-account-card .cl-icon-btn'), { tags: ['block:btn'] })
inter('focus-icon-btn', '/accounts', foc('.cl-account-card .cl-icon-btn'), { tags: ['block:btn'] })
inter('hover-corner-action', '/goals', hov('.cl-corner-action'), { tags: ['block:corner-tab'] })
inter('focus-corner-action', '/goals', foc('.cl-corner-action'), { tags: ['block:corner-tab'] })
inter('hover-nav-item', '/', hov('.cl-sidebar .cl-nav-item', 2), { tags: ['block:nav'] })
inter('focus-nav-item', '/', foc('.cl-sidebar .cl-nav-item', 2), { tags: ['block:nav'] })
inter('hover-seg-item', '/profile?tab=appearance', hov('.cl-seg-item:not([data-active])'), { tags: ['block:seg'] })
inter('focus-seg-item', '/profile?tab=appearance', foc('.cl-seg-item'), { tags: ['block:seg'] })
inter('hover-switch', '/admin?tab=general', hov('.cl-sw'), { tags: ['block:sw'] })
inter('focus-switch', '/admin?tab=general', foc('button.cl-sw-track'), { tags: ['block:sw'] })
inter('focus-input', '/goals?dialog=new', foc('.cl-modal input'), { tags: ['block:field'] })
inter('hover-logout', '/', async (p, h) => { await h.click(p.locator('.cl-usergroup-name')); await h.hover(p.locator('.cl-usergroup-logout, .cl-usermenu button').last()) }, { tags: ['block:frame'] })
inter('hover-table-row', '/transactions?view=list', hov('tr.cl-row-clickable', 2), { tags: ['block:table'] })
inter('hover-catsel-opt', '/transactions?view=list&catedit=101', async (p, h) => { await h.visible(p, '.cl-tx-c-cat .cl-catsel-pop'); await h.hover(p.locator('.cl-tx-c-cat .cl-catsel-opt').nth(2)) }, { tags: ['block:catsel'] })
inter('hover-tx-act', '/transactions?view=list', hov('button[aria-haspopup="menu"]', 1), { tags: ['block:table'] })
inter('hover-filter-trigger', '/transactions?view=list', hov('.cl-filter-trigger', 1), { tags: ['block:filter'] })
inter('hover-cm-row', '/categories', hov('.cl-cm-row, .cl-cm-item', 1), { tags: ['block:categories'] })
inter('hover-statcard', '/', hov('.cl-statcard', 0), { tags: ['block:statcard'] })

// overlay scrollbar thumb: the main area scrolled by a fixed amount, the fake clock stopped while the thumb is shown
add({ id: 'scroll-thumb', url: '/transactions?view=list', kind: 'interaction', capture: 'viewport', clock: 'install', styles: false,
  combos: [...DESKTOP_DE_4, ...THEMES.flatMap((t) => DESIGNS.map((d) => comboId(t, d, 'de', 360)))], tags: ['route:/transactions', 'kind:interaction', 'block:scroll'],
  act: async (p, h) => {
    // the overlay scrollbar must already track .cl-main (its scan runs at most every 150 ms of page time, and the clock stands still after the pause)
    await p.waitForFunction(() => document.querySelector('.cl-oscroll-track--y')?.parentElement && [...document.querySelectorAll('.cl-oscroll-track--y')].some((t) => t.style.display === ''), null, { timeout: 15000, polling: 100 })
    await p.clock.pauseAt(new Date(Date.parse(NOW) + 5 * 60 * 1000))
    // the scroll event fires at the next real frame: wait for it, else the app's handler runs after the fake clock has already advanced
    await p.locator('.cl-main').evaluate((el) => new Promise((resolve) => { el.addEventListener('scroll', () => resolve(), { once: true }); el.scrollTop = 300 }))
    await p.clock.runFor(50)
    await h.visible(p, '.cl-oscroll-track[data-visible="true"]')
  } })

// ── Breakpoint sweep: exact edges of every max-/min-width query, only on the pages whose rules use it ────────────────────
const SWEEP = {
  420: ['setup-2fa', 'sec-2fa'],
  520: ['dashboard', 'goals'],
  560: ['dashboard', 'accounts'],
  600: ['dashboard', 'admin-server'],
  640: ['settings-appearance'],
  700: ['dashboard'],
  720: ['frame-update'],
  760: ['dashboard', 'transactions'],
  900: ['dashboard', 'categories', 'countdown', 'settings-profile', 'transactions-list'],
  1000: ['dashboard'],
  1319: ['transactions-list'],
  1599: ['transactions'],
  1600: ['dashboard', 'transactions'],
  1919: ['budget', 'dashboard', 'categories-parent', 'goals'],
  2559: ['categories-parent', 'dashboard'],
}
// width list per query: the edge and its neighbours on both sides that change the result
const EDGES = { 420: [420, 421], 520: [520, 521], 560: [560, 561], 600: [600, 601], 640: [640, 641], 700: [700, 701], 720: [720, 721], 760: [760, 761],
  900: [899, 900, 901], 1000: [1000, 1001], 1319: [1319, 1320], 1599: [1599, 1600], 1600: [1600, 1601], 1919: [1919, 1920], 2559: [2559, 2560] }
const byId = new Map(states.map((s) => [s.id, s]))
for (const [bp, ids] of Object.entries(SWEEP)) {
  for (const baseId of ids) {
    const base = byId.get(baseId)
    if (!base) throw new Error(`sweep: unknown state ${baseId}`)
    const widths = EDGES[bp]
    const combos = widths.map((w) => comboId('light', 'klassisch', 'de', w))
    // Leicht at three widths of the frame (it has its own sizes for controls and type)
    if (['900', '1600', '600'].includes(bp) && baseId === 'dashboard') combos.push(...widths.map((w) => comboId('light', 'leicht', 'de', w)))
    add({ ...base, id: `sweep-${bp}-${baseId}`, kind: 'sweep', combos, styles: false, tags: [...base.tags.filter((t) => !t.startsWith('kind:')), `bp:${bp}`] })
  }
}

// ── Motion on: the non-reduced CSS paths (animations stopped by the screenshot, transitions settled) ───────────────────────
for (const id of ['dashboard', 'dashboard-anim', 'accounts', 'transactions', 'goals', 'login', 'dash-balance', 'goal-new', 'usermenu-open', 'helper-hint', 'whatsnew-auto', 'acc-add-bank', 'frame-update', 'status-404']) {
  const base = byId.get(id) ?? states.find((s) => s.id === id)
  add({ ...base, id: `motion-${id}`, kind: 'motion', motion: true, combos: [comboId('light', 'klassisch', 'de', 1280), comboId('dark', 'leicht', 'de', 1280)], styles: false,
    tags: [...base.tags.filter((t) => !t.startsWith('kind:')), 'motion'] })
}

// ── Dev build: the developer console instead of the calm crash page (needs --dev-dist) ──────────────────────────────────
add({ id: 'dev-console', kind: 'dev', devBuild: true, url: '/goals', capture: 'full', mock: { crash: true }, allowErrors: true, combos: [...DESKTOP_DE_4, comboId('light', 'klassisch', 'de', 360)], tags: ['crash', 'dev'] })
// state id suffix -> accessible name of the tab in DevConsole.tsx (the second tab is called "Component stack")
for (const [tab, tabName] of [['Components', 'Component stack'], ['Environment', 'Environment'], ['Raw', 'Raw']]) {
  add({ id: `dev-console-${tab.toLowerCase()}`, kind: 'dev', devBuild: true, url: '/goals', capture: 'full', mock: { crash: true }, allowErrors: true, combos: [comboId('light', 'klassisch', 'de', 1280)], tags: ['crash', 'dev'],
    act: async (p, h) => { await h.click(p.getByRole('tab', { name: tabName }).or(p.getByRole('button', { name: tabName })).first()) } })
}

// ── Coverage states for the block packages WP4-6 (added after the first baseline; every state makes rules of the shared block CSS match that no earlier state reached) ──
const NARROW_DE_4 = THEMES.flatMap((t) => DESIGNS.map((d) => comboId(t, d, 'de', 360)))
const COV = 'block:cov'
const covPage = (id, url, extra = {}) => page(id, url, { combos: DESKTOP_DE_4, ...extra, tags: [`route:${url.split('?')[0]}`, COV, ...(extra.tags ?? [])] })
const covDlg = (id, url, extra = {}) => dlg(id, url, { combos: DESKTOP_DE_4, ...extra, tags: [`route:${url.split('?')[0]}`, 'kind:dialog', COV, ...(extra.tags ?? [])] })
const covInter = (id, url, act, extra = {}) => inter(id, url, act, { ...extra, tags: [COV, ...(extra.tags ?? [])] })

// transactions table: upcoming badge, parent | child category, detail panel with and without reference lines, hovers
covPage('cov-tx-badges', '/transactions?view=list', { mock: { covTx: true } })
covPage('cov-tx-detail', '/transactions?view=list&detail=107', { mock: { covTx: true } })
covPage('cov-tx-detail-empty', '/transactions?view=list&detail=100', { mock: { covTx: true } })
covInter('cov-hover-ref-row', '/transactions?view=list&detail=107', hov('.cl-tx-ref-row'), { mock: { covTx: true } })
covInter('cov-hover-day-divider', '/transactions?view=list', hov('tr.cl-tx-day-divider', 1))
covInter('cov-hover-filter-check', '/transactions?view=list', async (p, h) => { await h.click(p.locator('.cl-filter-trigger').first()); await h.hover(p.locator('.cl-filter-check-row').nth(3)) })

// category select: search without a result (empty text, clear button), hover on clear, the inline "new category" form
const catsel = async (p, h) => { await h.visible(p, '.cl-tx-c-cat .cl-catsel-pop'); await p.locator('.cl-tx-c-cat .cl-catsel-search input').pressSequentially('zzz'); await h.visible(p, '.cl-catsel-empty') }
covInter('cov-catsel-search', '/transactions?view=list&catedit=101', catsel)
covInter('cov-hover-catsel-clear', '/transactions?view=list&catedit=101', async (p, h) => { await catsel(p, h); await h.hover(p.locator('.cl-catsel-clear')) })
covInter('cov-catsel-create', '/transactions?view=list&catedit=101', async (p, h) => { await catsel(p, h); await h.click(p.locator('.cl-catsel-add')); await h.visible(p, '.cl-catsel-create') })

// disabled switch (the request of the toggle is still open)
covInter('cov-sw-disabled', '/transactions?view=list', async (p, h) => { await h.click(p.locator('.cl-rec-card .cl-cal-nav').nth(1).locator('button').last()); await h.click(p.locator('.cl-rec-card .cl-sw-track').first()); await h.visible(p, '.cl-sw[data-disabled]') },
  { pending: true, mock: { hang: ['^/recurring-transactions/\\d+/toggle$'] } })

// two-factor setup: the recovery codes after the code was confirmed (also at the narrowest width)
const twofaCodes = async (p, h) => { await p.locator('.cl-tfa input[name="code"]').pressSequentially('123456'); await h.click(p.locator('.cl-tfa button[type="submit"]')); await h.visible(p, '.cl-tfa-codes') }
covDlg('cov-sec-2fa-codes', '/profile?tab=security&dialog=2fa', { mock: { twofaSetup: true }, ready: DIALOG, act: twofaCodes, combos: [...DESKTOP_DE_4, ...NARROW_DE_4] })

// confirmation slots of the settings: saved profile, changed password
covInter('cov-saved-profile', '/profile?tab=profile', async (p, h) => {
  await p.locator('.cl-set-row input').first().pressSequentially('x')
  await h.click(p.locator('.cl-set-foot .cl-btn-primary'))
  await h.visible(p, '.cl-set-foot .cl-msg-success')
})
// confirmation slot of the settings: changed password (the forced password page leaves before its own message could be seen: no state for that)
covInter('cov-saved-password', '/profile?tab=security', async (p, h) => {
  const pw = p.locator('.cl-set-panel input[type="password"]')
  await pw.nth(0).fill('Pixel-Passwort-1'); await pw.nth(1).fill('Pixel-Passwort-2'); await pw.nth(2).fill('Pixel-Passwort-2')
  await h.click(p.locator('.cl-set-foot button[type="submit"]').first())
  await h.visible(p, '.cl-set-foot .cl-msg-success')
}, { mock: { pwdOk: true } })

// admin: reset of the second factor (success dialog), the last administrator (role options disabled)
covInter('cov-inform-success', '/admin?tab=users', async (p, h) => {
  await h.click(p.locator('button.cl-icon-btn[aria-label*="2FA"], button.cl-icon-btn[aria-label*="Zwei"]').first())
  await h.click(p.locator('.cl-dialog .cl-btn-danger').first())
  await p.locator('.cl-dialog input[type="password"]').fill('pixel-passwort')
  await h.click(p.locator('.cl-dialog .cl-btn-primary').first())
  await h.visible(p, '.cl-dialog-icon--success')
}, { mock: { stepUpOk: true } })
covDlg('cov-admin-last-admin', '/admin?tab=users&dialog=edit&user=1')

// empty lists, a failed load, a late goal, a budget that is over
covPage('cov-goals-empty', '/goals', { mock: { covEmptyLists: true } })
covPage('cov-debts-empty', '/debts', { mock: { covEmptyLists: true } })
covPage('cov-goals-loaderror', '/goals', { mock: { fail: ['^/goals$'] }, allowErrors: true })
covPage('cov-goals-late', '/goals', { mock: { covGoals: true } })
covPage('cov-budget-over', '/budget', { mock: { covBudget: true } })

// category dialog: icon search without a result, the reset button of the suggestion
const iconSearch = async (p, h) => { await p.locator('.cl-modal input').first().pressSequentially('Haus'); await p.locator('.cl-icon-picker-input').fill('qqqq'); await h.visible(p, '.cl-icon-picker-reset') }
covDlg('cov-cat-icons-empty', '/categories?dialog=new', { ready: DIALOG, act: iconSearch })
covInter('cov-hover-icon-reset', '/categories?dialog=new', async (p, h) => { await iconSearch(p, h); await h.hover(p.locator('.cl-icon-picker-reset')) })

// What's new (all categories, platforms, maintenance line) and the update dialog (up to date; release notes with a paragraph)
covDlg('cov-whatsnew-history', '/profile?tab=help', { ready: null, mock: { covWhatsNew: true }, combos: [...DESKTOP_DE_4, ...NARROW_DE_4], act: async (p, h) => {
  await h.click(p.locator('.cl-page button').filter({ hasText: /Neuigkeiten|What.s new/i }).first()); await h.visible(p, DIALOG)
  await h.click(p.locator('.cl-whatsnew-entry-head').nth(1)); await h.visible(p, '.cl-whatsnew-entry[data-open="true"] .cl-whatsnew-emoji')
} })
covDlg('cov-update-uptodate', '/', { ready: null, act: async (p, h) => { await h.click(p.locator('.cl-update-trigger').first()); await h.visible(p, '.cl-update-state') } })
covDlg('cov-update-notes', '/', { ready: null, mock: { covUpdate: true }, act: async (p, h) => { await h.click(p.locator('.cl-update-trigger').first()); await h.visible(p, '.cl-update-notes p') } })

// sign-in errors: validation messages per field in the notice, a failed copy
covDlg('cov-login-fields', '/login', { guest: true, ready: null, capture: 'full', mock: { loginFields: true }, act: async (p, h) => {
  await p.locator('.cl-login-box input').nth(0).fill('mia'); await p.locator('.cl-login-box input').nth(1).fill('pixel-passwort')
  await h.click(p.locator('.cl-login-box button[type="submit"]')); await h.visible(p, '.cl-notice-fields')
} })
// the failed look ends after 1.8 s by itself: that one timer is made long for this state (no race against the pictures, in both channels)
covDlg('cov-copy-failed', '/login', { guest: true, ready: null, mock: { loginFail: true }, act: async (p, h) => {
  await p.locator('.cl-login-box input').nth(0).fill('mia'); await p.locator('.cl-login-box input').nth(1).fill('falsch-passwort')
  await h.click(p.locator('.cl-login-box button[type="submit"]')); await h.visible(p, '.cl-notice .cl-copy-btn')
  await p.evaluate(() => {
    // the clipboard refuses and the fallback fails too: the button shows the failed look
    Object.defineProperty(navigator, 'clipboard', { value: { writeText: () => Promise.reject(new Error('denied')) }, configurable: true })
    document.execCommand = () => false
    const native = window.setTimeout.bind(window)
    window.setTimeout = (fn, ms, ...rest) => native(fn, ms === 1800 ? 600000 : ms, ...rest)
  })
  await h.click(p.locator('.cl-notice .cl-copy-btn').first()); await h.visible(p, '.cl-copy-btn[data-state="failed"]')
} })

// overlay scrollbar: the pointer on the thumb (clock stopped, like scroll-thumb)
add({ id: 'cov-scroll-thumb-hover', url: '/transactions?view=list', kind: 'interaction', capture: 'viewport', clock: 'install', styles: false, combos: DESKTOP_DE_4, tags: ['route:/transactions', 'kind:interaction', COV, 'block:scroll'],
  act: async (p, h) => {
    await p.waitForFunction(() => document.querySelector('.cl-oscroll-track--y')?.parentElement && [...document.querySelectorAll('.cl-oscroll-track--y')].some((t) => t.style.display === ''), null, { timeout: 15000, polling: 100 })
    await p.clock.pauseAt(new Date(Date.parse(NOW) + 5 * 60 * 1000))
    await p.locator('.cl-main').evaluate((el) => new Promise((resolve) => { el.addEventListener('scroll', () => resolve(), { once: true }); el.scrollTop = 300 }))
    await p.clock.runFor(50)
    await h.visible(p, '.cl-oscroll-track[data-visible="true"] .cl-oscroll-thumb')
    await h.hover(p.locator('.cl-oscroll-track[data-visible="true"] .cl-oscroll-thumb').first())
    await p.clock.runFor(50)
    await h.visible(p, '.cl-oscroll-track[data-active="true"]')
  } })

// developer console: frames inside a dependency, hovers, an unparsable stack (needs the development dist)
const DEV_COMBOS = [comboId('light', 'klassisch', 'de', 1280), comboId('dark', 'leicht', 'de', 1280)]
const covDev = (id, extra) => add({ id, kind: 'dev', devBuild: true, url: '/goals', capture: 'full', mock: { crash: true }, allowErrors: true, combos: DEV_COMBOS, tags: ['crash', 'dev', COV], ...extra })
covDev('cov-dev-library', { stack: 'library', act: async (p, h) => { await h.click(p.locator('.cl-devconsole-frame').first()); await h.visible(p, '.cl-devconsole-note') } })
covDev('cov-dev-hover-frame', { stack: 'library', act: async (p, h) => { await h.hover(p.locator('.cl-devconsole-frame').nth(1)) } })
covDev('cov-dev-hover-copy', { act: async (p, h) => { await h.hover(p.locator('.cl-devconsole-actions .cl-devconsole-btn').nth(1)) } })
covDev('cov-dev-hover-reload', { act: async (p, h) => { await h.hover(p.locator('.cl-devconsole-btn--primary').first()) } })
covDev('cov-dev-nostack', { stack: 'none', act: async (p, h) => { await h.visible(p, '.cl-devconsole-empty') } })

// calm crash page when the theme attribute is missing (the rule exists for a failure of the theming itself: the attribute is removed after the crash), dark system scheme
add({ id: 'cov-crash-notheme', url: '/goals', capture: 'full', mock: { crash: true }, combos: [comboId('dark', 'klassisch', 'de', 1280)], media: [{ name: 'prefers-color-scheme', value: 'dark' }], allowErrors: true,
  tags: ['crash', COV], act: async (p) => { await p.locator('.cl-crash-calm').waitFor(); await p.evaluate(() => document.documentElement.removeAttribute('data-theme')) } })

// ── Coverage states for the page packages WP7b-WP9 (dashboard parts, frame variants, sign-in autofill): added after baseline-A, tag block:cov9 ──
const C9 = 'block:cov9'
const c9Page = (id, url, extra = {}) => page(id, url, { combos: DESKTOP_DE_4, ...extra, tags: [`route:${url.split('?')[0]}`, C9, ...(extra.tags ?? [])] })
const c9Dlg = (id, url, extra = {}) => dlg(id, url, { combos: DESKTOP_DE_4, ...extra, tags: [`route:${url.split('?')[0]}`, 'kind:dialog', C9, ...(extra.tags ?? [])] })
const c9Inter = (id, url, act, extra = {}) => inter(id, url, act, { ...extra, tags: [C9, ...(extra.tags ?? [])] })

// dashboard: category list with more than five entries, the bar view of the categories (also narrow), hover on a bar, charts without data
c9Page('cov9-dash-showall', '/', { mock: { covDash: true } })
const catBars = async (p, h) => { await h.click(p.locator('.cl-seg').filter({ hasText: 'Rose' }).getByRole('radio', { name: 'Balken' })); await h.visible(p, '.cl-catbar-chart') }
c9Page('cov9-dash-catbar', '/', { mock: { covDash: true }, ready: null, combos: [...DESKTOP_DE_4, ...NARROW_DE_4], act: catBars })
c9Inter('cov9-dash-catbar-hover', '/', async (p, h) => { await catBars(p, h); await h.hover(p.locator('.cl-catbar-row--clickable').first()) }, { mock: { covDash: true } })
c9Page('cov9-dash-empty-chart', '/', { mock: { covDashEmpty: true } })

// dashboard: loading (page, dialog list), a reload that is still running (the content stays, dimmed), a negative balance, a reversed date range
c9Page('cov9-dash-loading', '/', { ready: null, pending: true, mock: { hang: ['^/dashboard$'] } })
c9Dlg('cov9-dash-dialog-loading', '/?dialog=income', { pending: true, mock: { hang: ['^/transactions/by-type$'] } })
c9Inter('cov9-dash-refreshing', '/', async (p, h) => { await h.click(p.locator('.cl-seg-item', { hasText: '3 M' }).first()); await h.visible(p, '.cl-dash-refreshing') },
  { pending: true, mock: { hangLater: ['^/dashboard$'] } })
c9Dlg('cov9-dash-balance-negative', '/?dialog=balance', { mock: { covNegAcc: true } })
c9Dlg('cov9-dash-range-invalid', '/?dialog=range', { act: async (p, h) => {
  await p.locator('.cl-dash-range input[type="date"]').nth(0).fill('2026-11-20')
  await p.locator('.cl-dash-range input[type="date"]').nth(1).fill('2026-11-01')
  await h.visible(p, '.cl-dash-invalid')
} })

// frame: announcement banner of the other two types, release channel badge of the three pre-release channels (About page)
c9Page('cov9-frame-announcement-warning', '/', { mock: { announcement: true, announcementType: 'warning' } })
c9Page('cov9-frame-announcement-error', '/', { mock: { announcement: true, announcementType: 'error' } })
for (const channel of ['dev', 'nightly', 'beta']) c9Page(`cov9-channel-${channel}`, '/profile?tab=help', { mock: { channel } })

// sign-in: the browser's autofill look (forced through the DevTools protocol), also with focus
const forceAutofill = (focus) => async (p, h) => {
  const cdp = await p.context().newCDPSession(p)
  await cdp.send('DOM.enable'); await cdp.send('CSS.enable')
  const { root } = await cdp.send('DOM.getDocument', { depth: 0 })
  const { nodeId } = await cdp.send('DOM.querySelector', { nodeId: root.nodeId, selector: '.cl-login-box input' })
  await cdp.send('CSS.forcePseudoState', { nodeId, forcedPseudoClasses: focus ? ['autofill', 'focus'] : ['autofill'] })
  await p.waitForFunction(() => document.querySelector('.cl-login-box input')?.matches(':-webkit-autofill'))
}
add({ id: 'cov9-login-autofill', url: '/login', guest: true, kind: 'interaction', capture: 'viewport', combos: DESKTOP_DE_4, ready: null, styles: false, act: forceAutofill(false), tags: ['route:/login', 'auth', C9] })
add({ id: 'cov9-login-autofill-focus', url: '/login', guest: true, kind: 'interaction', capture: 'viewport', combos: DESKTOP_DE_4, ready: null, styles: false, act: forceAutofill(true), tags: ['route:/login', 'auth', C9] })

// ── Coverage states for WP10 (accounts and bank setup), tag block:cov10 ──
const C10 = 'block:cov10'
const c10Page = (id, url, extra = {}) => page(id, url, { combos: DESKTOP_DE_4, ...extra, tags: [`route:${url.split('?')[0]}`, C10, ...(extra.tags ?? [])] })
const c10Dlg = (id, url, extra = {}) => dlg(id, url, { combos: DESKTOP_DE_4, ...extra, tags: [`route:${url.split('?')[0]}`, 'kind:dialog', C10, ...(extra.tags ?? [])] })
const c10Inter = (id, url, act, extra = {}) => inter(id, url, act, { ...extra, tags: [C10, ...(extra.tags ?? [])] })

c10Page('cov10-acc-loaderror', '/accounts', { mock: { fail: ['^/accounts$'] }, allowErrors: true })
c10Page('cov10-acc-loading', '/accounts', { ready: null, pending: true, mock: { hang: ['^/bank-connections$'] } })
c10Page('cov10-profile-loaderror', '/profile?tab=profile', { mock: { fail: ['^/profile$'] }, allowErrors: true })
c10Page('cov10-acc-syncfailed', '/accounts', { mock: { covSyncError: true } })
c10Inter('cov10-acc-syncfailed-hover', '/accounts', hov('.cl-account-status .cl-text-btn'), { mock: { covSyncError: true } })
const bankSearch = async (p, h, text) => { const input = p.locator('.cl-bank-search input').first(); await h.click(input); if (text) await input.pressSequentially(text) }
c10Dlg('cov10-bank-search-empty', '/accounts?dialog=add&step=bank', { act: async (p, h) => { await bankSearch(p, h, 'qqqq'); await h.visible(p, '.cl-bank-list--empty') } })
c10Dlg('cov10-bank-option-active', '/accounts?dialog=add&step=bank', { act: async (p, h) => { await bankSearch(p, h); await p.keyboard.press('ArrowDown'); await p.keyboard.press('ArrowDown'); await h.visible(p, '.cl-bank-option[data-active]') } })
c10Dlg('cov10-color-disabled', '/accounts?dialog=add&step=access', {
  session: { bank_setup_draft: JSON.stringify({ bankName: 'Musterbank Beispielstadt', blz: '12345678', bic: 'MUSTDEFFXXX', url: 'https://banking.example.org/fints', accountName: 'Girokonto', color: '#2563eb' }) },
  mock: { hangWrite: ['^/bank-connections$'] }, pending: true,
  act: async (p, h) => {
    await p.locator('[data-field-name="bankUser"] input').fill('pixeluser')
    await p.locator('[data-field-name="bankPin"] input').fill('123456')
    await p.locator('[data-field-name="iban"] input').fill('DE89370400440532013000')
    await h.click(p.locator('.cl-modal .cl-add-accent, .cl-dialog .cl-add-accent').first())
    await h.visible(p, '.cl-color-swatch:disabled')
  } })

// ── Coverage states for WP11 (transactions: table, notices, suggestions, recurring card, calendar), tag block:cov11 ──
const C11 = 'block:cov11'
const c11Page = (id, url, extra = {}) => page(id, url, { combos: DESKTOP_DE_4, ...extra, tags: [`route:${url.split('?')[0]}`, C11, ...(extra.tags ?? [])] })
const c11Inter = (id, url, act, extra = {}) => inter(id, url, act, { ...extra, tags: [C11, ...(extra.tags ?? [])] })
const openRecurringList = async (p, h) => { await h.click(p.locator('.cl-rec-card .cl-cal-nav').nth(1).locator('button').last()); await h.visible(p, '.cl-rec-card .cl-sw-track') }

// table: a booking with a note, the "recurring?" badge (hovered; disabled while the dismissal is still running), the suggested category (hovered)
c11Page('cov11-tx-notes-suggest', '/transactions?view=list', { mock: { covTx11: true } })
c11Inter('cov11-hover-suggest-badge', '/transactions?view=list', hov('.cl-recurring-suggest-badge'), { mock: { covTx11: true } })
c11Inter('cov11-suggest-disabled', '/transactions?view=list', async (p, h) => {
  await h.click(p.getByRole('button', { name: /ausblenden/ }).first()) // the dismiss button beside the badge
  await h.visible(p, '.cl-recurring-suggest-badge:disabled')
}, { pending: true, mock: { covTx11: true, hangWrite: ['^/recurring-transactions/suggestions/dismiss$'] } })
c11Inter('cov11-hover-cat-suggestion', '/transactions?view=list', hov('.cl-cat-suggestion'))
c11Inter('cov11-hover-tx-act', '/transactions?view=list', hov('.cl-tx-actions .cl-tx-act', 0))
c11Inter('cov11-hover-ctx-item', '/transactions?view=list', async (p, h) => { await h.click(p.locator('button[aria-haspopup="menu"]').nth(1)); await h.visible(p, '.cl-context-menu'); await h.hover(p.locator('.cl-context-menu-item').nth(1)) })

// loading of the table and of the pinned recurring card
c11Page('cov11-tx-loading', '/transactions?view=list', { ready: null, pending: true, storage: { cal_pinned: 'true' }, mock: { hang: ['^/transactions$'] } })

// overlaid notices (a switch of the recurring list that failed), also at the narrow width
c11Inter('cov11-tx-notice', '/transactions?view=list', async (p, h) => { await openRecurringList(p, h); await h.click(p.locator('.cl-rec-card .cl-sw-track').first()); await h.visible(p, '.cl-tx-notice') },
  { combos: [...DESKTOP_DE_4, ...NARROW_DE_4], mock: { failWrite: ['^/recurring-transactions/\\d+/toggle$'] } })

// recurring list: a switched-off entry, hover on its remove button
c11Page('cov11-rec-inactive', '/transactions?view=list', { ready: null, mock: { covRecInactive: true }, act: openRecurringList })
c11Inter('cov11-hover-rec-remove', '/transactions?view=list', async (p, h) => { await openRecurringList(p, h); await h.hover(p.locator('.cl-rec-card .cl-tx-act--danger').nth(1)) })

// ── WP11c: recurring calendar (pinned card, fixed date 26 Nov 2026 is "today"), tag block:cov11c ──
const C11C = ['block:cov11c', 'route:/transactions']
const pinned = { cal_pinned: 'true' }
const calNext = async (p, h, n) => { for (let i = 0; i < n; i++) await h.click(p.locator('.cl-rec-card .cl-cal-nav button[aria-label*="chster"]').first()) } // next month
const tooltipAt = (col) => async (p, h) => { await calNext(p, h, 3); await h.click(p.locator(`.cl-cal-cell[data-row="0"][data-col="${col}"] .cl-cal-hit`)); await h.visible(p, '.cl-cal-tooltip') }
// today with entries, and the month grid at all widths (16 looks, 360 px included)
page('cov11c-cal', '/transactions', { storage: pinned, mock: { covCal: true }, tags: C11C })
// a day with entries hovered, and focused by keyboard
inter('cov11c-cal-hover-has', '/transactions', hov('.cl-cal-cell--has', 1), { storage: pinned, mock: { covCal: true }, tags: C11C })
inter('cov11c-cal-focus-hit', '/transactions', foc('.cl-cal-hit', 1), { storage: pinned, mock: { covCal: true }, tags: C11C })
// the popover open (title, rows with name, amounts of both kinds, total, remove button), top row, columns 0, 1, 5 and 6 (February 2027 starts on a Monday)
for (const col of [0, 1, 5, 6]) inter(`cov11c-cal-tooltip-r0c${col}`, '/transactions', tooltipAt(col), { storage: pinned, mock: { covCal: true }, tags: C11C })
// the popover of a day whose net is negative (total in the expense colour) and the today cell with its popover
inter('cov11c-cal-tooltip-today', '/transactions', async (p, h) => { await h.click(p.locator('.cl-cal-cell--today .cl-cal-hit')); await h.visible(p, '.cl-cal-tooltip') }, { storage: pinned, mock: { covCal: true }, tags: C11C })
inter('cov11c-cal-tooltip-r0c1-hover-remove', '/transactions', async (p, h) => { await tooltipAt(1)(p, h); await h.hover(p.locator('.cl-cal-tooltip .cl-tx-act--danger').first()) }, { storage: pinned, mock: { covCal: true }, tags: C11C })

// ── Coverage states for WP11b (bulk bar), tag block:cov11b: select-all, and a selection that offers the delete button (all four looks, both widths) ──
page('cov11b-bulk-all', '/transactions?view=list', { act: async (p, h) => { await h.click(p.locator('.cl-tx-bulk input[type="checkbox"]')); await h.visible(p, '.cl-tx-bulk--active') }, tags: ['route:/transactions', 'block:bulk', 'block:cov11b'] })
page('cov11b-bulk-deletable', '/transactions?view=list', { mock: { covTxManual: true }, session: { tx_selection: JSON.stringify([105, 107]) }, tags: ['route:/transactions', 'block:bulk', 'block:cov11b'] })

// ── Coverage states for WP12 (budget and anomalies), tag block:cov12 ──
const C12 = ['block:cov12']
const c12Page = (id, url, extra = {}) => page(id, url, { combos: DESKTOP_DE_4, ...extra, tags: [`route:${url.split('?')[0]}`, ...C12, ...(extra.tags ?? [])] })
const c12Dlg = (id, url, extra = {}) => dlg(id, url, { combos: DESKTOP_DE_4, ...extra, tags: [`route:${url.split('?')[0]}`, 'kind:dialog', ...C12, ...(extra.tags ?? [])] })
const c12Inter = (id, url, act, extra = {}) => inter(id, url, act, { ...extra, tags: [...C12, ...(extra.tags ?? [])] })
const pickable = '.cl-modal .cl-bd-pick:not(:disabled), .cl-dialog .cl-bd-pick:not(:disabled)'

c12Page('cov12-budget-loaderror', '/budget', { mock: { fail: ['^/budgets$'] }, allowErrors: true })
c12Page('cov12-budget-loading', '/budget', { ready: null, pending: true, mock: { hang: ['^/budgets$'] } })
c12Page('cov12-budget-empty', '/budget', { mock: { covEmptyBudgets: true } })
c12Page('cov12-budget-status', '/budget', { mock: { covBudget12: true }, combos: [...DESKTOP_DE_4, ...NARROW_DE_4] })
c12Inter('cov12-budget-hover-edit', '/budget', hov('.cl-bd-edit', 1), { mock: { covBudget12: true } })
c12Inter('cov12-budget-focus-edit', '/budget', foc('.cl-bd-edit', 1), { mock: { covBudget12: true } })
c12Inter('cov12-budget-hover-pick', '/budget?dialog=new', async (p, h) => { await h.visible(p, '.cl-bd-pick'); await h.hover(p.locator(pickable).first()) }, { mock: { covBudget12: true } })
c12Inter('cov12-budget-focus-pick', '/budget?dialog=new', async (p, h) => { await h.visible(p, '.cl-bd-pick'); await h.focusVisible(p.locator(pickable).first()) }, { mock: { covBudget12: true } })
c12Dlg('cov12-budget-form-nocats', '/budget?dialog=new', { ready: DIALOG, mock: { covNoCategories: true } })
c12Dlg('cov12-budget-form-allplanned', '/budget?dialog=new', { ready: DIALOG, mock: { covBudgetAllPlanned: true } })
c12Dlg('cov12-budget-form-servermsg', '/budget?dialog=new', { mock: { budgetFieldError: true }, act: async (p, h) => {
  await h.click(p.locator(pickable).first())
  await p.locator('.cl-modal input, .cl-dialog input').first().fill('150')
  await h.click(p.locator('.cl-modal .cl-btn-primary, .cl-dialog .cl-btn-primary').first())
  await h.visible(p, '.cl-bd-server-msg')
} })
c12Page('cov12-an-loaderror', '/anomalies', { mock: { fail: ['^/anomalies$'] }, allowErrors: true })
c12Page('cov12-an-loading', '/anomalies', { ready: null, pending: true, mock: { hang: ['^/anomalies$'] } })
c12Page('cov12-an-empty', '/anomalies', { mock: { covEmptyAnomalies: true } })

// goals and debts (WP13): loading of both pages, a debt whose payoff and total cost cannot be computed
const C13 = 'block:cov13'
const c13Page = (id, url, extra = {}) => page(id, url, { combos: DESKTOP_DE_4, ...extra, tags: [`route:${url.split('?')[0]}`, C13, ...(extra.tags ?? [])] })
c13Page('cov13-goals-loading', '/goals', { ready: null, pending: true, mock: { hang: ['^/goals$'] } })
c13Page('cov13-debts-loading', '/debts', { ready: null, pending: true, mock: { hang: ['^/debts$'] } })
c13Page('cov13-debts-unknown', '/debts', { mock: { covDebtUnknown: true }, combos: [...DESKTOP_DE_4, ...NARROW_DE_4] })

// categories page (WP14): load error and loading, locked sub-panel, server messages in the three dialogs, hover and keyboard focus of rows,
// actions, add buttons and text buttons (also in the selected row), the non-reduced motion path of the row actions and add buttons
const C14 = 'block:cov14'
const WIDE_NARROW = [...DESKTOP_DE_4, ...NARROW_DE_4]
const c14Page = (id, url, extra = {}) => page(id, url, { combos: WIDE_NARROW, ...extra, tags: [`route:${url.split('?')[0]}`, C14, ...(extra.tags ?? [])] })
const c14Dlg = (id, url, extra = {}) => dlg(id, url, { combos: WIDE_NARROW, ...extra, tags: [`route:${url.split('?')[0]}`, 'kind:dialog', C14, ...(extra.tags ?? [])] })
const c14Inter = (id, url, act, extra = {}) => inter(id, url, act, { ...extra, tags: [C14, ...(extra.tags ?? [])] })
// the main categories of the list in order: the last one (id 6) is the only one of the user that is not a default, so it has edit and delete buttons
const PARENT_ROW = '.cl-cm-row:not(.cl-cm-row--static)'
const rowOf = (i) => (p) => p.locator(PARENT_ROW).nth(i)
const MAIN = '.cl-cm-row-main'

c14Page('cov14-loaderror', '/categories', { mock: { fail: ['^/categories$'] }, allowErrors: true })
c14Page('cov14-loading', '/categories', { ready: null, pending: true, mock: { hang: ['^/categories$'] } })
c14Page('cov14-locked-note', '/categories?parent=4', { mock: { covCatForeign: true } })
c14Inter('cov14-hover-add-disabled', '/categories?parent=4', async (p, h) => { await h.hover(p.locator('.cl-cm-add').nth(1)) }, { mock: { covCatForeign: true } })

c14Dlg('cov14-servermsg-cat', '/categories?dialog=new', { mock: { covCmFieldError: true }, act: async (p, h) => {
  await p.locator('.cl-modal input, .cl-dialog input').first().fill('Demo')
  await h.click(p.locator('.cl-modal .cl-btn-primary, .cl-dialog .cl-btn-primary').first())
  await h.visible(p, '.cl-cm-server-msg')
} })
c14Dlg('cov14-servermsg-pm', '/categories?tab=payment-methods&dialog=new', { mock: { covCmFieldError: true }, act: async (p, h) => {
  await p.locator('.cl-modal input, .cl-dialog input').first().fill('Demo')
  await h.click(p.locator('.cl-modal .cl-btn-primary, .cl-dialog .cl-btn-primary').first())
  await h.visible(p, '.cl-cm-server-msg')
} })
c14Dlg('cov14-servermsg-lender', '/categories?tab=lenders&dialog=new', { mock: { covCmFieldError: true }, act: async (p, h) => {
  await p.locator('.cl-modal input, .cl-dialog input').first().fill('Demo')
  await h.click(p.locator('.cl-modal .cl-btn-primary, .cl-dialog .cl-btn-primary').first())
  await h.visible(p, '.cl-cm-server-msg')
} })

// row of the user's own category (the sixth), unselected (parent 4 is selected) and selected (parent 6)
c14Inter('cov14-hover-row', '/categories?parent=4', async (p, h) => { await h.hover(rowOf(5)(p).locator(MAIN)) })
c14Inter('cov14-hover-row-sel', '/categories?parent=6', async (p, h) => { await h.hover(rowOf(5)(p).locator(MAIN)) })
c14Inter('cov14-hover-act-edit', '/categories?parent=4', async (p, h) => { await h.hover(rowOf(5)(p).locator('.cl-cm-act').first()) })
c14Inter('cov14-hover-act-delete', '/categories?parent=4', async (p, h) => { await h.hover(rowOf(5)(p).locator('.cl-cm-act--danger')) })
c14Inter('cov14-hover-act-edit-sel', '/categories?parent=6', async (p, h) => { await h.hover(rowOf(5)(p).locator('.cl-cm-act').first()) })
c14Inter('cov14-hover-act-delete-sel', '/categories?parent=6', async (p, h) => { await h.hover(rowOf(5)(p).locator('.cl-cm-act--danger')) })
c14Inter('cov14-hover-text-btn-pm', '/categories?tab=payment-methods', hov('.cl-cm-text-btn'))
c14Inter('cov14-hover-text-btn-lender', '/categories?tab=lenders', hov('.cl-cm-text-btn'))
c14Inter('cov14-hover-add', '/categories?parent=6', hov('.cl-cm-add'))
c14Inter('cov14-hover-add-sub', '/categories?parent=6', hov('.cl-cm-add', 1))
c14Inter('cov14-hover-add-card', '/categories?tab=payment-methods', hov('.cl-cm-add-card'))
c14Inter('cov14-hover-add-card-lender', '/categories?tab=lenders', hov('.cl-cm-add-card'))

c14Inter('cov14-focus-row', '/categories?parent=4', async (p, h) => { await h.focusVisible(rowOf(5)(p).locator(MAIN)) })
c14Inter('cov14-focus-row-sel', '/categories?parent=6', async (p, h) => { await h.focusVisible(rowOf(5)(p).locator(MAIN)) })
c14Inter('cov14-focus-act-edit', '/categories?parent=4', async (p, h) => { await h.focusVisible(rowOf(5)(p).locator('.cl-cm-act').first()) })
c14Inter('cov14-focus-act-delete', '/categories?parent=4', async (p, h) => { await h.focusVisible(rowOf(5)(p).locator('.cl-cm-act--danger')) })
c14Inter('cov14-focus-act-delete-sel', '/categories?parent=6', async (p, h) => { await h.focusVisible(rowOf(5)(p).locator('.cl-cm-act--danger')) })
c14Inter('cov14-focus-add', '/categories?parent=6', foc('.cl-cm-add'))
c14Inter('cov14-focus-add-sub', '/categories?parent=6', foc('.cl-cm-add', 1))
c14Inter('cov14-focus-add-card', '/categories?tab=payment-methods', foc('.cl-cm-add-card'))
c14Inter('cov14-focus-text-btn-pm', '/categories?tab=payment-methods', foc('.cl-cm-text-btn'))
c14Inter('cov14-focus-text-btn-lender', '/categories?tab=lenders', foc('.cl-cm-text-btn'))

// motion on (the non-reduced path: the 0.15 s transitions of the actions and the add buttons); the other states run with reduced motion, where transition:none wins
const c14Motion = (id, url, act) => c14Inter(id, url, act, { motion: true, styles: true, combos: [comboId('light', 'klassisch', 'de', 1280), comboId('dark', 'leicht', 'de', 1280)] })
c14Motion('cov14-motion-hover-act', '/categories?parent=4', async (p, h) => { await h.hover(rowOf(5)(p).locator('.cl-cm-act').first()) })
c14Motion('cov14-motion-hover-act-delete', '/categories?parent=6', async (p, h) => { await h.hover(rowOf(5)(p).locator('.cl-cm-act--danger')) })
c14Motion('cov14-motion-hover-add', '/categories?parent=6', hov('.cl-cm-add'))
c14Motion('cov14-motion-hover-add-card', '/categories?tab=lenders', hov('.cl-cm-add-card'))

// settings (WP15): technical notice in a panel, the licence list with all its block kinds, hover and keyboard focus of the icon style tiles,
// every tab at 640 px (the edge of the narrow layout; 360 px is part of the page states)
const C15 = 'block:cov15'
const c15Page = (id, url, extra = {}) => page(id, url, { combos: WIDE_NARROW, ...extra, tags: [`route:${url.split('?')[0]}`, C15, ...(extra.tags ?? [])] })
const c15Inter = (id, url, act, extra = {}) => inter(id, url, act, { ...extra, tags: [C15, ...(extra.tags ?? [])] })
const openLicences = async (p, h) => {
  await h.click(p.locator('.cl-lic-sum').nth(0)); await h.visible(p, '.cl-lic-pre')
  await h.click(p.locator('.cl-lic-sum').nth(1)); await h.visible(p, '.cl-lic[open]:nth-of-type(2) .cl-lic-pre')
}

c15Page('cov15-notice-licenses', '/profile?tab=help&licenses=1', { mock: { fail: ['^/about/licenses$'] }, allowErrors: true })
c15Page('cov15-notice-profile', '/profile?tab=profile', { mock: { failWrite: ['^/profile(/.*)?$'] }, allowErrors: true, act: async (p, h) => {
  await p.locator('.cl-set-row input').first().pressSequentially('x')
  await h.click(p.locator('.cl-set-foot .cl-btn-primary'))
  await h.visible(p, '.cl-set-notice')
} })
c15Page('cov15-notice-appearance', '/profile?tab=appearance', { mock: { failWrite: ['^/profile(/.*)?$'] }, allowErrors: true, act: async (p, h) => {
  await h.click(p.locator('.cl-icon-pack-tile:not(.active)').first())
  await h.click(p.locator('.cl-set-foot .cl-btn-primary').last())
  await h.visible(p, '.cl-set-notice')
} })
c15Page('cov15-lic-blocks', '/profile?tab=help&licenses=1', { mock: { covLicenses: true } })
c15Page('cov15-lic-open', '/profile?tab=help&licenses=1', { mock: { covLicenses: true }, act: openLicences })
c15Inter('cov15-focus-lic-sum', '/profile?tab=help&licenses=1', async (p, h) => { await h.visible(p, '.cl-lic-sum'); await h.focusVisible(p.locator('.cl-lic-sum').nth(1)) }, { mock: { covLicenses: true } })

c15Inter('cov15-hover-icon-tile', '/profile?tab=appearance', hov('.cl-icon-pack-tile:not(.active)'))
c15Inter('cov15-hover-icon-tile-active', '/profile?tab=appearance', hov('.cl-icon-pack-tile.active'))
c15Inter('cov15-focus-icon-tile', '/profile?tab=appearance', foc('.cl-icon-pack-tile:not(.active)'))
c15Inter('cov15-focus-icon-tile-active', '/profile?tab=appearance', foc('.cl-icon-pack-tile.active'))
c15Inter('cov15-hover-icon-tile-narrow', '/profile?tab=appearance', hov('.cl-icon-pack-tile:not(.active)'), { combos: NARROW_DE_4 })
c15Inter('cov15-focus-icon-tile-narrow', '/profile?tab=appearance', foc('.cl-icon-pack-tile:not(.active)'), { combos: NARROW_DE_4 })

// every tab at 640 px in all four looks, and one pixel beyond the edge (641 px) in the light classic look
const W640 = [...THEMES.flatMap((t) => DESIGNS.map((d) => comboId(t, d, 'de', 640))), comboId('light', 'klassisch', 'de', 641)]
for (const [name, url, mock] of [['profile', '/profile?tab=profile', {}], ['appearance', '/profile?tab=appearance', {}], ['security', '/profile?tab=security', { twofa: true, passkeys: true }],
  ['help', '/profile?tab=help', {}], ['licenses', '/profile?tab=help&licenses=1', { covLicenses: true }]]) {
  c15Page(`cov15-w640-${name}`, url, { combos: W640, mock })
}

// app administration (WP16): loading and empty lists of users and log, the log with several pages and every badge kind, the server tab
// loading / threshold error / warn and crit levels, the success view after a password reset, a field error at the update channel,
// the loading fallbacks (router and admin hub)
const C16 = 'block:cov16'
const c16Page = (id, url, extra = {}) => page(id, url, { combos: WIDE_NARROW, ...extra, tags: [`route:${url.split('?')[0]}`, C16, ...(extra.tags ?? [])] })
const c16Dlg = (id, url, extra = {}) => dlg(id, url, { combos: WIDE_NARROW, ...extra, tags: [`route:${url.split('?')[0]}`, 'kind:dialog', C16, ...(extra.tags ?? [])] })

c16Page('cov16-users-loading', '/admin?tab=users', { ready: null, pending: true, mock: { hang: ['^/users$'] } })
c16Page('cov16-users-empty', '/admin?tab=users', { mock: { covEmptyUsers: true } })
c16Page('cov16-log-loading', '/admin?tab=log', { ready: null, pending: true, mock: { hang: ['^/activity-log$'] } })
c16Page('cov16-log-empty', '/admin?tab=log', { mock: { covEmptyLog: true } })
c16Page('cov16-log-pager', '/admin?tab=log', { mock: { covLog: true } })
c16Page('cov16-log-pager-last', '/admin?tab=log&page=3', { mock: { covLog: true } })
c16Page('cov16-srv-loading', '/admin?tab=server', { ready: null, pending: true, mock: { hang: ['^/system/server-stats$', '^/system/db-stats$'] } })
c16Page('cov16-srv-notice', '/admin?tab=server', { mock: { fail: ['^/thresholds$'] }, allowErrors: true })
c16Page('cov16-srv-levels', '/admin?tab=server', { mock: { covSrvLevels: true } })
c16Page('cov16-channel-error', '/admin?tab=system', { mock: { covChannelError: true, stepUpOk: true }, act: async (p, h) => {
  await h.click(p.locator('[data-hint="admin-save"]'))
  await h.visible(p, '.cl-dialog input[type="password"]')
  await p.locator('.cl-dialog input[type="password"]').fill('pixel-passwort')
  await h.click(p.locator('.cl-dialog .cl-btn-primary').first())
  await h.visible(p, '.cl-admin-field-error')
} })
c16Dlg('cov16-pwd-done', '/admin?tab=users&dialog=password&user=2', { mock: { stepUpOk: true }, act: async (p, h) => {
  await p.locator('.cl-modal input, .cl-dialog input').first().fill('Pixel-Passwort-1')
  await h.click(p.locator('.cl-modal .cl-btn-primary').first())
  await h.visible(p, '.cl-dialog input[type="password"]')
  await p.locator('.cl-dialog input[type="password"]').fill('pixel-passwort')
  await h.click(p.locator('.cl-dialog .cl-btn-primary').first())
  await h.visible(p, '.cl-admin-done')
} })
// the router's loading fallback (a page chunk that does not arrive) and the one inside the admin hub
c16Page('cov16-page-loading', '/goals', { ready: null, pending: true, keepPageLoading: true, mock: { hangChunk: ['Goals'] } })
c16Page('cov16-hub-loading', '/admin?tab=users', { ready: null, pending: true, mock: { hangChunk: ['AdminUsers'] } })

// WP17 (Leicht rules moved into the building blocks): the Leicht table rules of the transactions page at and around the 1319 px query and at 1000 px, light and dark
const C17 = 'block:cov17'
const TX_LEICHT_W = ['light', 'dark'].flatMap((t) => [899, 1000, 1319, 1320].map((w) => comboId(t, 'leicht', 'de', w)))
page('cov17-tx-list-leicht-widths', '/transactions?view=list', { combos: TX_LEICHT_W, tags: ['route:/transactions', C17] })

// ── finish ───────────────────────────────────────────────────────────────────────────────────────────────────────────────
const seen = new Set()
for (const s of states) {
  if (seen.has(s.id)) throw new Error(`duplicate state id ${s.id}`)
  seen.add(s.id)
  s.combos ??= ALL_COMBOS
  s.capture ??= s.guest ? 'full' : 'frame'
  if (s.styles === undefined) s.styles = s.kind === 'page' || s.kind === 'dialog'
}

export const STATES = states

/** States matching a --grep regex (tested against the id and every tag). */
export function selectStates(grep, { dev = false } = {}) {
  const re = grep ? new RegExp(grep) : null
  return STATES.filter((s) => (dev || !s.devBuild) && (!re || re.test(s.id) || s.tags.some((t) => re.test(t))))
}
