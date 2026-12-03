import { formatNumber } from '../../i18n/format'

// Shapes and pure helpers of the "Datenbank" card of the server tab (GET /system/db-stats, /system/backups).

export type BackupKind = 'auto' | 'daily' | 'before-migration' | 'manual' | 'before-restore'

export type BackupEntry = { file: string; kind: BackupKind; createdAt: string; sizeBytes: number }

export type DbStats = {
  provider: string
  sqliteVersion: string
  file: string
  dbSizeBytes: number
  walSizeBytes: number
  journalMode: string
  synchronous: string
  pageSizeBytes: number
  freePages: number
  lastCheckpointAt?: string
  storageWarning?: string
  backups: {
    folder: string
    count: number
    last?: BackupEntry
    lastError?: { code: string; message: string; at?: string }
  }
  import?: { importedAt: string; source: string; tables: number; rows: number; postgresUnchanged?: boolean }
}

export type DbNote = 'storage' | 'import' | 'postgres'

// Which notes the card shows, in display order. The PostgreSQL hint only follows a verified, unchanged import.
export function dbNotes(s: Pick<DbStats, 'storageWarning' | 'import'>): DbNote[] {
  const notes: DbNote[] = []
  if (s.storageWarning) notes.push('storage')
  if (s.import) notes.push('import')
  if (s.import?.postgresUnchanged === true) notes.push('postgres')
  return notes
}

// The write-ahead log value: "64 KB" while the log is in use, the journal mode in capitals otherwise (e.g. "DELETE")
export function journalLabel(mode: string): string {
  return mode.trim().toUpperCase()
}

/** Bytes as KB, MB or GB for the cards of the server tab. */
export function fmtBytes(b: number) {
  if (b >= 1024 ** 3) return formatNumber(b / 1024 ** 3, { maximumFractionDigits: 1 }) + ' GB'
  if (b >= 1024 ** 2) return formatNumber(b / 1024 ** 2, { maximumFractionDigits: 0 }) + ' MB'
  return formatNumber(b / 1024, { maximumFractionDigits: 0 }) + ' KB'
}
