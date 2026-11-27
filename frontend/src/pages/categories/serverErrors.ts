import { extractApiError } from '../../api/errors'

/**
 * Splits a failed save into answers that belong to a field of the form (400 validation_failed, `fields` keyed by camelCase property)
 * and everything else, which the form shows as an ErrorNotice. A field answer for a field the form does not have is kept as "rest",
 * so no server message is ever swallowed.
 */
export function splitServerError(err: unknown, known: readonly string[]): { fields: Record<string, string>; rest: unknown } {
  const e = extractApiError(err)
  if (e.code !== 'validation_failed' || !e.fields) return { fields: {}, rest: err }
  const fields: Record<string, string> = {}
  let unmapped = false
  for (const [key, message] of Object.entries(e.fields)) {
    if (known.includes(key)) fields[key] = message
    else unmapped = true
  }
  return { fields, rest: unmapped || Object.keys(fields).length === 0 ? err : null }
}
