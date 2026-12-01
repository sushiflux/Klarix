import i18n from '../i18n'
import type { AuthRules } from '../api/rules'

// Validation rules for the shared <Field>. Pure functions, no React. Messages are produced at call time, so they follow the UI language.
// The client is never stricter than the server: rules from GET /api/auth/rules are used as they are.

/** What a rule says about a value: nothing wrong, a problem to show now, or "unfinished" (not red, but not sendable; the text is shown after a submit attempt). */
export type RuleResult = null | string | { incomplete: string }

export interface SyncRule {
  id: string
  check: (value: string) => RuleResult
  /** Longest messages this rule can produce, used to reserve room for them. */
  reserve?: () => string[]
}

export interface AsyncRule {
  id: string
  async: true
  debounceMs: number
  check: (value: string, signal: AbortSignal) => Promise<string | null>
  reserve?: () => string[]
}

export type Rule = SyncRule | AsyncRule

export const isAsyncRule = (r: Rule): r is AsyncRule => 'async' in r && r.async === true

const t = (key: string, opts?: Record<string, unknown>) => i18n.t(key, { ns: 'forms', ...opts }) as string
const len = (v: string) => Array.from(v).length

export const required = (): SyncRule => ({
  id: 'required',
  check: (v) => (v.trim() === '' ? t('required') : null),
  reserve: () => [t('required')],
})

export const minLength = (min: number): SyncRule => ({
  id: 'minLength',
  check: (v) => (v !== '' && len(v) < min ? t('minLength', { count: len(v), min }) : null),
  reserve: () => [t('minLength', { count: 99, min: 99 })],
})

export const maxLength = (max: number): SyncRule => ({
  id: 'maxLength',
  check: (v) => (len(v) > max ? t('maxLength', { count: len(v), max }) : null),
  reserve: () => [t('maxLength', { count: 9999, max: 9999 })],
})

export const pattern = (re: RegExp, message: string, id = 'pattern'): SyncRule => ({
  id,
  check: (v) => (v !== '' && !re.test(v) ? message : null),
  reserve: () => [message],
})

/** A syntax check that does not fire while the address can still become valid by typing more. */
export const email = (): SyncRule => ({
  id: 'email',
  check: (v) => {
    if (v === '') return null
    if (/\s/.test(v) || (v.match(/@/g) ?? []).length > 1) return t('email')
    return /^[^@\s]+@[^@\s]+\.[^@\s]{2,}$/.test(v) ? null : { incomplete: t('email') }
  },
  reserve: () => [t('email')],
})

/**
 * Repeat field: red as soon as the repeat can no longer become the original (it is not the start of it),
 * calm while it is still a prefix. Changing the original re-checks the repeat because the form re-renders.
 */
export const sameAs = (getOther: () => string, label?: string): SyncRule => ({
  id: 'sameAs',
  check: (v) => {
    const other = getOther()
    if (v === other) return null
    if (v === '') return other === '' ? null : { incomplete: t('sameAsEmpty') }
    if (other.startsWith(v)) return { incomplete: t('sameAsPrefix') }
    return label ? t('sameAsLabel', { label }) : t('sameAs')
  },
  reserve: () => [t('sameAsLabel', { label: 'XXXXXXXXXXXX' })],
})

/** One-time code: a wrong character is red, an unfinished one is not (and is never sent). Spaces are ignored. */
export const oneTimeCode = (length = 6): SyncRule => ({
  id: 'oneTimeCode',
  check: (v) => {
    const digits = v.replace(/\s/g, '')
    if (digits === '') return null
    if (/\D/.test(digits)) return t('codeDigits')
    if (digits.length > length) return t('codeTooLong', { length })
    return digits.length < length ? { incomplete: t('codeLength', { length }) } : null
  },
  reserve: () => [t('codeTooLong', { length: 6 })],
})

export const asyncRule = (def: { id: string; debounceMs?: number; check: AsyncRule['check']; reserve?: () => string[] }): AsyncRule => ({
  id: def.id,
  async: true,
  debounceMs: def.debounceMs ?? 400,
  check: def.check,
  reserve: def.reserve,
})

// ── Rules from the server (GET /api/auth/rules) ─────────────────────────────

export function passwordRules(r?: AuthRules): SyncRule[] {
  const rules: SyncRule[] = [required()]
  if (!r) return rules
  const p = r.password
  rules.push(minLength(p.minLength), maxLength(p.maxLength))
  if (p.requireUppercase) rules.push(pattern(/\p{Lu}/u, t('passwordUppercase'), 'passwordUppercase'))
  if (p.requireNumber) rules.push(pattern(/\d/, t('passwordNumber'), 'passwordNumber'))
  return rules
}

/**
 * The user name the way the server stores and checks it: trimmed, then Unicode NFKC (decomposed umlauts become one character, fullwidth
 * and circled letters become plain ones). Length and character rules apply to this form, never to the raw typed text.
 */
export const canonicalUsername = (v: string): string => v.trim().normalize('NFKC')

/** A rule that looks at the canonical form of the value instead of the typed text. */
const onCanonical = (rule: SyncRule): SyncRule => ({ ...rule, check: (v) => rule.check(canonicalUsername(v)) })

/**
 * Longest answer the server gives at a user name field besides the rules above (400 user.username_mixed_scripts). The server answers in
 * the UI language (Accept-Language), so the German and the English text are both reserved: nothing moves in either.
 */
export const USERNAME_SERVER_RESERVE = [
  'Benutzername darf nicht Buchstaben aus verschiedenen Schriften mischen (z. B. lateinische und kyrillische oder griechische Buchstaben), weil sie sich zum Verwechseln ähnlich sehen können.',
  'The user name must not mix letters from different scripts (e.g. Latin and Cyrillic or Greek letters), because they can look confusingly alike.',
]

// The character rule comes from the server (`u.pattern`): letters, digits and . _ @ -, without the four invisible Hangul filler letters
// (U+115F, U+1160, U+3164, U+FFA0). The look-alike checks beyond that (mixed scripts, foreign digits, phonetic Latin letters) and the
// case folding of the uniqueness key stay on the server on purpose: the client is never stricter than the server, so it only shows what the
// shared pattern says and leaves the rest to the server's answer (400 user.username_mixed_scripts, 409 user.username_taken).
export function usernameRules(r?: AuthRules): SyncRule[] {
  const rules: SyncRule[] = [required()]
  if (!r) return rules
  const u = r.username
  rules.push(onCanonical(minLength(u.minLength)), onCanonical(maxLength(u.maxLength)))
  try {
    rules.push(onCanonical(pattern(new RegExp(u.pattern, u.patternFlags ?? 'u'), u.patternMessage ?? t('usernamePattern'), 'usernamePattern')))
  } catch {
    // A pattern this browser cannot compile is left to the server, which checks everything again.
  }
  return rules
}

export function displayNameRules(r?: AuthRules): SyncRule[] {
  return r ? [maxLength(r.displayName.maxLength)] : []
}

// ── Evaluation ──────────────────────────────────────────────────────────────

export interface Validation {
  /** The message to show now (a rule is violated), or null. */
  error: string | null
  /** Id of the rule that produced `error`. */
  ruleId: string | null
  /** True when nothing is violated but the value is unfinished (blocks sending, not shown in red). */
  incomplete: boolean
  /** Text for an unfinished value, shown after a submit attempt. */
  incompleteMessage: string | null
}

/** Runs the synchronous rules in order. An error beats an unfinished state; async rules are handled by the hook. */
export function validate(value: string, rules: readonly Rule[]): Validation {
  let incompleteMessage: string | null = null
  for (const rule of rules) {
    if (isAsyncRule(rule)) continue
    const result = rule.check(value)
    if (typeof result === 'string') return { error: result, ruleId: rule.id, incomplete: false, incompleteMessage: null }
    if (result && incompleteMessage === null) incompleteMessage = result.incomplete
  }
  return { error: null, ruleId: null, incomplete: incompleteMessage !== null, incompleteMessage }
}

/** Longest candidate messages of a rule set, for the reserved message room. */
export function reserveFor(rules: readonly Rule[]): string[] {
  return rules.flatMap((r) => r.reserve?.() ?? [])
}
