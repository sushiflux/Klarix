// Tiny TCP relay that runs INSIDE the Playwright container (Docker Desktop: Windows, macOS): it makes the app reachable there under
// "localhost", which browsers treat as a secure context (navigator.credentials / WebAuthn need one; the name host.docker.internal over
// plain http is not). Usage: node relay.ts <listen port> <target host> <target port>
import { createServer, connect } from 'node:net'

const [listenPort, targetHost, targetPort] = process.argv.slice(2)
if (!listenPort || !targetHost || !targetPort) {
  console.error('Usage: node relay.ts <listen port> <target host> <target port>')
  process.exit(2)
}

createServer((client) => {
  const upstream = connect({ host: targetHost, port: Number(targetPort) })
  client.pipe(upstream).pipe(client)
  // either side going away (or failing) ends both, so no half-open sockets pile up over a run
  const end = () => {
    client.destroy()
    upstream.destroy()
  }
  client.on('error', end)
  upstream.on('error', end)
  client.on('close', end)
  upstream.on('close', end)
}).listen(Number(listenPort), '127.0.0.1')
