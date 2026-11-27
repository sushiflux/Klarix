import { useCallback, useState } from 'react'
import type { FieldState } from './useFieldValidation'
import { isAsyncRule, validate, type Rule } from '../lib/rules'

/**
 * Form-level validity on top of the field rules. Fields report their async state back through `field(name).onValidity`.
 *
 *   const form = useFormValidation({ username: usernameRules(r), repeat: [sameAs(() => password)] }, { username, repeat })
 *   <Field {...form.field('username')} label=... value=... onChange=... />
 *   onSubmit: if (!form.attempt()) return   // never send a form that shows red
 */
export function useFormValidation<K extends string>(ruleMap: Record<K, readonly Rule[]>, values: Record<K, string>) {
  const [submitted, setSubmitted] = useState(false)
  const [reported, setReported] = useState<Partial<Record<K, FieldState>>>({})

  const names = Object.keys(ruleMap) as K[]
  const errors = {} as Record<K, string | null>
  let valid = true
  let firstProblem: K | null = null
  for (const name of names) {
    const v = validate(values[name] ?? '', ruleMap[name])
    errors[name] = v.error
    const asyncRules = ruleMap[name].some(isAsyncRule)
    const state = reported[name]
    const asyncBlocks = asyncRules && (state === 'pending' || state === 'invalid')
    if (v.error !== null || v.incomplete || asyncBlocks) {
      valid = false
      firstProblem ??= name
    }
  }

  const report = useCallback((name: K, state: FieldState) => {
    setReported((prev) => (prev[name] === state ? prev : { ...prev, [name]: state }))
  }, [])

  const field = (name: K) => ({
    name,
    rules: ruleMap[name],
    submitted,
    onValidity: (state: FieldState) => report(name, state),
  })

  /** Marks every problem in every field. Returns true when the form may be sent; otherwise focuses the first problem. */
  const attempt = (): boolean => {
    setSubmitted(true)
    if (valid) return true
    if (firstProblem) {
      const el = document.querySelector<HTMLElement>(`[data-field-name="${firstProblem}"] .cl-field-control`)
      el?.focus()
    }
    return false
  }

  const reset = () => setSubmitted(false)

  return { valid, submitted, errors, field, attempt, reset }
}
