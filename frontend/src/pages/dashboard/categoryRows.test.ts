import { describe, expect, it } from 'vitest'
import type { CategorySpendingRow } from '../../api/dashboard'
import { categoryRows, fullName } from './categoryRows'

const main = (id: number, name: string, amount: number, children: [number, string, number][] = []): CategorySpendingRow => ({
  id, name, color: '#111111', amount, children: children.map(([cid, cname, camount]) => ({ id: cid, name: cname, color: '#222222', amount: camount })),
})
const short = (list: CategorySpendingRow[]) => categoryRows(list).map((r) => [r.id, r.name, r.parent, r.amount])

describe('categoryRows', () => {
  it('keeps a category without sub-categories as it is', () => {
    expect(short([main(1, 'Lebensmittel', 30)])).toEqual([[1, 'Lebensmittel', undefined, 30]])
  })

  it('drops the main category when everything is booked on its sub-categories', () => {
    expect(short([main(1, 'Games', 50, [[11, 'Steam', 35], [12, 'Xbox', 15]])])).toEqual([[11, 'Steam', 'Games', 35], [12, 'Xbox', 'Games', 15]])
  })

  it('shows both when bookings exist on the main category and on a sub-category', () => {
    expect(short([main(1, 'Lebensmittel', 100, [[11, 'Rewe', 70]])])).toEqual([[11, 'Rewe', 'Lebensmittel', 70], [1, 'Lebensmittel', undefined, 30]])
  })

  it('counts in cents: no left-over from binary fractions, no lost cent', () => {
    expect(short([main(1, 'A', 0.3, [[11, 'B', 0.1], [12, 'C', 0.2]])])).toEqual([[12, 'C', 'A', 0.2], [11, 'B', 'A', 0.1]])
    expect(short([main(1, 'A', 1.01, [[11, 'B', 1]])])).toEqual([[11, 'B', 'A', 1], [1, 'A', undefined, 0.01]])
  })

  it('keeps sub-categories of the same name apart by id and parent', () => {
    const rows = categoryRows([main(1, 'Auto', 20, [[11, 'Sonstiges', 20]]), main(2, 'Haus', 10, [[21, 'Sonstiges', 10]])])
    expect(new Set(rows.map((r) => r.id)).size).toBe(2)
    expect(rows.map(fullName)).toEqual(['Sonstiges (Auto)', 'Sonstiges (Haus)'])
  })

  it('sorts all rows by amount, largest first, whatever they belong to', () => {
    const rows = categoryRows([main(1, 'A', 100, [[11, 'A1', 5], [12, 'A2', 60]]), main(2, 'B', 50)])
    expect(rows.map((r) => r.amount)).toEqual([60, 50, 35, 5])
  })

  it('has the same total as the server, to the cent', () => {
    const list = [main(1, 'A', 387.41, [[11, 'x', 129.99], [12, 'y', 82.07], [13, 'z', 0.1]]), main(2, 'B', 780.33), main(3, 'C', 19.99, [[31, 'x', 19.99]])]
    const sum = (n: number[]) => Math.round(n.reduce((a, b) => a + b, 0) * 100)
    expect(sum(categoryRows(list).map((r) => r.amount))).toBe(sum(list.map((c) => c.amount)))
  })

  it('returns nothing for nothing', () => {
    expect(categoryRows([])).toEqual([])
  })
})
