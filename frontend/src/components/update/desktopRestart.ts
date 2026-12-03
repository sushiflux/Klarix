import type { ApiError } from '../../api/errors'

// Decisions and names of the restart flow of the Windows program (contract 4.5). Pure, so the flow is testable without React.

/** URL state of the own restart dialog (`?dialog=update-restart`); the update window is `?dialog=update`. */
export const RESTART_DIALOG = 'update-restart'

/** What the controller reports for a request to restart and install. */
export type RestartResult = 'started' | 'running-work' | 'failed' | 'cancelled'

/** What the controller reports for "install on exit" / "unschedule"; `cancelled` = the user closed the password dialog (nothing was sent, nothing to show). */
export type ApplyResult = 'done' | 'failed' | 'cancelled'

/** Which action of the package a failure belongs to; picks the title of the error notice. */
export type DesktopActionKind = 'restart' | 'schedule' | 'retry'
export interface DesktopActionError { kind: DesktopActionKind; error: ApiError }

/** Unsaved input in this window decides whether the restart asks first; the server's own list (409) is asked only after a try. */
export const restartNeedsDialog = (localWork: readonly string[]): boolean => localWork.length > 0

/**
 * What the dialog's restart button sends as `confirmRunningWork`: true only when the server's list of running work was shown to the admin
 * (it came with an earlier 409). Without a list the first click only asks; a 409 then fills the list in the open dialog and the second
 * click confirms.
 */
export const confirmsRunningWork = (serverWork: string | null): boolean => serverWork !== null

/** The list kept for the dialog when a restart starts: a fresh ask (not confirmed) discards the old list, a confirming one keeps what was shown. */
export const serverWorkOnRestart = (current: string | null, confirming: boolean): string | null => (confirming ? current : null)

/** The server refused the restart because work is running and the text lists it (only when the request did not confirm yet). */
export const isRunningWorkRefusal = (error: Pick<ApiError, 'code'>, confirmed: boolean): boolean =>
  !confirmed && error.code === 'update.desktop.running_work'
