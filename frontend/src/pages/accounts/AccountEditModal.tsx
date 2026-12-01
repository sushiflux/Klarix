import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { WifiHigh } from '@phosphor-icons/react'
import type { AccountInput, AccountSummary, AccountType } from '../../api/accounts'
import { extractApiError } from '../../api/errors'
import Field from '../../components/form/Field'
import Segmented from '../../components/controls/Segmented'
import LoadingButton from '../../components/controls/LoadingButton'
import ErrorNotice from '../../components/feedback/ErrorNotice'
import Modal from '../../components/shared/Modal'
import { useFormValidation } from '../../hooks/useFormValidation'
import { maxLength, required } from '../../lib/rules'
import { formatNumber } from '../../i18n/format'
import AccountSyncInfo from './AccountSyncInfo'
import ColorPicker from './ColorPicker'
import { ACCOUNT_TYPES } from './constants'
import { amountRule, parseAmount } from './rules'
import type { FlatBankAccount } from './AccountCard'

interface Props {
  summary: AccountSummary
  bankAccount?: FlatBankAccount
  onSave: (data: AccountInput, balance: number, balanceChanged: boolean) => Promise<void>
  onClose: () => void
}

// Edits an existing account: name, type, colour and balance. The bank access data is fixed once the connection exists. The dialog only
// exists to edit this one account, so it closes after saving and the page behind it stays as it was.
export default function AccountEditModal({ summary, bankAccount, onSave, onClose }: Props) {
  const { t } = useTranslation('accounts')
  const a = summary.account
  const displayedBalance = summary.bankBalance ?? (a.currentBalance ?? 0) + summary.balance

  const [name, setName] = useState(a.name)
  const [type, setType] = useState<AccountType>(a.type)
  const [color, setColor] = useState(a.color)
  const [balance, setBalance] = useState(() => formatNumber(displayedBalance, { useGrouping: false, minimumFractionDigits: 2, maximumFractionDigits: 2 }))
  const [balanceChanged, setBalanceChanged] = useState(false)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [serverFields, setServerFields] = useState<Record<string, string>>({})

  const form = useFormValidation({ name: [required(), maxLength(200)], balance: [amountRule()] }, { name, balance })

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (!form.attempt()) return
    setSaving(true)
    setError(null)
    setServerFields({})
    try {
      await onSave({ name: name.trim(), type, color, isDefault: a.isDefault, currentBalance: a.currentBalance }, parseAmount(balance), balanceChanged)
      onClose()
    } catch (err) {
      const apiError = extractApiError(err)
      const fields = apiError.code === 'validation_failed' && apiError.fields ? apiError.fields : {}
      const hasFieldErrors = Object.keys(fields).some((k) => k === 'name' || k === 'balance')
      setServerFields(fields)
      setError(hasFieldErrors && !fields[''] ? null : err)
    } finally {
      setSaving(false)
    }
  }

  return (
    <Modal title={t('edit.title')} onClose={onClose} width="520px">
      <form onSubmit={submit} noValidate className="cl-account-form flex flex-col gap-[0.875rem]">
        <Field {...form.field('name')} label={t('edit.name')} value={name} onChange={setName} autoComplete="off" serverError={serverFields.name} />
        <div className="cl-field">
          <span className="cl-field-label">{t('edit.type')}</span>
          <Segmented
            ariaLabel={t('edit.type')}
            value={type}
            onChange={setType}
            options={ACCOUNT_TYPES.map((v) => ({ value: v, label: t(`types.${v}`) }))}
          />
        </div>
        <div className="cl-field">
          <span className="cl-field-label">{t('edit.color')}</span>
          <ColorPicker
            value={color}
            onChange={setColor}
            label={t('edit.color')}
            optionLabel={(c) => t('edit.colorOption', { color: c })}
            customLabel={t('edit.customColor')}
          />
        </div>
        <Field
          {...form.field('balance')}
          label={t('edit.balance')}
          value={balance}
          onChange={(v) => { setBalance(v); setBalanceChanged(true) }}
          inputMode="decimal"
          placeholder={t('edit.balancePh')}
          autoComplete="off"
          serverError={serverFields.balance}
        />

        {bankAccount && (
          <div className="cl-account-bankinfo flex flex-col gap-[0.625rem] pt-[0.875rem] [border-top:1px_solid_var(--c-border)]">
            <div className="cl-account-bankinfo-title flex items-center gap-2 text-[0.875rem] text-text [font-weight:600]"><WifiHigh size={16} aria-hidden /> {t('edit.bankConnection')}</div>
            <AccountSyncInfo bankAccount={bankAccount} />
            <p className="cl-account-note m-0 text-[0.78rem] text-text-2 [line-height:1.4]">{t('edit.credentialsFixed')}</p>
          </div>
        )}

        <div className="cl-account-form-actions flex flex-wrap justify-end gap-3">
          <button type="button" className="cl-btn cl-btn-ghost" onClick={onClose}>{t('edit.cancel')}</button>
          <LoadingButton type="submit" className="cl-btn cl-btn-primary" loading={saving}>{t('edit.save')}</LoadingButton>
        </div>
        {error != null && <ErrorNotice error={error} title={t('edit.saveFailed')} />}
      </form>
    </Modal>
  )
}
