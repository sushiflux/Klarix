import { useEffect, useRef, useState, type ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import { Landmark, FileText, Hash, Wallet, Copy, Check, AlertTriangle } from 'lucide-react'
import { copyText } from '../../components/feedback/copyText'
import Tip from '../../components/Layout/Tip'
import type { Tx } from './shared'

// Compact line for one technical reference field: monospace value that can be selected with the mouse, plus a copy button.
function ReferenceRow({ icon, label, value }: { icon: ReactNode; label: string; value: string }) {
  const { t } = useTranslation('transactions')
  const [state, setState] = useState<'idle' | 'copied' | 'failed'>('idle')
  const timer = useRef<ReturnType<typeof setTimeout> | null>(null)
  useEffect(() => () => { if (timer.current) clearTimeout(timer.current) }, [])

  const copy = async () => {
    const ok = await copyText(value)
    setState(ok ? 'copied' : 'failed')
    if (timer.current) clearTimeout(timer.current)
    timer.current = setTimeout(() => setState('idle'), 1500)
  }

  const copyLabel = t('detail.copy', { label })
  return (
    <div className="cl-tx-ref-row">
      <span className="cl-tx-ref-icon" aria-hidden>{icon}</span>
      <span className="cl-tx-ref-text">
        <span className="cl-tx-ref-label">{label}</span>
        <span className="cl-tx-ref-value">{value}</span>
      </span>
      <Tip label={copyLabel} side="top">
        <button type="button" className="cl-tx-act" aria-label={copyLabel} onClick={copy}>
          {state === 'copied' ? <Check size={14} aria-hidden /> : state === 'failed' ? <AlertTriangle size={14} aria-hidden /> : <Copy size={14} aria-hidden />}
        </button>
      </Tip>
      <span className="cl-sr-only" role="status">
        {state === 'copied' ? t('detail.copied', { label }) : state === 'failed' ? t('detail.copyFailed', { label }) : ''}
      </span>
    </div>
  )
}

/**
 * Expands as an extra table row under the transaction and shows what is not already in the main row: the account and the SEPA
 * reference fields the bank supplied (not every booking has all of them, so each line only exists when its value does).
 */
export default function TransactionDetailRow({ tx, leadingCols, trailingCols }: { tx: Tx; leadingCols: number; trailingCols: number }) {
  const { t } = useTranslation('transactions')
  const refs: { key: string; icon: ReactNode; label: string; value: string }[] = []
  if (tx.recipientIban) refs.push({ key: 'iban', icon: <Landmark size={13} />, label: t('detail.iban'), value: tx.recipientIban })
  if (tx.recipientBic) refs.push({ key: 'bic', icon: <Landmark size={13} />, label: t('detail.bic'), value: tx.recipientBic })
  if (tx.mandateReference) refs.push({ key: 'mref', icon: <FileText size={13} />, label: t('detail.mandate'), value: tx.mandateReference })
  if (tx.creditorId) refs.push({ key: 'cred', icon: <FileText size={13} />, label: t('detail.creditor'), value: tx.creditorId })
  if (tx.endToEndReference) refs.push({ key: 'eref', icon: <Hash size={13} />, label: t('detail.endToEnd'), value: tx.endToEndReference })
  if (tx.customerReference) refs.push({ key: 'kref', icon: <Hash size={13} />, label: t('detail.customerRef'), value: tx.customerReference })

  return (
    <tr className="cl-tx-detail-row">
      {leadingCols > 0 && <td colSpan={leadingCols} className="cl-tx-detail-spacer" />}
      <td colSpan={trailingCols}>
        <div className="cl-tx-detail-panel">
          {tx.account?.name && (
            <div className="cl-tx-detail-account">
              <Wallet size={13} aria-hidden />
              {tx.account.name}
            </div>
          )}
          <div className="cl-tx-ref-list">
            {refs.map((r) => <ReferenceRow key={r.key} icon={r.icon} label={r.label} value={r.value} />)}
          </div>
          {refs.length === 0 && <div className="cl-tx-detail-empty-hint">{t('detail.none')}</div>}
        </div>
      </td>
    </tr>
  )
}
