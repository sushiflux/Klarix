import { useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Save, Boxes, Megaphone, Lock, Wrench, RefreshCw, Database, Eraser, CheckCircle } from 'lucide-react'
import i18n from '../../i18n'
import client from '../../api/client'
import { getAppSettings, saveAppSettings, flushCache, type AppSettings, type UpdateChannelSetting } from '../../api/appSettings'
import { extractApiError } from '../../api/errors'
import { useStepUp, isStepUpCancelled } from '../../components/dialogs/useStepUp'
import { useAppSettings } from '../../context/AppSettingsContext'
import { useFormValidation } from '../../hooks/useFormValidation'
import { maxLength, required, type SyncRule } from '../../lib/rules'
import Field from '../../components/form/Field'
import Toggle from '../../components/controls/Toggle'
import Segmented from '../../components/controls/Segmented'
import LoadingButton from '../../components/controls/LoadingButton'
import ReservedMessage from '../../components/feedback/ReservedMessage'
import ErrorNotice from '../../components/feedback/ErrorNotice'
import { FIELD, HINT, LABEL } from './classes'

export type SettingsSection = 'general' | 'security' | 'system'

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
  updateCheckEnabled: true,
  updateChannel: 'auto',
}

type ConnectionInfo = { provider: string; host: string; port: string; database: string; username: string; readOnly: boolean }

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

// Columns of a settings tab: as many 360px columns as fit, one column on phones
const COLS = 'cl-admin-cols grid grid-cols-[repeat(auto-fit,minmax(360px,1fr))] gap-5 [align-items:start] to-600:grid-cols-[1fr]'

function Section({ icon, title, sub, children, hint }: { icon: React.ReactNode; title: string; sub: string; children: React.ReactNode; hint?: string }) {
  return (
    <section className="cl-card cl-card-pad cl-admin-section" data-hint={hint}>
      <h2 className="cl-card-title mb-1">{icon} {title}</h2>
      <p className="cl-admin-sub m-[0_0_1.25rem] text-[0.82rem] text-text-2">{sub}</p>
      {children}
    </section>
  )
}

function SwitchRow({ label, sub, value, onChange }: { label: string; sub?: string; value: boolean; onChange: (v: boolean) => void }) {
  return (
    <div className="cl-switch-row cl-switch-row--bordered">
      <div>
        <div className="cl-switch-row-title text-[0.875rem] text-text [font-weight:600]">{label}</div>
        {sub && <div className="cl-switch-row-sub mt-[2px] text-[0.78rem] text-text-2">{sub}</div>}
      </div>
      <Toggle checked={value} onChange={onChange} aria-label={label} />
    </div>
  )
}

// The three tabs (general, security, system) share ONE settings object and one save bar, so switching a tab never loses an edit.
// The server enforces admin + step-up for the save; field errors of a 400 land at their field and vanish when it is edited.
export default function AdminAppSettings({ section }: { section: SettingsSection }) {
  const { t } = useTranslation('frame')
  const { run } = useStepUp()
  const { refresh: refreshAppSettings } = useAppSettings()
  const [settings, setSettings] = useState<AppSettings>(DEFAULTS)
  const [loadError, setLoadError] = useState<unknown>(null)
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

  useEffect(() => { getAppSettings().then(s => { setSettings({ ...DEFAULTS, ...s }); setMinText(String(s.securityMinPasswordLength)) }).catch(setLoadError) }, [])
  useEffect(() => {
    if (section !== 'system' || conn) return
    client.get<ConnectionInfo>('/system/connection').then(r => setConn(r.data)).catch(setConnError)
  }, [section, conn])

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

  const channels: UpdateChannelSetting[] = ['auto', 'release', 'beta', 'nightly']

  return (
    <div className="cl-admin-sections flex flex-col gap-5">
      {loadError != null && <ErrorNotice error={loadError} title={t('admin.loadFailed')} />}

      {section === 'general' && (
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

      {section === 'security' && (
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
          <Section icon={<Wrench size={15} aria-hidden="true" />} title={t('admin.maintenance')} sub={t('admin.maintenanceSub')} hint="admin-maintenance">
            <SwitchRow label={t('admin.maintenanceOn')} value={!!settings.maintenanceEnabled} onChange={v => set('maintenanceEnabled', v)} />
            <Field {...form.field('maintenanceMessage')} as="textarea" rows={3} label={t('admin.maintenanceMessage')} value={settings.maintenanceMessage ?? ''}
              onChange={v => set('maintenanceMessage', v)} serverError={fieldErrors.maintenanceMessage ?? null} maxLength={600} />
          </Section>

          <Section icon={<RefreshCw size={15} aria-hidden="true" />} title={t('admin.updates')} sub={t('admin.updatesSub')}>
            <SwitchRow label={t('admin.updateCheck')} sub={t('admin.updateCheckSub')} value={settings.updateCheckEnabled !== false} onChange={v => set('updateCheckEnabled', v)} />
            <div className={FIELD}>
              <span className={LABEL}>{t('admin.updateChannel')}</span>
              <Segmented<UpdateChannelSetting>
                ariaLabel={t('admin.updateChannel')}
                value={settings.updateChannel ?? 'auto'}
                onChange={v => set('updateChannel', v)}
                options={channels.map(c => ({ value: c, label: t(`admin.channel.${c}`) }))}
              />
              {fieldErrors.updateChannel && <div className="cl-field-message-text cl-admin-field-error text-expense">{fieldErrors.updateChannel}</div>}
            </div>
          </Section>

          <Section icon={<Database size={15} aria-hidden="true" />} title={t('admin.database')} sub={t('admin.databaseSub')}>
            {connError != null && <ErrorNotice error={connError} title={t('admin.databaseFailed')} />}
            {conn && (
              <dl className="cl-admin-dl">
                <dt>{t('admin.dbProvider')}</dt><dd>{conn.provider}</dd>
                <dt>{t('admin.dbHost')}</dt><dd>{conn.host}</dd>
                <dt>{t('admin.dbPort')}</dt><dd>{conn.port}</dd>
                <dt>{t('admin.dbName')}</dt><dd>{conn.database}</dd>
                <dt>{t('admin.dbUser')}</dt><dd>{conn.username}</dd>
              </dl>
            )}
            <p className={HINT}>{t('admin.databaseEnv')}</p>
          </Section>

          <Section icon={<Eraser size={15} aria-hidden="true" />} title={t('admin.cache')} sub={t('admin.cacheSub')}>
            {flushError != null && <ErrorNotice error={flushError} title={t('admin.cacheFailed')} />}
            <div className="cl-form-actions cl-form-actions--plain">
              <LoadingButton type="button" className="cl-btn cl-btn-ghost" loading={flushing} onClick={doFlush}>{t('admin.cacheFlush')}</LoadingButton>
              <ReservedMessage reserve={[t('admin.cacheFlushed')]} lines={1}>
                {flushed && <span className="cl-msg cl-msg-success"><CheckCircle size={13} aria-hidden="true" /> {t('admin.cacheFlushed')}</span>}
              </ReservedMessage>
            </div>
          </Section>
        </div>
      )}

      {saveError != null && <ErrorNotice error={saveError} title={t('admin.saveFailed')} />}

      {/* Save stays where it is: nothing moves, nothing closes */}
      <div className="cl-admin-savebar flex items-center justify-end gap-4">
        <ReservedMessage reserve={[t('admin.saved')]} lines={1}>
          {saved && <span className="cl-msg cl-msg-success"><CheckCircle size={13} aria-hidden="true" /> {t('admin.saved')}</span>}
        </ReservedMessage>
        <LoadingButton type="button" className="cl-btn cl-btn-primary" loading={saving} onClick={save} data-hint="admin-save">
          <Save size={14} aria-hidden="true" /> {t('admin.save')}
        </LoadingButton>
      </div>
    </div>
  )
}
