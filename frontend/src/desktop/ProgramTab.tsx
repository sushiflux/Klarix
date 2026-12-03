import { useCallback, useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { CheckCircle, FolderOpen, HardDrive, Power } from 'lucide-react'
import { getDesktopInfo, openFolder, setAutostart, type DesktopInfo, type OpenTarget } from '../api/desktop'
import { extractApiError } from '../api/errors'
import ErrorNotice from '../components/feedback/ErrorNotice'
import CopyButton from '../components/feedback/CopyButton'
import ReservedMessage from '../components/feedback/ReservedMessage'
import { Section, SwitchRow } from '../pages/admin/AdminParts'
import { HINT } from '../pages/admin/classes'

// The cards "Start" and "Daten" of the App-Administration tab "Programm" (Windows program only; contract 3.10). The card "Updates" of
// the same tab is the shared AdminUpdatesSection, mounted by AdminAppSettings because its frequency is saved with that page's save bar.

/** What the two cards read from the program: loaded once, "Mit Windows starten" is changed in place. */
function useDesktopInfo() {
  const [info, setInfo] = useState<DesktopInfo | null>(null)
  const [loadError, setLoadError] = useState<unknown>(null)
  useEffect(() => {
    let alive = true
    getDesktopInfo().then((i) => { if (alive) setInfo(i) }).catch((e) => { if (alive) setLoadError(e) })
    return () => { alive = false }
  }, [])
  return { info, setInfo, loadError }
}

export function ProgramCards() {
  const { t } = useTranslation('desktop')
  const { info, setInfo, loadError } = useDesktopInfo()
  // One column of its own: "Start" above "Daten", so the tab's grid shows Updates on the left and these two on the right
  return (
    <div className="flex min-w-0 flex-col gap-5">
      {loadError != null && <ErrorNotice error={loadError} title={t('program.loadFailed')} />}
      <StartCard info={info} onChange={setInfo} />
      <DataCard info={info} />
    </div>
  )
}

function StartCard({ info, onChange }: { info: DesktopInfo | null; onChange: (i: DesktopInfo) => void }) {
  const { t } = useTranslation('desktop')
  const [error, setError] = useState<unknown>(null)
  const [openError, setOpenError] = useState<unknown>(null)
  const [saving, setSaving] = useState(false)
  const auto = info?.autostart
  const reason = auto?.unsupportedReason
  const blocked = !!auto?.blockedByWindows
  const unavailable = !info || !!reason || blocked || saving

  const toggle = async (enabled: boolean) => {
    if (!info) return
    setSaving(true); setError(null)
    try {
      const next = await setAutostart(enabled)
      onChange({ ...info, autostart: { ...info.autostart, enabled: next.enabled, blockedByWindows: next.blockedByWindows } })
    } catch (e) {
      setError(e)
    } finally {
      setSaving(false)
    }
  }

  const openSettings = async () => {
    setOpenError(null)
    try { await openFolder('startup-settings') } catch (e) { setOpenError(e) }
  }

  return (
    <Section icon={<Power size={15} aria-hidden="true" />} title={t('program.startTitle')} sub={t('program.startSub')} hint="admin-program" id="start">
      <SwitchRow
        label={t('program.autostart')}
        sub={t('program.autostartSub')}
        value={!!auto?.enabled && !blocked}
        onChange={(v) => void toggle(v)}
        disabled={unavailable}
      />
      {reason && <p className={HINT} data-hint-kind="autostart-unsupported">{t(reason === 'dev' ? 'program.autostartUnsupportedDev' : 'program.autostartUnsupportedNotInstalled')}</p>}
      {blocked && (
        <div className="mt-3 flex flex-col items-start gap-2" data-hint-kind="autostart-blocked">
          <p className="m-0 text-[0.78rem] text-text-2">{t('program.autostartBlocked')}</p>
          <button type="button" className="cl-btn cl-btn-ghost" onClick={() => void openSettings()} data-act="open-startup-settings">{t('program.autostartOpenSettings')}</button>
        </div>
      )}
      {error != null && <ErrorNotice error={error} title={t('program.autostartFailed')} />}
      {openError != null && <ErrorNotice error={openError} title={t('program.openFailed')} />}
    </Section>
  )
}

function PathRow({ label, path }: { label: string; path: string }) {
  return (
    <div className="mb-3">
      <div className="mb-1 text-[0.78rem] font-semibold text-text-2">{label}</div>
      <div className="cl-prog-path">
        <code data-fact="path">{path}</code>
        <CopyButton text={path} />
      </div>
    </div>
  )
}

function DataCard({ info }: { info: DesktopInfo | null }) {
  const { t } = useTranslation('desktop')
  const [error, setError] = useState<unknown>(null)
  const [opened, setOpened] = useState(false)
  const [opening, setOpening] = useState<OpenTarget | null>(null)

  const open = useCallback(async (target: OpenTarget) => {
    setOpening(target); setError(null); setOpened(false)
    try { await openFolder(target); setOpened(true) } catch (e) { setError(extractApiError(e)) } finally { setOpening(null) }
  }, [])

  return (
    <Section icon={<HardDrive size={15} aria-hidden="true" />} title={t('program.dataTitle')} sub={t('program.dataSub')} id="data">
      {info && <PathRow label={t('program.dataFolder')} path={info.dataFolder} />}
      {info && <PathRow label={t('program.logFolder')} path={info.logFolder} />}
      <div className="mt-4 flex min-w-0 flex-wrap items-center gap-x-3 gap-y-2">
        <button type="button" className="cl-btn cl-btn-ghost" disabled={!info || opening !== null} onClick={() => void open('data')} data-act="open-data">
          <FolderOpen size={14} aria-hidden="true" /> {t('program.openData')}
        </button>
        <button type="button" className="cl-btn cl-btn-ghost" disabled={!info || opening !== null} onClick={() => void open('logs')} data-act="open-logs">
          <FolderOpen size={14} aria-hidden="true" /> {t('program.openLogs')}
        </button>
        <ReservedMessage reserve={[t('program.opened')]} lines={1}>
          {opened && <span className="cl-msg cl-msg-success"><CheckCircle size={13} aria-hidden="true" /> {t('program.opened')}</span>}
        </ReservedMessage>
      </div>
      {error != null && <ErrorNotice error={error} title={t('program.openFailed')} />}
      <p className="mt-3 mb-0 text-[0.78rem] text-text-2">{t('program.dataKept')}</p>
    </Section>
  )
}
