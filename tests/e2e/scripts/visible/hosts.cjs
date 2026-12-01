// Preloaded into the Playwright server of the visible browser mode (node --require): inside the Docker container, the name host.docker.internal
// resolves to the host. The visible Chromium gets the same name through an argument (--host-resolver-rules), but requests the SERVER makes for the
// tests (route.fetch, page.request, context.request) go through Node's resolver, which on the host does not know the name. This makes Node resolve
// it to the loopback address as well, so both sides reach the app under the name the specs use.
'use strict'
const dns = require('node:dns')
const util = require('node:util')

const NAMES = new Set(['host.docker.internal'])
const original = dns.lookup

function patched(hostname, options, callback) {
  if (typeof options === 'function') {
    callback = options
    options = {}
  }
  if (typeof hostname === 'string' && NAMES.has(hostname.toLowerCase())) {
    const all = typeof options === 'object' && options !== null && options.all
    const entry = { address: '127.0.0.1', family: 4 }
    process.nextTick(() => (all ? callback(null, [entry]) : callback(null, entry.address, entry.family)))
    return {}
  }
  return original.call(dns, hostname, options, callback)
}
// util.promisify(dns.lookup) must still resolve { address, family } (or the list with all: true)
patched[util.promisify.custom] = (hostname, options) =>
  new Promise((resolve, reject) =>
    patched(hostname, options ?? {}, (error, address, family) => {
      if (error) reject(error)
      else if (options && options.all) resolve(address)
      else resolve({ address, family })
    }),
  )
dns.lookup = patched

const originalPromise = dns.promises.lookup
dns.promises.lookup = function lookup(hostname, options) {
  if (typeof hostname === 'string' && NAMES.has(hostname.toLowerCase())) {
    const entry = { address: '127.0.0.1', family: 4 }
    return Promise.resolve(options && typeof options === 'object' && options.all ? [entry] : entry)
  }
  return originalPromise.call(dns.promises, hostname, options)
}

// A process started through WMI has no console and nobody reads its output: whatever kills the server (a browser that is not there, a library that does
// not load) is written to the log file named in the settings file (the second argument of the script), where the runner reads it.
const settingsFile = process.argv[2]
if (settingsFile && settingsFile.endsWith('.json')) {
  const fs = require('node:fs')
  const record = (kind, error) => {
    try {
      const { logFile } = JSON.parse(fs.readFileSync(settingsFile, 'utf8'))
      fs.writeFileSync(logFile, `${new Date().toISOString()} ${kind}: ${error && error.stack ? error.stack : String(error)}\n`, { flag: 'a' })
    } catch {
      /* nowhere to write */
    }
  }
  process.on('uncaughtException', (error) => {
    record('uncaughtException', error)
    process.exit(1)
  })
  process.on('unhandledRejection', (error) => {
    record('unhandledRejection', error)
    process.exit(1)
  })
}
