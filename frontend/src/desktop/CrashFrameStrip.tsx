import { useEffect } from 'react'
import { isHostAvailable, setBridgeEnabled } from './bridge'
import { WindowButtons } from './WindowControls'
import { ENGLISH_WINDOW_LABELS } from './windowLabels'

/**
 * The frame strip of the crash page. The crash page sits outside every provider and must not depend on the translations or the edition
 * boot (it may be what crashed): a window host object means the program, so the strip shows and the bridge is switched on here. English.
 */
export default function CrashFrameStrip() {
  const inProgram = isHostAvailable()
  useEffect(() => { if (inProgram) setBridgeEnabled(true) }, [inProgram])
  if (!inProgram) return null
  return (
    <div className="cl-winstrip cl-winstrip--crash" data-desktop-strip>
      <WindowButtons labels={ENGLISH_WINDOW_LABELS} />
    </div>
  )
}
