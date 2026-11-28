// The product name on the sign-in page: title, tagline in both languages, wordmark images, request header, a clean console.
import { expect, test } from '../support/test.ts'

const languages = [
  { locale: 'de-DE', tagline: ['Deine Finanzen.', 'Klar im Blick.'] },
  { locale: 'en-GB', tagline: ['Your finances.', 'Clear at a glance.'] },
]

for (const l of languages) {
  test.describe(`brand ${l.locale}`, () => {
    test.use({ locale: l.locale })

    test('sign-in page shows the new name, tagline, loaded images and sends the new header', async ({ page }) => {
      const consoleErrors: string[] = []
      page.on('console', (m) => {
        if (m.type() === 'error') consoleErrors.push(m.text())
      })
      const headers: string[] = []
      page.on('request', (r) => {
        if (new URL(r.url()).pathname.startsWith('/api/') && r.method() !== 'GET') headers.push(r.headers()['x-klarix-request'] ?? '')
      })

      await page.goto('/login')
      await expect(page).toHaveTitle('Klarix')
      const h1 = page.getByRole('heading', { level: 1 }).first()
      for (const part of l.tagline) await expect(h1).toContainText(part)

      // every image is decoded (no broken image)
      const images = page.locator('img')
      await expect.poll(() => images.count()).toBeGreaterThan(0)
      await expect
        .poll(() => images.evaluateAll((els) => els.filter((e) => !(e as HTMLImageElement).complete || (e as HTMLImageElement).naturalWidth === 0).length))
        .toBe(0)

      // a state-changing request carries the new header
      await page.getByRole('textbox').first().fill('nobody')
      await page.locator('input[type=password]').first().fill('wrong-' + Date.now())
      await page.locator('form').first().locator('button[type=submit]').click()
      await expect.poll(() => headers.length).toBeGreaterThan(0)
      expect(headers.every((h) => h === '1')).toBe(true)

      // Allowed: the failed sign-in itself (401), and Chromium's note that the COOP header is ignored on a plain-HTTP origin (the suite runs over
      // http://host.docker.internal, which is no secure context; behind HTTPS the note does not exist)
      expect(consoleErrors.filter((e) => !/status of 40[01]/.test(e) && !/Cross-Origin-Opener-Policy header has been ignored/.test(e))).toEqual([])
    })
  })
}
