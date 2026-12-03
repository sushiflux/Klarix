// Direct database access for what the product deliberately offers no way to do: bank-synced bookings (manual entry was removed on
// purpose) and users from "before the What's new feature". Only used to seed data, never to change what a test asserts.
// The app keeps everything in one SQLite file in its data folder; node:sqlite opens it next to the running app (WAL mode: the app reads and
// writes meanwhile, a short busy timeout covers the moment both write).
import { DatabaseSync, type SQLInputValue } from 'node:sqlite'
import { join } from 'node:path'
import { DB_FILE_NAME, readState } from '../scripts/config.ts'

/**
 * Runs one statement against the database of the running stack and returns its rows. Parameters are positional (`?`). Values go in the way the app
 * writes them: decimals as text ('12.5'), booleans as 0/1, times as 'YYYY-MM-DD HH:MM:SS.fff' (UTC, no 'T' and no 'Z'; use `nowMinusDays` below).
 */
export async function sql<T = Record<string, unknown>>(text: string, params: SQLInputValue[] = []): Promise<T[]> {
  const database = new DatabaseSync(join(readState().dataDir, DB_FILE_NAME), { timeout: 30_000 })
  try {
    return database.prepare(text).all(...params) as T[]
  } finally {
    database.close()
  }
}

/** SQL expression for "now" in the format the app stores times in (UTC). */
export const NOW_SQL = `strftime('%Y-%m-%d %H:%M:%f', 'now')`

export interface SeedTransaction {
  description: string
  /** Positive amount; `type` decides whether it is income or expense. */
  amount: number
  type: 'Income' | 'Expense'
  /** Days back from today (0 = today). Ignored when `date` is given. */
  daysAgo?: number
  /** A fixed day (YYYY-MM-DD, noon): for specs whose result depends on the calendar month, so they cannot flip around a month change. */
  date?: string
  /** Category of the booking (budgets only count bookings that have one). */
  categoryId?: number
}

/** Inserts manually entered (not bank-synced) transactions: the product has no way to add one by hand any more. */
export async function seedTransactions(userId: number, accountId: number, rows: SeedTransaction[]): Promise<void> {
  for (const row of rows) {
    await sql(
      `insert into "Transactions" ("UserId","Amount","Description","Date","Type","Notes","AccountId","IsBankSynced","IsPending","CategoryId")
       values (?,?,?,case when ? is null then strftime('%Y-%m-%d %H:%M:%f', 'now', '-' || ? || ' days') else ? || ' 12:00:00' end,?,'',?,0,0,?)`,
      [userId, String(row.amount), row.description, row.date ?? null, String(row.daysAgo ?? 0), row.date ?? null, row.type === 'Income' ? 0 : 1, accountId, row.categoryId ?? null],
    )
  }
}
