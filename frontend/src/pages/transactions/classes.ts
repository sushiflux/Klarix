// Class strings shared by several files of the transactions page (row actions, amounts, the selection box, the loading area).
// Full literal strings, so the utility scanner (styles/index.css, @source) finds them; the cl- classes stay as hooks. The 48 px hit area
// of the action button (::after) and its margin inside a notice stay in pages/transactions/transactions-page.css.

/** Frameless icon button: 32 px to look at, 48 px to hit */
export const TX_ACT = 'cl-tx-act relative inline-flex h-[32px] w-[32px] flex-none cursor-pointer items-center justify-center rounded-sm p-0 text-text-2 [background:transparent] [border:none] [transition:background_0.15s,color_0.15s] disabled:cursor-not-allowed disabled:[opacity:0.4] not-disabled:hover:text-text not-disabled:hover:[background:var(--c-surface-2)]'
/** The same button switched on (pinned) */
export const TX_ACT_ON = 'cl-tx-act cl-tx-act--on relative inline-flex h-[32px] w-[32px] flex-none cursor-pointer items-center justify-center rounded-sm p-0 text-primary-text [background:transparent] [border:none] [transition:background_0.15s,color_0.15s] disabled:cursor-not-allowed disabled:[opacity:0.4] not-disabled:hover:text-text not-disabled:hover:[background:var(--c-surface-2)]'
/* The tinted pair of the row actions: same size and radius as TX_ACT and as the "recurring?" badge, light tints of equal strength (tokens.css) */
/** Tinted in the primary role; the button of an open menu is filled */
export const TX_ACT_PRIMARY = 'cl-tx-act cl-tx-act--primary relative inline-flex h-[32px] w-[32px] flex-none cursor-pointer items-center justify-center rounded-badge p-0 text-primary-text [background:var(--c-act-primary)] [border:none] [transition:background_0.15s,color_0.15s] disabled:cursor-not-allowed disabled:[opacity:0.4] not-disabled:hover:[background:var(--c-act-primary-h)] aria-expanded:text-on-primary aria-expanded:[background:var(--c-primary)] aria-expanded:not-disabled:hover:[background:var(--c-primary)]'
/** Tinted in the destructive role: dismisses a suggestion, removes a recurring entry */
export const TX_ACT_DANGER = 'cl-tx-act cl-tx-act--danger relative inline-flex h-[32px] w-[32px] flex-none cursor-pointer items-center justify-center rounded-badge p-0 text-danger-text [background:var(--c-act-danger)] [border:none] [transition:background_0.15s,color_0.15s] disabled:cursor-not-allowed disabled:[opacity:0.4] not-disabled:hover:[background:var(--c-act-danger-h)]'

export const TX_AMOUNT_INCOME = 'cl-tx-amount income shrink-0 text-md whitespace-nowrap text-income [font-weight:600]'
export const TX_AMOUNT_EXPENSE = 'cl-tx-amount expense shrink-0 text-md whitespace-nowrap text-expense [font-weight:600]'

/** Label around a selection checkbox: a 48 px target */
export const TX_CHECK = 'cl-tx-check inline-flex h-(--target) w-(--target) flex-none cursor-pointer items-center justify-center'

/** Loading area of the recurring card */
export const TX_LOADING = 'cl-tx-loading p-8 text-center'
