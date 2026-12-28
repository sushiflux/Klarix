// Case 12: a data folder that is not Klarix's alone. The program refuses to start with its own dialog (code, folder, entry, what to do) and leaves the
// folder exactly as it was: no log, no keys, no changed rights. The self test refuses as well. Then the way out the dialog describes is walked for real:
// Klarix's files are moved to a folder of their own and the program runs there with the same data and the same keys.
import { spawn, spawnSync } from 'node:child_process'
import { existsSync, mkdirSync, readdirSync, readFileSync, renameSync, statSync, writeFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { test } from '@playwright/test'
import { ADMIN, EXE } from '../support/config.ts'
import { Program, newDataDir, removeDir } from '../support/program.ts'
import { expect, step } from '../support/suite.ts'
import { createFirstAccount, windowButton } from '../support/ui.ts'
import { addRoot, closeWindow, controlTexts, endRoot, mainWindow, runEnvMonitor, visibleWindows } from '../support/watcher.ts'

/** Every entry with size, times and content, plus rights, owner and label of the whole tree as Windows prints them. */
function snapshot(dir: string): string[] {
  const entries = (readdirSync(dir, { recursive: true }) as string[]).sort().map((name) => {
    const path = join(dir, name)
    const info = statSync(path)
    return `${name} ${info.size} ${info.birthtimeMs} ${info.mtimeMs} ${info.isFile() ? readFileSync(path).toString('base64') : 'folder'}`
  })
  const rights = spawnSync('icacls.exe', [dir, '/T'], { encoding: 'latin1', windowsHide: true })
  const owners = spawnSync('cmd.exe', ['/c', 'dir', '/q', '/s', '/a', '/-c', dir], { encoding: 'latin1', windowsHide: true })
  expect(rights.status, rights.stderr).toBe(0)
  // The last lines of "dir" count the free bytes of the drive; ".." is the parent, the temp folder every other program writes to
  return [...entries, rights.stdout, ...owners.stdout.split(/\r?\n/).filter((line) => /^\d/.test(line) && !line.endsWith(' ..'))]
}

/** Starts the program on a folder it has to refuse and returns the texts of its dialog; the dialog is closed again and the exit code checked. */
async function refusedStart(dataDir: string): Promise<string> {
  const program = await Program.start({ dataDir, remoteDebugging: false })
  try {
    await expect.poll(() => mainWindow()?.hwnd ?? `no window (exit code ${program.exitCode})`, { message: 'the dialog is shown', timeout: 30_000 }).toMatch(/^0x/)
    const dialog = mainWindow()!
    expect(dialog.monitor).toBe(runEnvMonitor())
    const texts = controlTexts(dialog.hwnd).join('\n')
    closeWindow(dialog.hwnd)
    expect(await program.waitForExit(15_000), 'the program ends with its dialog').toBe(true)
    expect(program.exitCode, 'exit code').toBe(1)
    await expect.poll(() => visibleWindows().length, { message: 'no window is left' }).toBe(0)
    return texts
  } finally {
    await program.kill()
  }
}

test.describe.serial('data folder with foreign files', () => {
  for (const [language, sentences] of Object.entries({
    de: ['Klarix kann diesen Datenordner nicht verwenden', 'nicht zu Klarix gehört', 'in diesem Ordner nichts verändert', 'Lege einen eigenen, leeren Ordner nur für Klarix an', 'Kopieren', 'Beenden'],
    en: ['Klarix cannot use this data folder', "not Klarix's", 'has changed nothing in this folder', 'Create an empty folder of its own for Klarix', 'Copy', 'Quit'],
  })) {
    test(`the program refuses to start and changes nothing (${language})`, async () => {
      const dataDir = newDataDir()
      try {
        const foreign = join(dataDir, 'photos')
        mkdirSync(foreign)
        writeFileSync(join(foreign, 'holiday.txt'), 'not Klarix')
        // Someone who already runs Klarix in such a folder reads the message in the language of the program
        writeFileSync(join(dataDir, 'program.json'), JSON.stringify({ language }))
        const before = snapshot(dataDir)
        const texts = await step('start the program, read its dialog, close it', () => refusedStart(dataDir))
        for (const text of ['KLX-DESK-DATA-03', dataDir, foreign, 'KLARIX_DESKTOP_DATA_DIR', ...sentences]) expect(texts).toContain(text)
        expect(snapshot(dataDir)).toEqual(before)
      } finally {
        removeDir(dataDir)
      }
    })
  }

  test('the self test refuses the folder too, with exit code 1 and the reason', async () => {
    const dataDir = newDataDir()
    try {
      const foreign = join(dataDir, 'holiday.txt')
      writeFileSync(foreign, 'not Klarix')
      const before = snapshot(dataDir)
      const run = await step('run the self test', async () => {
        const env: Record<string, string | undefined> = { ...process.env }
        for (const key of Object.keys(env)) if (key.toUpperCase().startsWith('KLARIX_')) delete env[key]
        const child = spawn(EXE, ['--smoke'], { cwd: dirname(EXE), env: { ...env, KLARIX_DESKTOP_DATA_DIR: dataDir }, stdio: ['ignore', 'pipe', 'pipe'] })
        addRoot(child.pid!)
        let out = ''
        child.stdout.on('data', (chunk: Buffer) => { out += chunk.toString('latin1') })
        const timer = setTimeout(() => child.kill(), 60_000)
        const code = await new Promise<number | null>((done) => child.once('close', done))
        clearTimeout(timer)
        endRoot(child.pid!)
        return { code, out }
      })
      expect(run.code, run.out).toBe(1)
      const failures = run.out.split(/\r?\n/).filter((line) => line.startsWith('FEHLER'))
      expect(failures, run.out).toHaveLength(1)
      expect(failures[0]).toContain('KLX-DESK-DATA-03')
      expect(failures[0]).toContain(foreign)
      expect(snapshot(dataDir)).toEqual(before)
    } finally {
      removeDir(dataDir)
    }
  })

  test('moving the files the dialog names to an own folder brings everything back, keys included', async () => {
    const shared = newDataDir()
    const own = newDataDir()
    let program: Program | undefined
    try {
      let token = ''
      let origin = ''
      await step('Klarix is used, closed, and something foreign appears next to it', async () => {
        program = await Program.launch({ dataDir: shared })
        await createFirstAccount(program.page, ADMIN)
        origin = program.origin
        token = await program.page.evaluate(() => localStorage.getItem('klarix_token') ?? '')
        expect(token).not.toBe('')
        await windowButton(program.page, 'close').click({ timeout: 5000, noWaitAfter: true }).catch(() => {})
        expect(await program.waitForExit(15_000), 'the program ended').toBe(true)
        await program.disconnect()
        writeFileSync(join(shared, 'holiday.txt'), 'not Klarix')
      })
      await step('the next start is refused and names the files to take along', async () => {
        const texts = await refusedStart(shared)
        const named = ['klarix-database.json', 'klarix.lock', 'program.json', 'port.json', 'window.json', 'keys', 'backups', 'logs', 'webview']
        for (const name of ['klarix.db', ...named]) expect(texts).toContain(name)
        for (const name of readdirSync(shared).filter((entry) => entry.startsWith('klarix.db') || named.includes(entry))) renameSync(join(shared, name), join(own, name))
        expect(existsSync(join(own, 'keys', 'klarix-secrets.dat'))).toBe(true)
        // Nothing of value is missing from the list in the dialog
        expect(readdirSync(shared).filter((entry) => !/^instance-\d+\.json$/.test(entry))).toEqual(['holiday.txt'])
      })
      await step('the program runs in the own folder: same address, same data, and the old token is still accepted', async () => {
        program = await Program.launch({ dataDir: own })
        expect(program.origin).toBe(origin)
        const status = await program.page.evaluate(async (old) => (await fetch('/api/users', { headers: { Authorization: `Bearer ${old}`, 'X-Klarix-Request': '1' } })).status, token)
        expect(status).toBe(200)
        expect(program.hostLog()).not.toContain('liegt nicht nur Klarix')
      })
    } finally {
      await program?.kill()
      removeDir(shared)
      removeDir(own)
    }
  })
})
