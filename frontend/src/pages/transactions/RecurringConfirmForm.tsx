import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import i18n from '../../i18n'
import Field from '../../components/form/Field'
import Segmented from '../../components/controls/Segmented'
import LoadingButton from '../../components/controls/LoadingButton'
import ErrorNotice from '../../components/feedback/ErrorNotice'
import { useFormValidation } from '../../hooks/useFormValidation'
import { maxLength, required, type Rule, type SyncRule } from '../../lib/rules'

type Mode = 'none' | 'months' | 'date'

const tr = (key: string) => i18n.t(key, { ns: 'transactions' }) as string

/** The end date that "n months after the booking" gives, or null when it cannot be represented. */
function endDateAfterMonths(bookingDate: string, n: number): string | null {
  const d = new Date(bookingDate)
  d.setMonth(d.getMonth() + n)
  return Number.isNaN(d.getTime()) || d.getFullYear() > 9999 ? null : d.toISOString().slice(0, 10)
}

const monthsRule = (bookingDate: string): SyncRule => ({
  id: 'months',
  check: (v) => {
    if (v === '') return null
    if (!/^\d+$/.test(v) || Number(v) < 1) return tr('form.monthsInvalid')
    return endDateAfterMonths(bookingDate, Number(v)) === null ? tr('form.monthsTooBig') : null
  },
  reserve: () => [tr('form.monthsInvalid'), tr('form.monthsTooBig')],
})

const dateRule = (): SyncRule => ({
  id: 'date',
  // A date input hands over '' for an incomplete or impossible date.
  check: (v) => (v === '' ? null : /^\d{4}-\d{2}-\d{2}$/.test(v) && !Number.isNaN(new Date(v).getTime()) ? null : tr('form.endDateInvalid')),
  reserve: () => [tr('form.endDateInvalid')],
})

interface Props {
  tx: { description: string; date: string }
  /** Rejects when saving fails; the form then stays open and shows the error. */
  onSave: (name: string, endDate: string | null) => Promise<void>
  onClose: () => void
}

/**
 * Content of the "mark as recurring" dialog. Name and duration are optional: the name falls back to the original description,
 * an empty duration means "unlimited". Live validation on every keystroke; a failed save keeps the dialog open with the full error.
 */
export default function RecurringConfirmForm({ tx, onSave, onClose }: Props) {
  const { t } = useTranslation('transactions')
  const [name, setName] = useState(tx.description)
  const [mode, setMode] = useState<Mode>('none')
  const [months, setMonths] = useState('')
  const [endDate, setEndDate] = useState('')
  const [saving, setSaving] = useState(false)
  const [saveError, setSaveError] = useState<unknown>(null)

  const monthsRules: Rule[] = mode === 'months' ? [required(), monthsRule(tx.date)] : []
  const dateRules: Rule[] = mode === 'date' ? [required(), dateRule()] : []
  const form = useFormValidation(
    { name: [maxLength(2000)], months: monthsRules, endDate: dateRules },
    { name, months, endDate },
  )

  const computedEndDate = (): string | null => {
    if (mode === 'date') return endDate || null
    if (mode === 'months' && months) return endDateAfterMonths(tx.date, Number(months))
    return null
  }

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (saving || !form.attempt()) return
    setSaving(true)
    setSaveError(null)
    try {
      await onSave(name.trim() || tx.description, computedEndDate())
      onClose()
    } catch (err) {
      setSaveError(err)
      setSaving(false)
    }
  }

  return (
    <form onSubmit={submit} noValidate className="cl-tx-form flex flex-col gap-4">
      <Field
        {...form.field('name')}
        label={t('form.name')}
        value={name}
        onChange={setName}
        placeholder={tx.description}
        hint={t('form.nameHint')}
      />

      <div className="cl-field">
        <span className="cl-tx-form-label ml-[0.1rem] text-sm text-text-2 [font-weight:600]">{t('form.duration')}</span>
        <Segmented
          value={mode}
          onChange={setMode}
          ariaLabel={t('form.duration')}
          fullWidth
          options={[
            { value: 'none', label: t('form.durationNone') },
            { value: 'months', label: t('form.durationMonths') },
            { value: 'date', label: t('form.durationDate') },
          ]}
        />
      </div>

      {/* The duration input keeps its room whichever option is active, so switching the option moves nothing. */}
      <div className="cl-tx-form-slot min-h-32">
        {mode === 'none' && <p className="cl-field-hint">{t('form.noneHint')}</p>}
        {mode === 'months' && (
          <Field
            {...form.field('months')}
            label={t('form.months')}
            type="number"
            inputMode="numeric"
            value={months}
            onChange={setMonths}
            placeholder={t('form.monthsPlaceholder')}
            autoFocus
          />
        )}
        {mode === 'date' && (
          <Field
            {...form.field('endDate')}
            label={t('form.endDate')}
            type="date"
            value={endDate}
            onChange={setEndDate}
            autoFocus
          />
        )}
      </div>

      {saveError != null && <ErrorNotice error={saveError} title={t('form.saveFailed')} />}

      <div className="cl-tx-form-actions flex flex-wrap justify-end gap-3 pt-2 [&_.cl-btn]:max-w-full [&_.cl-btn]:whitespace-normal">
        <button type="button" className="cl-btn cl-btn-ghost" onClick={onClose}>{t('form.cancel')}</button>
        <LoadingButton type="submit" className="cl-btn cl-btn-primary" loading={saving}>{t('form.save')}</LoadingButton>
      </div>
    </form>
  )
}
