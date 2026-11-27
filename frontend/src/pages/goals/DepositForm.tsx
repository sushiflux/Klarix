import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import type { Goal } from '../../api/goals'
import Field from '../../components/form/Field'
import LoadingButton from '../../components/controls/LoadingButton'
import ErrorNotice from '../../components/feedback/ErrorNotice'
import ReservedMessage from '../../components/feedback/ReservedMessage'
import { useFormValidation } from '../../hooks/useFormValidation'
import { required } from '../../lib/rules'
import { fmtFull } from './money'
import { amountRule, MAX_AMOUNT, parseDecimal } from './numberRules'
import { splitServerError } from './serverErrors'

interface Props {
  goal: Goal
  onDeposit: (amount: number) => Promise<void>
  onClose: () => void
}

/** Deposit into one savings goal. A dialog that only does this one thing, so it closes after saving. */
export default function DepositForm({ goal, onDeposit, onClose }: Props) {
  const { t } = useTranslation('goals')
  const [amount, setAmount] = useState('')
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [serverFields, setServerFields] = useState<Record<string, string>>({})
  const remaining = Math.max(0, goal.targetAmount - goal.currentAmount)

  const v = useFormValidation(
    { amount: [required(), amountRule('goals', { greaterThan: 0, max: MAX_AMOUNT })] },
    { amount },
  )

  // The server credits at most up to the target: say so while typing instead of surprising the user afterwards.
  const typed = parseDecimal(amount)
  const capped = typed !== null && typed > remaining
  const cappedText = t('deposit.capped', { amount: fmtFull(remaining) })

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (!v.attempt()) return
    setSaving(true)
    setError(null)
    setServerFields({})
    try {
      await onDeposit(parseDecimal(amount) ?? 0)
      onClose()
    } catch (err) {
      const s = splitServerError(err, ['amount'])
      setServerFields(s.fields)
      setError(s.rest)
    } finally {
      setSaving(false)
    }
  }

  return (
    <form onSubmit={submit} noValidate className="cl-form-stack">
      <div className="cl-info-box">{t('deposit.remaining', { amount: fmtFull(remaining) })}</div>
      <Field {...v.field('amount')} label={t('deposit.amount')} value={amount} onChange={setAmount} required
             inputMode="decimal" suffix={<span className="cl-field-unit" aria-hidden>€</span>} serverError={serverFields.amount} />
      <ReservedMessage lines={1} reserve={[cappedText]} className="cl-note-slot">
        {capped && cappedText}
      </ReservedMessage>

      {error != null && <ErrorNotice error={error} title={t('deposit.failed')} />}

      <div className="cl-form-actions">
        <button type="button" className="cl-btn cl-btn-ghost" onClick={onClose}>{t('deposit.cancel')}</button>
        <LoadingButton type="submit" className="cl-btn cl-btn-primary" loading={saving}>{t('deposit.submit')}</LoadingButton>
      </div>
    </form>
  )
}
