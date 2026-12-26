// Runs a command below a console window that is never shown (Windows only; see startHeadlessBrowser in browser.ts).
// A detached process has no console on Windows, so every console program it starts (each headless browser) gets a new one, and Windows opens a
// terminal window for it. This process is the detached one: it starts the real command with windowsHide, which gives that command one hidden
// console, and everything below it shares that console. Ending this process with its tree (killTree) ends the command too.
//   node scripts/hidden-console.ts <arguments for node>
import { spawn } from 'node:child_process'

const child = spawn(process.execPath, process.argv.slice(2), { windowsHide: true, stdio: ['ignore', 'inherit', 'inherit'] })
child.on('error', (error) => {
  console.error(error)
  process.exit(1)
})
child.on('exit', (code) => process.exit(code ?? 1))
