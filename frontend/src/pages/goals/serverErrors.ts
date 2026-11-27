import { extractApiError } from '../../api/errors'

/**
 * Splits a failed save into answers for known form fields (400 validation_failed, camelCase property names) and everything else.
 * `rest` is the original error when something is left that no field can show (shown as a full notice), otherwise null.
 */
export function splitServerError(err: unknown, knownFields: readonly string[]): { fields: Record<string, string>; rest: unknown } {
  const e = extractApiError(err)
  if (e.code !== 'validation_failed' || !e.fields) return { fields: {}, rest: err }
  const fields: Record<string, string> = {}
  let leftover = false
  for (const [key, message] of Object.entries(e.fields)) {
    if (knownFields.includes(key)) fields[key] = message
    else leftover = true
  }
  return { fields, rest: leftover || Object.keys(fields).length === 0 ? err : null }
}
