import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import type { Debt } from '../../api/debts'
import Field from '../../components/form/Field'
import Toggle from '../../components/controls/Toggle'
import LoadingButton from '../../components/controls/LoadingButton'
import ErrorNotice from '../../components/feedback/ErrorNotice'
import { useFormValidation } from '../../hooks/useFormValidation'
import { required } from '../../lib/rules'
import { fmtFull } from '../goals/money'
import { amountRule, MAX_AMOUNT, parseDecimal, toFieldText } from '../goals/numberRules'
import { splitServerError } from '../goals/serverErrors'

interface Props {
  debt: Debt
  onPay: (amount: number, isSpecial: boolean) => Promise<void>
  onClose: () => void
}

/** Book a payment on one loan. A dialog that only does this one thing, so it closes after saving. */
export default function PayForm({ debt, onPay, onClose }: Props) {
  const { t } = useTranslation('debts')
  const [amount, setAmount] = useState(debt.monthlyPayment > 0 ? toFieldText(debt.monthlyPayment) : '')
  const [special, setSpecial] = useState(false)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [serverFields, setServerFields] = useState<Record<string, string>>({})

  const v = useFormValidation(
    { amount: [required(), amountRule('debts', { greaterThan: 0, max: MAX_AMOUNT })] },
    { amount },
  )

  const amountNum = parseDecimal(amount) ?? 0
  const interestPortion = special ? 0 : debt.remainingAmount * (debt.interestRate / 100 / 12)
  const principalPortion = Math.max(0, amountNum - interestPortion)
  const showSplit = !special && debt.interestRate > 0 && amountNum > 0

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (!v.attempt()) return
    setSaving(true)
    setError(null)
    setServerFields({})
    try {
      await onPay(amountNum, special)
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
      <div className="cl-info-box">{t('pay.remaining', { amount: fmtFull(debt.remainingAmount) })}</div>

      <Field {...v.field('amount')} label={t('pay.amount')} value={amount} onChange={setAmount} required
             inputMode="decimal" suffix={<span className="cl-field-unit" aria-hidden>€</span>} serverError={serverFields.amount} />

      <Toggle checked={special} label={<>{t('pay.special')} <span className="cl-switch-sub">({t('pay.specialHint')})</span></>}
              onChange={on => {
                setSpecial(on)
                if (on) setAmount(toFieldText(debt.remainingAmount))
              }} />

      <div className="cl-summary-grid cl-summary-grid--2">
        <div>
          <div className="cl-summary-label">{t('pay.interestPart')}</div>
          <div className="cl-summary-value cl-summary-value--bad">{showSplit ? fmtFull(interestPortion) : '–'}</div>
        </div>
        <div>
          <div className="cl-summary-label">{t('pay.principalPart')}</div>
          <div className="cl-summary-value cl-summary-value--good">{showSplit ? fmtFull(principalPortion) : '–'}</div>
        </div>
      </div>

      {error != null && <ErrorNotice error={error} title={t('pay.failed')} />}

      <div className="cl-form-actions">
        <button type="button" className="cl-btn cl-btn-ghost" onClick={onClose}>{t('pay.cancel')}</button>
        <LoadingButton type="submit" className="cl-btn cl-btn-primary" loading={saving}>{t('pay.submit')}</LoadingButton>
      </div>
    </form>
  )
}
