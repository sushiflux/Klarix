import api from './client'

/** GET /api/auth/rules: the single source of the client-side limits (backend-api.md section 4). */
export interface AuthRules {
  password: { minLength: number; maxLength: number; requireUppercase: boolean; requireNumber: boolean }
  username: { minLength: number; maxLength: number; pattern: string; patternFlags?: string; patternMessage?: string }
  displayName: { maxLength: number }
  email: { maxLength: number }
  name: { maxLength: number }
  text: { maxLength: number }
  maxIdsPerRequest: number
}

let cached: Promise<AuthRules> | null = null

/** Fetched once per page load; a failed request is not cached. */
export function fetchAuthRules(): Promise<AuthRules> {
  cached ??= api
    .get<AuthRules>('/auth/rules')
    .then((r) => r.data)
    .catch((e: unknown) => {
      cached = null
      throw e
    })
  return cached
}
