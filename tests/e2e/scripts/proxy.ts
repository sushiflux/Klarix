// Tiny reverse proxy in front of the backend (the role Caddy or nginx play in a real installation).
// The e2e suite needs it for ONE reason: the backend limits sign-ins per client address (10 per 5 minutes) and trusts X-Forwarded-For from
// loopback. A test sets the header x-e2e-client-ip, the proxy turns it into X-Forwarded-For, so every test has its own rate-limit bucket
// and the limiter itself stays switched on and untouched. Everything else is passed through unchanged (Host, cookies, bodies).
import http from 'node:http'
import { readFileSync } from 'node:fs'
import { FEED_PATH } from './config.ts'

const listenPort = Number(process.env.E2E_PROXY_PORT)
const targetPort = Number(process.env.E2E_TARGET_PORT)
if (!listenPort || !targetPort) throw new Error('E2E_PROXY_PORT and E2E_TARGET_PORT are required')

// The release feed of the update check (the backend is pointed at it with UPDATE_API_BASE, see stack.ts): whatever list of GitHub releases a spec wrote
// into FEED_PATH, an empty list while there is none. Test-only, loopback-only like everything on this port.
const FEED_PREFIX = '/__e2e/feed/'

const server = http.createServer((req, res) => {
  if (req.url?.startsWith(FEED_PREFIX)) {
    let body = '[]'
    try {
      body = readFileSync(FEED_PATH, 'utf8')
    } catch {
      /* no feed written: no releases */
    }
    res.writeHead(200, { 'content-type': 'application/json' })
    res.end(body)
    return
  }
  const headers = { ...req.headers }
  const client = headers['x-e2e-client-ip']
  delete headers['x-e2e-client-ip']
  delete headers['x-forwarded-for']
  delete headers['x-forwarded-proto']
  if (typeof client === 'string' && /^[0-9a-f:.]+$/i.test(client)) headers['x-forwarded-for'] = client
  headers['x-forwarded-proto'] = 'http'

  const upstream = http.request({ host: '127.0.0.1', port: targetPort, method: req.method, path: req.url, headers }, (up) => {
    res.writeHead(up.statusCode ?? 502, up.headers)
    up.pipe(res)
  })
  upstream.on('error', (err) => {
    if (!res.headersSent) res.writeHead(502, { 'content-type': 'text/plain' })
    res.end(`e2e proxy: backend not reachable (${err.message})`)
  })
  req.pipe(upstream)
})

server.listen(listenPort, '127.0.0.1', () => console.log(`e2e proxy on 127.0.0.1:${listenPort} -> 127.0.0.1:${targetPort}`))
