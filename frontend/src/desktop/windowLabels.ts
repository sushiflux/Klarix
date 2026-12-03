export interface WindowLabels {
  group: string
  minimize: string
  maximize: string
  restore: string
  close: string
}

/** Fixed English labels for the pages that never use the translations (crash page, full-page status screens are always English). */
export const ENGLISH_WINDOW_LABELS: WindowLabels = { group: 'Window', minimize: 'Minimize', maximize: 'Maximize', restore: 'Restore Down', close: 'Close' }
