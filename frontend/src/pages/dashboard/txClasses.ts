// Class strings shared by several dashboard files (transaction rows of the income/expense dialog, their texts also in the "recent"
// card, which has its own compact row; the empty chart area). Full literal strings, so the utility scanner (styles/index.css, @source) finds them; the cl- classes stay as hooks.
export const TX_LIST = 'cl-dash-tx-list m-0 p-0 [list-style:none]'
export const TX_ROW = 'cl-dash-tx flex items-center gap-[0.875rem] p-[0.75rem_0] [border-bottom:1px_solid_var(--c-border)] last:[border-bottom:0]'
export const TX_ICON = 'cl-dash-tx-icon grid h-[36px] w-[36px] flex-none place-items-center rounded-md [color:var(--tx-color)] [background:color-mix(in_srgb,var(--tx-color)_14%,transparent)]'
export const TX_INFO = 'cl-dash-tx-info flex min-w-0 flex-auto flex-col gap-[2px]'
export const TX_DESC = 'cl-dash-tx-desc text-md text-text wrap-anywhere [font-weight:500]'
export const TX_META = 'cl-dash-tx-meta text-sm text-text-3 wrap-anywhere'
export const TX_AMOUNT_INCOME = 'cl-dash-tx-amount income flex-none text-md text-income [font-variant-numeric:tabular-nums] [font-weight:600]'
export const TX_AMOUNT_EXPENSE = 'cl-dash-tx-amount expense flex-none text-md text-expense [font-variant-numeric:tabular-nums] [font-weight:600]'

/** Empty chart area, also the empty "recent transactions" list */
export const EMPTY_CHART = 'cl-dash-empty-chart flex min-h-[160px] flex-1 flex-col items-center justify-center gap-2 p-6 text-center text-sm text-text-3'
