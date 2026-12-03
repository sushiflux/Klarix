import { useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { RefreshCw, Database, CheckCircle, ShieldCheck } from 'lucide-react'
import client from '../../api/client'
import { extractApiError } from '../../api/errors'
import { formatNumber, formatDateTime } from '../../i18n/format'
import ErrorNotice from '../../components/feedback/ErrorNotice'
import LoadingButton from '../../components/controls/LoadingButton'
import ReservedMessage from '../../components/feedback/ReservedMessage'
import { Note, SectionCard, StatRow } from './ServerParts'
import { dbNotes, fmtBytes, journalLabel, type BackupEntry, type DbStats } from './serverDb'

/**
 * The "Datenbank" card: file, size, journal, last backup, "Jetzt sichern". Used on the server tab and, in the Windows program, on the
 * program tab (section "Daten"): one component, so both places always show the same.
 */
export default function DatabaseCard() {
  const { t } = useTranslation(['frame', 'admin'])
  const [dbError, setDbError] = useState<unknown>(null)
  const [dbStats, setDbStats] = useState<DbStats | null>(null)
  const [dbLoading, setDbLoading] = useState(true)
  const [backing, setBacking] = useState(false)
  const [backupDone, setBackupDone] = useState<BackupEntry | null>(null)
  const [backupError, setBackupError] = useState<unknown>(null)

  // The fetcher does not touch the spinner (the first load starts with loading=true); only the manual refresh button shows it
  const fetchDbStats = () => {
    client.get<DbStats>('/system/db-stats').then(r => { setDbStats(r.data); setDbError(null) }).catch(setDbError).finally(() => setDbLoading(false))
  }
  const loadDbStats = () => { setDbLoading(true); fetchDbStats() }
  useEffect(() => { fetchDbStats() }, [])

  // Manual backup: the result line has its room reserved, a failure is shown at the end of the card (it only grows downward)
  const backupNow = async () => {
    setBacking(true); setBackupError(null); setBackupDone(null)
    try {
      const r = await client.post<BackupEntry>('/system/backups')
      setBackupDone(r.data)
      fetchDbStats()
    } catch (err) {
      setBackupError(err)
    } finally {
      setBacking(false)
    }
  }

  const last = dbStats?.backups.last
  const notes = dbStats ? dbNotes(dbStats) : []

  return (
        <SectionCard icon={<Database size={16} />} title={t('admin.server.db')} sub={t('admin.server.dbSub')}
          action={
            <button type="button" className="cl-icon-btn cl-icon-btn--target" onClick={loadDbStats} aria-label={t('admin.server.refresh')}>
              <RefreshCw size={15} className={dbLoading ? 'cl-spin' : ''} aria-hidden="true" />
            </button>
          }>
          {dbError != null && <ErrorNotice error={dbError} title={t('admin.server.dbFailed')} />}
          {dbStats ? (
            <>
              <StatRow label={t('admin.server.dbKind')} value={t('admin.server.dbKindValue')} />
              <StatRow label={t('admin.server.dbFile')} value={dbStats.file} />
              <StatRow label={t('admin.server.dbSize')} value={fmtBytes(dbStats.dbSizeBytes)} />
              <StatRow label={t('admin.server.dbWal')} value={dbStats.journalMode === 'wal' ? fmtBytes(dbStats.walSizeBytes) : journalLabel(dbStats.journalMode)} />
              <StatRow label={t('admin.server.dbVersion')} value={dbStats.sqliteVersion} />
              <StatRow label={t('admin.server.dbLastBackup')}
                value={last ? `${formatDateTime(last.createdAt)}, ${last.file} (${t(`admin.server.backupKind.${last.kind}`, { defaultValue: last.kind })})` : t('admin.server.dbNoBackup')} />
              <StatRow label={t('admin.server.dbBackups')} value={t('admin.server.dbBackupsValue', { count: dbStats.backups.count, folder: dbStats.backups.folder })} />

              {notes.includes('storage') && <Note kind="warn">{t('admin.server.noteStorage', { fstype: dbStats.storageWarning })}</Note>}
              {dbStats.import && notes.includes('import') && (
                <Note kind="info">{t('admin.server.noteImport', { date: formatDateTime(dbStats.import.importedAt), tables: formatNumber(dbStats.import.tables), rows: formatNumber(dbStats.import.rows) })}</Note>
              )}
              {notes.includes('postgres') && <Note kind="info">{t('admin.server.notePostgres')}</Note>}

              <div className="cl-form-actions cl-form-actions--status mt-4">
                <LoadingButton type="button" className="cl-btn cl-btn-primary" loading={backing} onClick={backupNow}>
                  <ShieldCheck size={14} aria-hidden="true" /> {t('admin.server.backupNow')}
                </LoadingButton>
                <ReservedMessage lines={1} reserve={[t('admin.server.backupDone', { file: 'klarix-20261205-100512.db', size: '999 MB' })]}>
                  {backupDone && (
                    <span className="cl-msg cl-msg-success"><CheckCircle size={13} aria-hidden="true" /> {t('admin.server.backupDone', { file: backupDone.file, size: fmtBytes(backupDone.sizeBytes) })}</span>
                  )}
                </ReservedMessage>
              </div>
              {backupError != null && <div className="mt-4"><ErrorNotice error={backupError} title={t('admin.server.backupFailed')} /></div>}
              {dbStats.backups.lastError && (
                <div className="mt-4">
                  <ErrorNotice error={extractApiError(dbStats.backups.lastError)}
                    title={t('admin.server.backupAutoFailed', { time: dbStats.backups.lastError.at ? formatDateTime(dbStats.backups.lastError.at) : '?' })} />
                </div>
              )}
            </>
          ) : (
            <div className="cl-srv-loading text-[0.85rem] text-text-2">{t('admin:server.loadingValues')}</div>
          )}
        </SectionCard>
  )
}
