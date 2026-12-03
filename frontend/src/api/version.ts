import { useEffect, useState } from 'react'
import client from './client'

// GET /api/version (anonymous). `display` is the one readable form (five segments, channel symbol in parentheses, a release
// without) and is shown as it is: never assembled by hand. `version` is the technical form for comparisons.
export type Channel = 'dev' | 'nightly' | 'beta' | 'release'

// Which build answers: the server (Docker, Unraid, development) or the Windows program (loopback server inside the program window).
export type Edition = 'server' | 'desktop'

export interface VersionInfo {
  version: string
  releaseVersion: string
  channel: Channel
  symbol?: string
  display: string
  /** Absent with an older backend: the server edition. */
  edition?: Edition
  /** Desktop only: false when passkeys do not work in the program window (they are then hidden). Absent = available. */
  passkeys?: boolean
}

/**
 * The development channel has no symbol, so the server may write "v2026.12.13.0.80 ()": empty parentheses are dropped here, once, for
 * every place that shows a version string (tiny pure helper; strings without them are returned as they are).
 */
export const tidyDisplay = (display: string): string => display.replace(/\s*\(\s*\)\s*$/, '')

export const getVersion = () => client.get<VersionInfo>('/version').then(r => ({ ...r.data, display: tidyDisplay(r.data.display) }))

// One request per page load, shared by every component that shows the version
let cached: Promise<VersionInfo> | null = null
// The answer itself, once it is in: a component mounting later starts with it instead of with an empty first render
let known: VersionInfo | null = null
export function loadVersion(): Promise<VersionInfo> {
  cached ??= getVersion().then(v => { known = v; return v }).catch(err => { cached = null; throw err })
  return cached
}

export function useVersion(): VersionInfo | null {
  const [info, setInfo] = useState<VersionInfo | null>(known)
  useEffect(() => {
    let alive = true
    loadVersion().then(v => { if (alive) setInfo(v) }).catch(() => { /* the version is decoration: stay empty */ })
    return () => { alive = false }
  }, [])
  return info
}
