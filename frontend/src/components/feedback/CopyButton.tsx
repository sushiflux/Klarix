import { useEffect, useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Check, Copy } from '@phosphor-icons/react'
import { copyText } from './copyText'

interface Props {
  /** Text to copy, or a function producing it at click time (e.g. with the current time). */
  text: string | (() => string)
  label?: string
  className?: string
}

/**
 * "Kopieren" button. After the click "Kopiert" replaces the label inside the same box: both labels share one grid cell,
 * so the button never changes size and nothing around it moves.
 */
export default function CopyButton({ text, label, className = '' }: Props) {
  const { t } = useTranslation('common')
  const [state, setState] = useState<'idle' | 'copied' | 'failed'>('idle')
  const timer = useRef<ReturnType<typeof setTimeout> | undefined>(undefined)

  useEffect(() => () => clearTimeout(timer.current), [])

  const onClick = async () => {
    const ok = await copyText(typeof text === 'function' ? text() : text)
    setState(ok ? 'copied' : 'failed')
    clearTimeout(timer.current)
    timer.current = setTimeout(() => setState('idle'), 1800)
  }

  const idleLabel = label ?? t('copy')
  const stateLabel = state === 'failed' ? t('copyFailed') : t('copied')

  return (
    <button type="button" className={`cl-copy-btn ${className}`.trim()} onClick={onClick} data-state={state}>
      <span className="cl-copy-btn-cell" data-active={state === 'idle'}>
        <Copy size={15} aria-hidden /> {idleLabel}
      </span>
      <span className="cl-copy-btn-cell" data-active={state !== 'idle'} aria-hidden={state === 'idle'}>
        <Check size={15} aria-hidden /> {stateLabel}
      </span>
      <span className="cl-sr-only" role="status" aria-live="polite">{state === 'idle' ? '' : stateLabel}</span>
    </button>
  )
}
