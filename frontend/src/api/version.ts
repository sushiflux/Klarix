import { useEffect, useState } from 'react'
import client from './client'

// GET /api/version (anonymous). `display` is the one readable form (five segments, channel symbol in parentheses, a release
// without) and is shown as it is: never assembled by hand. `version` is the technical form for comparisons.
export type Channel = 'dev' | 'nightly' | 'beta' | 'release'

export interface VersionInfo {
  version: string
  releaseVersion: string
  channel: Channel
  symbol?: string
  display: string
}

export const getVersion = () => client.get<VersionInfo>('/version').then(r => r.data)

// One request per page load, shared by every component that shows the version
let cached: Promise<VersionInfo> | null = null
export function loadVersion(): Promise<VersionInfo> {
  cached ??= getVersion().catch(err => { cached = null; throw err })
  return cached
}

export function useVersion(): VersionInfo | null {
  const [info, setInfo] = useState<VersionInfo | null>(null)
  useEffect(() => {
    let alive = true
    loadVersion().then(v => { if (alive) setInfo(v) }).catch(() => { /* the version is decoration: stay empty */ })
    return () => { alive = false }
  }, [])
  return info
}
