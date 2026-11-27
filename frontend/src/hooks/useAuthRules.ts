import { useEffect, useState } from 'react'
import { fetchAuthRules, type AuthRules } from '../api/rules'

/** Limits from GET /api/auth/rules; undefined until loaded (or when the request failed: the server then checks alone). */
export function useAuthRules(): AuthRules | undefined {
  const [rules, setRules] = useState<AuthRules>()
  useEffect(() => {
    let alive = true
    fetchAuthRules()
      .then((r) => alive && setRules(r))
      .catch(() => {
        /* the rules are an aid, not a gate: without them only the required rule applies and the server decides */
      })
    return () => {
      alive = false
    }
  }, [])
  return rules
}
