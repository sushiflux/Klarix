import client from './client'

// The Windows program's own endpoints (admin, CSRF header; the server edition answers 404). Contract 3.10.

export type AutostartUnsupportedReason = 'dev' | 'not-installed'

/** GET /api/desktop as the backend sends it. */
interface DesktopProgramDto {
  program: {
    dataFolder: string
    logFolder: string
    installationChannel?: string
    autostart: { enabled: boolean; blockedByWindows: boolean }
    updates: { supported: boolean; unsupportedReason?: AutostartUnsupportedReason | null }
  }
}

/** What the program tab shows. */
export interface DesktopInfo {
  /** Absolute path of the data folder and of the log folder on this PC. */
  dataFolder: string
  logFolder: string
  autostart: {
    enabled: boolean
    /** Windows' own startup settings switched the entry off: the program cannot undo that. */
    blockedByWindows: boolean
    /** Set when "Mit Windows starten" cannot work at all (development build, copy not installed with the setup). */
    unsupportedReason?: AutostartUnsupportedReason | null
  }
}

export type OpenTarget = 'data' | 'logs' | 'backups' | 'startup-settings'

/** A copy that cannot update itself (development build, not installed) cannot start with Windows either: one reason for both. */
export function toDesktopInfo(dto: DesktopProgramDto): DesktopInfo {
  const p = dto.program
  return {
    dataFolder: p.dataFolder,
    logFolder: p.logFolder,
    autostart: { ...p.autostart, unsupportedReason: p.updates.supported ? null : (p.updates.unsupportedReason ?? 'not-installed') },
  }
}

export const getDesktopInfo = () => client.get<DesktopProgramDto>('/desktop').then((r) => toDesktopInfo(r.data))
export const setAutostart = (enabled: boolean) =>
  client.put<{ enabled: boolean; blockedByWindows: boolean }>('/desktop/autostart', { enabled }).then((r) => r.data)
export const openFolder = (target: OpenTarget) => client.post('/desktop/open', { target }).then(() => undefined)
