import { useEffect, useId, useMemo, useState, type KeyboardEvent, type ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import { CaretDown } from '@phosphor-icons/react'
import Field, { type FieldProps } from '../form/Field'
import { searchBanks, type BankEntry } from './bankData'

type Passed = Pick<FieldProps, 'name' | 'rules' | 'submitted' | 'serverError' | 'onValidity' | 'placeholder' | 'required' | 'hint'>

interface Props extends Passed {
  label: ReactNode
  value: string
  onChange: (value: string) => void
  /** Called when a bank of the list is picked; the caller fills BLZ, BIC and FinTS URL. */
  onSelectBank: (bank: BankEntry) => void
}

/**
 * Bank name field with a pick list of the built-in banks (a combobox: arrow keys, Enter, Esc, one option read out at a time).
 * Any other bank is typed in freely; the form then asks for BLZ and FinTS URL by hand.
 */
export default function BankSearchInput({ label, value, onChange, onSelectBank, ...field }: Props) {
  const { t } = useTranslation('bank')
  const [open, setOpen] = useState(false)
  const [active, setActive] = useState(-1)
  const listId = useId()

  const results = useMemo(() => searchBanks(value), [value])
  const showList = open && (results.length > 0 || value.trim() !== '')
  const activeId = showList && active >= 0 && active < results.length ? `${listId}-${active}` : undefined

  // Esc closes the list first; only a second Esc reaches the dialog behind it
  useEffect(() => {
    if (!showList) return
    const onKey = (e: globalThis.KeyboardEvent) => {
      if (e.key !== 'Escape') return
      e.stopPropagation()
      e.preventDefault()
      setOpen(false)
    }
    window.addEventListener('keydown', onKey, true)
    return () => window.removeEventListener('keydown', onKey, true)
  }, [showList])

  const pick = (bank: BankEntry) => {
    onSelectBank(bank)
    setOpen(false)
    setActive(-1)
  }

  const onKeyDown = (e: KeyboardEvent) => {
    if (e.key === 'ArrowDown') {
      e.preventDefault()
      if (!open) setOpen(true)
      setActive((i) => Math.min(i + 1, results.length - 1))
    } else if (e.key === 'ArrowUp') {
      e.preventDefault()
      setActive((i) => Math.max(i - 1, 0))
    } else if (e.key === 'Enter' && showList && active >= 0 && active < results.length) {
      e.preventDefault()
      pick(results[active])
    }
  }

  return (
    <Field
      {...field}
      className="cl-bank-search"
      label={label}
      value={value}
      onChange={(v) => { onChange(v); setOpen(true); setActive(-1) }}
      autoComplete="off"
      inputProps={{
        role: 'combobox',
        'aria-autocomplete': 'list',
        'aria-haspopup': 'listbox',
        'aria-expanded': showList && results.length > 0,
        'aria-controls': showList && results.length > 0 ? listId : undefined,
        'aria-activedescendant': activeId,
        // Focusing or clicking the input opens the list (again after Esc)
        onFocus: () => setOpen(true),
        onClick: () => setOpen(true),
      }}
      onKeyDown={onKeyDown}
      onBlur={() => setOpen(false)}
      suffix={
        <>
          <CaretDown size={14} className="cl-bank-search-caret text-text-3 [transition:transform_0.2s] data-[open=true]:[transform:rotate(180deg)]" data-open={showList} aria-hidden />
          {showList && results.length > 0 && (
            <ul id={listId} role="listbox" aria-label={t('search.listLabel')} className="cl-bank-list cl-scroll pointer-events-auto absolute top-[calc(100%+4px)] right-0 left-0 z-5 m-0 max-h-[220px] overflow-y-auto rounded-md p-0 [background:var(--c-surface)] [border:1px_solid_var(--c-border-strong)] [box-shadow:var(--s-lg)] [list-style:none]">
              {results.map((b, i) => (
                <li
                  key={b.name}
                  id={`${listId}-${i}`}
                  role="option"
                  aria-selected={i === active}
                  data-active={i === active || undefined}
                  className="cl-bank-option flex min-h-(--target) cursor-pointer items-center justify-between gap-3 p-[0.5rem_1rem] text-[0.875rem] text-text [border-bottom:1px_solid_var(--c-border-l)] last:[border-bottom:none] data-active:text-primary-text data-active:[background:var(--c-primary-l)]"
                  // mousedown (not click) so the input keeps the focus and its blur does not close the list first
                  onMouseDown={(e) => { e.preventDefault(); pick(b) }}
                  onMouseMove={() => setActive(i)}
                >
                  <span className="cl-bank-option-name min-w-0 wrap-anywhere">{b.name}</span>
                  <span className="cl-bank-option-meta flex-none text-[0.72rem] text-text-3">{b.blz ? t('search.blz', { blz: b.blz }) : t('search.noBlz')}</span>
                </li>
              ))}
            </ul>
          )}
          {showList && results.length === 0 && <div className="cl-bank-list cl-bank-list--empty pointer-events-auto absolute top-[calc(100%+4px)] right-0 left-0 z-5 m-0 max-h-[220px] overflow-y-auto rounded-md p-[0.875rem_1rem] text-[0.82rem] text-text-2 [background:var(--c-surface)] [border:1px_solid_var(--c-border-strong)] [box-shadow:var(--s-lg)] [line-height:1.4] [list-style:none]" role="status">{t('search.none')}</div>}
        </>
      }
    />
  )
}
