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
import { BD_TILE, BD_TILE_DIMMED } from './classes'

// Dialog parts; the tile comes from ./classes
const FORM_ACTIONS = 'cl-bd-form-actions flex flex-wrap justify-end gap-3'
const FORM_STATE_TEXT = 'm-[0_0_1.25rem] text-[0.9rem] text-text-2 [line-height:1.6]'
const LABEL = 'cl-bd-label ml-[0.1rem] text-[0.82rem] text-text-2 [font-weight:600]'
const PICK = 'cl-bd-pick relative flex min-h-(--target) cursor-pointer flex-col items-center gap-[0.35rem] overflow-hidden rounded-sm p-[0.75rem_0.5rem] text-text [background:var(--c-surface)] [border:1px_solid_var(--c-border-strong)] [font:inherit] not-disabled:hover:[background:var(--c-surface-2)] data-active:[background:var(--c-surface-2)] disabled:cursor-not-allowed'
const PICK_NAME = 'cl-bd-pick-name text-center text-[0.82rem] wrap-anywhere [font-weight:500]'
const PICK_NAME_DIMMED = 'cl-bd-pick-name text-center text-[0.82rem] wrap-anywhere [font-weight:500] [opacity:0.55]'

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
        <p className={FORM_STATE_TEXT}>{t('form.noCategories')}</p>
        <div className={FORM_ACTIONS}>
          <button type="button" className="cl-btn cl-btn-ghost" onClick={onClose}>{t('form.close')}</button>
          <Link className="cl-btn cl-btn-primary" to="/categories" onClick={onClose}>{t('form.toCategories')}</Link>
        </div>
      </div>
    )
  }

  if (!budget && free.length === 0) {
    return (
      <div className="cl-bd-form-state">
        <p className={FORM_STATE_TEXT}>{t('form.allPlanned', { month: monthLabel })}</p>
        <div className={FORM_ACTIONS}>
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
    <form onSubmit={submit} noValidate className="cl-bd-form flex flex-col gap-4">
      {budget ? (
        <div className="cl-field">
          <span className={LABEL}>{t('form.category')}</span>
          <div className="cl-bd-fixed flex items-center gap-3 rounded-sm p-[0.625rem_0.75rem] [background:var(--c-surface-2)]">
            <span className={BD_TILE} style={{ background: (editedCategory?.color ?? 'var(--c-primary)') + '22', color: editedCategory?.color }}>
              <CategoryIcon icon={editedCategory?.icon ?? 'category'} size={18} />
            </span>
            <span className="cl-bd-fixed-name text-[0.9rem] text-text wrap-anywhere [font-weight:600]">{editedCategory?.name ?? t('card.unknownCategory')}</span>
          </div>
        </div>
      ) : (
        <div className="cl-field">
          <span className={LABEL} id="cl-bd-cat-label">{t('form.pickCategory')}</span>
          <div className="cl-bd-picker grid grid-cols-[repeat(auto-fill,minmax(min(130px,100%),1fr))] gap-2" role="radiogroup" aria-labelledby="cl-bd-cat-label">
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
                  className={PICK}
                  data-active={active || undefined}
                  onClick={() => setCatId(c.id)}
                >
                  <span className={planned ? BD_TILE_DIMMED : BD_TILE} style={{ background: c.color }}>
                    <CategoryIcon icon={c.icon} size={20} />
                  </span>
                  <span className={planned ? PICK_NAME_DIMMED : PICK_NAME}>{c.name}</span>
                  {planned && <span className="cl-bd-pick-note text-[0.72rem] text-text-2">{t('form.alreadyPlanned')}</span>}
                  {active && <CheckCircle className="cl-bd-pick-check absolute top-[0.4rem] right-[0.4rem] text-primary-text" size={16} weight="fill" aria-hidden />}
                </button>
              )
            })}
          </div>
          {serverFields.categoryId && <div className="cl-bd-server-msg text-[0.78rem] text-expense">{serverFields.categoryId}</div>}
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
      <div className={FORM_ACTIONS}>
        <button type="button" className="cl-btn cl-btn-ghost" onClick={onClose}>{t('form.cancel')}</button>
        <LoadingButton type="submit" className="cl-btn cl-btn-primary" loading={saving} disabled={!catId}>{t('form.save')}</LoadingButton>
      </div>
    </form>
  )
}
