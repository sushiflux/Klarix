import type { CategorySpendingRow } from '../../api/dashboard'

export interface CategoryRow {
  id: number
  name: string
  /** Name of the main category; only set for a sub-category (two of them may share a name under different parents). */
  parent?: string
  color: string
  amount: number
}

const cents = (n: number) => Math.round(n * 100)

/**
 * Every booking under its most specific category. The server adds the sub-categories up into their main category and lists them in
 * `children`; here each sub-category becomes a row of its own, and the main category keeps only what was booked on it directly (no row
 * when that is nothing). Counted in cents, so the sum of the rows equals the sum of the server's amounts. Largest first.
 */
export function categoryRows(spending: CategorySpendingRow[]): CategoryRow[] {
  const rows: CategoryRow[] = []
  for (const main of spending) {
    let own = cents(main.amount)
    for (const sub of main.children) {
      own -= cents(sub.amount)
      rows.push({ id: sub.id, name: sub.name, parent: main.name, color: sub.color, amount: cents(sub.amount) / 100 })
    }
    if (own !== 0) rows.push({ id: main.id, name: main.name, color: main.color, amount: own / 100 })
  }
  return rows.sort((a, b) => b.amount - a.amount)
}

/** Name for places with one line of plain text (table, tooltip, screen reader): "Rewe (Lebensmittel)". */
export const fullName = (row: Pick<CategoryRow, 'name' | 'parent'>): string => (row.parent ? `${row.name} (${row.parent})` : row.name)
