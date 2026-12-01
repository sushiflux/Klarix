// Class strings shared by several account and bank files (the sync status line of the card and the edit dialog, the button row of
// the bank dialogs). Full literal strings, so the utility scanner (styles/index.css, @source) finds them; the cl- classes stay as hooks.
export const ACCOUNT_STATUS = 'cl-account-status flex min-w-0 flex-wrap items-center gap-[0.1rem_0.4rem] text-[0.8rem] text-text-2 [line-height:1.4]'
export const STATUS_ICON = 'cl-account-status-icon flex-none text-text-3'
export const STATUS_ICON_OK = 'cl-account-status-icon cl-account-status-icon--ok flex-none text-income'
export const STATUS_ICON_ERROR = 'cl-account-status-icon cl-account-status-icon--error flex-none text-expense'

/** Button row at the end of the bank setup, the sync dialog and the TAN form */
export const BANK_ACTIONS = 'cl-bank-actions flex flex-wrap justify-end gap-3 pt-1'
