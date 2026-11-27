import { useEffect, useState, type ReactNode } from 'react'
import { INITIAL_THEME, ThemeContext, applyTheme, storeTheme, type Theme } from './themeState'

export function ThemeProvider({ children }: { children: ReactNode }) {
  const [theme, setThemeState] = useState<Theme>(INITIAL_THEME)

  useEffect(() => { applyTheme(theme) }, [theme])

  const setTheme = (t: Theme) => {
    setThemeState(t)
    storeTheme(t)
  }

  return <ThemeContext.Provider value={{ theme, setTheme }}>{children}</ThemeContext.Provider>
}
