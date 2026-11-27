import type { SyncRule } from '../../lib/rules'

export const HEX_COLOR = /^#[0-9a-fA-F]{6}$/

/** "#RRGGBB": a wrong character is red at once, an unfinished value (still a start of a colour) is only flagged after a submit attempt. */
export const hexColorRule = (message: string): SyncRule => ({
  id: 'hexColor',
  check: (v) => {
    if (v === '' || HEX_COLOR.test(v)) return null
    return /^#[0-9a-fA-F]{0,5}$/.test(v) ? { incomplete: message } : message
  },
  reserve: () => [message],
})
