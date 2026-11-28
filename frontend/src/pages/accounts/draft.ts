import { STORAGE_KEYS } from '../../storage/keys'
// The non-secret part of the account setup (bank, BLZ, BIC, FinTS URL, account name and colour) survives F5 in the tab's session storage.
// Username, PIN and IBAN are deliberately never stored in the browser, the user types them again.

const KEY = STORAGE_KEYS.bankSetupDraft

export interface SetupDraft {
  bankName: string
  blz: string
  bic: string
  url: string
  accountName: string
  color: string
}

export const EMPTY_DRAFT: SetupDraft = { bankName: '', blz: '', bic: '', url: '', accountName: '', color: '' }

export function readDraft(): SetupDraft {
  try {
    const raw = sessionStorage.getItem(KEY)
    if (!raw) return EMPTY_DRAFT
    const v: unknown = JSON.parse(raw)
    if (typeof v !== 'object' || v === null) return EMPTY_DRAFT
    const rec = v as Record<string, unknown>
    const pick = (k: keyof SetupDraft) => (typeof rec[k] === 'string' ? (rec[k] as string) : '')
    return { bankName: pick('bankName'), blz: pick('blz'), bic: pick('bic'), url: pick('url'), accountName: pick('accountName'), color: pick('color') }
  } catch {
    return EMPTY_DRAFT
  }
}

export function writeDraft(draft: SetupDraft) {
  try {
    sessionStorage.setItem(KEY, JSON.stringify(draft))
  } catch {
    /* storage refused: the draft is simply not kept */
  }
}

export function clearDraft() {
  try {
    sessionStorage.removeItem(KEY)
  } catch {
    /* ignore */
  }
}
