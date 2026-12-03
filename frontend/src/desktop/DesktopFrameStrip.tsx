import { useDesktopShell } from './shellState'
import WindowControls, { WindowButtons } from './WindowControls'
import type { WindowLabels } from './windowLabels'

interface Props {
  /** Pages that are always English (status pages) pass the English labels; the others follow the UI language. */
  labels?: WindowLabels
}

/**
 * Screens without the layout (sign-in, first setup, forced password change and 2FA setup, status pages, access denied, crash page) have
 * no top bar. This strip is the window frame there: 56 px high, a drag area with the three window buttons at the right, so every state
 * can be moved and closed. Fixed and transparent: the page behind it keeps its own layout. In a browser it renders nothing.
 */
export default function DesktopFrameStrip({ labels }: Props) {
  const on = useDesktopShell()
  if (!on) return null
  return (
    <div className="cl-winstrip" data-desktop-strip>
      {labels ? <WindowButtons labels={labels} /> : <WindowControls />}
    </div>
  )
}
