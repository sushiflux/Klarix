import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'
import tailwindcss from '@tailwindcss/vite'
import mkcert from 'vite-plugin-mkcert'
import { readFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'

// Ports of the dev stack. start.ps1 sets them (it passes alternative ports for one run when asked to); the defaults are the
// registered ones, so "npm run dev" on its own works too.
// KLARIX_* are the names; the pre-rename FLUXO_* names still work (Legacy fallback).
const LegacyEnvPrefix = 'FLUXO_'
const env = (name: string): string | undefined => process.env['KLARIX_' + name] || process.env[LegacyEnvPrefix + name]
const frontendPort = Number(env('FRONTEND_PORT')) || 5320
const LegacyDevHost = 'fluxo.localhost' // old dev address, still allowed for one release
const backendPort = Number(env('BACKEND_PORT')) || 5321

// Product name for the page title: single source is branding/branding.json; the fallback keeps a build working where that file is not copied (Docker stage)
function readAppName(): string {
  try {
    return (JSON.parse(readFileSync(fileURLToPath(new URL('../branding/branding.json', import.meta.url)), 'utf-8')) as { name: string }).name
  } catch {
    return 'Klarix'
  }
}
const appName = readAppName()

// The version lives in version.txt at the repository root (written by the pre-commit hook): line 1 is vYear.Month.Commit,
// line 2 the five-segment id. package.json carries no version any more; it is only the fallback when the file is missing.
function readVersion(): string {
  try {
    const lines = readFileSync(fileURLToPath(new URL('../version.txt', import.meta.url)), 'utf-8').split(/\r?\n/)
    const id = (lines[1] || lines[0] || '').trim().replace(/^v/, '')
    if (id) return id
  } catch {
    // fall through to package.json
  }
  const pkg = JSON.parse(readFileSync(fileURLToPath(new URL('./package.json', import.meta.url)), 'utf-8')) as { version: string }
  return pkg.version
}

export default defineConfig(({ command }) => ({
  define: {
    // Version without the leading "v", all five segments (same text the backend serves at GET /api/version)
    __APP_VERSION__: JSON.stringify(readVersion()),
    // dev | nightly | beta | release. CI passes the channel of the tag as KLARIX_CHANNEL (LegacyEnvPrefix names still work); the dev server is always "dev".
    __APP_CHANNEL__: JSON.stringify(command === 'serve' ? 'dev' : env('CHANNEL') || 'release'),
  },
  plugins: [
    // Tailwind CSS 4: compiles styles/index.css (the only CSS entry; no Preflight, no default theme). Its own Lightning CSS pass stays
    // off: it targets older browsers than the app and rewrites the output (every color-mix() with a var() becomes a fallback plus an
    // @supports copy, rules are split around them). Vite's minifier, the same Lightning CSS, minifies the result as before.
    tailwindcss({ optimize: false }),
    react(),
    // Local HTTPS for the dev server: mkcert creates a local CA, installs it into the OS trust store and issues a certificate
    // for these names, so the browser shows no warning. The certificates stay on the developer machine.
    mkcert({ hosts: ['localhost', 'klarix.localhost', LegacyDevHost, '127.0.0.1', '::1'] }),
    {
      name: 'html-title',
      transformIndexHtml: (html: string) => html.replace('__VITE_APP_TITLE__', appName),
    },
  ],
  server: {
    // Never on 0.0.0.0: the dev server is for this machine only
    host: '127.0.0.1',
    port: frontendPort,
    strictPort: true,
    // *.localhost needs no DNS setup; the port stays in the URL
    allowedHosts: ['localhost', 'klarix.localhost', LegacyDevHost],
    proxy: {
      '/api': {
        target: `http://127.0.0.1:${backendPort}`,
        // The browser's Host header stays as it is (WebAuthn checks origin and RP ID against it) and the backend learns
        // the real scheme and client through the X-Forwarded-* headers.
        changeOrigin: false,
        xfwd: true,
      },
    },
  },
  build: {
    // The lazy chart chunk (Apache ECharts, ~560 kB, ~190 kB gzip) is not a page chunk and loads only with the first chart
    chunkSizeWarningLimit: 600,
    rollupOptions: {
      output: {
        // React/React-DOM/React-Router practically never change between feature releases: they go into their own, stable
        // chunk so the browser can serve it from cache across deployments instead of downloading it again after every
        // change to app code (the hash in the file name changes with every build, even when the vendor code did not).
        manualChunks(id: string) {
          if (/node_modules\/(react|react-dom|react-router)\//.test(id)) return 'vendor-react'
        },
      },
    },
  },
}))
