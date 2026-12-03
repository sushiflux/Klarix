import { describe, expect, it } from 'vitest'
import de from '../../i18n/locales/de/frame.json'
import en from '../../i18n/locales/en/frame.json'
import { dbNotes, journalLabel } from './serverDb'

const keys = (o: unknown, prefix = ''): string[] =>
  typeof o === 'object' && o !== null
    ? Object.entries(o).flatMap(([k, v]) => keys(v, prefix ? `${prefix}.${k}` : k))
    : [prefix]

describe('dbNotes', () => {
  it('shows nothing for a plain database', () => {
    expect(dbNotes({})).toEqual([])
  })
  it('shows the storage warning first, then the import note', () => {
    expect(dbNotes({ storageWarning: 'fuse.shfs', import: { importedAt: 'x', source: 's', tables: 1, rows: 2 } })).toEqual(['storage', 'import'])
  })
  it('adds the PostgreSQL hint only when the comparison said unchanged', () => {
    const base = { importedAt: 'x', source: 's', tables: 1, rows: 2 }
    expect(dbNotes({ import: { ...base, postgresUnchanged: true } })).toEqual(['import', 'postgres'])
    expect(dbNotes({ import: { ...base, postgresUnchanged: false } })).toEqual(['import'])
  })
})

describe('journalLabel', () => {
  it('upper-cases the mode', () => expect(journalLabel('wal')).toBe('WAL'))
})

describe('catalogue', () => {
  it('has the same admin keys in German and English', () => {
    const pick = (o: typeof de) => keys(o.admin).sort()
    expect(pick(en as typeof de)).toEqual(pick(de))
  })
  it('has no removed PostgreSQL rows left', () => {
    const all = keys(de.admin.server).join(' ')
    expect(all).not.toMatch(/dbConn|dbCache|dbCommits|dbRollbacks|dbDeadlocks|dbTemp|dbSince/)
  })
})
