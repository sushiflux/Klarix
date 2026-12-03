// Forms that show stored values (profile, app settings) are filled by a request. Until it has answered they show empty placeholders:
// the user must not type into them (the loaded values would overwrite the input) and must not save them (the empty placeholders
// would be sent as e-mail, display name or settings). The fields stay in place, only disabled, so nothing moves when the values arrive.

/** Fields and save button are active only once the stored values are in the form. */
export function formEditable(loaded: boolean): boolean {
  return loaded
}

/** The save button is active when the values are loaded and no save is running. */
export function saveEnabled(loaded: boolean, saving: boolean): boolean {
  return loaded && !saving
}

/** Loaded values replace only the fields the user has not changed since the form was created (defence in depth for a reload). */
export function mergeLoaded<T extends object>(current: T, placeholder: T, loaded: T): T {
  const next = { ...current }
  for (const key of Object.keys(loaded) as (keyof T)[]) {
    if (current[key] === placeholder[key]) next[key] = loaded[key]
  }
  return next
}
