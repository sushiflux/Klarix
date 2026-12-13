// Class strings shared by several files of the transactions page (row actions, amounts, the selection box, the loading area).
// Full literal strings, so the utility scanner (styles/index.css, @source) finds them; the cl- classes stay as hooks. The 48 px hit area
// of the action button (::after) and its margin inside a notice stay in pages/transactions/transactions-page.css.

/** Frameless icon button: 32 px to look at, 48 px to hit */
export const TX_ACT = 'cl-tx-act relative inline-flex h-[32px] w-[32px] flex-none cursor-pointer items-center justify-center rounded-sm p-0 text-text-2 [background:transparent] [border:none] [transition:background_0.15s,color_0.15s] disabled:cursor-not-allowed disabled:[opacity:0.4] not-disabled:hover:text-text not-disabled:hover:[background:var(--c-surface-2)]'
/** The same button switched on (pinned) */
export const TX_ACT_ON = 'cl-tx-act cl-tx-act--on relative inline-flex h-[32px] w-[32px] flex-none cursor-pointer items-center justify-center rounded-sm p-0 text-primary-text [background:transparent] [border:none] [transition:background_0.15s,color_0.15s] disabled:cursor-not-allowed disabled:[opacity:0.4] not-disabled:hover:text-text not-disabled:hover:[background:var(--c-surface-2)]'
/** The same button for a removing action: the hover turns destructive */
export const TX_ACT_DANGER = 'cl-tx-act cl-tx-act--danger relative inline-flex h-[32px] w-[32px] flex-none cursor-pointer items-center justify-center rounded-sm p-0 text-text-2 [background:transparent] [border:none] [transition:background_0.15s,color_0.15s] disabled:cursor-not-allowed disabled:[opacity:0.4] not-disabled:hover:text-danger-text not-disabled:hover:[background:var(--c-expense-bg)]'

export const TX_AMOUNT_INCOME = 'cl-tx-amount income shrink-0 text-[0.9rem] whitespace-nowrap text-income [font-weight:600]'
export const TX_AMOUNT_EXPENSE = 'cl-tx-amount expense shrink-0 text-[0.9rem] whitespace-nowrap text-expense [font-weight:600]'

/** Label around a selection checkbox: a 48 px target */
export const TX_CHECK = 'cl-tx-check inline-flex h-(--target) w-(--target) flex-none cursor-pointer items-center justify-center'

/** Loading area of the recurring card */
export const TX_LOADING = 'cl-tx-loading p-8 text-center'
