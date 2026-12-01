import { useEffect, useId, useState, type CSSProperties } from 'react'
import { useTranslation } from 'react-i18next'
import DialogShell from '../../components/dialogs/DialogShell'
import ErrorNotice from '../../components/feedback/ErrorNotice'
import ReservedMessage from '../../components/feedback/ReservedMessage'
import Toggle from '../../components/controls/Toggle'
import CategoryIcon from '../../components/shared/CategoryIcon'
import * as txApi from '../../api/transactions'
import type { AccountSummary } from '../../api/accounts'
import { LegendTable, type LegendRow } from './LegendTable'
import { money, moneyRounded, shortDate } from './format'
import { TX_LIST, TX_ROW, TX_ICON, TX_INFO, TX_DESC, TX_META, TX_AMOUNT_INCOME, TX_AMOUNT_EXPENSE } from './txClasses'

// Running text of the dialogs (the balance explanation, the empty transaction list)
const DIALOG_TEXT = 'cl-dash-dialog-text text-[0.9rem] text-text-2 wrap-anywhere [line-height:1.6]'

// All dashboard dialogs are open or closed by the address (?dialog=...), see useDashboardUrl: F5 keeps them open.

interface CloseProps {
  open: boolean
  onClose: () => void
}

function CloseButton({ onClose }: { onClose: () => void }) {
  const { t } = useTranslation('dialogs')
  return (
    <button type="button" className="cl-btn cl-btn-ghost" onClick={onClose}>
      {t('close')}
    </button>
  )
}

/** Which accounts count towards the total balance: one switch per account. */
export function BalanceDialog({ open, onClose, accounts, included, onToggle, total }: CloseProps & {
  accounts: AccountSummary[]
  included: number[]
  onToggle: (id: number) => void
  total: number
}) {
  const { t } = useTranslation('dashboard')
  return (
    <DialogShell open={open} onClose={onClose} size="sm" title={t('balance.title')} footer={<CloseButton onClose={onClose} />}>
      <p className={DIALOG_TEXT}>{t('balance.text')}</p>
      <ul className="cl-dash-balance-list m-0 p-0 [list-style:none]">
        {accounts.map((s) => (
          <li key={s.account.id} className="cl-dash-balance-row flex items-center gap-3 p-[0.5rem_0] [border-bottom:1px_solid_var(--c-border)]">
            <Toggle
              checked={included.includes(s.account.id)}
              onChange={() => onToggle(s.account.id)}
              aria-label={t('balance.toggle', { name: s.account.name })}
            />
            <span className="cl-dash-dot" style={{ background: s.account.color }} aria-hidden />
            <span className="cl-dash-balance-name min-w-0 flex-auto text-[0.9rem] text-text wrap-anywhere">{s.account.name}</span>
            <span className={s.balance >= 0
              ? 'cl-dash-balance-amount income flex-none text-[0.85rem] text-income [font-variant-numeric:tabular-nums] [font-weight:600]'
              : 'cl-dash-balance-amount expense flex-none text-[0.85rem] text-expense [font-variant-numeric:tabular-nums] [font-weight:600]'}>{moneyRounded(s.balance)}</span>
          </li>
        ))}
      </ul>
      <div className="cl-dash-balance-total flex items-center justify-between pt-1 text-[0.9rem] text-text-2">
        <span>{t('balance.total')}</span>
        <strong className="text-text [font-variant-numeric:tabular-nums] [font-weight:600]">{moneyRounded(total)}</strong>
      </div>
    </DialogShell>
  )
}

/** Individual period: two dates, checked on every change (the end may not lie before the start). */
export function RangeDialog({ open, onClose, range, onApply, onReset }: CloseProps & {
  range: { from: string; to: string } | null
  onApply: (from: string, to: string) => void
  onReset: () => void
}) {
  const { t } = useTranslation('dashboard')
  const fromId = useId()
  const toId = useId()
  const msgId = useId()
  const [draft, setDraft] = useState<{ from: string; to: string } | null>(null)
  const from = draft?.from ?? range?.from ?? ''
  const to = draft?.to ?? range?.to ?? ''
  const reversed = from !== '' && to !== '' && to < from
  const complete = from !== '' && to !== ''

  const close = () => { setDraft(null); onClose() }
  const apply = () => { if (!complete || reversed) return; setDraft(null); onApply(from, to) }
  const reset = () => { setDraft(null); onReset() }

  return (
    <DialogShell
      open={open}
      onClose={close}
      size="sm"
      title={t('range.title')}
      footer={
        <>
          <button type="button" className="cl-btn cl-btn-ghost" onClick={reset} disabled={!range}>{t('range.reset')}</button>
          <button type="button" className="cl-btn cl-btn-primary" onClick={apply} disabled={!complete || reversed}>{t('range.apply')}</button>
        </>
      }
    >
      <form className="cl-dash-range flex flex-col gap-[0.875rem]" onSubmit={(e) => { e.preventDefault(); apply() }} noValidate>
        <div className="cl-field">
          <label htmlFor={fromId}>{t('range.from')}</label>
          <input id={fromId} type="date" value={from} max={to || undefined} aria-invalid={reversed || undefined} aria-describedby={msgId}
            onChange={(e) => setDraft({ from: e.target.value, to })} />
        </div>
        <div className="cl-field">
          <label htmlFor={toId}>{t('range.to')}</label>
          <input id={toId} type="date" value={to} min={from || undefined} aria-invalid={reversed || undefined} aria-describedby={msgId}
            onChange={(e) => setDraft({ from, to: e.target.value })} />
        </div>
        <ReservedMessage id={msgId} className="cl-dash-range-msg" reserve={[t('range.reversed')]}>
          {reversed && <span className="cl-dash-invalid text-expense">{t('range.reversed')}</span>}
        </ReservedMessage>
      </form>
    </DialogShell>
  )
}

/** The full category list, or the sub-categories of one category. */
export function CategoryListDialog({ open, onClose, title, rows }: CloseProps & { title: string; rows: LegendRow[] }) {
  return (
    <DialogShell open={open} onClose={onClose} size="md" title={title} footer={<CloseButton onClose={onClose} />}>
      <LegendTable rows={rows} />
    </DialogShell>
  )
}

interface TxQuery {
  type: 'Income' | 'Expense'
  accountId: number | null
  months: number
  range: { from: string; to: string } | null
}

/** All income or expense transactions of the shown period. The list loads when the dialog opens. */
export function TxListDialog({ open, onClose, query }: CloseProps & { query: TxQuery }) {
  const { t } = useTranslation('dashboard')
  return (
    <DialogShell
      open={open}
      onClose={onClose}
      size="md"
      title={query.type === 'Income' ? t('legend.income') : t('legend.expenses')}
      footer={<CloseButton onClose={onClose} />}
    >
      <TxList query={query} />
    </DialogShell>
  )
}

function TxList({ query }: { query: TxQuery }) {
  const { t } = useTranslation('dashboard')
  const [result, setResult] = useState<{ items?: txApi.Transaction[]; error?: unknown } | null>(null)
  const [nonce, setNonce] = useState(0)
  const { type, accountId, months, range } = query
  const from = range?.from
  const to = range?.to

  useEffect(() => {
    let alive = true
    const acc = accountId ?? undefined
    const request = from && to ? txApi.getByType(type, acc, undefined, from, to) : txApi.getByType(type, acc, months)
    request
      .then((items) => alive && setResult({ items }))
      .catch((error: unknown) => alive && setResult({ error }))
    return () => {
      alive = false
    }
  }, [type, accountId, months, from, to, nonce])

  if (result === null) {
    return (
      <div className="cl-dash-dialog-center flex justify-center p-[2rem_0]" role="status">
        <span className="cl-spinner" aria-hidden />
        <span className="cl-sr-only">{t('loading')}</span>
      </div>
    )
  }
  if (result.error !== undefined) {
    return <ErrorNotice error={result.error} title={t('tx.loadFailed')} onRetry={() => { setResult(null); setNonce((n) => n + 1) }} />
  }
  if (!result.items || result.items.length === 0) return <p className={DIALOG_TEXT}>{t('tx.empty')}</p>

  return (
    <ul className={TX_LIST}>
      {result.items.map((tx) => (
        <li key={tx.id} className={TX_ROW} style={{ '--tx-color': tx.category?.color ?? 'var(--c-text-3)' } as CSSProperties}>
          <span className={TX_ICON} aria-hidden>
            <CategoryIcon icon={tx.category?.icon ?? 'receipt'} size={16} />
          </span>
          <span className={TX_INFO}>
            <span className={TX_DESC}>{tx.description}</span>
            <span className={TX_META}>{shortDate(tx.date)} · {tx.category?.name ?? t('tx.noCategory')}</span>
          </span>
          <span className={tx.type === 'Income' ? TX_AMOUNT_INCOME : TX_AMOUNT_EXPENSE}>
            {tx.type === 'Income' ? '+' : '−'}{money(tx.amount)}
          </span>
        </li>
      ))}
    </ul>
  )
}
