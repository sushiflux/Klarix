import logoColor from '../../assets/brand/logo.svg'
import logoWhite from '../../assets/brand/logo-white.svg'
import logoBlack from '../../assets/brand/logo-black.svg'
import wordmarkColor from '../../assets/brand/wordmark.svg'
import wordmarkWhite from '../../assets/brand/wordmark-white.svg'
import { useTheme } from '../../context/ThemeContext'
import { APP_NAME } from '../../constants'

// Assets are copies of branding/ (the single source). 'auto' follows the theme: black mark on light, white mark on dark. The wordmark has
// dark text and a gradient x on light, white text on dark.
// 'white' is for the fixed dark brand panel, 'color' for the gradient version.
type Tone = 'auto' | 'white' | 'color'

function pick(tone: Tone, theme: string, black: string, white: string, color: string) {
  if (tone === 'white') return white
  if (tone === 'color') return color
  return theme === 'dark' ? white : black
}

export function LogoMark({ tone = 'auto', size = 32, className }: { tone?: Tone; size?: number; className?: string }) {
  const { theme } = useTheme()
  // Decorative next to the product name; the name itself is real text
  return <img src={pick(tone, theme, logoBlack, logoWhite, logoColor)} alt="" aria-hidden="true" width={size} height={size} className={className} />
}

export function Wordmark({ tone = 'auto', width = 160, className }: { tone?: Tone; width?: number; className?: string }) {
  const { theme } = useTheme()
  return <img src={pick(tone, theme, wordmarkColor, wordmarkWhite, wordmarkColor)} alt={APP_NAME} width={width} className={className} />
}
