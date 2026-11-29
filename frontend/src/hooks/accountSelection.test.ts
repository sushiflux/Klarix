import { beforeEach, describe, expect, it } from 'vitest'
import { ALL_ACCOUNTS, readRemembered, remember, resetRememberedMemory, resolveSelection } from './accountSelection'

const none = () => null

describe('account selection', () => {
  it('without a usable value the account created first is the default, not "all"', () => {
    expect(resolveSelection([4, 7, 9], null, none)).toEqual({ id: 4, param: '4' })
    expect(resolveSelection([4, 7, 9], 'unsinn', none)).toEqual({ id: 4, param: '4' })
  })

  it('the address wins over the remembered choice', () => {
    expect(resolveSelection([4, 7, 9], '7', () => '9')).toEqual({ id: 7, param: '7' })
    expect(resolveSelection([4, 7, 9], ALL_ACCOUNTS, () => '9')).toEqual({ id: null, param: ALL_ACCOUNTS })
  })

  it('a page opened without the parameter takes the remembered choice, "all" included', () => {
    expect(resolveSelection([4, 7, 9], null, () => '9')).toEqual({ id: 9, param: '9' })
    expect(resolveSelection([4, 7, 9], null, () => ALL_ACCOUNTS)).toEqual({ id: null, param: ALL_ACCOUNTS })
  })

  it('ignores ids that no longer exist, in the address and in the memory', () => {
    expect(resolveSelection([4, 7], '9', () => '7')).toEqual({ id: 7, param: '7' })
    expect(resolveSelection([4, 7], '9', () => '8')).toEqual({ id: 4, param: '4' })
    expect(resolveSelection([4, 7], '-3', none)).toEqual({ id: 4, param: '4' })
  })

  it('with one account there is nothing to choose, with none there is no selection', () => {
    expect(resolveSelection([5], ALL_ACCOUNTS, none)).toEqual({ id: 5, param: '5' })
    expect(resolveSelection([], '3', none)).toEqual({ id: null, param: null })
  })
})

describe('memory of the last choice', () => {
  beforeEach(() => resetRememberedMemory())

  it('keeps the choice per user (in memory when the browser storage is not there)', () => {
    expect(readRemembered(1)).toBeNull()
    remember(1, '7')
    remember(2, ALL_ACCOUNTS)
    expect(readRemembered(1)).toBe('7')
    expect(readRemembered(2)).toBe(ALL_ACCOUNTS)
    remember(1, ALL_ACCOUNTS)
    expect(readRemembered(1)).toBe(ALL_ACCOUNTS)
  })
})
