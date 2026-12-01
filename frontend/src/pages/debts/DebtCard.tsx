import { useTranslation } from 'react-i18next'
import { Banknote, CreditCard, Pencil } from 'lucide-react'
import type { Debt } from '../../api/debts'
import CornerAction from '../../components/controls/CornerAction'
import { BAR_FILL, BAR_TRACK } from '../../components/shared/progressBar'
import { DEBT_CARD } from '../goals/classes'
import AccountNote from '../goals/AccountNote'
import { formatDate } from '../../i18n/format'
import { fmt, fmtFull, fmtPercent } from '../goals/money'
import { payoffMonth, simulateLoan } from './loan'

interface Props {
  debt: Debt
  /** Today as YYYY-MM-DD (from useToday), so the card never reads the clock while rendering. */
  today: string
  /** Name of the loan's account; the line is only shown when the loan has one. */
  accountName?: string
  onEdit: () => void
  onDelete: () => void
  onPay: () => void
  /** Marks the controls of this card as targets of the screen hints (only the first card does). */
  hintCard?: boolean
  hintPay?: boolean
}

export default function DebtCard({ debt, today, accountName, onEdit, onDelete, onPay, hintCard, hintPay }: Props) {
  const { t } = useTranslation('debts')
  const paid = debt.originalAmount - debt.remainingAmount
  const pct = debt.originalAmount > 0 ? Math.min((paid / debt.originalAmount) * 100, 100) : 0
  const done = debt.remainingAmount <= 0
  const payoff = payoffMonth(debt.remainingAmount, debt.monthlyPayment, debt.interestRate, today)
  const totalCost = simulateLoan(debt.originalAmount, debt.monthlyPayment, debt.interestRate, debt.introInterestRate, debt.introMonths)
  const accent = done ? 'var(--c-income)' : debt.color
  const hasIntro = debt.introInterestRate != null && debt.introMonths != null

  return (
    <div className={DEBT_CARD} style={{ ['--card-accent' as string]: accent }} data-hint={hintCard ? 'debts-card' : undefined}>
      <CornerAction kind="delete" label={t('card.deleteAria', { name: debt.name })} onClick={onDelete} />
      <div className="cl-card-inner">
        <span className="cl-card-accent" aria-hidden />
        <div className="cl-debt-body">
          <div className="cl-card-head cl-notch-clear">
            <div className="cl-card-icon" style={{ ['--card-accent' as string]: debt.color }} aria-hidden>
              <CreditCard size={18} />
            </div>
            <div className="cl-card-titles">
              <div className="cl-card-name">{debt.name}</div>
              {accountName && <AccountNote name={accountName} label={t('card.account')} />}
              {debt.lender && <div className="cl-card-note">{debt.lender.name}</div>}
              {debt.notes && <div className="cl-card-note">{debt.notes}</div>}
            </div>
          </div>

          <div className="cl-card-figures">
            <span className="cl-card-figure-main">{t('card.paid', { amount: fmt(paid) })}</span>
            <span className="cl-card-figure-sub">{t('card.of', { amount: fmt(debt.originalAmount) })}</span>
          </div>
          <div
            className={BAR_TRACK}
            role="progressbar"
            aria-label={t('card.progressAria', { name: debt.name })}
            aria-valuemin={0}
            aria-valuemax={100}
            aria-valuenow={Math.round(pct)}
          >
            <div className={BAR_FILL} style={{ width: `${pct.toFixed(1)}%`, background: accent }} />
          </div>
          <div className="cl-card-status">
            <span className={done ? 'cl-card-status-ok' : 'cl-card-status-open'}>
              {done ? t('card.repaid') : t('card.remaining', { amount: fmtFull(debt.remainingAmount) })}
            </span>
            <span className="cl-card-pct" style={{ color: done ? 'var(--c-income)' : undefined }}>{pct.toFixed(0)}%</span>
          </div>
        </div>

        <div className="cl-card-meta cl-card-meta--2 grid-cols-[1fr_1fr]">
          <div className="cl-card-meta-item">
            <span className="cl-meta-label">{t('card.rate')}</span>
            <span className="cl-meta-value">
              {hasIntro
                ? t('card.rateIntro', { intro: fmtPercent(debt.introInterestRate ?? 0), rate: fmtPercent(debt.interestRate) })
                : t('card.ratePerYear', { rate: fmtPercent(debt.interestRate) })}
            </span>
          </div>
          <div className="cl-card-meta-item">
            <span className="cl-meta-label">{t('card.monthly')}</span>
            <span className="cl-meta-value">{fmtFull(debt.monthlyPayment)}</span>
          </div>
          <div className="cl-card-meta-item">
            <span className="cl-meta-label">{t('card.start')}</span>
            <span className="cl-meta-value">{formatDate(`${debt.startDate.slice(0, 10)}T12:00:00`, { month: 'short', year: 'numeric' })}</span>
          </div>
          <div className="cl-card-meta-item">
            <span className="cl-meta-label">{t('card.payoff')}</span>
            <span className={`cl-meta-value${done ? ' cl-meta-value--ok' : ''}`}>
              {done ? t('card.done') : payoff ? formatDate(payoff, { month: 'short', year: 'numeric' }) : t('card.unknown')}
            </span>
          </div>
        </div>

        <div className="cl-debt-totals flex flex-wrap items-center justify-between gap-2 p-[0.625rem_1.25rem_0.625rem_1.5rem] text-[0.75rem] text-text-3 [border-top:1px_solid_var(--c-border-l)]">
          {totalCost ? (
            <>
              <span>{t('card.totalCost', { amount: fmtFull(totalCost.totalRepayment) })}</span>
              <span className="cl-debt-totals-interest text-expense [font-weight:600]">{t('card.totalInterest', { amount: fmtFull(totalCost.totalInterest) })}</span>
            </>
          ) : (
            <span>{t('card.unknown')}</span>
          )}
        </div>

        <div className="cl-card-actions">
          <button type="button" className="cl-btn cl-btn-ghost" onClick={onEdit} aria-label={t('card.editAria', { name: debt.name })}>
            <Pencil size={15} aria-hidden /> {t('card.edit')}
          </button>
          {!done && (
            <button type="button" className="cl-btn cl-btn-primary" onClick={onPay}
                    aria-label={t('card.payAria', { name: debt.name })} data-hint={hintPay ? 'debts-pay' : undefined}>
              <Banknote size={15} aria-hidden /> {t('card.pay')}
            </button>
          )}
        </div>
      </div>
    </div>
  )
}
