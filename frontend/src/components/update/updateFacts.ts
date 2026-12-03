import type { UpdateStatus } from '../../api/updates'

// Pure decisions for the facts list of the "Updates" card (App-Administration, tab System). In the Windows program no wording of the
// server edition (image tag, Docker, Unraid, environment) may show up, so the program has its own, smaller set of answers.

export type InstallFact =
  | 'oneClick' | 'oneClickPlain' | 'manual' | 'manualNotReady' | 'manualAccessDenied' | 'unraid' | 'desktop' | 'none'
  // Windows program only
  | 'desktopNotInstalled' | 'desktopDev'

type FactStatus = Pick<UpdateStatus, 'platform' | 'install' | 'status' | 'disabledReason' | 'desktop' | 'imageTag'>

/** A program copy that cannot update itself: not installed by the setup, or a development build. */
export function desktopUnsupported(status: FactStatus | null): 'not-installed' | 'dev' | null {
  const d = status?.desktop
  if (d?.state === 'unsupported') return d.unsupportedReason === 'dev' ? 'dev' : 'not-installed'
  if (status?.status === 'disabled' && status.disabledReason === 'not-installed') return 'not-installed'
  if (status?.status === 'disabled' && status.disabledReason === 'dev') return 'dev'
  // The program reports install mode "none" for a copy the setup did not install
  if (status?.install?.mode === 'none') return 'not-installed'
  return null
}

/** The row "Installation": which sentence describes how updates arrive. */
export function installFact(status: FactStatus | null, isDesktop: boolean): InstallFact {
  if (isDesktop) {
    const why = desktopUnsupported(status)
    return why === 'dev' ? 'desktopDev' : why === 'not-installed' ? 'desktopNotInstalled' : 'desktop'
  }
  const mode = status?.install?.mode ?? 'none'
  const updater = status?.install?.updater
  if (mode === 'one_click') return updater?.version ? 'oneClick' : 'oneClickPlain'
  if (mode === 'manual') return updater?.problem === 'access_denied' ? 'manualAccessDenied' : updater?.present && !updater.ready ? 'manualNotReady' : 'manual'
  if (status?.platform === 'unraid') return 'unraid'
  if (mode === 'desktop') return 'desktop'
  return 'none'
}

/** The row "Kanal": the image tag decides only in the server edition (Docker, Unraid); the program's channel comes from its installation. */
export function channelFromTag(status: Pick<UpdateStatus, 'imageTag'> | null, isDesktop: boolean): string | null {
  if (isDesktop) return null
  return status?.imageTag ?? null
}
