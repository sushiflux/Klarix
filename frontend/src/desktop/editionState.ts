import { createContext, useContext } from 'react'
import { extractApiError } from '../api/errors'
import type { Edition, VersionInfo } from '../api/version'

// Which build the page talks to. GET /api/version (anonymous, before sign-in) carries `edition`; the boot waits for it so the page never
// shows the UI of the wrong edition for a moment. Pure parts live here (tested), the component is EditionProvider.tsx.

export interface EditionInfo {
  edition: Edition
  /** Shorthand for edition === "desktop": the page runs in the Windows program's window. */
  desktop: boolean
  /** Passkeys work in this edition (the program hides them when WebView2 on 127.0.0.1 cannot carry them). */
  passkeys: boolean
}

/** What a component sees without the provider (tests, the crash page): the browser/server edition. */
export const SERVER_EDITION: EditionInfo = { edition: 'server', desktop: false, passkeys: true }

export const EditionContext = createContext<EditionInfo>(SERVER_EDITION)
export const useEdition = (): EditionInfo => useContext(EditionContext)

export type BootState =
  | { status: 'loading' }
  | { status: 'ready'; info: EditionInfo }
  | { status: 'denied'; message: string }

export const BOOT_LOADING: BootState = { status: 'loading' }

export function bootFromVersion(version: Pick<VersionInfo, 'edition' | 'passkeys'>): BootState {
  const desktop = version.edition === 'desktop'
  return { status: 'ready', info: { edition: desktop ? 'desktop' : 'server', desktop, passkeys: desktop ? version.passkeys !== false : true } }
}

/**
 * The version request failed. The program's window guard answers 403 `desktop.access_denied` to a request that did not come from its
 * window: that is the access-denied page. Anything else (server down, proxy error) falls back to the server edition and leaves the
 * message to the status layer (ApiStatusGate), so a browser behaves exactly as before.
 */
export function bootFromError(err: unknown): BootState {
  const e = extractApiError(err)
  if (e.code === 'desktop.access_denied') return { status: 'denied', message: e.message }
  return bootFromVersion({})
}

/** Waits between the repeated version requests inside the program's window (the loopback backend may still be starting). */
export const BOOT_RETRY_DELAYS_MS: readonly number[] = [400, 800, 1600, 3200]

export interface BootRetryOptions {
  /** The host object of the program window exists (bridge.isHostAvailable): only then is a failure worth repeating. */
  hostAvailable: boolean
  delaysMs?: readonly number[]
  sleep?: (ms: number) => Promise<void>
  /** False once the provider is gone: the loop ends without another request. */
  alive?: () => boolean
}

/**
 * GET /api/version with a few retries. A failure inside the program window (timeout, 503, short network error) must not boot the server
 * edition for the whole session: `shell.ready` would never be sent and the host would show its start error. Every failure is repeated
 * with backoff while the host object exists; 403 desktop.access_denied is an answer, not a failure, and is never repeated. A browser
 * (no host object) falls back at once, exactly as before.
 */
export async function bootWithRetry(load: () => Promise<VersionInfo>, opts: BootRetryOptions): Promise<BootState> {
  const delays = opts.delaysMs ?? BOOT_RETRY_DELAYS_MS
  const sleep = opts.sleep ?? ((ms: number) => new Promise<void>((resolve) => setTimeout(resolve, ms)))
  const alive = opts.alive ?? (() => true)
  for (let attempt = 0; ; attempt++) {
    try {
      return bootFromVersion(await load())
    } catch (err) {
      const denied = extractApiError(err).code === 'desktop.access_denied'
      if (denied || !opts.hostAvailable || attempt >= delays.length || !alive()) return bootFromError(err)
      await sleep(delays[attempt])
    }
  }
}

/**
 * The page runs inside the program's window: a ready desktop edition, or the access-denied page when the host object exists. In a normal
 * browser that opens the program's address the denied page is just a page: no window frame, no window buttons.
 */
export const isInProgram = (boot: BootState, hostAvailable: boolean): boolean =>
  (boot.status === 'denied' && hostAvailable) || (boot.status === 'ready' && boot.info.desktop)
