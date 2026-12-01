import { useTranslation } from 'react-i18next'
import { Pencil, TrendingUp } from 'lucide-react'
import type { Goal } from '../../api/goals'
import CornerAction from '../../components/controls/CornerAction'
import { BAR_FILL, BAR_TRACK } from '../../components/shared/progressBar'
import { GOAL_CARD } from './classes'
import AccountNote from './AccountNote'
import CategoryIcon from '../../components/shared/CategoryIcon'
import { formatDate } from '../../i18n/format'
import { dayDiff } from './clock'
import { fmt, fmtFull } from './money'

interface Props {
  goal: Goal
  /** Today as YYYY-MM-DD (from useToday), so the card never reads the clock while rendering. */
  today: string
  /** Name of the goal's account; the line is only shown when the goal has one. */
  accountName?: string
  onEdit: () => void
  onDelete: () => void
  onDeposit: () => void
  /** Marks the controls of this card as targets of the screen hints (only the first card does). */
  hintCard?: boolean
  hintDeposit?: boolean
}

export default function GoalCard({ goal, today, accountName, onEdit, onDelete, onDeposit, hintCard, hintDeposit }: Props) {
  const { t } = useTranslation('goals')
  const pct = goal.targetAmount > 0 ? Math.min((goal.currentAmount / goal.targetAmount) * 100, 100) : 0
  const done = goal.currentAmount >= goal.targetAmount
  const daysLeft = goal.deadline ? dayDiff(today, goal.deadline) : null

  const deadlineLabel = goal.deadline
    ? formatDate(`${goal.deadline.slice(0, 10)}T12:00:00`, { month: 'short', year: 'numeric' })
    : t('card.noDate')

  const daysLabel = done
    ? t('card.achieved')
    : daysLeft === null
      ? t('card.noDeadline')
      : daysLeft > 0
        ? t('card.days', { count: daysLeft })
        : daysLeft === 0
          ? t('card.dueToday')
          : t('card.over', { count: Math.abs(daysLeft) })

  const accent = done ? 'var(--c-income)' : goal.color
  const lateClass = !done && daysLeft !== null && daysLeft < 0 ? ' cl-meta-value--late' : ''

  return (
    <div className={GOAL_CARD} style={{ ['--card-accent' as string]: accent }} data-hint={hintCard ? 'goals-card' : undefined}>
      <CornerAction kind="delete" label={t('card.deleteAria', { name: goal.name })} onClick={onDelete} />
      <div className="cl-card-inner">
        <span className="cl-card-accent" aria-hidden />
        <div className="cl-goal-body">
          <div className="cl-card-head cl-notch-clear">
            <div className="cl-card-icon" style={{ ['--card-accent' as string]: goal.color }} aria-hidden>
              <CategoryIcon icon={goal.icon} size={20} />
            </div>
            <div className="cl-card-titles">
              <div className="cl-card-name">{goal.name}</div>
              {accountName && <AccountNote name={accountName} label={t('card.account')} />}
              {goal.notes && <div className="cl-card-note">{goal.notes}</div>}
            </div>
          </div>

          <div className="cl-card-figures">
            <span className="cl-card-figure-main">{t('card.saved', { amount: fmtFull(goal.currentAmount) })}</span>
            <span className="cl-card-figure-sub">{t('card.of', { amount: fmt(goal.targetAmount) })}</span>
          </div>
          <div
            className={BAR_TRACK}
            role="progressbar"
            aria-label={t('card.progressAria', { name: goal.name })}
            aria-valuemin={0}
            aria-valuemax={100}
            aria-valuenow={Math.round(pct)}
          >
            <div className={BAR_FILL} style={{ width: `${pct.toFixed(1)}%`, background: accent }} />
          </div>
          <div className="cl-card-status">
            <span className={done ? 'cl-card-status-ok' : 'cl-card-status-open'}>
              {done ? t('card.reached') : t('card.remaining', { amount: fmt(goal.targetAmount - goal.currentAmount) })}
            </span>
            <span className="cl-card-pct" style={{ color: done ? 'var(--c-income)' : undefined }}>{pct.toFixed(0)}%</span>
          </div>
        </div>

        <div className="cl-card-meta cl-card-meta--2">
          <div className="cl-card-meta-item">
            <span className="cl-meta-label">{t('card.deadline')}</span>
            <span className="cl-meta-value">{deadlineLabel}</span>
          </div>
          <div className="cl-card-meta-item">
            <span className="cl-meta-label">{done ? t('card.statusLabel') : t('card.remainingLabel')}</span>
            <span className={`cl-meta-value${done ? ' cl-meta-value--ok' : ''}${lateClass}`}>{daysLabel}</span>
          </div>
        </div>

        <div className="cl-card-actions">
          <button type="button" className="cl-btn cl-btn-ghost" onClick={onEdit} aria-label={t('card.editAria', { name: goal.name })}>
            <Pencil size={15} aria-hidden /> {t('card.edit')}
          </button>
          {!done && (
            <button type="button" className="cl-btn cl-btn-primary" onClick={onDeposit}
                    aria-label={t('card.depositAria', { name: goal.name })} data-hint={hintDeposit ? 'goals-deposit' : undefined}>
              <TrendingUp size={15} aria-hidden /> {t('card.deposit')}
            </button>
          )}
        </div>
      </div>
    </div>
  )
}
