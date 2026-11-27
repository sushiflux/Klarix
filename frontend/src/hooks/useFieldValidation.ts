import { useEffect, useMemo, useRef, useState } from 'react'
import { isAsyncRule, validate, type Rule } from '../lib/rules'

export type FieldState = 'idle' | 'valid' | 'invalid' | 'incomplete' | 'pending'

export interface FieldValidation {
  /** Message to show now: a violated rule, an async answer, or (after a submit attempt) the text of an unfinished value. */
  message: string | null
  /** True when the field is shown red. */
  invalid: boolean
  /** Everything satisfied, nothing unfinished, no async check running or failed. */
  valid: boolean
  pending: boolean
  state: FieldState
}

interface Options {
  /** The user typed in this field (or emptied it). Enables "required" and unfinished texts to show. */
  dirty: boolean
  /** A submit attempt happened: every problem is shown, also in untouched fields. */
  submitted: boolean
}

/** Live validation of one value: sync rules on every render (so every keystroke), async rules debounced and aborted when the value changes. */
export function useFieldValidation(value: string, rules: readonly Rule[], { dirty, submitted }: Options): FieldValidation {
  const sync = useMemo(() => validate(value, rules), [value, rules])
  const asyncRules = useMemo(() => rules.filter(isAsyncRule), [rules])
  // Callers build their rule arrays on every render, so the effect below depends on the rule ids, not on the array identity.
  const asyncKey = asyncRules.map((r) => r.id).join('|')
  const asyncRef = useRef(asyncRules)
  useEffect(() => {
    asyncRef.current = asyncRules
  })
  const runAsync = sync.error === null && !sync.incomplete && value !== '' && asyncRules.length > 0

  // Async result is keyed by the value it was computed for; a result for an older value is ignored.
  const [asyncResult, setAsyncResult] = useState<{ value: string; error: string | null } | null>(null)

  useEffect(() => {
    if (!runAsync) return
    const controller = new AbortController()
    const list = asyncRef.current
    const delay = Math.max(...list.map((r) => r.debounceMs))
    const timer = setTimeout(async () => {
      try {
        for (const rule of list) {
          const error = await rule.check(value, controller.signal)
          if (controller.signal.aborted) return
          if (error) {
            setAsyncResult({ value, error })
            return
          }
        }
        setAsyncResult({ value, error: null })
      } catch {
        // A failed check is not a verdict on the value: the server checks again on submit.
        if (!controller.signal.aborted) setAsyncResult({ value, error: null })
      }
    }, delay)
    return () => {
      clearTimeout(timer)
      controller.abort()
    }
  }, [runAsync, value, asyncKey])

  const asyncCurrent = runAsync && asyncResult?.value === value ? asyncResult : null
  const pending = runAsync && asyncCurrent === null
  const asyncError = asyncCurrent?.error ?? null

  // "required" stays calm until the user typed or tried to submit.
  const hideRequired = sync.ruleId === 'required' && !dirty && !submitted
  const error = hideRequired ? null : (sync.error ?? asyncError)
  const incompleteShown = sync.incomplete && submitted ? sync.incompleteMessage : null

  const message = error ?? incompleteShown
  const invalid = error !== null || incompleteShown !== null
  const valid = sync.error === null && !sync.incomplete && asyncError === null && !pending
  const state: FieldState = invalid ? 'invalid' : pending ? 'pending' : sync.incomplete ? 'incomplete' : valid && value !== '' ? 'valid' : 'idle'

  return { message, invalid, valid, pending, state }
}
