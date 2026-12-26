import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Plus } from 'lucide-react'
import type { Goal, GoalInput } from '../../api/goals'
import type { AccountSummary } from '../../api/accounts'
import Field from '../../components/form/Field'
import LoadingButton from '../../components/controls/LoadingButton'
import ErrorNotice from '../../components/feedback/ErrorNotice'
import { useFormValidation } from '../../hooks/useFormValidation'
import { maxLength, required } from '../../lib/rules'
import { nextColor } from '../../lib/nextColor'
import { amountRule, dateRule, MAX_AMOUNT, parseDecimal, toFieldText } from './numberRules'
import { ACCOUNT_SERVER_RESERVE, accountFieldValue, accountFromField, accountOptions } from './accountScope'
import { splitServerError } from './serverErrors'
import ColorField from './ColorField'
import IconField from './IconField'

const ICON_OPTIONS = [
  'savings', 'home', 'directions_car', 'flight', 'school',
  'laptop', 'phone_android', 'favorite', 'beach_access', 'star',
]

// Goal colours are user data (stored with the goal), not theme colours.
const COLOR_PRESETS = [
  '#6366f1', '#16a34a', '#dc2626', '#f59e0b', '#0ea5e9',
  '#8b5cf6', '#ec4899', '#14b8a6', '#f97316', '#64748b',
]

const KNOWN_FIELDS = ['name', 'targetAmount', 'currentAmount', 'deadline', 'notes', 'accountId']

interface Props {
  goal?: Goal
  /** The user's accounts for the optional account field (creation order). */
  accounts: AccountSummary[]
  onSave: (d: GoalInput) => Promise<void>
  onClose: () => void
  /** Colours of the existing goals; a new one starts with a different one. */
  usedColors: string[]
}

/** Create / edit form of a savings goal: live validation on every keystroke, errors of the server at the field or as a full notice. */
export default function GoalForm({ goal, accounts, onSave, onClose, usedColors }: Props) {
  const { t } = useTranslation('goals')
  const [name, setName] = useState(goal?.name ?? '')
  const [target, setTarget] = useState(goal ? toFieldText(goal.targetAmount) : '')
  const [current, setCurrent] = useState(goal && goal.currentAmount > 0 ? toFieldText(goal.currentAmount) : '')
  const [deadline, setDeadline] = useState(goal?.deadline ? goal.deadline.slice(0, 10) : '')
  // The account is optional; a new goal starts without one, so it shows under every account choice
  const [account, setAccount] = useState(accountFieldValue(accounts, goal?.accountId))
  const [icon, setIcon] = useState(goal?.icon ?? 'savings')
  const [color, setColor] = useState(() => goal?.color ?? nextColor(usedColors))
  const [notes, setNotes] = useState(goal?.notes ?? '')
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [serverFields, setServerFields] = useState<Record<string, string>>({})

  const v = useFormValidation(
    {
      name: [required(), maxLength(100)],
      target: [required(), amountRule('goals', { greaterThan: 0, max: MAX_AMOUNT })],
      current: [amountRule('goals', { min: 0, max: MAX_AMOUNT })],
      deadline: [dateRule('goals')],
      notes: [maxLength(500)],
    },
    { name, target, current, deadline, notes },
  )

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (!v.attempt()) return
    setSaving(true)
    setError(null)
    setServerFields({})
    try {
      await onSave({
        name: name.trim(),
        targetAmount: parseDecimal(target) ?? 0,
        currentAmount: parseDecimal(current) ?? 0,
        deadline: deadline || null,
        accountId: accountFromField(account),
        color,
        icon,
        notes: notes.trim(),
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

  const unit = <span className="cl-field-unit" aria-hidden>€</span>

  return (
    <form onSubmit={submit} noValidate className="cl-form-stack">
      <Field {...v.field('name')} label={t('form.name')} value={name} onChange={setName} required
             placeholder={t('form.namePlaceholder')} serverError={serverFields.name} />

      <div className="cl-form-row">
        <Field {...v.field('target')} label={t('form.target')} value={target} onChange={setTarget} required
               inputMode="decimal" suffix={unit} serverError={serverFields.targetAmount} />
        <Field {...v.field('current')} label={t('form.current')} value={current} onChange={setCurrent}
               inputMode="decimal" suffix={unit} serverError={serverFields.currentAmount} />
      </div>

      <div className="cl-form-row">
        <Field type="date" {...v.field('deadline')} label={t('form.deadline')} value={deadline} onChange={setDeadline}
         serverError={serverFields.deadline} />
        <Field as="select" name="account" label={t('form.account')} value={account} onChange={setAccount}
               options={accountOptions(accounts, t('form.accountNone'))} serverError={serverFields.accountId} reserve={ACCOUNT_SERVER_RESERVE} />
      </div>

      <IconField label={t('form.icon')} value={icon} onChange={setIcon} icons={ICON_OPTIONS} />
      <ColorField ns="goals" label={t('form.color')} value={color} onChange={setColor} presets={COLOR_PRESETS} />

      <Field {...v.field('notes')} label={t('form.notes')} value={notes} onChange={setNotes}
             placeholder={t('form.notesPlaceholder')} serverError={serverFields.notes} />

      {error != null && <ErrorNotice error={error} title={t('form.saveFailed')} />}

      <div className="cl-form-actions">
        <button type="button" className="cl-btn cl-btn-ghost" onClick={onClose}>{t('form.cancel')}</button>
        {goal ? (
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
