import { useCallback } from 'react'
import { useTranslation } from 'react-i18next'
import { setLanguage as apply, type Language } from '../i18n'

/** Active UI language (de | en) and a setter that stores the user's choice (it wins over the system language from then on). */
export function useLanguage() {
  const { i18n } = useTranslation()
  const language: Language = i18n.language === 'de' ? 'de' : 'en'
  const setLanguage = useCallback((lang: Language) => apply(lang), [])
  return { language, setLanguage }
}
