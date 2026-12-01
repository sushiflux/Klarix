// Class strings shared by the administration tabs (pages/admin/*)

// Toolbar above a tab's card: the count on the left, filters or an action on the right
export const TOOLBAR = 'cl-admin-toolbar mb-4 flex items-center justify-between gap-4'
export const TOOLBAR_WRAP = 'cl-admin-toolbar cl-admin-toolbar--wrap mb-4 flex flex-wrap items-center justify-between gap-4'
export const COUNT = 'cl-admin-count text-[0.82rem] text-text-3'
export const EMPTY = 'cl-admin-empty flex justify-center p-10 text-center text-[0.875rem] text-text-3'

// Muted table cells; their font size comes from .cl-table td (components/shared/table.css), which outranks a single class
export const MUTED_CELL = 'cl-admin-muted text-text-2'

// Form parts of the settings tab and the user dialogs
export const FIELD = 'cl-admin-field m-[0.75rem_0] flex flex-col gap-1.5'
export const LABEL = 'cl-admin-label text-[0.82rem] text-text-2 [font-weight:600]'
export const HINT = 'cl-admin-hint mt-2 text-[0.78rem] text-text-2'
export const HINT_WARN = 'cl-admin-hint cl-admin-hint--warn mt-2 text-[0.78rem] text-warning'
