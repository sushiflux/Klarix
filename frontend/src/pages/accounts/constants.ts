import type { AccountType } from '../../api/accounts'

// Palette the user can pick an account colour from. These are data values stored with the account (they identify it on cards and
// in charts), not theme colours, so they stay the same in the light and the dark theme.
export const PRESET_COLORS = ['#6366f1', '#16a34a', '#d97706', '#dc2626', '#2563eb', '#0d9488', '#db2777', '#7c3aed']

export const ACCOUNT_TYPES: AccountType[] = ['Girokonto', 'Tagesgeld', 'Depot']
