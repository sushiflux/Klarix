// The one definition of a release tag. release-context.ts (channel, targets, Docker tags) and desktop-release.ts (pack version and file
// names of the Windows program) both read tags through it, so they can never disagree on what a valid tag is.
//
//   v<year>.<month>.<commit>                             -> release
//   v<year>.<month>.<commit>.<prompts>.<lines>-beta      -> beta
//   v<year>.<month>.<commit>.<prompts>.<lines>-nightly   -> nightly
//
// Numbers have no leading zero and at most 9 digits (the same rule as backend/Versioning/ReleaseOffers.cs), the month is 1 to 12, and
// nothing may stand before or after the tag. Old -rc<N> tags are history and are not rebuilt.
//
// Only erasable TypeScript syntax is used, so the file runs with plain `node` (type stripping).

export type ReleaseChannel = 'nightly' | 'beta' | 'release'

export interface ReleaseTag {
  tag: string
  channel: ReleaseChannel
  /** The tag without leading "v" and without channel suffix, e.g. 2026.11.12.13.557 or 2026.11.12. */
  version: string
  /** The numbers of the version: three for a release, five for a nightly or beta. */
  segments: string[]
}

export const RE_YEAR = '[0-9]{4}'
export const RE_MONTH = '(?:[1-9]|1[0-2])'
/** One numeric segment without a leading zero, at most 9 digits. */
export const RE_NUMBER = '(?:0|[1-9][0-9]{0,8})'

const RE_RELEASE = new RegExp(`^v(${RE_YEAR}\\.${RE_MONTH}\\.${RE_NUMBER})$`)
const RE_PRERELEASE = new RegExp(`^v(${RE_YEAR}\\.${RE_MONTH}\\.${RE_NUMBER}\\.${RE_NUMBER}\\.${RE_NUMBER})-(nightly|beta)$`)

/** The parts of a release tag, or undefined for everything that is not one. */
export function parseReleaseTag(tag: string): ReleaseTag | undefined {
  const release = RE_RELEASE.exec(tag)
  if (release) return { tag, channel: 'release', version: release[1], segments: release[1].split('.') }
  const pre = RE_PRERELEASE.exec(tag)
  if (pre) return { tag, channel: pre[2] as ReleaseChannel, version: pre[1], segments: pre[1].split('.') }
  return undefined
}
