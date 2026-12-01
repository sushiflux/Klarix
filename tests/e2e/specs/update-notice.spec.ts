// The update window (top bar, administrators) shows the steps of the platform the server reports: Unraid (Docker tab and the image the container must
// use, no compose command), Docker (compose command plus the image line), Windows and a generic hint. `/api/updates` is mocked, because the real
// answer depends on where the backend runs. Everything is complete (nothing cut off), copyable, moves nothing, and has enough contrast in all four looks.
import type { Locator, Page } from '@playwright/test'
import { measureElements, sweepText } from '../support/contrast.ts'
import { expectNothingMoved, snapshot } from '../support/layout.ts'
import { expect, test } from '../support/test.ts'
import { pasteFromClipboard } from '../support/ui.ts'

const IMAGE = 'ghcr.io/sushiflux/klarix'
const COMMAND = 'docker compose pull && docker compose up -d'

type Platform = 'unraid' | 'docker' | 'windows' | 'other'

/** An invented update answer: an update on the nightly channel is available. */
function updateStatus(platform: Platform | undefined, overrides: Record<string, unknown> = {}) {
  return {
    status: 'update_available',
    currentVersion: '2026.12.1', currentDisplay: 'v2026.12.1 α', currentChannel: 'nightly', checkChannel: 'nightly',
    checkedAt: '2026-12-01T08:00:00Z', updateAvailable: true,
    latest: {
      tag: 'v2026.12.2-nightly', version: '2026.12.2', display: 'v2026.12.2 α', channel: 'nightly', publishedAt: '2026-12-01T09:30:00Z',
      url: 'https://github.com/sushiflux/klarix/releases/tag/v2026.12.2-nightly', notes: '### Neu\n- Beispieleintrag für den Test',
    },
    ...(platform ? { platform, image: IMAGE, imageTag: 'nightly', command: platform === 'docker' ? COMMAND : null } : {}),
    ...overrides,
  }
}

/** Both the status and the manual check answer with the same invented status. */
async function mockUpdates(page: Page, body: unknown) {
  await page.route('**/api/updates', (route) => route.request().method() === 'GET'
    ? route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(body) })
    : route.continue())
  await page.route('**/api/updates/check', (route) => route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(body) }))
}

const TEXTS = {
  de: {
    locale: 'de-DE', trigger: /Neue Version verfügbar/, title: 'Updates', stepsTitle: 'So aktualisierst du', copy: 'Kopieren', copied: 'Kopiert', check: 'Nach Updates suchen',
    stepsUnraid: 'Öffne in Unraid den Docker-Tab, wähle „Check for Updates“ und klicke dann beim Container auf „Update“. Danach lädt die Seite mit der neuen Version.',
    imageUnraid: 'Beim Container muss unter „Repository“ genau dieses Image stehen, denn dieser Tag entscheidet, welche Versionen ankommen:',
    stepsDocker: 'Auf dem Docker-Host ausführen. Danach lädt die Seite mit der neuen Version.',
    imageDocker: 'In der Compose-Datei muss beim Dienst genau dieses Image stehen, denn dieser Tag entscheidet, welche Versionen ankommen:',
    stepsWindows: 'Lade den neuen Installer von der Release-Seite herunter und führe ihn auf dem Server aus. Die Daten bleiben erhalten.',
    stepsGeneric: 'Prüfe die Update-Funktion deiner Plattform',
  },
  en: {
    locale: 'en-GB', trigger: /New version available/, title: 'Updates', stepsTitle: 'How to update', copy: 'Copy', copied: 'Copied', check: 'Check for updates',
    stepsUnraid: 'In Unraid, open the Docker tab, choose "Check for Updates", then click "Update" at the container. The page then loads with the new version.',
    imageUnraid: 'The container\'s "Repository" must be exactly this image, because this tag decides which versions arrive:',
    stepsDocker: 'Run this on the Docker host. The page then loads with the new version.',
    imageDocker: 'The service in the Compose file must use exactly this image, because this tag decides which versions arrive:',
    stepsWindows: 'Download the new installer from the release page and run it on the server. Your data is kept.',
    stepsGeneric: 'Use the update function of your platform',
  },
} as const

async function openUpdateWindow(page: Page, language: 'de' | 'en'): Promise<Locator> {
  const t = TEXTS[language]
  await page.locator('.cl-update-trigger').click()
  const dialog = page.getByRole('dialog', { name: t.title })
  await expect(dialog).toBeVisible()
  await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'))
  // the window fades in with a script-driven animation that getAnimations() does not list: measure only when card and overlay are fully opaque
  await expect.poll(() => dialog.evaluate((el) => `${getComputedStyle(el).opacity}/${getComputedStyle(el.parentElement!).opacity}`)).toBe('1/1')
  return dialog
}

/** Every command line is complete (not clipped, not scrolled) and the whole window lies inside the browser window. */
async function expectComplete(dialog: Locator, expected: string[]) {
  const result = await dialog.evaluate((root) => {
    const box = root.getBoundingClientRect()
    const lines = Array.from(root.querySelectorAll<HTMLElement>('.cl-update-command code'))
    return {
      texts: lines.map((c) => c.textContent ?? ''),
      clipped: lines.filter((c) => c.scrollWidth > c.clientWidth + 1 || c.scrollHeight > c.clientHeight + 1).map((c) => c.textContent),
      outside: lines.filter((c) => { const r = c.getBoundingClientRect(); return r.left < box.left - 0.5 || r.right > box.right + 0.5 }).map((c) => c.textContent),
      ellipsis: lines.filter((c) => getComputedStyle(c).textOverflow === 'ellipsis').length,
      windowFits: box.left >= -0.5 && box.right <= document.documentElement.clientWidth + 0.5,
    }
  })
  expect(result.texts).toEqual(expected)
  expect(result.clipped, 'a command line is cut off').toEqual([])
  expect(result.outside, 'a command line leaves the window').toEqual([])
  expect(result.ellipsis).toBe(0)
  expect(result.windowFits, 'the update window fits into the browser window').toBe(true)
}

/** Boxes of the command lines and their copy buttons, which the layout snapshot does not list. */
const commandBoxes = (dialog: Locator) => dialog.locator('.cl-update-command').evaluateAll((els) =>
  els.map((el) => Array.from(el.children).map((c) => {
    const r = c.getBoundingClientRect()
    // add what every scrolled ancestor has scrolled: opening the next button may scroll the body of the window
    let scrollX = 0
    let scrollY = 0
    for (let a: HTMLElement | null = c.parentElement; a; a = a.parentElement) { scrollX += a.scrollLeft; scrollY += a.scrollTop }
    return [Math.round((r.x + scrollX) * 10) / 10, Math.round((r.y + scrollY) * 10) / 10, Math.round(r.width * 10) / 10, Math.round(r.height * 10) / 10]
  })))

for (const language of ['de', 'en'] as const) {
  for (const width of [1280, 360]) {
    const t = TEXTS[language]

    test.describe(`update window, ${language} at ${width} px`, () => {
      test.use({ locale: t.locale, viewport: { width, height: width === 360 ? 740 : 900 } })

      test('Unraid: the Unraid steps and the image with the tag of the channel, no compose command; complete, copyable, nothing moves', async ({ page, asAdmin }) => {
        await mockUpdates(page, updateStatus('unraid'))
        await asAdmin('/')
        const dialog = await openUpdateWindow(page, language)
        await expect(dialog.getByRole('heading', { name: t.stepsTitle })).toBeVisible()
        await expect(dialog.getByText(t.stepsUnraid)).toBeVisible()
        await expect(dialog.getByText(t.imageUnraid)).toBeVisible()
        await expect(dialog.locator('.cl-update-command code')).toHaveText([`${IMAGE}:nightly`])
        // the Compose way of working is not offered on Unraid
        await expect(dialog.getByText(t.stepsDocker)).toHaveCount(0)
        await expect(dialog.getByText(t.imageDocker)).toHaveCount(0)
        await expect(dialog).not.toContainText('docker compose')
        await expect(dialog).not.toContainText('image:')
        await expectComplete(dialog, [`${IMAGE}:nightly`])

        // copy: the image reference as it stands, the button changes its label inside its own box, nothing around it moves
        const before = await snapshot(page)
        const boxes = await commandBoxes(dialog)
        const copy = dialog.getByRole('button', { name: t.copy })
        await expect(copy).toHaveCount(1)
        await copy.click()
        await expect(dialog.locator('.cl-copy-btn[data-state="copied"]')).toBeVisible()
        await expect(dialog.locator('.cl-copy-btn-cell[data-active="true"]')).toHaveText(t.copied)
        expect(await pasteFromClipboard(page)).toBe(`${IMAGE}:nightly`)
        expectNothingMoved(before, await snapshot(page), 'copy: "Kopiert" replaces the label')
        expect(await commandBoxes(dialog), 'command line and copy button keep their boxes').toEqual(boxes)

        // "check for updates" answers with the same status: the window does not change
        const idle = await snapshot(page)
        const answered = page.waitForResponse((response) => new URL(response.url()).pathname === '/api/updates/check')
        await dialog.getByRole('button', { name: t.check }).click()
        await answered
        await expect(dialog.getByRole('button', { name: t.check })).toBeEnabled()
        expectNothingMoved(idle, await snapshot(page), 'manual check answered')
      })

      test('Docker: the compose command and the image line, complete, both copyable, nothing moves', async ({ page, asAdmin }) => {
        await mockUpdates(page, updateStatus('docker'))
        await asAdmin('/')
        const dialog = await openUpdateWindow(page, language)
        await expect(dialog.getByText(t.stepsDocker)).toBeVisible()
        await expect(dialog.getByText(t.imageDocker)).toBeVisible()
        await expect(dialog.getByText(t.stepsUnraid)).toHaveCount(0)
        await expect(dialog.getByText(t.imageUnraid)).toHaveCount(0)
        await expectComplete(dialog, [COMMAND, `image: ${IMAGE}:nightly`])

        const before = await snapshot(page)
        const boxes = await commandBoxes(dialog)
        const copies = dialog.getByRole('button', { name: t.copy })
        await expect(copies).toHaveCount(2)

        await copies.nth(0).click()
        await expect(dialog.locator('.cl-copy-btn[data-state="copied"]')).toBeVisible()
        expect(await pasteFromClipboard(page), 'the first button copies the command').toBe(COMMAND)
        expectNothingMoved(before, await snapshot(page), 'first copy')
        // after the confirmation the label returns, then the second line
        await expect(dialog.locator('.cl-copy-btn[data-state="idle"]')).toHaveCount(2)
        await copies.nth(1).click()
        await expect(dialog.locator('.cl-copy-btn[data-state="copied"]')).toBeVisible()
        expect(await pasteFromClipboard(page), 'the second button copies the image line as it is written in a Compose file').toBe(`image: ${IMAGE}:nightly`)
        expectNothingMoved(before, await snapshot(page), 'second copy')
        expect(await commandBoxes(dialog), 'command lines and copy buttons keep their boxes').toEqual(boxes)
      })
    })
  }
}

test.describe('update window: the other platforms and an older backend', () => {
  for (const language of ['de', 'en'] as const) {
    const t = TEXTS[language]
    test.describe(language, () => {
      test.use({ locale: t.locale })

      test('Windows shows the installer hint; "other" and an older backend without platform show the generic hint; no command, no image line', async ({ page, asAdmin }) => {
        for (const [platform, hint] of [['windows', t.stepsWindows], ['other', t.stepsGeneric], [undefined, t.stepsGeneric]] as const) {
          await page.unrouteAll({ behavior: 'ignoreErrors' })
          await mockUpdates(page, updateStatus(platform))
          await asAdmin('/')
          const dialog = await openUpdateWindow(page, language)
          await expect(dialog.getByText(hint, { exact: false })).toBeVisible()
          await expect(dialog.locator('.cl-update-command')).toHaveCount(0)
          await expect(dialog).not.toContainText('docker compose')
        }
      })

      test('a Docker answer without a command (or an Unraid answer from an older backend without image) never shows a half command', async ({ page, asAdmin }) => {
        await mockUpdates(page, updateStatus('docker', { command: null }))
        await asAdmin('/')
        let dialog = await openUpdateWindow(page, language)
        await expect(dialog.getByText(t.stepsGeneric, { exact: false })).toBeVisible()
        await expect(dialog.locator('.cl-update-command')).toHaveCount(0)

        await page.unrouteAll({ behavior: 'ignoreErrors' })
        await mockUpdates(page, updateStatus('unraid', { image: undefined, imageTag: undefined }))
        await page.reload()
        dialog = await openUpdateWindow(page, language)
        await expect(dialog.getByText(t.stepsUnraid)).toBeVisible()
        await expect(dialog.getByText(t.imageUnraid)).toHaveCount(0)
        await expect(dialog.locator('.cl-update-command')).toHaveCount(0)
      })
    })
  }
})

// Contrast in the four looks: every visible text of the window (sweep) and the parts of the steps by their real colours.
for (const theme of ['light', 'dark'] as const) {
  for (const design of ['klassisch', 'leicht'] as const) {
    test(`update window: contrast of Unraid and Docker steps, ${theme} / ${design}`, async ({ page, asAdmin }) => {
      await page.addInitScript(([th, d]) => {
        try {
          localStorage.setItem('klarix_theme', th)
          localStorage.setItem('klarix_design', d)
        } catch {
          /* documents without storage */
        }
      }, [theme, design] as const)
      const problems: string[] = []
      for (const platform of ['unraid', 'docker'] as const) {
        await page.unrouteAll({ behavior: 'ignoreErrors' })
        await mockUpdates(page, updateStatus(platform))
        await asAdmin('/')
        await expect(page.locator('html')).toHaveAttribute('data-theme', theme)
        await expect(page.locator('html')).toHaveAttribute('data-design', design)
        const dialog = await openUpdateWindow(page, 'de')
        await expect(dialog.locator('.cl-update-command')).toHaveCount(platform === 'docker' ? 2 : 1)
        // The notched window paints its surface with a pseudo-element (its own background is transparent), which the measurement does not see:
        // the real fill of that pseudo-element is copied onto the card for the measurement, so the texts are measured on the surface the user sees.
        await dialog.evaluate((card) => { card.style.background = getComputedStyle(card, '::after').backgroundColor })
        const sweep = await sweepText(page)
        expect(sweep.checked, 'texts measured').toBeGreaterThan(10)
        for (const o of sweep.offenders) problems.push(`${platform}: "${o.text}" ${o.selector} ${o.ratio}:1 < ${o.min}:1 (${o.fg} on ${o.bg})`)
        const rows = await measureElements(page, [
          { name: 'command line', selector: '.cl-update-command code', min: 4.5, kind: 'text' },
          { name: 'step text', selector: '.cl-update-steps p', min: 4.5, kind: 'text' },
          { name: 'step heading', selector: '.cl-update-steps h4', min: 4.5, kind: 'text' },
          { name: 'release link', selector: '.cl-update-link', min: 4.5, kind: 'text' },
          { name: 'copy button', selector: '.cl-update-command .cl-copy-btn', min: 4.5, kind: 'text' },
        ])
        for (const r of rows) if (r.ratio < r.min) problems.push(`${platform}: ${r.name}: ${r.ratio}:1 < ${r.min}:1 (${r.detail})`)
      }
      expect(problems, `contrast of the update window in ${theme} / ${design}`).toEqual([])
    })
  }
}
