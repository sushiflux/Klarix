import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Link } from 'react-router'
import { CheckCircle } from '@phosphor-icons/react'
import type { BudgetItem } from '../../api/budgets'
import type { Category } from '../../api/categories'
import Field from '../../components/form/Field'
import LoadingButton from '../../components/controls/LoadingButton'
import ErrorNotice from '../../components/feedback/ErrorNotice'
import CategoryIcon from '../../components/shared/CategoryIcon'
import { useFormValidation } from '../../hooks/useFormValidation'
import { required } from '../../lib/rules'
import { splitServerError } from '../categories/serverErrors'
import { amountRule, amountToInput, parseAmount } from './amount'

interface Props {
  /** The budget being edited; without it a new one is created. */
  budget?: BudgetItem
  /** Main categories only (the server accepts budgets for nothing else). */
  cats: Category[]
  budgets: BudgetItem[]
  monthLabel: string
  onSave: (categoryId: number, amount: number) => Promise<void>
  onClose: () => void
}

const KNOWN_FIELDS = ['plannedAmount', 'categoryId']

export default function BudgetForm({ budget, cats, budgets, monthLabel, onSave, onClose }: Props) {
  const { t, i18n } = useTranslation('budget')
  const plannedIds = budgets.map((b) => b.categoryId)
  const free = cats.filter((c) => !plannedIds.includes(c.id))

  const [catId, setCatId] = useState<number>(budget?.categoryId ?? free[0]?.id ?? 0)
  const [amount, setAmount] = useState(() => (budget ? amountToInput(budget.plannedAmount, i18n.language === 'de') : ''))
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [serverFields, setServerFields] = useState<Record<string, string>>({})

  const v = useFormValidation(
    {
      amount: [
        required(),
        amountRule({ format: t('form.amountFormat'), decimals: t('form.amountDecimals'), tooBig: t('form.amountTooBig') }),
      ],
    },
    { amount },
  )

  if (!budget && cats.length === 0) {
    return (
      <div className="cl-bd-form-state">
        <p>{t('form.noCategories')}</p>
        <div className="cl-bd-form-actions">
          <button type="button" className="cl-btn cl-btn-ghost" onClick={onClose}>{t('form.close')}</button>
          <Link className="cl-btn cl-btn-primary" to="/categories" onClick={onClose}>{t('form.toCategories')}</Link>
        </div>
      </div>
    )
  }

  if (!budget && free.length === 0) {
    return (
      <div className="cl-bd-form-state">
        <p>{t('form.allPlanned', { month: monthLabel })}</p>
        <div className="cl-bd-form-actions">
          <button type="button" className="cl-btn cl-btn-primary" onClick={onClose}>{t('form.close')}</button>
        </div>
      </div>
    )
  }

  const editedCategory = budget ? cats.find((c) => c.id === budget.categoryId) ?? budget.category : undefined

  const submit = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!v.attempt() || !catId) return
    const value = parseAmount(amount)
    if (value === null) return
    setSaving(true)
    setError(null)
    setServerFields({})
    try {
      await onSave(catId, value)
      onClose()
    } catch (err) {
      const s = splitServerError(err, KNOWN_FIELDS)
      setServerFields(s.fields)
      setError(s.rest)
    } finally {
      setSaving(false)
    }
  }

  return (
    <form onSubmit={submit} noValidate className="cl-bd-form">
      {budget ? (
        <div className="cl-field">
          <span className="cl-bd-label">{t('form.category')}</span>
          <div className="cl-bd-fixed">
            <span className="cl-bd-tile" style={{ background: (editedCategory?.color ?? 'var(--c-primary)') + '22', color: editedCategory?.color }}>
              <CategoryIcon icon={editedCategory?.icon ?? 'category'} size={18} />
            </span>
            <span className="cl-bd-fixed-name">{editedCategory?.name ?? t('card.unknownCategory')}</span>
          </div>
        </div>
      ) : (
        <div className="cl-field">
          <span className="cl-bd-label" id="cl-bd-cat-label">{t('form.pickCategory')}</span>
          <div className="cl-bd-picker" role="radiogroup" aria-labelledby="cl-bd-cat-label">
            {cats.map((c) => {
              const planned = plannedIds.includes(c.id)
              const active = catId === c.id && !planned
              return (
                <button
                  key={c.id}
                  type="button"
                  role="radio"
                  aria-checked={active}
                  disabled={planned}
                  className="cl-bd-pick"
                  data-active={active || undefined}
                  onClick={() => setCatId(c.id)}
                >
                  <span className="cl-bd-tile" style={{ background: c.color }}>
                    <CategoryIcon icon={c.icon} size={20} />
                  </span>
                  <span className="cl-bd-pick-name">{c.name}</span>
                  {planned && <span className="cl-bd-pick-note">{t('form.alreadyPlanned')}</span>}
                  {active && <CheckCircle className="cl-bd-pick-check" size={16} weight="fill" aria-hidden />}
                </button>
              )
            })}
          </div>
          {serverFields.categoryId && <div className="cl-bd-server-msg">{serverFields.categoryId}</div>}
        </div>
      )}

      <Field
        {...v.field('amount')}
        label={t('form.amount', { month: monthLabel })}
        value={amount}
        onChange={setAmount}
        inputMode="decimal"
        autoComplete="off"
        autoFocus={!!budget}
        placeholder={t('form.amountPlaceholder')}
        serverError={serverFields.plannedAmount}
        className="cl-field-narrow"
      />

      {error != null && <ErrorNotice error={error} title={t('errors.save')} />}
      <div className="cl-bd-form-actions">
        <button type="button" className="cl-btn cl-btn-ghost" onClick={onClose}>{t('form.cancel')}</button>
        <LoadingButton type="submit" className="cl-btn cl-btn-primary" loading={saving} disabled={!catId}>{t('form.save')}</LoadingButton>
      </div>
    </form>
  )
}
