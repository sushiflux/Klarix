// Direct database access for what the product deliberately offers no way to do: bank-synced bookings (manual entry was removed on
// purpose) and users from "before the What's new feature". Only used to seed data, never to change what a test asserts.
import pg from 'pg'
import { readState } from '../scripts/config.ts'

export async function sql<T extends pg.QueryResultRow = any>(text: string, params: unknown[] = []): Promise<T[]> {
  const { pg: cfg } = readState()
  const client = new pg.Client({ host: cfg.host, port: cfg.port, user: cfg.user, password: cfg.password, database: cfg.database })
  await client.connect()
  try {
    return (await client.query<T>(text, params)).rows
  } finally {
    await client.end()
  }
}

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
       values ($1,$2,$3,case when $7::text is null then now() - ($4 || ' days')::interval else ($7::text || ' 12:00')::timestamp end,$5,'',$6,false,false,$8::int)`,
      [userId, row.amount, row.description, String(row.daysAgo ?? 0), row.type === 'Income' ? 0 : 1, accountId, row.date ?? null, row.categoryId ?? null],
    )
  }
}
