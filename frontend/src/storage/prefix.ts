// The two key prefixes, in their own tiny module so keys.ts and migrateLegacyKeys.ts can both use them without importing each other.
export const KEY_PREFIX = 'klarix_'
/** Prefix of the keys written before the rename to Klarix (read by the one-time migration only). */
export const LegacyKeyPrefix = 'fluxo_'
