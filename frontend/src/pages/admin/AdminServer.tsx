import { useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { RefreshCw, Pencil, Server } from 'lucide-react'
import client from '../../api/client'
import * as thresholdsApi from '../../api/thresholds'
import type { Threshold } from '../../api/thresholds'
import { useVersion } from '../../api/version'
import { useUrlState } from '../../hooks/useUrlState'
import { useFormValidation } from '../../hooks/useFormValidation'
import { maxLength, type SyncRule } from '../../lib/rules'
import i18n from '../../i18n'
import ErrorNotice from '../../components/feedback/ErrorNotice'
import DialogShell from '../../components/dialogs/DialogShell'
import Field from '../../components/form/Field'
import LoadingButton from '../../components/controls/LoadingButton'
import { COUNT, TOOLBAR } from './classes'
import DatabaseCard from './DatabaseCard'
import { SectionCard, StatRow, type Level } from './ServerParts'
import { fmtBytes } from './serverDb'

type DriveInfo = { name: string; totalBytes: number; usedBytes: number; isAppDrive: boolean }
type ServerStats = {
  cpu: number; memUsedBytes: number; memTotalBytes: number
  drives: DriveInfo[]; hostname: string; os: string; dotnetVersion: string; cpuCores: number
}

const DEFAULT_WARN = 60
const DEFAULT_CRIT = 80
const ALIAS_MAX = 200   // the server allows up to 200 characters for names


// Ring gauge: colours come from the level (tokens in admin-page.css), never from inline styles
function RingChart({ pct, label, sub, highlight, level, onEdit }: {
  pct: number; label: string; sub: string; highlight?: boolean; level: Level; onEdit?: () => void
}) {
  const { t } = useTranslation(['frame', 'admin'])
  const r = 38
  const circumference = 2 * Math.PI * r
  const offset = circumference * (1 - Math.min(Math.max(pct, 0), 100) / 100)
  const rounded = Math.round(pct)
  return (
    <div className="cl-ring flex flex-col items-center gap-2.5" data-level={level} data-highlight={highlight || undefined}>
      <div className="cl-ring-gauge relative h-[110px] w-[110px]" role="img" aria-label={`${label}: ${t('admin:server.percent', { value: rounded })}`}>
        <svg viewBox="0 0 100 100" aria-hidden="true">
          <circle className="cl-ring-track" cx="50" cy="50" r={r} />
          <circle className="cl-ring-inner" cx="50" cy="50" r="33" />
          <circle className="cl-ring-fill" cx="50" cy="50" r={r} strokeDasharray={circumference} strokeDashoffset={offset} />
        </svg>
        <span className="cl-ring-value absolute inset-0 flex items-center justify-center text-[1.15rem] [font-weight:600] [line-height:1]">{rounded}%</span>
      </div>
      <div className="cl-ring-text max-w-[160px] text-center">
        <div className="cl-ring-labelrow flex items-center justify-center gap-1">
          <span className="cl-ring-label text-[0.85rem] text-text wrap-anywhere [font-weight:600]">{label}</span>
          {onEdit && (
            <button type="button" onClick={onEdit} aria-label={t('admin.server.configure', { name: label })} className="cl-icon-btn cl-icon-btn--target">
              <Pencil size={13} aria-hidden="true" />
            </button>
          )}
        </div>
        <div className="cl-ring-sub text-[0.78rem] text-text-2">{sub}</div>
      </div>
    </div>
  )
}

// A whole number within the bounds the server enforces (warn 1..99, crit 2..100)
const wholeBetween = (min: number, max: number): SyncRule => ({
  id: 'wholeBetween',
  check: (v) => {
    const text = i18n.t('admin:threshold.range', { min, max }) as string
    if (v.trim() === '') return text
    const n = Number(v)
    return Number.isInteger(n) && n >= min && n <= max ? null : text
  },
  reserve: () => [i18n.t('admin:threshold.range', { min: 999, max: 999 }) as string],
})

function ThresholdDialog({ metric, label, current, onSave, onClose }: {
  metric: string; label: string; current?: Threshold
  onSave: (metric: string, warn: number, crit: number, alias?: string) => Promise<void>
  onClose: () => void
}) {
  const { t } = useTranslation(['frame', 'admin'])
  const isDrive = metric.startsWith('drive:')
  const [alias, setAlias] = useState(current?.alias ?? '')
  const [warn, setWarn] = useState(String(current?.warn ?? DEFAULT_WARN))
  const [crit, setCrit] = useState(String(current?.crit ?? DEFAULT_CRIT))
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<unknown>(null)

  // The critical threshold must lie above the warning threshold (the server checks the same)
  const above: SyncRule = {
    id: 'critAboveWarn',
    check: (v) => (Number.isInteger(Number(v)) && Number.isInteger(Number(warn)) && Number(v) <= Number(warn) ? (i18n.t('admin:threshold.order') as string) : null),
    reserve: () => [i18n.t('admin:threshold.order') as string],
  }
  const form = useFormValidation(
    { alias: [maxLength(ALIAS_MAX)], warn: [wholeBetween(1, 99)], crit: [wholeBetween(2, 100), above] },
    { alias, warn, crit },
  )

  const submit = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!form.attempt()) return
    setSaving(true); setError(null)
    try {
      await onSave(metric, Number(warn), Number(crit), isDrive ? alias.trim() || undefined : undefined)
      onClose()
    } catch (err) {
      setError(err)
    } finally {
      setSaving(false)
    }
  }

  const formId = `threshold-form-${metric.replace(/[^a-z0-9]/gi, '_')}`
  return (
    <DialogShell
      open
      onClose={onClose}
      size="sm"
      title={t('admin.server.configTitle', { name: label })}
      footer={
        <>
          <button type="button" className="cl-btn cl-btn-ghost" onClick={onClose}>{t('common.cancel')}</button>
          <LoadingButton type="submit" form={formId} className="cl-btn cl-btn-primary" loading={saving}>{t('admin.save')}</LoadingButton>
        </>
      }
    >
      <form id={formId} onSubmit={submit} noValidate className="cl-dialog-form">
        {isDrive && (
          <Field {...form.field('alias')} label={t('admin.server.alias')} value={alias} onChange={setAlias} placeholder={label}
            hint={t('admin:threshold.aliasHint')} maxLength={ALIAS_MAX + 20} />
        )}
        <Field {...form.field('warn')} type="number" inputMode="numeric" label={`${t('admin.server.warn')}`} value={warn} onChange={setWarn}
          hint={t('admin:threshold.unit')} />
        <Field {...form.field('crit')} type="number" inputMode="numeric" label={`${t('admin.server.crit')}`} value={crit} onChange={setCrit}
          hint={t('admin:threshold.unit')} />
        {error != null && <ErrorNotice error={error} title={t('admin:threshold.saveFailed')} />}
      </form>
    </DialogShell>
  )
}

// Server tab: live values of the host and the database. In the Windows program (resourcesOnly) it is the resources card of the PC on the
// program tab; the database card sits there on its own. The open threshold dialog lives in the URL (?threshold=<metric>).
export default function AdminServer({ resourcesOnly = false }: { resourcesOnly?: boolean }) {
  const { t } = useTranslation(['frame', 'admin'])
  const version = useVersion()
  const [statsError, setStatsError] = useState<unknown>(null)
  const [thresholdError, setThresholdError] = useState<unknown>(null)
  const [stats, setStats] = useState<ServerStats | null>(null)
  const [loading, setLoading] = useState(true)
  const [thresholds, setThresholds] = useState<Record<string, Threshold>>({})
  const [editKey, setEditKey] = useUrlState('threshold', '')

  // The fetchers do not touch the spinner (the first load starts with loading=true, the 10 s refresh stays quiet);
  // only the manual refresh button shows it.
  const fetchStats = () => {
    client.get<ServerStats>('/system/server-stats').then(r => { setStats(r.data); setStatsError(null) }).catch(setStatsError).finally(() => setLoading(false))
  }
  const loadStats = () => { setLoading(true); fetchStats() }

  useEffect(() => {
    fetchStats()
    thresholdsApi.getAll().then(list => setThresholds(Object.fromEntries(list.map(x => [x.metric, x])))).catch(setThresholdError)
    const id = setInterval(fetchStats, 10_000)
    return () => clearInterval(id)
  }, [])

  const driveMetric = (name: string) => `drive:${name}`

  const level = (metric: string, pct: number): Level => {
    const th = thresholds[metric]
    return pct >= (th?.crit ?? DEFAULT_CRIT) ? 'crit' : pct >= (th?.warn ?? DEFAULT_WARN) ? 'warn' : 'ok'
  }

  const handleSave = async (metric: string, warn: number, crit: number, alias?: string) => {
    const saved = await thresholdsApi.upsert(metric, warn, crit, alias)
    setThresholds(prev => ({ ...prev, [metric]: saved }))
  }

  const driveLabel = (name: string, isApp: boolean) => {
    const alias = thresholds[driveMetric(name)]?.alias
    return isApp ? t('admin:server.driveApp', { name: alias || name }) : alias || name
  }

  const memPct = stats ? (stats.memUsedBytes / stats.memTotalBytes) * 100 : 0

  // The label of the metric whose dialog is open (derived, so a reload with ?threshold= opens it as soon as the values are there)
  let editLabel: string | null = null
  if (editKey === 'cpu') editLabel = 'CPU'
  else if (editKey === 'ram') editLabel = t('admin.server.memory')
  else if (editKey.startsWith('drive:') && stats) {
    const d = stats.drives.find(x => driveMetric(x.name) === editKey)
    if (d) editLabel = driveLabel(d.name, d.isAppDrive)
  }

  return (
    <div>
      {editKey && editLabel && (
        <ThresholdDialog key={editKey} metric={editKey} label={editLabel} current={thresholds[editKey]} onSave={handleSave} onClose={() => setEditKey('')} />
      )}

      {/* The values refresh themselves every 10 s; on the program tab the card sits among others and needs no toolbar of its own */}
      {!resourcesOnly && <div className={TOOLBAR}>
        <div className={COUNT}>{t('admin.server.sub')}</div>
        <button type="button" className="cl-icon-btn cl-icon-btn--target" onClick={() => { loadStats() }} aria-label={t('admin.server.refresh')}>
          <RefreshCw size={15} className={loading ? 'cl-spin' : ''} aria-hidden="true" />
        </button>
      </div>}

      {thresholdError != null && <div className="cl-srv-notice mb-4"><ErrorNotice error={thresholdError} title={t('admin:server.thresholdsFailed')} /></div>}

      <div className="cl-srv-stack flex flex-col gap-5">
        {/* Server ring charts */}
        <SectionCard icon={<Server size={16} />} title={t('admin.server.system')} sub={t('admin.server.systemSub')}>
          {statsError != null && <ErrorNotice error={statsError} title={t('admin.server.statsFailed')} />}
          {stats ? (
            <>
              <div className="cl-rings mb-7 flex flex-wrap justify-center gap-6" role="group" aria-label={t('admin:server.rings')}>
                <RingChart pct={stats.cpu} level={level('cpu', stats.cpu)} label="CPU" sub={t('admin.server.cores', { count: stats.cpuCores })}
                  onEdit={() => setEditKey('cpu')} />
                <RingChart pct={memPct} level={level('ram', memPct)} label={t('admin.server.memory')} sub={`${fmtBytes(stats.memUsedBytes)} / ${fmtBytes(stats.memTotalBytes)}`}
                  onEdit={() => setEditKey('ram')} />
                {stats.drives.map(d => {
                  const pct = d.totalBytes > 0 ? (d.usedBytes / d.totalBytes) * 100 : 0
                  return (
                    <RingChart key={d.name} pct={pct} level={level(driveMetric(d.name), pct)} label={driveLabel(d.name, d.isAppDrive)}
                      sub={`${fmtBytes(d.usedBytes)} / ${fmtBytes(d.totalBytes)}`} highlight={d.isAppDrive}
                      onEdit={() => setEditKey(driveMetric(d.name))} />
                  )
                })}
              </div>
              <div className="cl-server-info mt-5 pt-4 [border-top:1px_solid_var(--c-border-l)]">
                <StatRow label={t('admin.server.hostname')} value={stats.hostname} />
                <StatRow label={t('admin.server.os')} value={stats.os} />
                <StatRow label=".NET" value={stats.dotnetVersion} />
                <StatRow label="Klarix" value={version?.display ?? '…'} />
              </div>
            </>
          ) : (
            <div className="cl-srv-loading text-[0.85rem] text-text-2">{t('admin:server.loadingValues')}</div>
          )}
        </SectionCard>

        {/* Database (own file: the Windows program shows the same card on its program tab, next to this one) */}
        {!resourcesOnly && <DatabaseCard />}
      </div>
    </div>
  )
}
