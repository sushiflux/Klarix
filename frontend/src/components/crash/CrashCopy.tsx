import { useEffect, useRef, useState } from 'react'
import { copyText } from '../feedback/copyText'

/** Copy button of the crash pages: English, no i18n, no theme tokens. "Copied" replaces the label in the same box. */
export default function CrashCopy({ text, className = '' }: { text: () => string; className?: string }) {
  const [state, setState] = useState<'idle' | 'copied' | 'failed'>('idle')
  const timer = useRef<ReturnType<typeof setTimeout> | undefined>(undefined)
  useEffect(() => () => clearTimeout(timer.current), [])

  const onClick = async () => {
    const ok = await copyText(text())
    setState(ok ? 'copied' : 'failed')
    clearTimeout(timer.current)
    timer.current = setTimeout(() => setState('idle'), 1800)
  }

  return (
    <button type="button" className={`cl-copy-btn-plain ${className}`.trim()} onClick={onClick}>
      <span style={{ gridArea: '1 / 1', visibility: state === 'idle' ? 'visible' : 'hidden' }}>Copy details</span>
      <span style={{ gridArea: '1 / 1', visibility: state === 'idle' ? 'hidden' : 'visible' }}>{state === 'failed' ? 'Copy failed' : 'Copied'}</span>
    </button>
  )
}
