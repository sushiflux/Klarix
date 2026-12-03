// Which cards of the app administration wait for the stored settings. Only the cards that edit the shared settings object are locked until
// GET /app-settings has answered (typing would be overwritten, saving would send placeholders). The self-contained cards use their own
// endpoints and must keep working while the settings load, and after a failed load.

export type SettingsCard = 'general' | 'security' | 'maintenance' | 'updates' | 'database' | 'cache' | 'program'

/** Cards bound to the form of the settings page. */
export const FORM_CARDS: readonly SettingsCard[] = ['general', 'security', 'maintenance']

/** Cards with their own actions (backup, folders, autostart, update check, cache): never locked by the settings load. */
export const SELF_CONTAINED_CARDS: readonly SettingsCard[] = ['updates', 'database', 'cache', 'program']

export const lockedWhileLoading = (card: SettingsCard, loaded: boolean): boolean => !loaded && FORM_CARDS.includes(card)
