// App-Administration -> System -> "Updates": how often the server looks for a new version (saved with the page's save bar), the channel (read only),
// the installed version, how the update is installed, "Jetzt nach Updates suchen" and "Was ist neu", and the status line with reserved height.
// The frequency is an instance-wide setting and the install kind depends on the platform the backend detects, so this file runs in the instance
// phase (alone, one worker) and puts everything back. It runs before update-install.global.spec.ts (file order).
import { ADMIN } from '../scripts/config.ts'
import { ApiClient, nextClientIp } from '../support/api.ts'
import { expectNothingMoved, fontsLoaded, snapshot } from '../support/layout.ts'
import { expect, test } from '../support/test.ts'
import { loadedAfter, successMessage } from '../support/ui.ts'
import { clearUpdateDir, emptyFeed, publishRelease, setPlatform, writeHeartbeat } from '../support/update.ts'

test.describe.configure({ mode: 'serial' })

const section = (page: import('@playwright/test').Page) => page.locator('section, .cl-admin-section', { has: page.getByRole('heading', { name: 'Updates', exact: true }) }).last()

async function adminClient(): Promise<ApiClient> {
  const admin = new ApiClient(nextClientIp(1))
  await admin.login(ADMIN.username, ADMIN.password)
  return admin
}

async function setFrequency(admin: ApiClient, value: string) {
  const headers = await admin.withStepUp(ADMIN.password)
  const current = await admin.ok<Record<string, unknown>>('GET', '/app-settings')
  await admin.ok('PUT', '/app-settings', { ...current, updateCheckFrequency: value }, headers)
}

test.afterEach(async () => {
  const admin = await adminClient()
  await setFrequency(admin, 'start')
  clearUpdateDir()
  emptyFeed()
  await setPlatform(admin, 'default')
  await expect.poll(async () => (await admin.call('GET', '/updates')).body?.platform).not.toBe('docker')
  await admin.ok('POST', '/app-settings/flush-cache')
})

const TEXTS = {
  de: {
    locale: 'de-DE', frequency: 'Automatische Suche', options: ['Beim Start und alle 12 Stunden', 'Täglich', 'Wöchentlich', 'Nur manuell'], channel: 'Kanal', channelBy: 'festgelegt durch den Image-Tag',
    version: 'Installierte Version', install: 'Installation', checkNow: 'Jetzt nach Updates suchen', whatsNew: 'Was ist neu', toSlot: 'Zum Update-Bereich',
    saved: 'Einstellungen gespeichert.', upToDate: 'Klarix ist auf dem neuesten Stand', available: 'Update verfügbar', manualOnly: 'Nur manuell', daily: 'Täglich',
    installKinds: { docker: 'Von Hand, die Schritte stehen im Update-Fenster', unraid: 'Über den Docker-Reiter von Unraid', windows: 'Mit dem neuen Installer', other: 'Keine Installation von Updates in dieser Umgebung', oneClick: 'Mit einem Klick (Updater v2026.12.12.0.88)', notReady: 'Von Hand (der Updater ist nicht bereit)' },
  },
  en: {
    locale: 'en-GB', frequency: 'Automatic check', options: ['At start and every 12 hours', 'Daily', 'Weekly', 'Manual only'], channel: 'Channel', channelBy: 'set by the image tag',
    version: 'Installed version', install: 'Installation', checkNow: 'Check for updates now', whatsNew: 'What’s new', toSlot: 'Go to the update area',
    saved: 'Settings saved.', upToDate: 'Klarix is up to date', available: 'Update available', manualOnly: 'Manual only', daily: 'Daily',
    installKinds: { docker: 'By hand, the steps are in the update window', unraid: 'Through the Docker tab of Unraid', windows: 'With the new installer', other: 'No update installation in this environment', oneClick: 'With one click (updater v2026.12.12.0.88)', notReady: 'By hand (the updater is not ready)' },
  },
} as const

for (const language of ['de', 'en'] as const) {
  const t = TEXTS[language]
  for (const width of [1280, 360]) {
    test.describe(`administration: Updates, ${language} at ${width} px`, () => {
      test.use({ locale: t.locale, viewport: { width, height: width === 360 ? 740 : 900 } })

      test('frequency, read-only channel, version, installation kind and both buttons are there; the status line holds its place', async ({ page, asAdmin }) => {
        const admin = await adminClient()
        await emptyFeed()
        await admin.ok('POST', '/app-settings/flush-cache')
        await loadedAfter(page, '/app-settings', () => asAdmin('/admin?tab=system'))
        const card = section(page)
        await expect(card).toBeVisible()

        // the frequency: four choices as one group, the default is "at start and every 12 hours"
        const group = card.getByRole('radiogroup', { name: t.frequency })
        await expect(group.getByRole('radio')).toHaveCount(4)
        for (const [index, label] of t.options.entries()) await expect(group.getByRole('radio').nth(index)).toHaveAccessibleName(label)
        await expect(group.getByRole('radio', { name: t.options[0] })).toBeChecked()

        // the channel is a fact of the installation: text, no control; the version of this build; how updates are installed
        const channel = card.locator('[data-fact="channel"]')
        await expect(channel).toContainText('Release')
        await expect(channel).toContainText(t.channelBy)
        await expect(channel.locator('code')).toHaveText('latest')
        await expect(channel.locator('input, button, select, [role="radio"], [role="switch"]')).toHaveCount(0)
        await expect(card.locator('[data-fact="version"]')).toContainText('v2026.11.12')
        const platform = (await admin.call('GET', '/updates')).body.platform as keyof typeof t.installKinds
        await expect(card.locator('[data-fact="install"]')).toHaveText(t.installKinds[platform])

        await expect(card.getByRole('button', { name: t.checkNow })).toBeEnabled()
        await expect(card.getByRole('button', { name: t.whatsNew })).toBeEnabled()
        // nothing is cut off or runs out of the card
        const overflow = await card.evaluate((el) => ({ x: el.scrollWidth - el.clientWidth, page: document.documentElement.scrollWidth - document.documentElement.clientWidth }))
        expect(overflow).toEqual({ x: 0, page: 0 })
      })

      test('"' + t.checkNow + '" shows the result in the reserved line and moves nothing; with an offer the line links to the update area', async ({ page, asAdmin }) => {
        const admin = await adminClient()
        emptyFeed()
        await admin.ok('POST', '/app-settings/flush-cache')
        await loadedAfter(page, '/app-settings', () => asAdmin('/admin?tab=system'))
        const card = section(page)
        const state = card.locator('[data-fact="state"]')
        await expect(card.getByRole('radiogroup')).toBeVisible()
        await fontsLoaded(page)
        // the page may already know the result of the check 30 s after the start; whatever it shows, a check ends in "up to date" now
        const height = (await state.boundingBox())!.height
        const lineHeight = await state.evaluate((el) => parseFloat(getComputedStyle(el).lineHeight) || parseFloat(getComputedStyle(el).fontSize) * 1.2)
        expect(height / lineHeight, 'the status line reserves two lines').toBeGreaterThanOrEqual(2)
        const before = await snapshot(page, page.locator('main'))

        await card.getByRole('button', { name: t.checkNow }).click()
        await expect(state).toContainText(t.upToDate)
        expect((await state.boundingBox())!.height, 'the line keeps its height').toBe(height)
        expectNothingMoved(before, await snapshot(page, page.locator('main')), 'a check without a result of interest')

        // a newer version is published: the same check says so and points to the place where it is installed
        publishRelease('v2026.12.40')
        await admin.ok('POST', '/app-settings/flush-cache')
        const afterFlush = await snapshot(page, page.locator('main'))
        await card.getByRole('button', { name: t.checkNow }).click()
        await expect(state).toContainText(`${t.available} · v2026.12.40`)
        await expect(state.getByRole('link', { name: t.toSlot })).toBeVisible()
        expect((await state.boundingBox())!.height).toBe(height)
        expectNothingMoved(afterFlush, await snapshot(page, page.locator('main')), 'a check that finds an update')
        await state.getByRole('link', { name: t.toSlot }).click()
        await expect(page).toHaveURL(/\/profile\?tab=help/)
        await expect(page.locator('.cl-update-slot')).toHaveAttribute('data-state', /^available/)
      })

      test('"' + t.whatsNew + '" opens the entry of the running version', async ({ page, asAdmin }) => {
        await loadedAfter(page, '/app-settings', () => asAdmin('/admin?tab=system'))
        await section(page).getByRole('button', { name: t.whatsNew }).click()
        const dialog = page.getByRole('dialog', { name: /Was ist neu|What's new|What’s new/ })
        await expect(dialog).toBeVisible()
        await expect(dialog).toContainText('v2026.11.12')
        await expect(dialog).toContainText(language === 'de' ? 'Das Dashboard zeigt eine neue Testkarte.' : 'E2E fixture entry: the dashboard shows a new test card.')
      })
    })
  }
}

test.describe('administration: Updates, saving and the platform', () => {
  test('the frequency is saved with the save bar (password first), survives F5 and is in the settings and the activity log', async ({ page, asAdmin }) => {
    const admin = await adminClient()
    await loadedAfter(page, '/app-settings', () => asAdmin('/admin?tab=system'))
    const card = section(page)
    const group = card.getByRole('radiogroup', { name: 'Automatische Suche' })
    await expect(group.getByRole('radio', { name: 'Beim Start und alle 12 Stunden' })).toBeChecked()

    await group.getByRole('radio', { name: 'Täglich' }).click()
    await expect(group.getByRole('radio', { name: 'Täglich' })).toBeChecked()
    // nothing is stored before the bar is used
    expect((await admin.ok('GET', '/app-settings')).updateCheckFrequency).toBe('start')
    await page.getByRole('button', { name: 'Speichern' }).click()
    const stepUp = page.getByRole('alertdialog', { name: 'Zur Sicherheit bestätigen' })
    await expect(stepUp).toBeVisible()
    await stepUp.getByLabel('Dein Passwort').fill(ADMIN.password)
    await stepUp.getByRole('button', { name: 'Bestätigen' }).click()
    await expect(successMessage(page, 'Einstellungen gespeichert.')).toBeVisible()
    expect((await admin.ok('GET', '/app-settings')).updateCheckFrequency).toBe('daily')

    await page.reload()
    await expect(section(page).getByRole('radiogroup', { name: 'Automatische Suche' }).getByRole('radio', { name: 'Täglich' })).toBeChecked()
    // the status of the check shows the same frequency
    expect((await admin.ok('GET', '/updates')).checkFrequency).toBe('daily')

    const log = await admin.ok<{ items: { action: string; detail: string | null }[] }>('GET', '/activity-log?action=SettingsSaved&pageSize=5')
    expect(log.items[0].detail).toContain('updateCheckFrequency')
  })

  test('"Nur manuell": the automatic check is off, the manual check still works', async () => {
    const admin = await adminClient()
    await setFrequency(admin, 'manual')
    expect((await admin.ok('GET', '/updates')).checkFrequency).toBe('manual')
    publishRelease('v2026.12.40')
    await admin.ok('POST', '/app-settings/flush-cache')
    const checked = await admin.call('POST', '/updates/check')
    expect(checked.status).toBe(200)
    expect(checked.body.status).toBe('update_available')
    expect(checked.body.checkFrequency).toBe('manual')
  })

  test('the settings API: a wrong frequency is refused with the field, the old switches are ignored, a missing member keeps the value', async () => {
    const admin = await adminClient()
    const headers = await admin.withStepUp(ADMIN.password)
    const current = await admin.ok<Record<string, unknown>>('GET', '/app-settings')
    expect(current.updateCheckFrequency).toBe('start')
    expect(current).not.toHaveProperty('updateCheckEnabled')
    expect(current).not.toHaveProperty('updateChannel')

    const bad = await admin.call('PUT', '/app-settings', { ...current, updateCheckFrequency: 'hourly' }, headers)
    expect(bad.status).toBe(400)
    expect(bad.body.code).toBe('validation_failed')
    expect(bad.body.fields.updateCheckFrequency).toBe('Die Häufigkeit muss start, daily, weekly oder manual sein.')

    // a cached older page still sends the old members: no error, no effect
    const old = await admin.call('PUT', '/app-settings', { ...current, updateCheckEnabled: false, updateChannel: 'nightly' }, headers)
    expect(old.status).toBe(200)
    expect((await admin.ok('GET', '/app-settings')).updateCheckFrequency).toBe('start')
    expect((await admin.ok('GET', '/updates')).checkChannel).toBe('release')

    await setFrequency(admin, 'weekly')
    const { updateCheckFrequency, ...withoutIt } = current
    void updateCheckFrequency
    expect((await admin.call('PUT', '/app-settings', withoutIt, headers)).status).toBe(200)
    expect((await admin.ok('GET', '/app-settings')).updateCheckFrequency, 'a missing member keeps the stored value').toBe('weekly')
  })

  test('the line "Installation" follows the platform and the updater: one click, not ready, Unraid', async ({ page, asAdmin }) => {
    const admin = await adminClient()
    const row = () => section(page).locator('[data-fact="install"]')
    clearUpdateDir()
    writeHeartbeat()
    await setPlatform(admin, 'docker')
    await loadedAfter(page, '/app-settings', () => asAdmin('/admin?tab=system'))
    await expect(row()).toHaveText(TEXTS.de.installKinds.oneClick)

    writeHeartbeat({ ready: false, notReadyCode: 'updater.docker_unreachable' })
    await page.reload()
    await expect(row()).toHaveText(TEXTS.de.installKinds.notReady)

    clearUpdateDir()
    await page.reload()
    await expect(row()).toHaveText(TEXTS.de.installKinds.docker)

    await setPlatform(admin, 'unraid')
    await page.reload()
    await expect(row()).toHaveText(TEXTS.de.installKinds.unraid)
  })
})
