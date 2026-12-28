import { lazy, Suspense, useEffect, useState, type ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import { Save, Boxes, Megaphone, Lock, Wrench, RefreshCw, Database, Eraser, CheckCircle } from 'lucide-react'
import i18n from '../../i18n'
import client from '../../api/client'
import { getAppSettings, saveAppSettings, flushCache, type AppSettings } from '../../api/appSettings'
import { extractApiError } from '../../api/errors'
import { useStepUp, isStepUpCancelled } from '../../components/dialogs/useStepUp'
import { useAppSettings } from '../../context/AppSettingsContext'
import { useFormValidation } from '../../hooks/useFormValidation'
import { maxLength, required, type SyncRule } from '../../lib/rules'
import Field from '../../components/form/Field'
import Segmented from '../../components/controls/Segmented'
import LoadingButton from '../../components/controls/LoadingButton'
import ReservedMessage from '../../components/feedback/ReservedMessage'
import ErrorNotice from '../../components/feedback/ErrorNotice'
import { useEdition } from '../../desktop/editionState'
import { ProgramCards } from '../../desktop/ProgramTab'
import { saveEnabled } from '../../components/form/loadGate'
import AdminUpdatesSection from './AdminUpdatesSection'
import DatabaseCard from './DatabaseCard'
import { COLS, Section, SwitchRow } from './AdminParts'
import { lockedWhileLoading, type SettingsCard } from './settingsGate'

const AdminServer = lazy(() => import('./AdminServer'))
import { FIELD, HINT, LABEL } from './classes'

export type SettingsSection = 'general' | 'security' | 'system' | 'program'

const DEFAULTS: AppSettings = {
  featureGoals: true,
  featureDebts: true,
  featureBudgets: true,
  announcementEnabled: false,
  announcementText: '',
  announcementType: 'info',
  maintenanceEnabled: false,
  maintenanceMessage: '',
  securityMinPasswordLength: 8,
  securityRequireUppercase: false,
  securityRequireNumber: false,
  securityRequire2FA: false,
  updateCheckFrequency: 'start',
}

type ConnectionInfo = { provider: string; file: string; readOnly: boolean }

// Whole numbers within the bounds the server enforces (8..128): the client is never stricter than the server
const intBetween = (min: number, max: number): SyncRule => ({
  id: 'intBetween',
  check: (v) => {
    if (v.trim() === '') return i18n.t('frame:admin.range', { min, max }) as string
    const n = Number(v)
    return Number.isInteger(n) && n >= min && n <= max ? null : (i18n.t('frame:admin.range', { min, max }) as string)
  },
  reserve: () => [i18n.t('frame:admin.range', { min: 999, max: 999 }) as string],
})

// The tabs general, security, system and (Windows program) program share ONE settings object and one save bar, so switching a tab never loses an edit.
// The server enforces admin + step-up for the save; field errors of a 400 land at their field and vanish when it is edited.
export default function AdminAppSettings({ section }: { section: SettingsSection }) {
  const { t } = useTranslation('frame')
  const { desktop } = useEdition()
  const { run } = useStepUp()
  const { refresh: refreshAppSettings } = useAppSettings()
  const [settings, setSettings] = useState<AppSettings>(DEFAULTS)
  const [loadError, setLoadError] = useState<unknown>(null)
  // Until the stored settings are in, the form is disabled (not moved): typing would be overwritten, saving would send the placeholders
  const [loaded, setLoaded] = useState(false)
  const [saving, setSaving] = useState(false)
  const [saved, setSaved] = useState(false)
  const [saveError, setSaveError] = useState<unknown>(null)
  const [fieldErrors, setFieldErrors] = useState<Record<string, string>>({})
  // The field keeps what is typed; the number is only taken over while it is a whole number
  const [minText, setMinText] = useState('8')
  const [conn, setConn] = useState<ConnectionInfo | null>(null)
  const [connError, setConnError] = useState<unknown>(null)
  const [flushing, setFlushing] = useState(false)
  const [flushed, setFlushed] = useState(false)
  const [flushError, setFlushError] = useState<unknown>(null)

  // Bumped by "Erneut versuchen" of the load error: the request is simply made again
  const [loadAttempt, setLoadAttempt] = useState(0)
  useEffect(() => {
    let alive = true
    getAppSettings()
      .then(s => { if (alive) { setSettings({ ...DEFAULTS, ...s }); setMinText(String(s.securityMinPasswordLength)); setLoadError(null); setLoaded(true) } })
      .catch(e => { if (alive) setLoadError(e) })
    return () => { alive = false }
  }, [loadAttempt])
  useEffect(() => {
    // The program keeps its database in the data folder: the connection line only exists on the server
    if (section !== 'system' || desktop || conn) return
    client.get<ConnectionInfo>('/system/connection').then(r => setConn(r.data)).catch(setConnError)
  }, [section, desktop, conn])

  const set = <K extends keyof AppSettings>(key: K, value: AppSettings[K]) => {
    setSettings(s => ({ ...s, [key]: value }))
    setSaved(false)
    setFieldErrors(f => { if (!(key in f)) return f; const rest = { ...f }; delete rest[key as string]; return rest })
  }

  const form = useFormValidation(
    {
      announcementText: settings.announcementEnabled ? [required(), maxLength(500)] : [maxLength(500)],
      maintenanceMessage: [maxLength(500)],
      minLength: [intBetween(8, 128)],
    },
    { announcementText: settings.announcementText, maintenanceMessage: settings.maintenanceMessage ?? '', minLength: minText },
  )

  const save = async () => {
    if (!saveEnabled(loaded, false)) return
    if (!form.attempt()) return
    setSaving(true); setSaveError(null); setSaved(false); setFieldErrors({})
    try {
      await run(() => saveAppSettings(settings))
      // Module switches and the announcement apply at once, without a reload
      await refreshAppSettings()
      setSaved(true)
    } catch (err) {
      if (isStepUpCancelled(err)) return
      const apiError = extractApiError(err)
      if (apiError.code === 'validation_failed' && apiError.fields) setFieldErrors(apiError.fields)
      else setSaveError(err)
    } finally { setSaving(false) }
  }

  const doFlush = async () => {
    setFlushing(true); setFlushError(null); setFlushed(false)
    try { await flushCache(); setFlushed(true) } catch (err) { setFlushError(err) } finally { setFlushing(false) }
  }

  // The same card on the System tab (server) and on the Program tab (Windows program): the frequency is saved with this page's save bar
  const updatesCard = (
    <Section icon={<RefreshCw size={15} aria-hidden="true" />} title={t('admin.updates')} sub={t('admin.updatesSub')} id="updates">
      <AdminUpdatesSection frequency={settings.updateCheckFrequency ?? 'start'} onFrequency={v => set('updateCheckFrequency', v)} frequencyLocked={!loaded} />
      {fieldErrors.updateCheckFrequency && <div className="cl-field-message-text cl-admin-field-error text-expense">{fieldErrors.updateCheckFrequency}</div>}
    </Section>
  )

  // Locks only what edits the stored settings (fields, switches) until they are in. display: contents keeps the grid exactly as it was.
  // The self-contained cards (backup, folders, database, start, updates, cache) have their own endpoints and stay outside it.
  const gate = (card: SettingsCard, children: ReactNode) => <fieldset disabled={lockedWhileLoading(card, loaded)} className="m-0 contents border-0 p-0">{children}</fieldset>

  return (
    <div className="cl-admin-sections flex flex-col gap-5">
      {loadError != null && <ErrorNotice error={loadError} title={t('admin.loadFailed')} onRetry={() => { setLoadError(null); setLoadAttempt(a => a + 1) }} />}

      <>
        {section === 'general' && gate('general',
          <div className={COLS}>
            <Section icon={<Boxes size={15} aria-hidden="true" />} title={t('admin.modules')} sub={t('admin.modulesSub')} hint="admin-modules">
              <SwitchRow label={t('nav.goals')} sub={t('admin.moduleGoals')} value={settings.featureGoals} onChange={v => set('featureGoals', v)} />
              <SwitchRow label={t('nav.debts')} sub={t('admin.moduleDebts')} value={settings.featureDebts} onChange={v => set('featureDebts', v)} />
              <SwitchRow label={t('nav.budget')} sub={t('admin.moduleBudget')} value={settings.featureBudgets} onChange={v => set('featureBudgets', v)} />
            </Section>

            <Section icon={<Megaphone size={15} aria-hidden="true" />} title={t('admin.announcement')} sub={t('admin.announcementSub')} hint="admin-announcement">
              <SwitchRow label={t('admin.announcementOn')} value={settings.announcementEnabled} onChange={v => set('announcementEnabled', v)} />
              <div className={FIELD}>
                <span className={LABEL} id="ann-type">{t('admin.announcementType')}</span>
                <Segmented<'info' | 'warning' | 'error'>
                  ariaLabel={t('admin.announcementType')}
                  value={(['info', 'warning', 'error'] as const).find(x => x === settings.announcementType) ?? 'info'}
                  onChange={v => set('announcementType', v)}
                  options={[
                    { value: 'info', label: t('admin.typeInfo') },
                    { value: 'warning', label: t('admin.typeWarning') },
                    { value: 'error', label: t('admin.typeError') },
                  ]}
                />
              </div>
              <Field {...form.field('announcementText')} as="textarea" rows={3} label={t('admin.announcementText')} value={settings.announcementText}
                onChange={v => set('announcementText', v)} serverError={fieldErrors.announcementText ?? null} maxLength={600}
                placeholder={t('admin.announcementPlaceholder')} />
            </Section>
          </div>
        )}

        {section === 'security' && gate('security',
          <div className={COLS}>
            <Section icon={<Lock size={15} aria-hidden="true" />} title={t('admin.passwordPolicy')} sub={t('admin.passwordPolicySub')} hint="admin-policy">
              <div className="cl-field-narrow">
                <Field {...form.field('minLength')} type="number" inputMode="numeric" label={t('admin.minLength')} value={minText}
                  onChange={v => { setMinText(v); if (v.trim() !== '' && Number.isInteger(Number(v))) set('securityMinPasswordLength', Number(v)); else setSaved(false) }}
                  serverError={fieldErrors.securityMinPasswordLength ?? null} />
              </div>
              <SwitchRow label={t('admin.requireUppercase')} value={settings.securityRequireUppercase} onChange={v => set('securityRequireUppercase', v)} />
              <SwitchRow label={t('admin.requireNumber')} value={settings.securityRequireNumber} onChange={v => set('securityRequireNumber', v)} />
            </Section>
            <Section icon={<Lock size={15} aria-hidden="true" />} title={t('admin.twofaTitle')} sub={t('admin.twofaSub')}>
              <SwitchRow label={t('admin.twofaRequired')} sub={t('admin.twofaRequiredSub')} value={settings.securityRequire2FA} onChange={v => set('securityRequire2FA', v)} />
            </Section>
          </div>
        )}

        {section === 'system' && (
          <div className={COLS}>
            {gate('maintenance',
            <Section icon={<Wrench size={15} aria-hidden="true" />} title={t('admin.maintenance')} sub={t('admin.maintenanceSub')} hint="admin-maintenance">
              <SwitchRow label={t('admin.maintenanceOn')} value={!!settings.maintenanceEnabled} onChange={v => set('maintenanceEnabled', v)} />
              <Field {...form.field('maintenanceMessage')} as="textarea" rows={3} label={t('admin.maintenanceMessage')} value={settings.maintenanceMessage ?? ''}
                onChange={v => set('maintenanceMessage', v)} serverError={fieldErrors.maintenanceMessage ?? null} maxLength={600} />
            </Section>)}

            {!desktop && updatesCard}

            {!desktop && (
              <Section icon={<Database size={15} aria-hidden="true" />} title={t('admin.database')} sub={t('admin.databaseSub')}>
                {connError != null && <ErrorNotice error={connError} title={t('admin.databaseFailed')} />}
                {conn && <p className={`${HINT} wrap-anywhere`}>{t('admin.databaseFile', { file: conn.file })}</p>}
              </Section>
            )}

            <Section icon={<Eraser size={15} aria-hidden="true" />} title={t('admin.cache')} sub={t('admin.cacheSub')}>
              {flushError != null && <ErrorNotice error={flushError} title={t('admin.cacheFailed')} />}
              <div className="cl-form-actions cl-form-actions--status">
                <LoadingButton type="button" className="cl-btn cl-btn-ghost" loading={flushing} onClick={doFlush}>{t('admin.cacheFlush')}</LoadingButton>
                <ReservedMessage reserve={[t('admin.cacheFlushed')]} lines={1}>
                  {flushed && <span className="cl-msg cl-msg-success"><CheckCircle size={13} aria-hidden="true" /> {t('admin.cacheFlushed')}</span>}
                </ReservedMessage>
              </div>
            </Section>
          </div>
        )}

        {section === 'program' && desktop && (
          <>
            <div className={COLS}>
              {updatesCard}
              <ProgramCards />
            </div>
            <div className="flex flex-col gap-5">
              <DatabaseCard />
              <Suspense fallback={null}><AdminServer resourcesOnly /></Suspense>
            </div>
          </>
        )}

      </>

      {saveError != null && <ErrorNotice error={saveError} title={t('admin.saveFailed')} />}

      {/* Save stays where it is: nothing moves, nothing closes */}
      <div className="cl-admin-savebar flex items-center justify-end gap-4">
        <ReservedMessage reserve={[t('admin.saved')]} lines={1}>
          {saved && <span className="cl-msg cl-msg-success"><CheckCircle size={13} aria-hidden="true" /> {t('admin.saved')}</span>}
        </ReservedMessage>
        <LoadingButton type="button" className="cl-btn cl-btn-primary" loading={saving} disabled={!saveEnabled(loaded, false)} onClick={save} data-hint="admin-save">
          <Save size={14} aria-hidden="true" /> {t('admin.save')}
        </LoadingButton>
      </div>
    </div>
  )
}
