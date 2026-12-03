import { AxiosError, AxiosHeaders, type InternalAxiosRequestConfig } from 'axios'
import { beforeEach, describe, expect, it, vi } from 'vitest'

// The step-up cache lives in api/stepUp.ts; here it is replaced by a plain variable so no request is needed
let token: string | null = null
vi.mock('../../api/stepUp', () => ({ getStepUpToken: () => token, clearStepUp: () => { token = null } }))

import { createStepUpRun, isStepUpCancelled } from './useStepUp'
import { isRunningWorkRefusal } from '../update/desktopRestart'
import { extractApiError } from '../../api/errors'

const config = { method: 'post', url: '/updates/desktop/restart', headers: new AxiosHeaders() } as InternalAxiosRequestConfig
const httpError = (status: number, code: string, message = 'x') =>
  new AxiosError('Request failed', 'ERR_BAD_REQUEST', config, {}, { status, statusText: '', headers: {}, config, data: { code, message } })

beforeEach(() => { token = null })

describe('step-up around the restart and install-on-exit actions of the program', () => {
  it('asks for the password first when there is no token, then sends once', async () => {
    const ensure = vi.fn(async () => { token = 't1'; return true })
    const send = vi.fn(async () => 'ok')
    expect(await createStepUpRun(ensure)(send)).toBe('ok')
    expect(ensure).toHaveBeenCalledTimes(1)
    expect(send).toHaveBeenCalledTimes(1)
  })

  it('403 auth.step_up_required: opens the dialog and repeats the request exactly once', async () => {
    token = 'stale'
    const ensure = vi.fn(async () => { token = 'fresh'; return true })
    const send = vi.fn()
      .mockRejectedValueOnce(httpError(403, 'auth.step_up_required'))
      .mockResolvedValueOnce('ok')
    expect(await createStepUpRun(ensure)(send)).toBe('ok')
    expect(ensure).toHaveBeenCalledTimes(1)
    expect(send).toHaveBeenCalledTimes(2)
  })

  it('a second 403 step_up_required after the repeat is passed on, no third try', async () => {
    token = 'stale'
    const ensure = vi.fn(async () => true)
    const send = vi.fn().mockRejectedValue(httpError(403, 'auth.step_up_required'))
    await expect(createStepUpRun(ensure)(send)).rejects.toMatchObject({ response: { status: 403 } })
    expect(send).toHaveBeenCalledTimes(2)
  })

  it('cancel: nothing is sent and the rejection is the cancel code', async () => {
    const ensure = vi.fn(async () => false)
    const send = vi.fn(async () => 'ok')
    const err = await createStepUpRun(ensure)(send).catch((e) => e)
    expect(isStepUpCancelled(err)).toBe(true)
    expect(send).not.toHaveBeenCalled()
  })

  it('cancel at the repeat after step_up_required: the request is not sent again', async () => {
    token = 'stale'
    const ensure = vi.fn(async () => false)
    const send = vi.fn().mockRejectedValue(httpError(403, 'auth.step_up_required'))
    const err = await createStepUpRun(ensure)(send).catch((e) => e)
    expect(isStepUpCancelled(err)).toBe(true)
    expect(send).toHaveBeenCalledTimes(1)
  })

  it('409 running_work: the confirmed retry uses the cached token, no second password prompt', async () => {
    const ensure = vi.fn(async () => { token = 't1'; return true })
    const run = createStepUpRun(ensure)
    const first = vi.fn().mockRejectedValue(httpError(409, 'update.desktop.running_work', '2 Bankabfragen laufen.'))
    const refused = await run(first).catch((e) => e)
    expect(isRunningWorkRefusal(extractApiError(refused), false)).toBe(true)
    expect(ensure).toHaveBeenCalledTimes(1)

    const confirmed = vi.fn(async () => 'started')
    expect(await run(confirmed)).toBe('started')
    expect(ensure).toHaveBeenCalledTimes(1)
    expect(confirmed).toHaveBeenCalledTimes(1)
  })
})
