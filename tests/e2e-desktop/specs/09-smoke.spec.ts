// Case 9: "Klarix.exe --smoke" is the program's self test (no window, own data folder): exit code 0 and every line OK.
import { spawn } from 'node:child_process'
import { dirname } from 'node:path'
import { test } from '@playwright/test'
import { EXE } from '../support/config.ts'
import { newDataDir, removeDir } from '../support/program.ts'
import { expect, step } from '../support/suite.ts'
import { addRoot, visibleWindows } from '../support/watcher.ts'

test('Klarix.exe --smoke exits 0', async () => {
  const dataDir = newDataDir()
  try {
    const run = await step('run the self test', async () => {
      const env: Record<string, string | undefined> = { ...process.env, KLARIX_DESKTOP_DATA_DIR: dataDir }
      for (const key of Object.keys(env)) if (key.toUpperCase().startsWith('KLARIX_') && key !== 'KLARIX_DESKTOP_DATA_DIR') delete env[key]
      const child = spawn(EXE, ['--smoke'], { cwd: dirname(EXE), env, stdio: ['ignore', 'pipe', 'pipe'] })
      addRoot(child.pid!)
      let out = ''
      child.stdout.on('data', (chunk: Buffer) => { out += chunk.toString('latin1') })
      child.stderr.on('data', (chunk: Buffer) => { out += chunk.toString('latin1') })
      // The window system is watched while it runs: a self test shows no window
      const timer = setTimeout(() => child.kill(), 240_000)
      const code = await new Promise<number | null>((done) => child.once('exit', done))
      clearTimeout(timer)
      expect(visibleWindows(), 'the self test shows no window').toHaveLength(0)
      return { code, out }
    })
    await step('exit code 0 and no failing line', async () => {
      expect(run.code, run.out).toBe(0)
      const lines = run.out.split(/\r?\n/).filter((l) => l.trim() !== '')
      expect(lines.length, 'the self test printed its report').toBeGreaterThan(10)
      expect(lines.filter((l) => /^(FEHLER|FAIL|AUSSTEHEND)/i.test(l)), run.out).toEqual([])
      expect(lines.filter((l) => l.startsWith('OK')).length).toBeGreaterThan(10)
    })
  } finally {
    removeDir(dataDir)
  }
})
