import { useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { ChevronLeft, ChevronRight } from 'lucide-react'
import { getActivityLog, getActivityLogActions, type ActivityLogEntry } from '../../api/activityLog'
import { formatDateTime } from '../../i18n/format'
import { useUrlParams } from '../../hooks/useUrlParams'
import Segmented from '../../components/controls/Segmented'
import ErrorNotice from '../../components/feedback/ErrorNotice'
import { COUNT, EMPTY, MUTED_CELL, TOOLBAR_WRAP } from './classes'

const CATEGORIES = ['', 'Auth', 'Data', 'Admin', 'Error'] as const
type Category = typeof CATEGORIES[number]
const PAGE_SIZE = 50

// Colour kinds of the action badges, all from tokens (text >= 4.5:1 on its own background in light and dark)
// Time and IP cells: monospace; the font size of .cl-table td (components/shared/table.css) outranks a single class
const TIME_CELL = 'whitespace-nowrap text-text-2 [font-family:ui-monospace,SFMono-Regular,Menlo,Consolas,monospace]'

function actionKind(action: string): 'income' | 'warning' | 'expense' | 'info' | 'neutral' {
  if (action.endsWith('Created') || action === 'AdminSetup' || action === 'TwoFactorEnabled' || action === 'PasskeyAdded' || action === 'BankConnectionAdded'
    || action === 'UpdateSucceeded') return 'income'
  if (action === 'LoginFailed' || action === 'LoginLockout' || action === 'RefreshTokenReuse' || action === 'StepUpFailed' || action.endsWith('Deleted')
    || action === 'TwoFactorDisabled' || action === 'PasskeyRemoved'
    || action === 'UpdateFailed' || action === 'UpdateRolledBack' || action === 'UpdateRollbackFailed') return 'expense'
  if (action.endsWith('Updated') || action === 'PasswordReset' || action === 'TwoFactorReset' || action === 'SettingsSaved' || action === 'RoleChanged'
    || action === 'PasswordChanged' || action === 'CacheFlushed') return 'warning'
  if (action === 'LoginSuccess' || action === 'BankSynced' || action === 'DatabaseImported' || action === 'UpdateRequested') return 'info'
  return 'neutral'
}

function ActionBadge({ action }: { action: string }) {
  const { t } = useTranslation('frame')
  return <span className={`cl-badge cl-log-badge cl-log-badge--${actionKind(action)}`}>{t(`admin.log.action.${action}`, { defaultValue: action })}</span>
}

const URL_DEFAULTS = { category: '', action: '', page: '1' }

// Page, filters live in the URL (?page=, ?category=, ?action=), so F5 keeps the view
export default function AdminActivityLog() {
  const { t } = useTranslation('frame')
  // Filter and page change together (a new filter goes back to page 1), so they are ONE patch
  const [url, setUrl] = useUrlParams(URL_DEFAULTS)
  const { category: categoryParam, action, page: pageParam } = url
  const category: Category = (CATEGORIES as readonly string[]).includes(categoryParam) ? (categoryParam as Category) : ''
  const page = Math.max(1, parseInt(pageParam, 10) || 1)

  // The answer is kept together with the query it belongs to: a different query means loading (no setState in the effect)
  const key = page + '|' + category + '|' + action
  const [result, setResult] = useState<{ key: string; items: ActivityLogEntry[]; total: number; error: unknown } | null>(null)
  const loading = result?.key !== key
  const entries = result?.key === key ? result.items : []
  const total = result?.total ?? 0
  const error = result?.key === key ? result.error : null
  const [availableActions, setAvailableActions] = useState<string[]>([])

  useEffect(() => {
    let alive = true
    getActivityLog({ page, pageSize: PAGE_SIZE, category, action })
      .then(res => { if (alive) setResult({ key, items: res.items, total: res.total, error: null }) })
      .catch(e => { if (alive) setResult({ key, items: [], total: 0, error: e }) })
    getActivityLogActions(category).then(a => { if (alive) setAvailableActions(a) }).catch(() => {})
    return () => { alive = false }
  }, [page, category, action, key])

  const totalPages = Math.max(1, Math.ceil(total / PAGE_SIZE))

  return (
    <div>
      <div className={TOOLBAR_WRAP}>
        <div className={COUNT}>{t('admin.log.count', { count: total })}</div>
        <div className="cl-log-filters flex min-w-0 max-w-full flex-wrap items-center gap-3">
          <Segmented<Category>
            ariaLabel={t('admin.log.category')}
            value={category}
            onChange={c => setUrl({ category: c, page: '1' })}
            options={CATEGORIES.map(c => ({ value: c, label: t(`admin.log.cat.${c || 'all'}`) }))}
          />
          <div className="cl-field cl-log-action min-w-[220px]">
            <select aria-label={t('admin.log.actionFilter')} value={action} onChange={e => setUrl({ action: e.target.value, page: '1' })}>
              <option value="">{t('admin.log.allActions')}</option>
              {availableActions.map(a => <option key={a} value={a}>{t(`admin.log.action.${a}`, { defaultValue: a })}</option>)}
            </select>
          </div>
        </div>
      </div>

      {error != null && <ErrorNotice error={error} title={t('admin.log.loadFailed')} />}

      <div className="cl-card">
        {loading ? (
          <div className={EMPTY}>{t('common.loading')}</div>
        ) : entries.length === 0 ? (
          <div className={EMPTY}>{t('admin.log.none')}</div>
        ) : (
          <div className="cl-table-scroll">
            <table className="cl-table">
              <thead>
                <tr>
                  <th>{t('admin.log.time')}</th><th>{t('admin.log.user')}</th><th>{t('admin.log.actionCol')}</th>
                  <th>{t('admin.log.target')}</th><th>{t('admin.log.detail')}</th><th>{t('admin.log.ip')}</th><th>{t('admin.log.category')}</th>
                </tr>
              </thead>
              <tbody>
                {entries.map(e => (
                  <tr key={e.id}>
                    <td className={TIME_CELL}>{formatDateTime(e.occurredAt)}</td>
                    <td className={MUTED_CELL}>{e.username || '—'}</td>
                    <td><ActionBadge action={e.action} /></td>
                    <td className={MUTED_CELL}>{e.targetName || '—'}</td>
                    <td className="cl-log-detail max-w-[360px] text-text-2 wrap-anywhere">{e.detail || '—'}</td>
                    <td className={TIME_CELL}>{e.ipAddress || '—'}</td>
                    <td><span className={`cl-badge cl-log-cat cl-log-cat--${e.category}`}>{t(`admin.log.cat.${e.category}`, { defaultValue: e.category })}</span></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>

      {totalPages > 1 && (
        <div className="cl-log-pager mt-5 flex items-center justify-center gap-3">
          <button className="cl-btn cl-btn-ghost cl-icon-btn--target" aria-label={t('admin.log.prev')} onClick={() => setUrl({ page: String(Math.max(1, page - 1)) })} disabled={page === 1}>
            <ChevronLeft size={16} aria-hidden="true" />
          </button>
          <span className={COUNT}>{t('admin.log.page', { page, pages: totalPages })}</span>
          <button className="cl-btn cl-btn-ghost cl-icon-btn--target" aria-label={t('admin.log.next')} onClick={() => setUrl({ page: String(Math.min(totalPages, page + 1)) })} disabled={page === totalPages}>
            <ChevronRight size={16} aria-hidden="true" />
          </button>
        </div>
      )}
    </div>
  )
}
