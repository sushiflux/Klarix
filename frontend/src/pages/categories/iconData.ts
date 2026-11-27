import {
  FaCcPaypal, FaCcVisa, FaCcMastercard, FaCcAmex, FaCcApplePay,
  FaCcStripe, FaCcDiscover, FaCcDinersClub, FaCcJcb,
} from 'react-icons/fa'
import { SiKlarna, SiSepa, SiGooglepay } from 'react-icons/si'

// Same palette as PRESET_COLORS in Accounts and BankConnectionSetup, so new entries match the rest of the app.
// It is only used as the starting value of a NEW form (useState initializer), never for a saved colour.
const COLOR_PALETTE = ['#6366f1', '#16a34a', '#d97706', '#dc2626', '#2563eb', '#0d9488', '#db2777', '#7c3aed']
export function randomPresetColor(): string {
  return COLOR_PALETTE[Math.floor(Math.random() * COLOR_PALETTE.length)]
}

export type IconComp = React.ComponentType<{ size?: number; color?: string }>

// Brand logos always stay as they are, whatever icon pack is chosen: a Visa logo stays a Visa logo.
export const FA_MAP: Record<string, IconComp> = {
  FaCcPaypal, FaCcVisa, FaCcMastercard, FaCcAmex, FaCcApplePay,
  FaCcStripe, FaCcDiscover, FaCcDinersClub, FaCcJcb,
  SiKlarna, SiSepa, SiGooglepay,
}

export const PM_MI_ICONS = [
  'credit_card', 'account_balance', 'account_balance_wallet',
  'payments', 'local_atm', 'contactless', 'savings',
  'smartphone', 'qr_code_2', 'currency_exchange', 'receipt_long',
  'euro', 'attach_money',
]

export const PM_FA_ICONS = [
  'FaCcPaypal', 'FaCcVisa', 'FaCcMastercard', 'FaCcAmex',
  'FaCcApplePay', 'FaCcStripe', 'FaCcDiscover', 'FaCcDinersClub',
  'FaCcJcb', 'SiKlarna', 'SiSepa', 'SiGooglepay',
]

export const LENDER_ICONS = [
  'account_balance', 'account_balance_wallet', 'savings', 'home',
  'business', 'apartment', 'local_atm', 'credit_card',
  'currency_exchange', 'euro', 'attach_money', 'real_estate_agent',
  'corporate_fare', 'store', 'work', 'domain',
]

export function getInitials(name: string): string {
  const words = name.trim().split(/\s+/).filter(Boolean)
  if (words.length >= 2) return words.slice(0, 2).map(w => w[0].toUpperCase()).join('')
  return name.slice(0, 3).toUpperCase()
}
