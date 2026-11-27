import { defineConfig } from 'vitest/config'

// Unit tests of the pure helpers (error mapping, rules, stack parsing). Separate from vite.config.ts on purpose: the dev server
// config loads mkcert and the version file, which tests do not need.
export default defineConfig({
  define: {
    __APP_VERSION__: JSON.stringify('0.0.0-test'),
    __APP_CHANNEL__: JSON.stringify('dev'),
  },
  test: { environment: 'node', include: ['src/**/*.test.ts'] },
})
