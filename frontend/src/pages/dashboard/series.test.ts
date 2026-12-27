import { describe, expect, it } from 'vitest'
import type { CategoryTrend, CategoryTrendSeries } from '../../api/dashboard'
import { axisAroundZero, categoryLines, differences, runningTotal, sharedNames } from './series'

const series = (id: number, name: string, amounts: number[], parentName: string | null = null): CategoryTrendSeries => ({
  id, name, color: '#111111', parentId: parentName ? 100 + id : null, parentName, amounts,
})

describe('differences', () => {
  it('is income minus expenses per bucket, negative where more went out', () => {
    expect(differences([{ income: 100, expenses: 40 }, { income: 0, expenses: 25.5 }, { income: 10, expenses: 10 }])).toEqual([60, -25.5, 0])
  })

  it('counts in cents', () => {
    expect(differences([{ income: 0.3, expenses: 0.1 }, { income: 1000.1, expenses: 1000 }])).toEqual([0.2, 0.1])
  })

  it('is empty without buckets', () => {
    expect(differences([])).toEqual([])
  })
})

describe('runningTotal', () => {
  it('starts from zero and may go negative', () => {
    expect(runningTotal([-50, 20, 40, -30])).toEqual([-50, -30, 10, -20])
  })

  it('does not drift', () => {
    const total = runningTotal(Array.from({ length: 10 }, () => 0.1))
    expect(total[2]).toBe(0.3)
    expect(total[9]).toBe(1)
  })

  it('is empty without values', () => {
    expect(runningTotal([])).toEqual([])
  })
})

describe('categoryLines', () => {
  const many: CategoryTrend = {
    labels: ['Nov', 'Dez'],
    // ten categories, deliberately not sorted
    series: [3, 10, 1, 7, 5, 9, 2, 8, 4, 6].map((n) => series(n, `K${n}`, [n, 0.1])),
  }

  it('keeps the eight largest and sums the rest up in one line without a colour', () => {
    const result = categoryLines(many)!
    expect(result.lines.map((l) => l.key)).toEqual(['10', '9', '8', '7', '6', '5', '4', '3', 'others'])
    const others = result.lines[8]
    expect(others.amounts).toEqual([3, 0.2])
    expect(others.total).toBe(3.2)
    expect(others.color).toBeUndefined()
  })

  it('leaves "others" out when there are none', () => {
    const result = categoryLines({ labels: ['Dez'], series: [series(1, 'A', [5]), series(2, 'B', [7])] })!
    expect(result.lines.map((l) => l.key)).toEqual(['2', '1'])
  })

  it('has the same total as all series, to the cent', () => {
    const trend: CategoryTrend = { labels: ['a', 'b', 'c'], series: Array.from({ length: 14 }, (_, i) => series(i, `K${i}`, [0.1, 0.2, 10.01 + i])) }
    const cents = (values: number[]) => values.reduce((sum, v) => sum + Math.round(v * 100), 0)
    expect(cents(categoryLines(trend)!.lines.flatMap((l) => l.amounts))).toBe(cents(trend.series.flatMap((s) => s.amounts)))
  })

  it('names the main category of a sub-category', () => {
    expect(categoryLines({ labels: ['Dez'], series: [series(1, 'Obst', [1], 'Lebensmittel')] })!.lines[0].parent).toBe('Lebensmittel')
  })

  it('copes with an older or incomplete answer', () => {
    expect(categoryLines(undefined)).toBeNull()
    expect(categoryLines({} as CategoryTrend)).toBeNull()
    expect(categoryLines({ labels: ['a', 'b'], series: [series(1, 'A', [3])] })!.lines[0].amounts).toEqual([3, 0])
  })

  it('has labels and no lines without expenses', () => {
    expect(categoryLines({ labels: ['Nov', 'Dez'], series: [] })).toEqual({ labels: ['Nov', 'Dez'], lines: [] })
  })
})

describe('sharedNames', () => {
  it('finds names two lines have in common', () => {
    const lines = categoryLines({ labels: ['x'], series: [series(1, 'Sonstiges', [3], 'Auto'), series(2, 'Sonstiges', [2], 'Haus'), series(3, 'Miete', [1])] })!.lines
    expect([...sharedNames(lines)]).toEqual(['Sonstiges'])
  })
})

describe('axisAroundZero', () => {
  it('leaves room below a negative and above a positive value', () => {
    const axis = axisAroundZero([-400, 900], 0.1)
    expect(axis.min).toBeLessThanOrEqual(-530)
    expect(axis.max).toBeGreaterThanOrEqual(1030)
    expect(axis.min % axis.interval === 0).toBe(true)
  })

  it('does not go below zero when nothing is negative, nor above when nothing is positive', () => {
    expect(axisAroundZero([10, 200], 0.1).min).toBe(0)
    expect(axisAroundZero([-10, -200], 0.1).max).toBe(0)
  })

  it('has a usable range when everything is zero', () => {
    const axis = axisAroundZero([0, 0, 0], 0.1)
    expect(axis.min).toBe(0)
    expect(axis.max).toBeGreaterThan(0)
  })
})
