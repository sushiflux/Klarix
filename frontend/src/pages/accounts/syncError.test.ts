import { describe, expect, it } from 'vitest'
import { syncFailure } from './syncError'

describe('syncFailure', () => {
  it('keeps the stored code of a failed sync, e.g. a refused FinTS address', () => {
    const e = syncFailure('Die FinTS-Adresse (x) ist nicht zulässig.', undefined, 'bank.url_not_allowed')
    expect(e.code).toBe('bank.url_not_allowed')
    expect(e.message).toBe('Die FinTS-Adresse (x) ist nicht zulässig.')
  })

  it('falls back to bank.sync_failed for failures stored without a code', () => {
    expect(syncFailure('Alt', undefined, null).code).toBe('bank.sync_failed')
    expect(syncFailure('Alt').code).toBe('bank.sync_failed')
  })
})
