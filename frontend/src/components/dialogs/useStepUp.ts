import { useMemo } from 'react'
import { extractApiError, isApiCode, type ApiError } from '../../api/errors'
import { clearStepUp, getStepUpToken } from '../../api/stepUp'
import { useEnsureStepUp } from './useConfirm'

export const STEP_UP_CANCELLED = 'step_up.cancelled'

/** True when the user closed the step-up dialog without confirming (nothing to report, just stop). */
export const isStepUpCancelled = (err: unknown) => isApiCode(err, STEP_UP_CANCELLED)

/**
 * const { run } = useStepUp()
 * await run(() => api.put(...))   // asks for password (and the 2FA code) first when there is no valid token
 *
 * Rejects with { code: 'step_up.cancelled' } when the user aborts (use isStepUpCancelled). When the server still answers
 * auth.step_up_required (token lost, e.g. server restart), the dialog opens once more and the call is repeated once.
 */
export function useStepUp() {
  const ensure = useEnsureStepUp()
  const run = useMemo(() => createStepUpRun(ensure), [ensure])
  return { run }
}

/** The logic of `run` without React: `ensure` opens the dialog and resolves with whether the user confirmed. */
export function createStepUpRun(ensure: () => Promise<boolean>) {
  return async <T,>(fn: () => Promise<T>): Promise<T> => {
    const cancelled = (): ApiError => ({ code: STEP_UP_CANCELLED, message: 'Step-up cancelled.' })
    if (!getStepUpToken() && !(await ensure())) throw cancelled()
    try {
      return await fn()
    } catch (e) {
      if (extractApiError(e).code !== 'auth.step_up_required') throw e
      clearStepUp()
      if (!(await ensure())) throw cancelled()
      return fn()
    }
  }
}
