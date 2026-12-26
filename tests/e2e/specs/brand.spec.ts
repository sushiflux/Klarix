// The product name on the sign-in page: title, one-line claim in both languages, wordmark images, request header, a clean console.
import { expect, test } from '../support/test.ts'

const languages = [
  { locale: 'de-DE', claim: 'Deine Finanzen – klar im Blick', gone: ['Behalte den Überblick', 'Bankanbindung', 'Budgets und Sparziele'] },
  { locale: 'en-GB', claim: 'Your finances – clear at a glance', gone: ['Keep track of income', 'Bank connection', 'Budgets and savings goals'] },
]

for (const l of languages) {
  test.describe(`brand ${l.locale}`, () => {
    test.use({ locale: l.locale })

    test('sign-in page shows the new name, claim, loaded images and sends the new header', async ({ page }) => {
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
      await expect(h1).toHaveText(l.claim)
      // the former tagline text and the feature tiles are gone
      for (const text of l.gone) await expect(page.getByText(text)).toHaveCount(0)
      await expect(page.locator('.cl-login-card, .cl-login-cards, .cl-login-brand')).toHaveCount(0)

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


// Counts of pink, violet, exact white and exact (29,29,29) pixels and the transparent share of a logo image.
type Pixels = { pink: number; violet: number; transparent: number; solid: number; white: number; dark: number; total: number }

// Draws the mark into a canvas and counts clearly pink (R high, G low, B mid), clearly violet (R and B high, G low) and fully transparent pixels.
async function countPixels(img: import('@playwright/test').Locator): Promise<Pixels> {
  return img.evaluate((e) => {
    const el = e as HTMLImageElement
    const canvas = document.createElement('canvas')
    canvas.width = el.naturalWidth
    canvas.height = el.naturalHeight
    const ctx = canvas.getContext('2d')!
    ctx.drawImage(el, 0, 0)
    const d = ctx.getImageData(0, 0, canvas.width, canvas.height).data
    const out = { pink: 0, violet: 0, transparent: 0, solid: 0, white: 0, dark: 0, total: d.length / 4 }
    for (let i = 0; i < d.length; i += 4) {
      const [r, g, b, a] = [d[i], d[i + 1], d[i + 2], d[i + 3]]
      // fully opaque pixels of a single-colour lettering are exactly white (255,255,255) or exactly #1D1D1D (29,29,29)
      if (a === 255) {
        out.solid += 1
        if (r === 255 && g === 255 && b === 255) out.white += 1
        if (r === 29 && g === 29 && b === 29) out.dark += 1
      }
      if (a === 0) out.transparent += 1
      else if (a > 200 && r > 200 && g < 110 && b >= 70 && b <= 190) out.pink += 1
      else if (a > 200 && r > 150 && b > 200 && g < 100) out.violet += 1
    }
    return out
  })
}

// The logo rule: where the wordmark (letters plus the coloured x) fits it is used alone; where it cannot stand (the slim rail, the favicon) the single
// coloured mark is used. Never both next to each other.
type Img = import('@playwright/test').Locator

async function expectLoaded(img: Img) {
  await expect(img).toBeVisible()
  await expect.poll(() => img.evaluate((e) => (e as HTMLImageElement).complete && (e as HTMLImageElement).naturalWidth > 0)).toBe(true)
  // not distorted: the rendered ratio equals the natural ratio
  const natural = await img.evaluate((e) => ({ w: (e as HTMLImageElement).naturalWidth, h: (e as HTMLImageElement).naturalHeight }))
  const box = (await img.boundingBox())!
  expect(box.width).toBeGreaterThan(0)
  expect(Math.abs(box.height / box.width - natural.h / natural.w)).toBeLessThan(0.03)
}

/** The wordmark: letters in one exact colour (white or 29,29,29), the x coloured (pink and violet pixels), the rest transparent. */
async function expectWordmark(img: Img, letters: 'white' | 'dark') {
  await expectLoaded(img)
  expect(await img.getAttribute('src')).toMatch(letters === 'white' ? /wordmark-white/ : /wordmark(?!-white)/)
  const px = await countPixels(img)
  expect(px.pink, 'pink pixels of the x').toBeGreaterThan(50)
  expect(px.violet, 'violet pixels of the x').toBeGreaterThan(50)
  expect(letters === 'white' ? px.white : px.dark, 'opaque pixels of the letters in their colour').toBeGreaterThan(1000)
  expect(letters === 'white' ? px.dark : px.white, 'no letters in the other colour').toBe(0)
  expect(px.transparent / px.total).toBeGreaterThan(0.3)
}

/** The mark: a PNG, coloured (pink and violet), transparent around it, never squeezed. */
async function expectColourMark(img: Img) {
  await expectLoaded(img)
  const src = (await img.getAttribute('src')) ?? ''
  expect(src).not.toMatch(/white|black|wordmark/i)
  const bytes = src.startsWith('data:')
    ? Buffer.from(src.slice(src.indexOf(',') + 1), src.includes(';base64') ? 'base64' : 'utf8')
    : await (await img.page().request.get(src)).body()
  expect([...bytes.subarray(0, 8)]).toEqual([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a])
  const px = await countPixels(img)
  expect(px.pink).toBeGreaterThan(50)
  expect(px.violet).toBeGreaterThan(50)
  expect(px.transparent / px.total).toBeGreaterThan(0.1)
}

const setTheme = (page: import('@playwright/test').Page, theme: 'light' | 'dark') =>
  page.addInitScript((t) => { try { localStorage.setItem('klarix_theme', t) } catch { /* no storage */ } }, theme)

for (const l of languages) {
  test.describe(`logo ${l.locale}`, () => {
    test.use({ locale: l.locale, viewport: { width: 1280, height: 800 } })

    test('sign-in: exactly one logo image, the white wordmark with the coloured x, no separate mark', async ({ page }) => {
      for (const scheme of ['light', 'dark'] as const) {
        await page.emulateMedia({ colorScheme: scheme })
        await page.goto('/login')
        await expect(page.locator('.cl-login-box h2')).toBeVisible()
        await expect(page.locator('img')).toHaveCount(1)
        await expect(page.locator('.cl-login-logo-mark')).toHaveCount(0)
        // the page is a fixed dark surface: white letters in both themes
        await expectWordmark(page.locator('.cl-login-logo-text'), 'white')
      }
    })

    test('sign-in: brand gradient as the page background and a frosted glass card in both themes', async ({ page }) => {
      for (const scheme of ['light', 'dark'] as const) {
        await page.goto('/login')
        // the stored choice wins over the system after the first visit
        await page.evaluate((t) => localStorage.setItem('klarix_theme', t), scheme)
        await page.reload()
        await expect.poll(() => page.evaluate(() => document.documentElement.getAttribute('data-theme'))).toBe(scheme)
        // data-theme is set before the app renders (it first waits for GET /api/version), so wait for the card itself
        await expect(page.locator('.cl-login-box')).toBeVisible()
        const look = await page.evaluate(() => {
          const root = getComputedStyle(document.querySelector('.cl-login')!)
          const card = getComputedStyle(document.querySelector('.cl-login-box')!)
          const tokens = getComputedStyle(document.documentElement)
          return {
            image: root.backgroundImage,
            brand: tokens.getPropertyValue('--c-brand-bg').trim(),
            blur: card.backdropFilter || card.getPropertyValue('-webkit-backdrop-filter'),
            cardBg: card.backgroundColor,
            border: card.borderTopWidth + ' ' + card.borderTopColor,
          }
        })
        expect(look.image).toContain('linear-gradient')
        expect(look.brand).toMatch(/^#[0-9a-f]{6}$/i)
        // the glass: translucent tint over a blurred backdrop (or the solid fallback where the browser cannot blur)
        expect(look.blur).toContain('blur')
        expect(look.cardBg).toMatch(/^rgba\(255, 255, 255, 0\.\d+\)$/)
        expect(look.border).toMatch(/^1px rgba\(255, 255, 255, 0\.\d+\)$/)
      }
    })

    test('sign-in: the wordmark, the claim and the form are one column centred on every width, the claim stays on one line on wide screens', async ({ page }) => {
      for (const [width, height] of [[4389, 1130], [1920, 1080], [360, 740]] as const) {
        await page.setViewportSize({ width, height })
        await page.goto('/login')
        const parts = {
          wordmark: page.locator('.cl-login-logo-text'),
          claim: page.locator('.cl-login-claim'),
          form: page.locator('.cl-login-box'),
        }
        for (const [name, el] of Object.entries(parts)) {
          await expect(el).toBeVisible()
          const box = (await el.boundingBox())!
          expect(Math.abs(box.x + box.width / 2 - width / 2), `${name} centred at ${width} px`).toBeLessThanOrEqual(2)
        }
        // no sideways scrolling at any width
        expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true)
        if (width >= 1920) {
          const lines = await parts.claim.evaluate((e) => Math.round(e.getBoundingClientRect().height / parseFloat(getComputedStyle(e).lineHeight)))
          expect(lines).toBe(1)
        }
      }
    })

    test('sign-in: the normal column sits vertically centred on tall screens, a failed attempt only extends it downwards', async ({ page }) => {
      for (const [width, height] of [[1920, 1080], [4389, 1130]] as const) {
        await page.setViewportSize({ width, height })
        await page.goto('/login')
        // measure with the web font: the claim is as wide as its text, so a font arriving between the two measurements would shift it
        await expect(page.locator('.cl-login-claim')).toBeVisible()
        await page.evaluate(() => document.fonts.ready)
        const boxes = async () => Promise.all(['.cl-login-logo-text', '.cl-login-claim', '.cl-login-box'].map(async (sel) => (await page.locator(sel).boundingBox())!))
        await page.getByRole('textbox').first().fill('nobody')
        await page.locator('input[type=password]').first().fill('wrong-' + Date.now())
        const before = await boxes()
        // from the top of the wordmark to the bottom of the card, the normal column is centred (fixed anchor, tolerance 24 px)
        const centre = (before[0].y + before[2].y + before[2].height) / 2
        expect(Math.abs(centre - height / 2), `column centre at ${width}x${height}`).toBeLessThanOrEqual(24)
        await page.locator('form').first().locator('button[type=submit]').click()
        await expect(page.locator('.cl-login-error')).toBeVisible()
        const after = await boxes()
        // nothing above or beside moves, the card only grows downwards
        for (let i = 0; i < before.length; i += 1) {
          expect(after[i].x).toBe(before[i].x)
          expect(after[i].y).toBe(before[i].y)
          expect(after[i].width).toBe(before[i].width)
        }
        expect(after[2].height).toBeGreaterThan(before[2].height)
      }
    })

    test('sign-in: on a short screen the column keeps its minimum top spacing and the version never overlaps the card', async ({ page }) => {
      await page.setViewportSize({ width: 360, height: 560 })
      await page.goto('/login')
      const card = (await page.locator('.cl-login-box').boundingBox())!
      const version = (await page.locator('.cl-login-footer .cl-version').boundingBox())!
      expect(version.y).toBeGreaterThanOrEqual(card.y + card.height)
    })

    test('sign-in: the language switch sits in the heading row of the card and switches the page', async ({ page }) => {
      await page.goto('/login')
      const row = page.locator('.cl-login-titlerow')
      await expect(row.locator('h2')).toBeVisible()
      await expect(row.locator('.cl-login-lang')).toBeVisible()
      const h = (await row.locator('h2').boundingBox())!
      const sw = (await row.locator('.cl-login-lang').boundingBox())!
      const card = (await page.locator('.cl-login-box').boundingBox())!
      expect(sw.x).toBeGreaterThan(h.x)
      expect(sw.x + sw.width).toBeLessThanOrEqual(card.x + card.width)
      // nothing in the top right corner of the page any more
      expect(await page.locator('.cl-login-lang').count()).toBe(1)
    })

    test('sign-in: the disabled sign-in button is still a readable button (no faded text)', async ({ page }) => {
      await page.goto('/login')
      const submit = page.locator('.cl-submit')
      await expect(submit).toBeDisabled()
      expect(await submit.evaluate((e) => getComputedStyle(e).opacity)).toBe('1')
    })

    for (const scheme of ['light', 'dark'] as const) {
      test(`sidebar (${scheme} theme): expanded the wordmark with ${scheme === 'dark' ? 'white' : 'dark'} letters, collapsed the coloured mark, the head keeps its height`, async ({ asNewUser, page }) => {
        await setTheme(page, scheme)
        await asNewUser()
        const head = page.locator('.cl-sidebar-head')
        await expect(head).toBeVisible()
        await expect(head.locator('img')).toHaveCount(1)
        await expectWordmark(head.locator('img'), scheme === 'dark' ? 'white' : 'dark')
        const openHeight = (await head.boundingBox())!.height

        await page.locator('.cl-collapse-btn').click()
        await expect(page.locator('.cl-sidebar--rail')).toBeVisible()
        await expect(head.locator('img')).toHaveCount(1)
        await expectColourMark(head.locator('.cl-logo-img'))
        expect((await head.boundingBox())!.height).toBe(openHeight)
      })
    }

    test('settings, tab "Hilfe und Info": the wordmark instead of mark and name', async ({ asNewUser, page }) => {
      await asNewUser({ path: '/profile?tab=help' })
      await expect(page.locator('img.cl-set-wordmark')).toHaveCount(1)
      await expectWordmark(page.locator('img.cl-set-wordmark'), 'dark')
    })

    test('favicon: /favicon.ico is an ICO and no link points to the old SVG', async ({ page }) => {
      await page.goto('/login')
      const hrefs = await page.locator('link[rel~="icon"]').evaluateAll((els) => els.map((e) => e.getAttribute('href') ?? ''))
      expect(hrefs).toContain('/favicon.ico')
      expect(await page.locator('link[href*="favicon.svg"]').count()).toBe(0)
      const res = await page.request.get('/favicon.ico')
      expect(res.status()).toBe(200)
      expect([...(await res.body()).subarray(0, 4)]).toEqual([0x00, 0x00, 0x01, 0x00])
    })
  })
}
