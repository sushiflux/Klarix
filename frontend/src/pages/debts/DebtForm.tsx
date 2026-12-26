import { useId, useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Plus } from 'lucide-react'
import type { Debt, DebtInput } from '../../api/debts'
import type { Lender } from '../../api/lenders'
import type { AccountSummary } from '../../api/accounts'
import Field from '../../components/form/Field'
import Toggle from '../../components/controls/Toggle'
import LoadingButton from '../../components/controls/LoadingButton'
import ErrorNotice from '../../components/feedback/ErrorNotice'
import ReservedMessage from '../../components/feedback/ReservedMessage'
import { useFormValidation } from '../../hooks/useFormValidation'
import { formatNumber } from '../../i18n/format'
import { maxLength, required, type SyncRule } from '../../lib/rules'
import { nextColor } from '../../lib/nextColor'
import { useToday } from '../goals/clock'
import ColorField from '../goals/ColorField'
import { fmtFull } from '../goals/money'
import { amountRule, dateRule, MAX_AMOUNT, MAX_RATE, parseDecimal, toFieldText } from '../goals/numberRules'
import { ACCOUNT_SERVER_RESERVE, accountFieldValue, accountFromField, accountOptions } from '../goals/accountScope'
import { splitServerError } from '../goals/serverErrors'
import { simulateLoan } from './loan'

// Loan colours are user data (stored with the loan), not theme colours.
const COLOR_PRESETS = [
  '#6366f1', '#dc2626', '#d97706', '#0ea5e9',
  '#8b5cf6', '#ec4899', '#14b8a6', '#64748b',
]

const KNOWN_FIELDS = [
  'name', 'originalAmount', 'remainingAmount', 'interestRate', 'introInterestRate', 'introMonths', 'monthlyPayment', 'startDate', 'notes', 'accountId',
]

const textOrEmpty = (n: number | null | undefined, keepZero = false) => (n == null || (n === 0 && !keepZero) ? '' : toFieldText(n))

interface Props {
  debt?: Debt
  // Pre-filled values without a full Debt object, e.g. "add as loan" from a transaction (Transactions.tsx), where only the
  // name, monthly instalment and start date are known.
  initial?: Partial<DebtInput>
  lenders: Lender[]
  /** The user's accounts for the optional account field (creation order). */
  accounts: AccountSummary[]
  onSave: (d: DebtInput) => Promise<void>
  onClose: () => void
  /** Colours of the existing loans, where the caller has them; a new one starts with a different one. */
  usedColors?: string[]
}

/** Create / edit form of a loan with live validation, a live cost preview with fixed room, and errors of the server at the field. */
export default function DebtForm({ debt, initial, lenders, accounts, onSave, onClose, usedColors = [] }: Props) {
  const { t } = useTranslation('debts')
  const today = useToday()
  const lenderId = useId()

  const [name, setName] = useState(debt?.name ?? initial?.name ?? '')
  const [lender, setLender] = useState<number | null>(debt?.lenderId ?? initial?.lenderId ?? null)
  // The account is optional; a new loan starts without one (or with the one of the transaction it is made from), so it shows under every account choice
  const [account, setAccount] = useState(accountFieldValue(accounts, debt?.accountId ?? initial?.accountId))
  const [original, setOriginal] = useState(textOrEmpty(debt?.originalAmount ?? initial?.originalAmount))
  const [paid, setPaid] = useState(
    textOrEmpty(debt ? debt.originalAmount - debt.remainingAmount : 0),
  )
  const [rate, setRate] = useState(textOrEmpty(debt?.interestRate ?? initial?.interestRate))
  const [monthly, setMonthly] = useState(textOrEmpty(debt?.monthlyPayment ?? initial?.monthlyPayment))
  const [hasIntro, setHasIntro] = useState((debt?.introInterestRate ?? initial?.introInterestRate) != null)
  const [introRate, setIntroRate] = useState(textOrEmpty(debt?.introInterestRate ?? initial?.introInterestRate, true))
  const [introMonths, setIntroMonths] = useState(textOrEmpty(debt?.introMonths ?? initial?.introMonths))
  const [startDate, setStartDate] = useState(debt?.startDate?.slice(0, 10) ?? initial?.startDate ?? today)
  const [color, setColor] = useState(() => debt?.color ?? initial?.color ?? nextColor(usedColors))
  const [notes, setNotes] = useState(debt?.notes ?? initial?.notes ?? '')
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [serverFields, setServerFields] = useState<Record<string, string>>({})

  const originalNum = parseDecimal(original)
  const paidMax: SyncRule = {
    id: 'paidMax',
    check: (value) => {
      const p = parseDecimal(value)
      return p !== null && originalNum !== null && p > originalNum ? t('rules.paidTooHigh', { amount: fmtFull(originalNum) }) : null
    },
    reserve: () => [t('rules.paidTooHigh', { amount: fmtFull(MAX_AMOUNT) })],
  }

  const v = useFormValidation(
    {
      name: [required(), maxLength(100)],
      original: [required(), amountRule('debts', { greaterThan: 0, max: MAX_AMOUNT })],
      paid: [amountRule('debts', { min: 0, max: MAX_AMOUNT }), paidMax],
      rate: [amountRule('debts', { min: 0, max: MAX_RATE, decimals: 3 })],
      monthly: [required(), amountRule('debts', { greaterThan: 0, max: MAX_AMOUNT })],
      introRate: hasIntro ? [required(), amountRule('debts', { min: 0, max: MAX_RATE, decimals: 3 })] : [],
      introMonths: hasIntro ? [required(), amountRule('debts', { greaterThan: 0, max: 1200, integer: true })] : [],
      startDate: [required(), dateRule('debts')],
      notes: [maxLength(500)],
    },
    { name, original, paid, rate, monthly, introRate, introMonths, startDate, notes },
  )

  // Live figures (always shown, so nothing moves while typing)
  const paidNum = parseDecimal(paid) ?? 0
  const rateNum = parseDecimal(rate) ?? 0
  const monthlyNum = parseDecimal(monthly) ?? 0
  const introRateNum = hasIntro ? parseDecimal(introRate) : null
  const introMonthsNum = hasIntro ? parseDecimal(introMonths) : null
  const remaining = Math.max(0, Math.round(((originalNum ?? 0) - paidNum) * 100) / 100)
  const cost = simulateLoan(originalNum ?? 0, monthlyNum, rateNum, introRateNum, introMonthsNum)
  const monthlyInterest = ((originalNum ?? 0) * rateNum) / 100 / 12
  const neverRepaid = (originalNum ?? 0) > 0 && monthlyNum > 0 && cost === null
  const neverRepaidText = t('form.neverRepaid', { interest: fmtFull(monthlyInterest) })
  const neverRepaidReserve = t('form.neverRepaid', { interest: fmtFull(MAX_AMOUNT) })

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (!v.attempt()) return
    setSaving(true)
    setError(null)
    setServerFields({})
    try {
      await onSave({
        name: name.trim(),
        originalAmount: originalNum ?? 0,
        remainingAmount: remaining,
        interestRate: rateNum,
        introInterestRate: hasIntro ? introRateNum : null,
        introMonths: hasIntro ? introMonthsNum : null,
        monthlyPayment: monthlyNum,
        startDate,
        notes: notes.trim() || null,
        color,
        lenderId: lender,
        accountId: accountFromField(account),
      })
      onClose()
    } catch (err) {
      const s = splitServerError(err, KNOWN_FIELDS)
      setServerFields(s.fields)
      setError(s.rest)
    } finally {
      setSaving(false)
    }
  }

  const percent = <span className="cl-field-unit" aria-hidden>%</span>
  const euro = <span className="cl-field-unit" aria-hidden>€</span>

  return (
    <form onSubmit={submit} noValidate className="cl-form-stack">
      <div className="cl-form-row">
        <Field {...v.field('name')} label={t('form.name')} value={name} onChange={setName} required
               placeholder={t('form.namePlaceholder')} serverError={serverFields.name} />
        <div className="cl-field">
          <label htmlFor={lenderId}>{t('form.lender')}</label>
          <select id={lenderId} value={lender ?? ''} onChange={e => setLender(e.target.value ? parseInt(e.target.value) : null)}>
            <option value="">{t('form.lenderNone')}</option>
            {lenders.map(l => <option key={l.id} value={l.id}>{l.name}</option>)}
          </select>
        </div>
      </div>

      <div className="cl-form-row">
        <Field {...v.field('original')} label={t('form.original')} value={original} onChange={setOriginal} required
               inputMode="decimal" suffix={euro} serverError={serverFields.originalAmount} />
        <Field {...v.field('paid')} label={t('form.paid')} value={paid} onChange={setPaid}
               inputMode="decimal" suffix={euro} serverError={serverFields.remainingAmount} />
      </div>
      <div className="cl-form-line">
        {t('form.remaining')}: <strong className="cl-form-line-value">{fmtFull(remaining)}</strong>
      </div>

      <Field {...v.field('rate')} label={hasIntro ? t('form.rateRegular') : t('form.rate')} value={rate} onChange={setRate}
             inputMode="decimal" suffix={percent} placeholder={t('form.ratePlaceholder')} serverError={serverFields.interestRate}
             hint={t('form.ratePerMonth', { value: formatNumber(rateNum / 12, { minimumFractionDigits: 3, maximumFractionDigits: 3 }) })} />

      <Field {...v.field('monthly')} label={t('form.monthly')} value={monthly} onChange={setMonthly} required
             inputMode="decimal" suffix={euro} placeholder={t('form.monthlyPlaceholder')} serverError={serverFields.monthlyPayment} />

      <Toggle checked={hasIntro} label={<>{t('form.intro')} <span className="cl-switch-sub">({t('form.introHint')})</span></>}
              onChange={on => {
                setHasIntro(on)
                if (on) {
                  setIntroRate(r => r === '' ? '0' : r)
                  setIntroMonths(m => m === '' ? '3' : m)
                }
              }} />

      <div className="cl-form-row">
        <Field {...v.field('introRate')} label={t('form.introRate')} value={introRate} onChange={setIntroRate} disabled={!hasIntro}
               inputMode="decimal" suffix={percent} serverError={serverFields.introInterestRate} />
        <Field {...v.field('introMonths')} label={t('form.introMonths')} value={introMonths} onChange={setIntroMonths} disabled={!hasIntro}
               inputMode="numeric" serverError={serverFields.introMonths} />
      </div>

      <div className="cl-summary-grid" aria-live="polite">
        <div>
          <div className="cl-summary-label">{t('form.totalRepayment')}</div>
          <div className="cl-summary-value">{cost ? fmtFull(cost.totalRepayment) : '–'}</div>
        </div>
        <div>
          <div className="cl-summary-label">{t('form.totalInterest')}</div>
          <div className="cl-summary-value cl-summary-value--bad">{cost ? `+${fmtFull(cost.totalInterest)}` : '–'}</div>
        </div>
        <div>
          <div className="cl-summary-label">{t('form.duration')}</div>
          <div className="cl-summary-value">{cost ? t('form.months', { count: cost.months }) : '–'}</div>
        </div>
      </div>
      <ReservedMessage lines={2} reserve={[neverRepaidReserve]} className="cl-note-slot cl-note-slot--warn">
        {neverRepaid && neverRepaidText}
      </ReservedMessage>

      <div className="cl-form-row">
        <Field type="date" {...v.field('startDate')} label={t('form.startDate')} value={startDate} onChange={setStartDate} required
         serverError={serverFields.startDate} />
        <Field as="select" name="account" label={t('form.account')} value={account} onChange={setAccount}
               options={accountOptions(accounts, t('form.accountNone'))} serverError={serverFields.accountId} reserve={ACCOUNT_SERVER_RESERVE} />
      </div>

      <ColorField ns="debts" label={t('form.color')} value={color} onChange={setColor} presets={COLOR_PRESETS} />

      <Field {...v.field('notes')} label={t('form.notes')} value={notes} onChange={setNotes}
             placeholder={t('form.notesPlaceholder')} serverError={serverFields.notes} />

      {error != null && <ErrorNotice error={error} title={t('form.saveFailed')} />}

      <div className="cl-form-actions">
        <button type="button" className="cl-btn cl-btn-ghost" onClick={onClose}>{t('form.cancel')}</button>
        {debt ? (
          <LoadingButton type="submit" className="cl-btn cl-btn-primary" loading={saving}>{t('form.save')}</LoadingButton>
        ) : (
          <LoadingButton type="submit" className="cl-btn cl-add-accent" loading={saving}>
            <Plus size={15} aria-hidden /> {t('form.create')}
          </LoadingButton>
        )}
      </div>
    </form>
  )
}
