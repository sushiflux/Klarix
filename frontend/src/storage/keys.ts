// Importing this module first moves the keys of the old prefix to the new one (migrateLegacyKeys), so no reader can see an empty
// new key while an old value exists, whatever order the bundler runs the chunks in.
import { KEY_PREFIX, LegacyKeyPrefix } from './prefix'
import './migrateLegacyKeys'

// Every browser-storage key of the app in one place. All keys carry the product prefix "klarix_"; the old prefix (LegacyKeyPrefix) is only
// known to migrateLegacyKeys.ts, which moves existing values over once. Never write a storage key as a literal elsewhere.

export { KEY_PREFIX, LegacyKeyPrefix }

export const STORAGE_KEYS = {
  token: `${KEY_PREFIX}token`,
  user: `${KEY_PREFIX}user`,
  lang: `${KEY_PREFIX}lang`,
  theme: `${KEY_PREFIX}theme`,
  design: `${KEY_PREFIX}design`,
  textSize: `${KEY_PREFIX}text_size`,
  iconPack: `${KEY_PREFIX}icon_pack`,
  devMockActive: `${KEY_PREFIX}dev_mock_active`,
  animDashboard: `${KEY_PREFIX}anim_dashboard`,
  calPinned: `${KEY_PREFIX}cal_pinned`,
  balanceAccounts: `${KEY_PREFIX}balance_accounts`,
  /** JSON map user id -> last chosen account ("all" or an account id), see hooks/accountSelection.ts */
  accountSelection: `${KEY_PREFIX}account_selection`,
  txSelection: `${KEY_PREFIX}tx_selection`,
  bankSetupDraft: `${KEY_PREFIX}bank_setup_draft`,
  helperSeen: `${KEY_PREFIX}helper_seen`,
  sidebarCollapsed: `${KEY_PREFIX}sidebar_collapsed`,
  /** Id of the last update run whose result the administrator already saw (a successful check clears the notice), see components/update/useUpdateState.ts */
  updateAckRun: `${KEY_PREFIX}update_ack_run`,
  /** JSON map user id -> last known shape of the security tab (two-factor on/off, any passkey), see pages/settings/securityShape.ts */
  securityShape: `${KEY_PREFIX}security_shape`,
  /** sessionStorage: one-off notice shown on the login page after a forced sign-out */
  sessionNotice: `${KEY_PREFIX}session_notice`,
  /** sessionStorage: page to return to after signing in again */
  returnTo: `${KEY_PREFIX}return_to`,
  /** Prefix; the dismissed announcement text is appended */
  announcementDismissed: `${KEY_PREFIX}announcement_dismissed:`,
} as const

/** Browser events (window level), same prefix with a colon. */
export const EVENT_PREFIX = 'klarix:'
