import { useTranslation } from 'react-i18next'
import Tip from '../components/Layout/Tip'
import { closeWindow, minimizeWindow, toggleMaximizeWindow } from './bridge'
import { useWindowState } from './shellState'
import type { WindowLabels } from './windowLabels'

// 10 x 10 glyphs, one line weight, like the ones Windows draws
function Glyph({ kind }: { kind: 'minimize' | 'maximize' | 'restore' | 'close' }) {
  return (
    <svg className="cl-winbtn-glyph" viewBox="0 0 10 10" aria-hidden="true" focusable="false">
      {kind === 'minimize' && <path d="M0 5.5h10" />}
      {kind === 'maximize' && <rect x="0.5" y="0.5" width="9" height="9" rx="1" />}
      {kind === 'restore' && <path d="M2.5 2.5V1.5a1 1 0 0 1 1-1h5a1 1 0 0 1 1 1v5a1 1 0 0 1-1 1h-1M1.5 2.5h5a1 1 0 0 1 1 1v5a1 1 0 0 1-1 1h-5a1 1 0 0 1-1-1v-5a1 1 0 0 1 1-1z" />}
      {kind === 'close' && <path d="M0.5 0.5l9 9M9.5 0.5l-9 9" />}
    </svg>
  )
}

interface ButtonsProps {
  labels: WindowLabels
}

/**
 * The three window buttons of the program, 46 x 56 px, at the right end of the top bar and of the frame strip (contract 3.2).
 * They only post a message to the host; the window state comes back as `window.state` (maximise glyph and label swap). Every button is
 * `no-drag` (desktop.css), has an own tooltip, an aria-label and a visible focus ring. The close button's colours are the two tokens
 * --c-winclose-bg / --c-winclose-fg (tokens.css): one place to change the look.
 */
export function WindowButtons({ labels: l }: ButtonsProps) {
  const { maximized } = useWindowState()
  const maxLabel = maximized ? l.restore : l.maximize
  return (
    <div className="cl-winctl" role="group" aria-label={l.group}>
      <Tip label={l.minimize} side="bottom">
        <button type="button" className="cl-winbtn" aria-label={l.minimize} data-win="minimize" onClick={() => { minimizeWindow() }}>
          <Glyph kind="minimize" />
        </button>
      </Tip>
      <Tip label={maxLabel} side="bottom">
        <button type="button" className="cl-winbtn" aria-label={maxLabel} data-win="maximize" onClick={() => { toggleMaximizeWindow() }}>
          <Glyph kind={maximized ? 'restore' : 'maximize'} />
        </button>
      </Tip>
      <Tip label={l.close} side="bottom-end">
        <button type="button" className="cl-winbtn cl-winbtn--close" aria-label={l.close} data-win="close" onClick={() => { closeWindow() }}>
          <Glyph kind="close" />
        </button>
      </Tip>
    </div>
  )
}

/** The buttons with the labels of the UI language. Pages that are always English use WindowButtons with ENGLISH_WINDOW_LABELS. */
export default function WindowControls() {
  const { t } = useTranslation('desktop')
  return (
    <WindowButtons
      labels={{ group: t('window.group'), minimize: t('window.minimize'), maximize: t('window.maximize'), restore: t('window.restore'), close: t('window.close') }}
    />
  )
}
