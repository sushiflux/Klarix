// Security tab ("Sicherheit"): while its two answers (two-factor status, passkey list) are on their way, the tab holds room for them, so nothing moves
// when they arrive. The room follows a remembered shape per user (two-factor on/off, any passkey); on the very first visit the sections appear only
// with their answer. The answers are mocked and held back by a gate, so the "loading" state can be measured and the arrival is exact: first answer
// of each kind in either order. Checked for two-factor off/on x no passkey / one passkey, in German and English, at 1280 px and at 360 px.
import type { Page, Route } from '@playwright/test'
import { expectNothingMoved, snapshot, type LayoutSnapshot } from '../support/layout.ts'
import { expect, test } from '../support/test.ts'
import { securityTabLoaded } from '../support/ui.ts'

const TEXTS = {
  de: { locale: 'de-DE', twofa: 'Zwei-Faktor-Authentifizierung', passkeys: 'Sicherheitsschlüssel und Passkeys', password: 'Passwort ändern' },
  en: { locale: 'en-GB', twofa: 'Two-factor authentication', passkeys: 'Security keys and passkeys', password: 'Change password' },
} as const

/** A promise that is resolved from outside: the held answer is sent when it opens. */
function gate() {
  let open!: () => void
  const promise = new Promise<void>((resolve) => { open = resolve })
  return { promise, open }
}

interface Mock {
  /** Holds the answer of the two-factor status until opened. */
  twofa: ReturnType<typeof gate>
  /** Holds the answer of the passkey list until opened. */
  passkeys: ReturnType<typeof gate>
}

/** Mocks the two answers of the tab; each is sent only after its gate is open (a gate opened beforehand does not hold anything back). */
async function mockAnswers(page: Page, shape: { twofa: boolean; passkeys: boolean }): Promise<Mock> {
  const mock: Mock = { twofa: gate(), passkeys: gate() }
  const answer = (held: ReturnType<typeof gate>, body: unknown) => async (route: Route) => {
    if (route.request().method() !== 'GET') return route.continue()
    await held.promise
    await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(body) })
  }
  await page.route('**/api/profile/2fa/status', answer(mock.twofa, { enabled: shape.twofa }))
  await page.route('**/api/profile/webauthn', answer(mock.passkeys, shape.passkeys
    ? [{ id: 1, name: 'Laptop E2E', isDiscoverable: true, createdAt: '2026-03-01T10:00:00Z', lastUsedAt: null }]
    : []))
  return mock
}

interface Measure {
  layout: LayoutSnapshot
  /** Height of the scrolling content area (the page itself does not scroll): a block that grows or shrinks at the bottom moves nothing in the snapshot, but changes this. */
  scrollHeight: number
}

async function measure(page: Page): Promise<Measure> {
  await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
  return { layout: await snapshot(page), scrollHeight: await page.evaluate(() => document.querySelector('main')!.scrollHeight) }
}

function expectSame(before: Measure, after: Measure, what: string) {
  expectNothingMoved(before.layout, after.layout, what)
  expect(after.scrollHeight, `${what}: the height of the content area changed`).toBe(before.scrollHeight)
}

/** The sections of the tab and the rows inside each of them never overlap one another (half a pixel of tolerance for rounding). */
async function expectNoOverlap(page: Page, what: string) {
  const overlaps = await page.evaluate(() => {
    const boxes = (els: Element[]) => els.map((el) => ({ name: (el.getAttribute('aria-label') ?? el.querySelector('h2, h3')?.textContent ?? el.className).toString().slice(0, 40), r: el.getBoundingClientRect(), el }))
      .filter((b) => b.r.width > 0 && b.r.height > 0 && getComputedStyle(b.el).visibility !== 'hidden')
    const hit = (a: DOMRect, b: DOMRect) => a.left < b.right - 0.5 && b.left < a.right - 0.5 && a.top < b.bottom - 0.5 && b.top < a.bottom - 0.5
    const out: string[] = []
    const check = (items: ReturnType<typeof boxes>, where: string) => {
      for (let i = 0; i < items.length; i += 1) for (let j = i + 1; j < items.length; j += 1) {
        if (hit(items[i].r, items[j].r)) out.push(`${where}: "${items[i].name}" overlaps "${items[j].name}"`)
      }
    }
    const panels = Array.from(document.querySelectorAll('main .cl-set-panel'))
    check(boxes(panels), 'sections')
    for (const panel of panels) check(boxes(Array.from(panel.querySelectorAll(':scope .cl-set-row'))), `rows of "${panel.getAttribute('aria-label') ?? ''}"`)
    return out
  })
  expect(overlaps, `${what}: overlapping blocks`).toEqual([])
}

const SHAPES = [
  { twofa: false, passkeys: false },
  { twofa: false, passkeys: true },
  { twofa: true, passkeys: false },
  { twofa: true, passkeys: true },
] as const

for (const language of ['de', 'en'] as const) {
  for (const width of [1280, 360]) {
    const t = TEXTS[language]

    test.describe(`security tab while loading, ${language} at ${width} px`, () => {
      test.use({ locale: t.locale, viewport: { width, height: width === 360 ? 740 : 900 } })

      for (const shape of SHAPES) {
        const name = `two-factor ${shape.twofa ? 'on' : 'off'}, ${shape.passkeys ? 'one passkey' : 'no passkey'}`

        test(`${name}: first visit and visit with the remembered shape move nothing when the answers arrive`, async ({ page, asNewUser }) => {
          const { user } = await asNewUser({ path: '/' })
          const twofaSection = page.getByRole('region', { name: t.twofa, exact: true })
          const passkeySection = page.getByRole('region', { name: t.passkeys, exact: true })

          // ── First visit: nothing is remembered. The sections come with their answers, nothing is laid out blindly.
          expect(await page.evaluate(() => localStorage.getItem('klarix_security_shape')), 'a new user has no remembered shape').toBeNull()
          const first = await mockAnswers(page, shape)
          await page.goto('/profile?tab=security')
          await expect(page.getByRole('region', { name: t.password })).toBeVisible()
          await expect(twofaSection, 'no two-factor card before its answer').toHaveCount(0)
          await expect(passkeySection, 'no passkey section before the answers').toHaveCount(0)
          const loading = await measure(page)
          await expectNoOverlap(page, 'first visit, loading')

          // the status arrives first: its card appears, the password form stays where it was
          first.twofa.open()
          await expect(twofaSection.getByText(shape.twofa ? /^\s*(Aktiv|Active)\s*$/ : /^\s*(Nicht aktiv|Not active)\s*$/)).toBeVisible()
          await expect(passkeySection, 'the passkey section still waits for its list').toHaveCount(0)
          const statusIn = await measure(page)
          expectNothingMoved(loading.layout, statusIn.layout, 'first visit: the two-factor card arrives')
          await expectNoOverlap(page, 'first visit, status in')

          // the list arrives: the last block is added below, everything above stays
          first.passkeys.open()
          await securityTabLoaded(page, language)
          const done = await measure(page)
          expectNothingMoved(loading.layout, done.layout, 'first visit: everything arrived')
          expectNothingMoved(statusIn.layout, done.layout, 'first visit: the passkey section arrives')
          await expectNoOverlap(page, 'first visit, loaded')
          expect(JSON.parse((await page.evaluate(() => localStorage.getItem('klarix_security_shape')))!)[String(user.userId)], 'the shape is remembered for the next visit').toEqual(shape)

          // ── Second visit: the remembered shape lays out the room first; the answers (held again, one after the other) change nothing.
          await page.unroute('**/api/profile/2fa/status')
          await page.unroute('**/api/profile/webauthn')
          const again = await mockAnswers(page, shape)
          await page.goto('/profile?tab=security')
          await expect(twofaSection, 'the remembered shape shows the card at once').toBeVisible()
          await expect(passkeySection, 'and the passkey section').toBeVisible()
          const held = await measure(page)
          await expectNoOverlap(page, 'remembered visit, loading')

          again.twofa.open()
          await expect(twofaSection.getByText(shape.twofa ? /^\s*(Aktiv|Active)\s*$/ : /^\s*(Nicht aktiv|Not active)\s*$/)).toBeVisible()
          const statusKnown = await measure(page)
          expectSame(held, statusKnown, 'remembered visit: the two-factor status arrives')

          again.passkeys.open()
          await securityTabLoaded(page, language)
          const complete = await measure(page)
          expectSame(held, complete, 'remembered visit: the passkey list arrives')
          await expectNoOverlap(page, 'remembered visit, loaded')
        })
      }

      test('the remembered shape is wrong (the user disabled two-factor elsewhere): the answer corrects the tab, the room already held is the nearest guess', async ({ page, asNewUser }) => {
        // The shape is a guess; a wrong guess must still end in the correct tab without a broken layout or overlapping blocks.
        const { user } = await asNewUser({ path: '/' })
        await page.evaluate(([id]) => localStorage.setItem('klarix_security_shape', JSON.stringify({ [String(id)]: { twofa: true, passkeys: true } })), [user.userId])
        const mock = await mockAnswers(page, { twofa: false, passkeys: false })
        await page.goto('/profile?tab=security')
        await expect(page.getByRole('region', { name: t.twofa, exact: true })).toBeVisible()
        await expectNoOverlap(page, 'wrong guess, loading')
        mock.twofa.open()
        mock.passkeys.open()
        await securityTabLoaded(page, language)
        await expectNoOverlap(page, 'wrong guess, corrected')
        const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)
        expect(overflow, 'the page is not wider than the window').toBeLessThanOrEqual(0)
        expect(JSON.parse((await page.evaluate(() => localStorage.getItem('klarix_security_shape')))!)[String(user.userId)]).toEqual({ twofa: false, passkeys: false })
      })
    })
  }
}
