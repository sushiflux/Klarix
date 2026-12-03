import i18n from 'i18next'
import { initReactI18next } from 'react-i18next'
import { STORAGE_KEYS } from '../storage/keys'

export type Language = 'de' | 'en'
export const LANGUAGES: Language[] = ['de', 'en']
export const LANGUAGE_KEY = STORAGE_KEYS.lang
// Every namespace of the app, typed (common is the default). One catalogue per language lives in locales/<lang>/<name>.json. A file
// that is not listed here is still found by the glob below and registered (letters only in the file name), so the list can never
// hide a catalogue; it is the typed place to name them.
export const KNOWN_NAMESPACES = [
  'common', 'errors', 'status', 'dialogs', 'forms', 'frame', 'shared', 'helper', 'account', 'accounts', 'bank', 'admin',
  'anomalies', 'budget', 'categories', 'countdown', 'dashboard', 'debts', 'desktop', 'goals', 'transactions',
] as const
export type Namespace = (typeof KNOWN_NAMESPACES)[number]
const CORE_NAMESPACES: readonly string[] = KNOWN_NAMESPACES

// All catalogues are bundled (small); the glob tolerates a namespace file that does not exist yet.
const modules = import.meta.glob('./locales/*/*.json', { eager: true, import: 'default' }) as Record<string, Record<string, unknown>>

const resources: Record<string, Record<string, Record<string, unknown>>> = { de: {}, en: {} }
for (const [path, content] of Object.entries(modules)) {
  const m = /\.\/locales\/([a-z]+)\/([A-Za-z]+)\.json$/.exec(path)
  if (m && (m[1] === 'de' || m[1] === 'en')) resources[m[1]][m[2]] = content
}

/** Every namespace that has a catalogue in at least one language, plus the core ones. */
export const NAMESPACES: string[] = [...new Set([...CORE_NAMESPACES, ...Object.keys(resources.de), ...Object.keys(resources.en)])]

function readStored(): Language | null {
  try {
    const v = localStorage.getItem(LANGUAGE_KEY)
    return v === 'de' || v === 'en' ? v : null
  } catch {
    return null
  }
}

/** First start: the system language decides (de* gives German, everything else English). */
export function detectLanguage(): Language {
  const stored = readStored()
  if (stored) return stored
  const candidates = typeof navigator === 'undefined' ? [] : (navigator.languages?.length ? navigator.languages : [navigator.language])
  const first = (candidates[0] ?? '').toLowerCase()
  const lang: Language = first === 'de' || first.startsWith('de-') ? 'de' : 'en'
  try { localStorage.setItem(LANGUAGE_KEY, lang) } catch { /* storage refused: in-memory only */ }
  return lang
}

const initial = detectLanguage()

void i18n.use(initReactI18next).init({
  resources,
  lng: initial,
  fallbackLng: 'en',
  supportedLngs: LANGUAGES,
  ns: NAMESPACES,
  defaultNS: 'common',
  interpolation: { escapeValue: false },
  returnNull: false,
  // Empty catalogue strings are deliberate (e.g. the English credit line has nothing after the heart); do not show the key instead.
  returnEmptyString: true,
})

if (typeof document !== 'undefined') document.documentElement.lang = initial

i18n.on('languageChanged', (lng) => {
  if (typeof document !== 'undefined') document.documentElement.lang = lng
})

export function setLanguage(lang: Language) {
  try { localStorage.setItem(LANGUAGE_KEY, lang) } catch { /* ignore */ }
  void i18n.changeLanguage(lang)
}

export function currentLanguage(): Language {
  return i18n.language === 'de' ? 'de' : 'en'
}

export default i18n
