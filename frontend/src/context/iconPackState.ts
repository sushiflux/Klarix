import { createContext, useContext } from 'react'
import type { IconPackId } from '../data/iconPacks'
import { STORAGE_KEYS } from '../storage/keys'

export const ICON_PACK_STORAGE_KEY = STORAGE_KEYS.iconPack
export const DEFAULT_ICON_PACK: IconPackId = 'material'
const VALID_PACKS: IconPackId[] = ['material', 'material-symbols', 'lucide', 'phosphor', 'fa-solid']

export function isValidIconPack(v: unknown): v is IconPackId {
  return typeof v === 'string' && (VALID_PACKS as string[]).includes(v)
}

export function readStoredIconPack(): IconPackId {
  try {
    const stored = localStorage.getItem(ICON_PACK_STORAGE_KEY)
    return isValidIconPack(stored) ? stored : DEFAULT_ICON_PACK
  } catch {
    return DEFAULT_ICON_PACK
  }
}

export interface IconPackContextValue {
  iconPack: IconPackId
  setIconPack: (pack: IconPackId) => void
}

export const IconPackContext = createContext<IconPackContextValue>({ iconPack: DEFAULT_ICON_PACK, setIconPack: () => {} })
export const useIconPack = () => useContext(IconPackContext)
