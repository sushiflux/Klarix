import { useEffect, useId, useRef, useState, type AriaAttributes, type AriaRole, type FocusEventHandler, type KeyboardEventHandler, type MouseEventHandler, type ReactNode, type Ref } from 'react'
import { useTranslation } from 'react-i18next'
import { Eye, EyeSlash, WarningCircle } from '@phosphor-icons/react'
import ReservedMessage from '../feedback/ReservedMessage'
import { useFieldValidation, type FieldState } from '../../hooks/useFieldValidation'
import { reserveFor, type Rule } from '../../lib/rules'

/** Attributes passed straight to the input element (combobox semantics and focus/click hooks of composed fields). The field's own attributes win. */
export type FieldInputProps = AriaAttributes & {
  role?: AriaRole
  onFocus?: FocusEventHandler<HTMLInputElement | HTMLTextAreaElement>
  onClick?: MouseEventHandler<HTMLInputElement | HTMLTextAreaElement>
}

export interface FieldProps {
  name: string
  label: ReactNode
  value: string
  /** Receives the new string (not the event). */
  onChange: (next: string) => void
  /** `date` expects and reports `YYYY-MM-DD` or an empty string; an unfinished date is not reported by the browser, so it is never shown red. */
  type?: 'text' | 'password' | 'email' | 'number' | 'search' | 'tel' | 'url' | 'date'
  /** `select` needs `options`; it has no typing, so only `serverError`, `hint`, `disabled` and the other shared props apply to it. */
  as?: 'input' | 'textarea' | 'select'
  options?: readonly { value: string; label: string }[]
  rules?: readonly Rule[]
  /** True after a submit attempt: every problem is shown, also in untouched fields. */
  submitted?: boolean
  /** Answer of the server about this field; disappears the moment the value is edited. */
  serverError?: string | null
  hint?: ReactNode
  /** Extra long messages to reserve room for (rules add their own). */
  reserve?: string[]
  placeholder?: string
  autoComplete?: string
  disabled?: boolean
  /** Only the asterisk next to the label: the rule itself is `required()` in `rules`. */
  required?: boolean
  maxLength?: number
  inputMode?: 'text' | 'numeric' | 'decimal' | 'email' | 'tel' | 'search' | 'url'
  rows?: number
  autoFocus?: boolean
  /** Password fields: show/hide button inside the field. */
  revealable?: boolean
  suffix?: ReactNode
  inputRef?: Ref<HTMLInputElement & HTMLTextAreaElement>
  inputProps?: FieldInputProps
  onKeyDown?: KeyboardEventHandler<HTMLInputElement | HTMLTextAreaElement>
  onBlur?: () => void
  onValidity?: (state: FieldState) => void
  className?: string
  /** Changes when the form was reset (set by `useFormValidation.field`): the field turns back to untouched. */
  resetKey?: number
}

/**
 * The one form field of the app. Live validation on every keystroke (aria-invalid plus text, never colour alone), calm while untouched,
 * reserved room for its message, server answers that vanish on edit. Native validation attributes are deliberately not used.
 */
export default function Field({
  name, label, value, onChange, type = 'text', as = 'input', options = [], rules = [], submitted = false, serverError, hint, reserve = [],
  placeholder, autoComplete, disabled, required, maxLength, inputMode, rows = 3, autoFocus, revealable, suffix, inputRef, inputProps,
  onKeyDown, onBlur, onValidity, className = '', resetKey = 0,
}: FieldProps) {
  const { t } = useTranslation('forms')
  const id = useId()
  const messageId = `${id}-msg`
  const hintId = `${id}-hint`
  const [dirty, setDirty] = useState(false)
  const [revealed, setRevealed] = useState(false)

  // A server answer is tied to the value it was given for.
  const [prevServer, setPrevServer] = useState(serverError)
  const [serverAt, setServerAt] = useState<string | null>(null)
  if (serverError !== prevServer) {
    setPrevServer(serverError)
    setServerAt(serverError ? value : null)
  }
  // A form reset (`useFormValidation.reset`) bumps `resetKey`: the field is untouched again and forgets stale server answers.
  const [prevResetKey, setPrevResetKey] = useState(resetKey)
  if (resetKey !== prevResetKey) {
    setPrevResetKey(resetKey)
    setDirty(false)
    setServerAt(null)
  }
  const serverShown = serverError && serverAt === value ? serverError : null

  const v = useFieldValidation(value, rules, { dirty, submitted })
  const message = v.message ?? serverShown
  const invalid = v.invalid || serverShown !== null
  const state: FieldState = serverShown ? 'invalid' : v.state

  const reportRef = useRef(onValidity)
  useEffect(() => {
    reportRef.current = onValidity
  })
  useEffect(() => {
    reportRef.current?.(state)
  }, [state])

  const common = {
    ...inputProps,
    id,
    name,
    value,
    placeholder,
    autoComplete,
    disabled,
    maxLength,
    autoFocus,
    className: 'cl-field-control',
    'aria-invalid': invalid || undefined,
    'aria-describedby': [message || reserve.length ? messageId : '', hint ? hintId : ''].filter(Boolean).join(' ') || undefined,
    onBlur,
    onKeyDown,
    onChange: (e: { target: { value: string } }) => {
      setDirty(true)
      onChange(e.target.value)
    },
  }

  const isPassword = type === 'password'
  const inputType = isPassword && revealable && revealed ? 'text' : type

  return (
    <div className={`cl-field cl-field--validated ${invalid ? 'cl-field--invalid' : ''} ${className}`.trim()} data-field-name={name} data-state={state}>
      <label htmlFor={id}>
        {label}
        {required && <span className="cl-field-required" aria-hidden> *</span>}
      </label>
      <div className="cl-field-control-wrap">
        {as === 'select' ? (
          <select
            id={id}
            name={name}
            value={value}
            disabled={disabled}
            autoFocus={autoFocus}
            className="cl-field-control"
            aria-invalid={invalid || undefined}
            aria-describedby={common['aria-describedby']}
            onBlur={onBlur}
            onChange={(e) => {
              setDirty(true)
              onChange(e.target.value)
            }}
          >
            {options.map((o) => <option key={o.value} value={o.value}>{o.label}</option>)}
          </select>
        ) : as === 'textarea' ? (
          <textarea {...common} rows={rows} ref={inputRef as Ref<HTMLTextAreaElement>} />
        ) : (
          <input {...common} type={inputType} inputMode={inputMode} ref={inputRef as Ref<HTMLInputElement>} />
        )}
        {(revealable && isPassword) || suffix ? (
          <div className="cl-field-suffix">
            {revealable && isPassword && (
              <button
                type="button"
                className="cl-field-reveal"
                onClick={() => setRevealed((r) => !r)}
                aria-pressed={revealed}
                aria-label={revealed ? t('hidePassword') : t('showPassword')}
                disabled={disabled}
              >
                {revealed ? <EyeSlash size={18} aria-hidden /> : <Eye size={18} aria-hidden />}
              </button>
            )}
            {suffix}
          </div>
        ) : null}
      </div>
      {hint && <div id={hintId} className="cl-field-hint">{hint}</div>}
      <ReservedMessage id={messageId} className="cl-field-message" lines={1} reserve={[...reserveFor(rules), ...reserve]}>
        {message && (
          <span className="cl-field-message-text">
            <WarningCircle size={14} weight="fill" aria-hidden /> {message}
          </span>
        )}
      </ReservedMessage>
    </div>
  )
}
