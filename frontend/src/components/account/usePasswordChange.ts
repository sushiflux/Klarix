import { useState } from 'react'
import { useFormValidation } from '../../hooks/useFormValidation'
import { useAuthRules } from '../../hooks/useAuthRules'
import { passwordRules, required, sameAs } from '../../lib/rules'
import { extractApiError } from '../../api/errors'
import { changePassword } from '../../api/profile'

/**
 * State and behaviour of the one own-password change (current password once, new one twice), shared by the forced change after sign-in
 * (`PasswordChangeForm`) and the settings page. Rules come from GET /api/auth/rules, checked on every keystroke; the server checks
 * everything again and answers with specific errors that land at the matching field and vanish when that field is edited.
 * The own password change returns a new access token that `changePassword` already stores.
 */
export function usePasswordChange(onDone?: () => void) {
  const authRules = useAuthRules()
  const [current, setCurrent] = useState('')
  const [next, setNext] = useState('')
  const [repeat, setRepeat] = useState('')
  const [busy, setBusy] = useState(false)
  const [done, setDone] = useState(false)
  const [serverFields, setServerFields] = useState<{ current?: string; next?: string }>({})
  const [error, setError] = useState<unknown>(null)

  const form = useFormValidation(
    { current: [required()], next: passwordRules(authRules), repeat: [required(), sameAs(() => next)] },
    { current, next, repeat },
  )

  const edit = (setter: (v: string) => void) => (v: string) => { setter(v); setDone(false); setError(null) }

  const submit = async (e: React.FormEvent) => {
    e.preventDefault()
    if (busy || !form.attempt()) return
    setBusy(true); setError(null); setDone(false); setServerFields({})
    try {
      await changePassword({ currentPassword: current, newPassword: next })
      setCurrent(''); setNext(''); setRepeat(''); form.reset()
      setDone(true)
      onDone?.()
    } catch (err) {
      const apiError = extractApiError(err)
      if (apiError.code === 'password.current_wrong') setServerFields({ current: apiError.message })
      else if (apiError.code === 'password.policy') setServerFields({ next: apiError.message })
      else if (apiError.code === 'validation_failed' && apiError.fields) {
        setServerFields({ current: apiError.fields.currentPassword, next: apiError.fields.newPassword })
        if (!apiError.fields.currentPassword && !apiError.fields.newPassword) setError(err)
      } else setError(err)
    } finally {
      setBusy(false)
    }
  }

  return {
    form, serverFields, busy, done, error, submit,
    values: { current, next, repeat },
    setters: { current: edit(setCurrent), next: edit(setNext), repeat: edit(setRepeat) },
  }
}
