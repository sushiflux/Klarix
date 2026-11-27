/** One step of a screen's live-helper hints: a spotlight on the control marked with `data-hint={target}` plus a small card. */
export interface HintStep {
  /** Stable id of the step, unique within the screen. */
  id: string
  /** Value of the `data-hint` attribute of the control the spotlight sits on. A missing control is skipped. */
  target: string
  /** i18n key (with namespace, e.g. "transactions:hints.add.title") of the card title. */
  titleKey: string
  /** i18n key of the one or two sentences that say what the control does. */
  bodyKey: string
}

/** All hints of one main screen. `screen` is the key under which "seen" is remembered. */
export interface ScreenHints {
  screen: string
  steps: HintStep[]
}
