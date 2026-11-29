import logoColor from '../../assets/brand/logo.png'
import wordmarkDark from '../../assets/brand/wordmark.png'
import wordmarkWhite from '../../assets/brand/wordmark-white.png'
import { useTheme } from '../../context/ThemeContext'
import { APP_NAME } from '../../constants'

// Assets are copies of branding/ (the single source), raster PNGs with a transparent background. Rule: where the wordmark fits it is
// used (dark letters on light surfaces, white letters on dark ones, the x always coloured); where it cannot stand (rail, favicon) the
// single coloured mark is used instead. Never both next to each other.

// The mark is not square (256 x 230 px file): size is the width, the height follows the aspect ratio so it is never distorted.
// width/height attributes reserve the room before the file loads; CSS height:auto then keeps the exact file ratio (no rounding error).
const MARK_RATIO = 230 / 256
const WORDMARK_RATIO = 338 / 1159

export function LogoMark({ size = 32, className }: { size?: number; className?: string }) {
  // The name is the accessible label where the mark stands alone
  return <img src={logoColor} alt={APP_NAME} width={size} height={Math.round(size * MARK_RATIO)} style={{ height: 'auto' }} className={className} />
}

// tone 'auto' follows the theme; 'white' is for surfaces that are dark in both themes (the sign-in page)
export function Wordmark({ tone = 'auto', width = 160, className }: { tone?: 'auto' | 'white'; width?: number; className?: string }) {
  const { theme } = useTheme()
  const src = tone === 'white' || theme === 'dark' ? wordmarkWhite : wordmarkDark
  return <img src={src} alt={APP_NAME} width={width} height={Math.round(width * WORDMARK_RATIO)} style={{ height: 'auto' }} className={className} />
}
