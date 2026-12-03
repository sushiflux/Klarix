// The update display, driven by the demo switch (?updateDemo=<state>, built only into the "--mode e2e" frontend of this suite): the info icon of the
// top bar and the update slot of Settings -> "Hilfe und Info" in every state, German and English, with invented data and no server involved.
// States, texts and marks: plan update-per-klick-plan section 3. Rigid layout ("nothing moves"), exactly one filled button, the update window
// that opens only from the slot and survives F5, the demo install run, a non-administrator who sees nothing, and the demo itself (gallery).
import type { Page } from '@playwright/test'
import { BROWSER_SECURE_URL } from '../scripts/config.ts'
import { fontsLoaded } from '../support/layout.ts'
import { DEMO_NEW, DEMO_OLD, DEMO_STATES, DESKTOP_GALLERY, TEXTS, demoPath, type DemoState } from '../support/update.ts'
import { expect, test } from '../support/test.ts'
import { errorNotice, pasteFromClipboard } from '../support/ui.ts'

const info = (page: Page) => page.locator('[data-hint="info"]')
const slot = (page: Page) => page.locator('.cl-update-slot')
const window_ = (page: Page) => page.getByRole('dialog')

/** Opens a demo state and waits until the demo data is in (the module sets this attribute on <html> once it has loaded). */
async function openDemo(page: Page, key: string, extra = '', path?: string) {
  await page.goto(path ?? demoPath(key, extra))
  await expect(page.locator('html')).toHaveAttribute('klarix-update-demo', key)
  await fontsLoaded(page)
}

interface Rect { x: number; y: number; w: number; h: number }

/** Boxes of the parts of the slot (absolute page coordinates and relative to the slot), null for a part this state does not draw. */
async function slotGeometry(page: Page, scope = '.cl-update-slot') {
  return page.evaluate((root) => {
    const slot = document.querySelector(root)!
    const base = slot.getBoundingClientRect()
    const box = (selector: string) => {
      const el = slot.querySelector(selector)
      if (!el) return null
      const r = el.getBoundingClientRect()
      return {
        abs: { x: r.x, y: r.y, w: r.width, h: r.height },
        rel: { x: r.x - base.x, y: r.y - base.y, w: r.width, h: r.height },
      }
    }
    const st = slot.querySelector('.cl-update-slot-st')!
    const dt = slot.querySelector('.cl-update-slot-dt')!
    return {
      slot: { x: base.x, y: base.y, w: base.width, h: base.height },
      ico: box('.cl-update-slot-ico'),
      status: box('.cl-update-slot-st'),
      detail: box('.cl-update-slot-dt'),
      mainCell: box('.cl-update-slot-main'),
      bar: box('.cl-update-bar'),
      pct: box('.cl-update-pct'),
      check: box('[data-act="check"]'),
      // text that does not fit its box would grow it or be cut off: both are wrong
      textOverflow: {
        status: [st.scrollWidth - st.clientWidth, st.scrollHeight - st.clientHeight],
        detail: [dt.scrollWidth - dt.clientWidth, dt.scrollHeight - dt.clientHeight],
      },
      page: { scrollWidth: document.documentElement.scrollWidth, clientWidth: document.documentElement.clientWidth },
    }
  }, scope)
}
type Geometry = Awaited<ReturnType<typeof slotGeometry>>

const near = (a: Rect, b: Rect) => Math.abs(a.x - b.x) <= 0.5 && Math.abs(a.y - b.y) <= 0.5 && Math.abs(a.w - b.w) <= 0.5 && Math.abs(a.h - b.h) <= 0.5
const fmt = (r: Rect | null | undefined) => (r ? `${r.x.toFixed(1)},${r.y.toFixed(1)} ${r.w.toFixed(1)}x${r.h.toFixed(1)}` : 'none')

/** What differs between two geometries; `absolute` also compares the position on the page (same page, different state). */
function differences(label: string, ref: Geometry, now: Geometry, absolute: boolean): string[] {
  const out: string[] = []
  const compare = (name: string, a: Rect | undefined | null, b: Rect | undefined | null) => {
    if (!a || !b) return
    if (!near(a, b)) out.push(`${label}: ${name} ${fmt(a)} -> ${fmt(b)}`)
  }
  // side by side (gallery) the slots stand at different places: then only the size counts
  compare('slot', absolute ? ref.slot : { ...ref.slot, x: 0, y: 0 }, absolute ? now.slot : { ...now.slot, x: 0, y: 0 })
  for (const part of ['ico', 'status', 'detail', 'mainCell', 'bar', 'pct', 'check'] as const) {
    const a = ref[part]
    const b = now[part]
    compare(part, a && (absolute ? a.abs : a.rel), b && (absolute ? b.abs : b.rel))
  }
  if (now.textOverflow.status[0] > 0 || now.textOverflow.status[1] > 0) out.push(`${label}: the status line does not fit its box ${now.textOverflow.status}`)
  if (now.textOverflow.detail[0] > 0 || now.textOverflow.detail[1] > 0) out.push(`${label}: the detail text does not fit its two reserved lines ${now.textOverflow.detail}`)
  if (now.page.scrollWidth > now.page.clientWidth) out.push(`${label}: the page is wider than the window (${now.page.scrollWidth} > ${now.page.clientWidth})`)
  return out
}

// ── Every state: icon, mark, texts, buttons ───────────────────────────────────────────────────────────────────────────

for (const language of ['de', 'en'] as const) {
  const t = TEXTS[language]

  test.describe(`states of the info icon and the slot, ${language}`, () => {
    test.use({ locale: t.locale })

    test('every state shows the right icon mark, tooltip, aria-label, status line and exactly the right filled button', async ({ page, asNewUser }) => {
      test.setTimeout(120_000)
      await asNewUser({ role: 'Administrator', path: '/' })
      const problems: string[] = []
      const check = async (what: string, run: () => Promise<void>) => {
        try {
          await run()
        } catch (error) {
          problems.push(`${what}: ${String(error).split('\n').slice(0, 3).join(' | ')}`)
        }
      }

      for (const d of DEMO_STATES) {
        await openDemo(page, d.key)
        await check(`${d.key}: icon and slot state`, async () => {
          await expect(info(page)).toHaveAttribute('data-state', d.state)
          await expect(info(page)).toHaveAttribute('data-mark', d.mark)
          await expect(slot(page)).toHaveAttribute('data-state', d.state)
        })
        await check(`${d.key}: aria-label of the icon`, async () => {
          await expect(info(page)).toHaveAttribute('aria-label', d.label[language])
        })
        await check(`${d.key}: tooltip of the icon`, async () => {
          await info(page).hover()
          await expect(page.getByRole('tooltip')).toHaveText(d.label[language])
          await page.mouse.move(600, 600)
          await expect(page.getByRole('tooltip')).toHaveCount(0)
        })
        await check(`${d.key}: status line`, async () => {
          const line = slot(page).locator('.cl-update-slot-st')
          if (typeof d.status[language] === 'string') await expect(line).toHaveText(d.status[language] as string)
          else await expect(line).toHaveText(d.status[language] as RegExp)
        })
        await check(`${d.key}: exactly the right button is filled`, async () => {
          const filled = slot(page).locator('.cl-btn-primary')
          await expect(filled).toHaveCount(d.filled === 'none' ? 0 : 1)
          if (d.filled === 'check') await expect(slot(page).locator('[data-act="check"]')).toHaveClass(/cl-btn-primary/)
          if (d.filled === 'main') await expect(slot(page).locator('[data-act="main"]')).toHaveClass(/cl-btn-primary/)
          // the main action exists exactly where the state has a window to open
          await expect(slot(page).locator('[data-act="main"]')).toHaveCount(d.hasWindow && d.state !== 'succeeded' ? 1 : 0)
        })
        await check(`${d.key}: "${t.check}"`, async () => {
          const button = slot(page).locator('[data-act="check"]')
          await expect(button).toHaveText(t.check)
          if (d.checkEnabled) await expect(button).not.toHaveAttribute('aria-disabled', 'true')
          else if (d.state === 'checking') await expect(button).toHaveAttribute('aria-busy', 'true')
          else await expect(button).toHaveAttribute('aria-disabled', 'true')
        })
        await check(`${d.key}: the mark is drawn as the state says`, async () => {
          const dots = d.mark === 'dot' || d.mark === 'ring-dot' || d.mark === 'ring-spin-dot' ? 1 : 0
          await expect(info(page).locator('.cl-update-mark-dot')).toHaveCount(dots)
          await expect(info(page).locator('.cl-update-mark-ring')).toHaveCount(d.mark === 'ring-dot' || d.mark === 'ring-spin-dot' ? 1 : 0)
          await expect(info(page).locator('.cl-update-mark-ring--spin')).toHaveCount(d.mark === 'ring-spin-dot' ? 1 : 0)
          await expect(info(page).locator('.cl-update-mark-warn')).toHaveCount(d.mark === 'warn' ? 1 : 0)
        })
      }
      expect(problems, `states of the update display in ${language}`).toEqual([])
    })

    test('the ring of the installing state fills with the progress', async ({ page, asNewUser }) => {
      await asNewUser({ role: 'Administrator', path: '/' })
      await openDemo(page, 'installing')
      const filled = await info(page).locator('.cl-update-mark-prog').getAttribute('stroke-dasharray')
      const [drawn, whole] = filled!.split(' ').map(Number)
      // the demo run stands at 28 %
      expect(drawn / whole, 'the drawn part of the ring is the progress').toBeCloseTo(0.28, 2)
      await expect(slot(page).getByRole('progressbar')).toHaveAttribute('aria-valuenow', '28')
      await expect(slot(page).locator('.cl-update-pct')).toHaveText('28 %')
    })
  })
}

// ── Rigid layout ("nothing moves") ────────────────────────────────────────────────────────────────────────────────────

for (const language of ['de', 'en'] as const) {
  const t = TEXTS[language]
  for (const width of [360, 1280]) {
    test.describe(`the slot is rigid, ${language} at ${width} px`, () => {
      test.use({ locale: t.locale, viewport: { width, height: width === 360 ? 740 : 900 } })

      test('every state has the same slot box, and "' + t.check + '" and everything on the page stay at the same coordinates', async ({ page, asNewUser }) => {
        test.setTimeout(120_000)
        await asNewUser({ role: 'Administrator', path: '/' })
        let ref: Geometry | null = null
        let refPage: Record<string, Rect> | null = null
        const problems: string[] = []
        for (const d of DEMO_STATES) {
          await openDemo(page, d.key)
          await expect(slot(page)).toHaveAttribute('data-state', d.state)
          // the version label beside "What's new" arrives with its own request and widens that row: measure when it is there
          await expect(page.locator('.cl-set-version')).toHaveText(/\S/)
          const geometry = await slotGeometry(page)
          // the rest of the page does not move either: headings and controls above and below the slot
          const around = await page.evaluate(() => {
            const out: Record<string, Rect> = {}
            const take = (name: string, el: Element | null) => {
              if (!el) return
              const r = el.getBoundingClientRect()
              out[name] = { x: r.x, y: r.y, w: r.width, h: r.height }
            }
            take('page title', document.querySelector('.cl-page-title'))
            take('tab bar', document.querySelector('[role="radiogroup"]'))
            take('updates heading', document.querySelector('#cl-set-updates-h'))
            take('links', document.querySelector('.cl-update-links'))
            take('help heading', document.querySelector('[data-hint="account-helper"] h2, [data-hint="account-helper"] .cl-set-h'))
            const buttons = Array.from(document.querySelectorAll('.cl-set-panel .cl-btn, main .cl-set-section .cl-btn')).filter((b) => !b.closest('.cl-update-slot'))
            buttons.slice(0, 3).forEach((b, i) => take(`button ${i}`, b))
            return out
          })
          if (!ref || !refPage) {
            ref = geometry
            refPage = around
            continue
          }
          problems.push(...differences(`${d.key} against ${DEMO_STATES[0].key}`, ref, geometry, true))
          for (const [name, box] of Object.entries(around)) {
            if (refPage[name] && !near(refPage[name], box)) problems.push(`${d.key}: ${name} moved ${fmt(refPage[name])} -> ${fmt(box)}`)
          }
        }
        expect(problems, `the slot or the page moved between states (${language}, ${width} px)`).toEqual([])
      })

      test('the gallery: all states side by side have one box, one place for "' + t.check + '" and one icon size', async ({ page, asNewUser }) => {
        await asNewUser({ role: 'Administrator', path: '/' })
        await openDemo(page, 'gallery')
        await expect(page.locator('[data-demo-state]')).toHaveCount(DEMO_STATES.length + DESKTOP_GALLERY.length)
        const geometries: { key: string; g: Geometry; icon: Rect }[] = []
        for (const cell of await page.locator('[data-demo-state]').all()) {
          const key = (await cell.getAttribute('data-demo-state'))!
          const scope = `[data-demo-state="${key}"] .cl-update-slot`
          const g = await slotGeometry(page, scope)
          const icon = await cell.locator('.cl-info-icon').evaluate((e) => {
            const r = e.getBoundingClientRect()
            return { x: r.x, y: r.y, w: r.width, h: r.height }
          })
          geometries.push({ key, g, icon })
        }
        const problems: string[] = []
        const [first, ...rest] = geometries
        for (const other of rest) {
          problems.push(...differences(`${other.key} against ${first.key}`, first.g, other.g, false))
          if (Math.abs(other.icon.w - first.icon.w) > 0.5 || Math.abs(other.icon.h - first.icon.h) > 0.5) problems.push(`${other.key}: the icon is ${other.icon.w}x${other.icon.h}`)
        }
        expect(first.icon.w, 'the top bar button is 48 px wide').toBe(48)
        expect(first.icon.h, 'the top bar button is 48 px high').toBe(48)
        expect(problems, `the gallery slots differ (${language}, ${width} px)`).toEqual([])
      })
    })
  }
}

test.describe('a click moves nothing', () => {
  test('"Nach Updates suchen" in the demo: spinner in the same box, then the result, nothing moves', async ({ page, asNewUser }) => {
    await asNewUser({ role: 'Administrator', path: '/' })
    await openDemo(page, 'unknown')
    await expect(slot(page)).toHaveAttribute('data-state', 'unknown')
    const before = await slotGeometry(page)
    await slot(page).locator('[data-act="check"]').click()
    await expect(slot(page)).toHaveAttribute('data-state', 'checking')
    await expect(slot(page).locator('[data-act="check"]')).toHaveAttribute('aria-busy', 'true')
    // the label stays in the box (invisible under the spinner), so the width does not change
    expect(differences('checking', before, await slotGeometry(page), true)).toEqual([])
    await expect(slot(page)).toHaveAttribute('data-state', 'up-to-date')
    expect(differences('up to date', before, await slotGeometry(page), true)).toEqual([])
    await expect(slot(page).locator('.cl-update-slot-st')).toHaveText('Klarix ist auf dem neuesten Stand')
  })

  test('the demo install: confirm dialog of its own, then installing, restarting, succeeded in the same box', async ({ page, asNewUser }) => {
    test.setTimeout(90_000)
    await asNewUser({ role: 'Administrator', path: '/' })
    await openDemo(page, 'available')
    const before = await slotGeometry(page)
    await slot(page).locator('[data-act="main"]').click()
    await window_(page).getByRole('button', { name: 'Aktualisieren', exact: true }).click()
    // an own confirm dialog (the guard of the suite fails the test on window.confirm), "Abbrechen" first, then "Aktualisieren"
    const confirm = page.getByRole('alertdialog', { name: 'Klarix jetzt aktualisieren?' })
    await expect(confirm).toBeVisible()
    await expect(confirm).toContainText('Geht etwas schief, kommen die alte Version und ihre Daten von selbst zurück.')
    await confirm.getByRole('button', { name: 'Aktualisieren', exact: true }).click()
    // the window stays; close it to look at the slot
    await expect(window_(page).getByRole('heading', { name: /Update wird installiert/ })).toBeVisible()
    await window_(page).getByRole('button', { name: 'Schließen' }).first().click()
    await expect(window_(page)).toHaveCount(0)
    const problems: string[] = []
    for (const state of ['installing', 'restarting', 'succeeded']) {
      await expect(slot(page)).toHaveAttribute('data-state', state, { timeout: 15_000 })
      problems.push(...differences(state, before, await slotGeometry(page), true))
      await expect(info(page)).toHaveAttribute('data-state', state)
    }
    expect(problems, 'the slot moved while the demo installed').toEqual([])
    await expect(slot(page).locator('.cl-update-slot-st')).toHaveText(`Aktualisiert auf ${DEMO_NEW}`)
  })
})

// ── The window ────────────────────────────────────────────────────────────────────────────────────────────────────────

test.describe('the update window', () => {
  test('opens only from the slot, keeps ?dialog=update in the URL and survives F5; "Später" and Esc close it', async ({ page, asNewUser }) => {
    await asNewUser({ role: 'Administrator', path: '/' })
    await openDemo(page, 'available')
    await expect(window_(page)).toHaveCount(0)

    await slot(page).locator('[data-act="main"]').click()
    const dialog = page.getByRole('dialog', { name: 'Update verfügbar' })
    await expect(dialog).toBeVisible()
    await expect(page).toHaveURL(/dialog=update/)
    await expect(dialog).toContainText(DEMO_OLD)
    await expect(dialog).toContainText(DEMO_NEW)
    await expect(dialog).toContainText('Neu in dieser Version')
    await expect(dialog.getByRole('button', { name: 'Später' })).toBeVisible()
    // the main action holds the focus (not a link of the body)
    await expect(dialog.getByRole('button', { name: 'Aktualisieren', exact: true })).toBeFocused()

    await page.reload()
    await expect(page.getByRole('dialog', { name: 'Update verfügbar' })).toBeVisible()
    await expect(page).toHaveURL(/dialog=update/)

    await page.getByRole('dialog').getByRole('button', { name: 'Später' }).click()
    await expect(window_(page)).toHaveCount(0)
    await expect(page).not.toHaveURL(/dialog=update/)

    await slot(page).locator('[data-act="main"]').click()
    await expect(page.getByRole('dialog', { name: 'Update verfügbar' })).toBeVisible()
    await page.keyboard.press('Escape')
    await expect(window_(page)).toHaveCount(0)
    await expect(page).not.toHaveURL(/dialog=update/)
  })

  test('there is no window anywhere else: not from the top bar, not on another page, not for a state without one', async ({ page, asNewUser }) => {
    await asNewUser({ role: 'Administrator', path: '/' })
    // another page with the window address: nothing opens
    await openDemo(page, 'available', '', '/accounts?updateDemo=available&dialog=update')
    await expect(page.getByRole('heading', { name: 'Konten', level: 1 })).toBeVisible()
    await expect(window_(page)).toHaveCount(0)
    // the "i" leads to the page, it does not open a window
    await info(page).click()
    await expect(page).toHaveURL(/\/profile\?tab=help/)
    await expect(page.getByRole('heading', { name: 'Hilfe und Info' }).or(page.getByRole('radio', { name: 'Hilfe und Info' }))).toBeVisible()
    await expect(window_(page)).toHaveCount(0)
    // a state that has no window cleans the address up instead of showing one
    await openDemo(page, 'up-to-date', '&dialog=update')
    await expect(slot(page)).toHaveAttribute('data-state', 'up-to-date')
    await expect(page).not.toHaveURL(/dialog=update/)
    await expect(window_(page)).toHaveCount(0)
  })

  test('"Alle Änderungen anzeigen" lists the offered entry (open) and the shipped history, newest first', async ({ page, asNewUser }) => {
    await asNewUser({ role: 'Administrator', path: '/' })
    await openDemo(page, 'available', '&dialog=update')
    await page.getByRole('dialog', { name: 'Update verfügbar' }).getByRole('button', { name: 'Alle Änderungen anzeigen' }).click()
    const all = page.getByRole('dialog', { name: 'Alle Änderungen' })
    await expect(all).toBeVisible()
    const heads = all.locator('.cl-whatsnew-entry-head .cl-whatsnew-entry-version')
    await expect(heads).toHaveText([`${DEMO_NEW} (α)`, `${DEMO_OLD} (α)`, 'v2026.12.9.0.40 (α)'])
    // the newest starts open, with the word of the category (never colour alone)
    await expect(all.getByText('Konten lassen sich jetzt mit einer eigenen Farbe markieren.')).toBeVisible()
    await expect(all.getByText('Neu', { exact: true }).first()).toBeVisible()
    await all.locator('.cl-whatsnew-entry-head', { hasText: 'v2026.12.9.0.40' }).click()
    await expect(all.getByText('Konten können archiviert werden.')).toBeVisible()
  })

  for (const key of ['rolled-back', 'recovery-skipped', 'not-installed', 'rollback-failed', 'check-failed']) {
    // @headless: the copy button writes the real clipboard, which a visible run never touches (see playwright.config.ts)
    test(`${key}: the complete message is shown, copyable, with its error code`, { tag: '@headless' }, async ({ page, asNewUser }) => {
      await asNewUser({ role: 'Administrator', path: '/' })
      await openDemo(page, key, '&dialog=update')
      const notice = errorNotice(page)
      await expect(notice).toBeVisible()
      const messages: Record<string, { code: string; text: string; copied: string }> = {
        'rolled-back': { code: 'updater.health_timeout', text: 'Die neue Version war nach 300 Sekunden nicht gesund. Die alte Version und ihre Daten wurden wiederhergestellt.', copied: 'klarix.db.failed-20261201140742' },
        'recovery-skipped': { code: 'updater.recovery_skipped', text: 'Der Updater wurde mitten im Update gestoppt und hat beim Neustart nichts zurückgesetzt, weil Klarix inzwischen von Hand geändert wurde oder zu lange weiterlief (installation_changed). Klarix läuft so, wie es jetzt eingerichtet ist. Was vom Update übrig ist und wie du es entfernst, steht im Protokoll des Updaters.', copied: 'left over: image klarix-rollback' },
        'not-installed': { code: 'updater.disk_space', text: 'Zu wenig Platz für die Sicherung: 3600 MB nötig, 2400 MB frei. Es wurde nichts verändert.', copied: '/backups: 2400 MB free' },
        'rollback-failed': { code: 'updater.rollback_failed', text: 'Die Wiederherstellung ist fehlgeschlagen (die SQLite-Sicherung konnte nicht zurückgespielt werden). Klarix braucht deine Hilfe: die genauen Schritte stehen im Protokoll des Updaters.', copied: 'db restore klarix-2026.12.11.0.5067-to-2026.12.12.0.88-20261201-140512.db' },
        'check-failed': { code: 'update.check_failed', text: 'Die Update-Suche ist fehlgeschlagen: GitHub antwortet nicht (Zeitüberschreitung nach 10 Sekunden). Prüfe die Internetverbindung des Servers.', copied: 'timeout (10 s)' },
      }
      const expected = messages[key]
      await expect(notice).toContainText(expected.code)
      // complete: the whole sentence is there and nothing is cut off by the box
      await expect(notice.locator('.cl-notice-message')).toHaveText(expected.text)
      const cut = await notice.locator('.cl-notice-message').evaluate((e) => ({ x: e.scrollWidth - e.clientWidth, y: e.scrollHeight - e.clientHeight }))
      expect(cut, 'the message is not cut off').toEqual({ x: 0, y: 0 })
      await notice.getByRole('button', { name: 'Kopieren' }).click()
      await expect(notice.locator('.cl-copy-btn[data-state="copied"]')).toBeVisible()
      const report = await pasteFromClipboard(page)
      expect(report).toContain(expected.code)
      expect(report).toContain(expected.text)
      expect(report, 'the copy carries the technical details').toContain(expected.copied)
      expect(report).toMatch(/Fehler-ID: 9C41D0A7B2/)
    })
  }

  test('a manual state shows the steps of its platform with copy buttons and offers no install button', async ({ page, asNewUser }) => {
    await asNewUser({ role: 'Administrator', path: '/' })
    for (const [key, text, copy] of [
      ['available-manual', 'docker compose pull && docker compose up -d', true],
      ['available-unraid', 'Docker-Reiter', true],
    ] as const) {
      await openDemo(page, key, '&dialog=update')
      const dialog = page.getByRole('dialog', { name: 'Update verfügbar' })
      await expect(dialog, key).toBeVisible()
      await expect(dialog.locator('.cl-update-manual'), key).toContainText(text)
      expect(await dialog.getByRole('button', { name: 'Kopieren' }).count() > 0, `${key}: copy button`).toBe(copy)
      await expect(dialog.getByRole('button', { name: 'Aktualisieren', exact: true }), key).toHaveCount(0)
      // the pointer to the updater log shows for the Docker steps only
      await expect(dialog.locator('[data-hint="updater-log-hint"]'), key).toHaveCount(key === 'available-manual' ? 1 : 0)
    }
    await openDemo(page, 'updater-denied', '&dialog=update')
    await expect(window_(page).locator('[data-hint="updater-log-hint"]'), 'updater-denied').toHaveCount(0)
  })

  // The note is part of the panel, complete and inside the window, in both languages and at both widths
  for (const language of ['de', 'en'] as const) {
    test.describe(`updater log note, ${language}`, () => {
      test.use({ locale: TEXTS[language].locale })
      for (const width of [1280, 360]) {
        test(`is complete and copyable at ${width} px`, async ({ page, asNewUser }) => {
          await page.setViewportSize({ width, height: 900 })
          await asNewUser({ role: 'Administrator', path: '/' })
          await openDemo(page, 'available-manual', '&dialog=update')
          const note = window_(page).locator('[data-hint="updater-log-hint"]')
          await expect(note).toBeVisible()
          await expect(note.locator('p')).toContainText(language === 'de' ? 'Abschnitt 16.8' : 'section 16.8')
          await expect(note.locator('code')).toHaveText('docker compose logs updater')
          const m = await note.evaluate((e) => {
            const p = e.querySelector('p')!
            const r = e.getBoundingClientRect(), d = document.querySelector('[role="dialog"]')!.getBoundingClientRect()
            return { cut: [p.scrollWidth - p.clientWidth, p.scrollHeight - p.clientHeight], inside: r.left >= d.left - 0.5 && r.right <= d.right + 0.5, page: [document.documentElement.scrollWidth, document.documentElement.clientWidth] }
          })
          expect(m.cut).toEqual([0, 0])
          expect(m.inside).toBe(true)
          expect(m.page[0]).toBeLessThanOrEqual(m.page[1])
        })
      }
    })
  }

  // The exchange folder of the updater is not readable (PUID/PGID differ): the window shows the full hint and the command to copy, in both languages
  for (const language of ['de', 'en'] as const) {
    const hint = {
      de: 'Klarix darf den Austauschordner des Updaters nicht lesen. Der Updater läuft möglicherweise einwandfrei. Meist haben Klarix und der Updater unterschiedliche PUID oder PGID. Beide kommen aus der .env und müssen gleich sein. Prüfe sie dort und starte beide Dienste neu:',
      en: "Klarix is not allowed to read the updater's exchange folder. The updater may be running fine. Usually Klarix and the updater have a different PUID or PGID. Both come from the .env file and must be the same. Check them there and restart both services:",
    }[language]
    test.describe(`updater-denied hint, ${language}`, () => {
      test.use({ locale: TEXTS[language].locale })

      for (const width of [1280, 360]) {
        // @headless: the copy button writes the real clipboard, which a visible run never touches (see playwright.config.ts)
        test(`the full hint and a copyable command are shown at ${width} px`, { tag: '@headless' }, async ({ page, asNewUser }) => {
          await page.setViewportSize({ width, height: 900 })
          await asNewUser({ role: 'Administrator', path: '/' })
          await openDemo(page, 'updater-denied', '&dialog=update')
          const dialog = window_(page)
          await expect(dialog).toBeVisible()
          const note = dialog.locator('[data-hint="updater-access-denied"]')
          await expect(note).toBeVisible()
          await expect(note).toHaveAttribute('role', 'note')
          // complete: the whole text is there and no box cuts it off
          await expect(note.locator('p')).toHaveText(hint)
          const cut = await note.evaluate((e) => {
            const p = e.querySelector('p')!
            return { hint: [e.scrollWidth - e.clientWidth, e.scrollHeight - e.clientHeight], text: [p.scrollWidth - p.clientWidth, p.scrollHeight - p.clientHeight] }
          })
          expect(cut, 'the hint is not cut off').toEqual({ hint: [0, 0], text: [0, 0] })
          // the hint stays inside the window and the window inside the page
          const boxes = await page.evaluate(() => {
            const note = document.querySelector('[data-hint="updater-access-denied"]')!.getBoundingClientRect()
            const dlg = document.querySelector('[role="dialog"]')!.getBoundingClientRect()
            return { noteLeft: note.left, noteRight: note.right, dlgLeft: dlg.left, dlgRight: dlg.right, page: [document.documentElement.scrollWidth, document.documentElement.clientWidth] }
          })
          expect(boxes.noteLeft).toBeGreaterThanOrEqual(boxes.dlgLeft - 0.5)
          expect(boxes.noteRight).toBeLessThanOrEqual(boxes.dlgRight + 0.5)
          expect(boxes.page[0], 'the page is not wider than the window').toBeLessThanOrEqual(boxes.page[1])
          // the command to copy
          await expect(note.locator('code')).toHaveText('docker compose up -d')
          await note.getByRole('button', { name: language === 'de' ? 'Kopieren' : 'Copy' }).click()
          await expect(note.locator('.cl-copy-btn[data-state="copied"]')).toBeVisible()
          expect(await pasteFromClipboard(page)).toBe('docker compose up -d')
          // it is still a manual state: no install button
          await expect(dialog.getByRole('button', { name: language === 'de' ? 'Aktualisieren' : 'Update', exact: true })).toHaveCount(0)
        })
      }
    })
  }
})

// ── Not for everybody ─────────────────────────────────────────────────────────────────────────────────────────────────

test.describe('a user who is not an administrator', () => {
  test('sees the plain icon in every demo state, no dot, no slot and no request to the update API', async ({ page, asNewUser }) => {
    const requests: string[] = []
    page.on('request', (request) => {
      if (new URL(request.url()).pathname.startsWith('/api/updates')) requests.push(`${request.method()} ${request.url()}`)
    })
    await asNewUser({ path: '/' })
    for (const key of ['available', 'installing', 'restarting', 'check-failed', 'rollback-failed']) {
      // the demo switch belongs to administrators: nothing is switched on, so there is no demo attribute either
      await page.goto(demoPath(key))
      await expect(page.getByRole('heading', { name: 'Einstellungen', level: 1 })).toBeVisible()
      await expect(info(page)).toHaveAttribute('data-state', 'hidden')
      await expect(info(page)).toHaveAttribute('data-mark', 'plain')
      await expect(info(page)).toHaveAttribute('aria-label', 'Info')
      await expect(info(page).locator('.cl-update-mark, .cl-update-mark-dot, .cl-update-mark-ring')).toHaveCount(0)
      await expect(page.locator('.cl-update-slot, [data-hint="update-slot"]')).toHaveCount(0)
      await expect(page.getByRole('heading', { name: 'Updates', exact: true })).toHaveCount(0)
      await expect(page.locator('html')).not.toHaveAttribute('klarix-update-demo', /.*/)
    }
    // the page itself (version, help, licences) is still there for everybody
    await expect(page.getByRole('heading', { name: /Über Klarix/ })).toBeVisible()
    expect(requests, 'a normal user never asks the update API').toEqual([])
  })

  test('opening the window address shows no window', async ({ page, asNewUser }) => {
    await asNewUser({ path: '/' })
    await page.goto(demoPath('available', '&dialog=update'))
    await expect(page.getByRole('heading', { name: 'Einstellungen', level: 1 })).toBeVisible()
    await expect(window_(page)).toHaveCount(0)
  })
})

// ── Motion ────────────────────────────────────────────────────────────────────────────────────────────────────────────

test.describe('motion', () => {
  test('the ring of the restart turns, and stands still with reduced motion (also the sliding bar)', async ({ page, asNewUser }) => {
    await asNewUser({ role: 'Administrator', path: '/' })
    const animationOf = (selector: string) => page.locator(selector).first().evaluate((e) => {
      const s = getComputedStyle(e)
      return { name: s.animationName, running: e.getAnimations().some((a) => a.playState === 'running') }
    })

    await openDemo(page, 'restarting')
    await expect(info(page)).toHaveAttribute('data-mark', 'ring-spin-dot')
    expect(await animationOf('[data-hint="info"] .cl-update-mark-ring--spin'), 'the ring turns by default').toEqual({ name: 'spin', running: true })
    expect((await animationOf('.cl-update-bar--ind i')).running, 'the bar slides by default').toBe(true)

    await page.emulateMedia({ reducedMotion: 'reduce' })
    expect(await animationOf('[data-hint="info"] .cl-update-mark-ring--spin'), 'the ring stands still with reduced motion').toEqual({ name: 'none', running: false })
    // Switching the preference starts one transition of 0.00001 s on the bar (the global reduced-motion rule); it is still listed for a moment in a window that
    // paints, so the bar is polled until nothing runs any more. A bar that keeps sliding never settles and fails.
    await expect.poll(async () => (await animationOf('.cl-update-bar--ind i')).running, { message: 'the bar stands still with reduced motion' }).toBe(false)
    // the ring is still there, as a static mark
    await expect(info(page).locator('.cl-update-mark-ring')).toBeVisible()
    await expect(info(page).locator('.cl-update-mark-dot')).toBeVisible()
  })
})

// ── The demo itself ───────────────────────────────────────────────────────────────────────────────────────────────────

// @headless: another origin than the one the shared context of a visible run has (see playwright.config.ts)
test.describe('the gallery', { tag: '@headless' }, () => {
  // The page under localhost, which a browser trusts over plain http: on the container address it logs a notice about the response headers of every page
  test.use({ baseURL: BROWSER_SECURE_URL })

  test('renders every state without a console error, each with the state its name says', async ({ page, asNewUser }) => {
    const errors: string[] = []
    page.on('console', (message) => {
      if (message.type() === 'error') errors.push(message.text())
    })
    await asNewUser({ role: 'Administrator', path: '/' })
    await openDemo(page, 'gallery')
    await expect(page.locator('[data-demo-state]')).toHaveCount(DEMO_STATES.length + DESKTOP_GALLERY.length)
    const byKey = new Map<string, DemoState>(DEMO_STATES.map((d) => [d.key, d]))
    for (const cell of await page.locator('[data-demo-state]').all()) {
      const key = (await cell.getAttribute('data-demo-state'))!
      const desktop = DESKTOP_GALLERY.find((d) => d.key === key)
      if (desktop) {
        await expect(cell.locator('.cl-update-slot'), key).toHaveAttribute('data-state', desktop.state)
        continue
      }
      const def = byKey.get(key)
      expect(def, `the gallery shows an unknown state ${key}`).toBeTruthy()
      await expect(cell.locator('.cl-update-slot'), key).toHaveAttribute('data-state', def!.state)
      await expect(cell.locator('.cl-info-icon'), key).toHaveAttribute('data-mark', def!.mark)
      await expect(cell.locator('.cl-info-icon'), key).toHaveAttribute('aria-label', def!.label.de)
    }
    // the gallery is for looking at: no clickable action runs anything (the buttons are inert)
    expect(errors, 'console errors while rendering the gallery').toEqual([])
  })

  test('the gallery follows the language', async ({ page, asNewUser }) => {
    await asNewUser({ role: 'Administrator', path: '/' })
    await openDemo(page, 'gallery')
    await expect(page.locator('[data-demo-state="up-to-date"] .cl-update-slot-st')).toHaveText('Klarix ist auf dem neuesten Stand')
    await page.locator('.cl-usergroup .cl-usergroup-name').click()
    await page.getByRole('radio', { name: 'EN' }).click()
    await expect(page.locator('[data-demo-state="up-to-date"] .cl-update-slot-st')).toHaveText('Klarix is up to date')
    await expect(page.locator('[data-demo-state="up-to-date"] [data-act="check"]')).toHaveText('Check for updates')
  })
})
