// Class strings shared by the savings goals and the loans page (pages/Goals.tsx, pages/Debts.tsx and their cards)

// Page parts: error notice, loading block and empty state (on a .cl-card)
export const PAGE_NOTICE = 'cl-page-notice mb-5'
export const LOADING_BLOCK = 'cl-loading-block flex justify-center p-16'
export const EMPTY_STATE = 'cl-card cl-empty-state p-[4rem_2rem] text-center text-text-3'
export const EMPTY_ICON = 'cl-empty-icon m-[0_auto_1rem] text-text-4'
export const EMPTY_TITLE = 'cl-empty-title mb-[0.4rem] text-[1rem] text-text-2 [font-weight:600]'
export const EMPTY_TEXT = 'cl-empty-text mb-6 text-[0.85rem]'

// Card grid of both pages
export const ITEM_GRID_GOALS = 'cl-goal-grid grid grid-cols-[repeat(auto-fill,minmax(min(100%,300px),1fr))] gap-5 [align-content:start]'
export const ITEM_GRID_DEBTS = 'cl-debt-grid grid grid-cols-[repeat(auto-fill,minmax(min(100%,300px),1fr))] gap-5 [align-content:start]'

// Card root: frame, fill and radius come from components/shared/item-card.css and .cl-notched; "Leicht" makes it borderless with
// the card radius (the same values as the borderless cards of components/shared/card.css)
export const GOAL_CARD = 'cl-goal-card cl-notched leicht:rounded-card leicht:[border-color:transparent] leicht:[box-shadow:none]'
export const DEBT_CARD = 'cl-debt-card cl-notched leicht:rounded-card leicht:[border-color:transparent] leicht:[box-shadow:none]'
