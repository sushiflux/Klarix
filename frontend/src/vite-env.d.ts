/// <reference types="vite/client" />

declare const __APP_VERSION__: string
// dev | nightly | beta | release (set in vite.config.ts from KLARIX_CHANNEL, the dev server is always "dev")
declare const __APP_CHANNEL__: 'dev' | 'nightly' | 'beta' | 'release'
