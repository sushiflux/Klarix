import { describe, expect, it } from 'vitest'
import type { AccountSummary } from '../../api/accounts'
import { accountFieldValue, accountFromField, accountNameOf, accountOptions, filterByAccount } from './accountScope'

// Invented accounts for the tests
const account = (id: number, name: string): AccountSummary => ({
  account: { id, userId: 1, name, type: 'Girokonto', color: '#336699', isDefault: false },
  balance: 0,
  isBankLinked: false,
})
const ACCOUNTS = [account(4, 'Alltag'), account(7, 'Rücklagen')]

describe('filterByAccount (same rule as ?accountId= on the server)', () => {
  const items = [{ id: 1, accountId: 4 }, { id: 2, accountId: 7 }, { id: 3 }, { id: 4, accountId: null }]

  it('keeps the items of the account plus the items without an account', () => {
    expect(filterByAccount(items, 4).map((i) => i.id)).toEqual([1, 3, 4])
    expect(filterByAccount(items, 7).map((i) => i.id)).toEqual([2, 3, 4])
  })

  it('"Alle Konten" (null) keeps everything, in a copy', () => {
    const all = filterByAccount(items, null)
    expect(all.map((i) => i.id)).toEqual([1, 2, 3, 4])
    expect(all).not.toBe(items)
  })

  it('an account without items of its own still shows the items without an account', () => {
    expect(filterByAccount(items, 99).map((i) => i.id)).toEqual([3, 4])
  })
})

describe('accountNameOf', () => {
  it('names the account of an item', () => {
    expect(accountNameOf(ACCOUNTS, 7)).toBe('Rücklagen')
  })

  it('has no name for an item without an account or an unknown id', () => {
    expect(accountNameOf(ACCOUNTS, undefined)).toBeUndefined()
    expect(accountNameOf(ACCOUNTS, null)).toBeUndefined()
    expect(accountNameOf(ACCOUNTS, 5)).toBeUndefined()
  })
})

describe('account field', () => {
  it('offers "no account" first, then the accounts in the given order', () => {
    expect(accountOptions(ACCOUNTS, 'Kein Konto')).toEqual([
      { value: '', label: 'Kein Konto' },
      { value: '4', label: 'Alltag' },
      { value: '7', label: 'Rücklagen' },
    ])
  })

  it('shows the account of the item, and "none" for a missing or vanished account', () => {
    expect(accountFieldValue(ACCOUNTS, 7)).toBe('7')
    expect(accountFieldValue(ACCOUNTS, undefined)).toBe('')
    expect(accountFieldValue(ACCOUNTS, null)).toBe('')
    expect(accountFieldValue(ACCOUNTS, 55)).toBe('')
  })

  it('sends the id as a number and null for "no account"', () => {
    expect(accountFromField('7')).toBe(7)
    expect(accountFromField('')).toBeNull()
    expect(accountFromField('abc')).toBeNull()
  })
})
