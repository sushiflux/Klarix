import { useMemo } from 'react'
import { useTranslation } from 'react-i18next'
import { useUpdate } from './updateContext'
import { tooltipText } from './updateTexts'
import type { UpdateMark, UpdateUi, UpdateUiState } from './updateState'

export interface UpdateIndicator {
  state: UpdateUiState
  mark: UpdateMark
  /** 0..100 while installing, else null. */
  progress: number | null
  /** The mark is something other than the plain icon (dot, ring, warning): a menu entry may show a badge. */
  active: boolean
  /** "Info · Update verfügbar" (or just "Info"): tooltip and aria-label of the info button. */
  tooltip: string
  /** "Update verfügbar" without the "Info · " prefix; empty when plain. For menu entries and menu buttons. */
  hint: string
  /** `base` plus the hint: "Hilfe · Update verfügbar", "Menü öffnen · Update verfügbar"; just `base` when plain. */
  labelFor: (base: string) => string
}

/**
 * Mark and texts of the update display for any button or menu entry: the same state and the same words wherever it is shown
 * (plain "i" button, merged help button, menu entry, menu button of the phone). `override` shows a given state instead of the real one
 * (the demo gallery).
 */
export function useUpdateIndicator(override?: UpdateUi): UpdateIndicator {
  const { t, i18n } = useTranslation('dialogs')
  const live = useUpdate().ui
  const ui = override ?? live
  return useMemo(() => {
    const tooltip = tooltipText(ui, t)
    const hint = ui.tooltip === 'info' ? '' : tooltip.replace(/^Info · /, '')
    return {
      state: ui.state, mark: ui.mark, progress: ui.progress, active: ui.mark !== 'plain', tooltip, hint,
      labelFor: (base: string) => (hint ? `${base} · ${hint}` : base),
    }
    // i18n.language: the texts change with the language although `t` keeps its identity
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [ui, t, i18n.language])
}
