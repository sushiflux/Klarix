import type { ComponentType } from 'react'
import { motion, type Variants } from 'motion/react'
import { Compass, Hourglass, LockKey, ProhibitInset, WarningOctagon, Wrench, WifiSlash } from '@phosphor-icons/react'
import type { IconProps } from '@phosphor-icons/react'
import i18n from '../../i18n'
import DesktopFrameStrip from '../../desktop/DesktopFrameStrip'
import { ENGLISH_WINDOW_LABELS } from '../../desktop/windowLabels'

export type StatusCode = 401 | 403 | 404 | 429 | 500 | 503 | 'offline'

interface Props {
  code: StatusCode
  /** Replaces the standard text (e.g. the maintenance message of the server). */
  message?: string
  onRetry?: () => void
  /** Replaces the default primary link ("Back to start page", "Sign in" for 401). */
  primary?: { label: string; href?: string; onClick?: () => void }
  /** Default true: fills the viewport. False: only the content block (for use inside a layout). */
  fullscreen?: boolean
}

const ICONS: Record<StatusCode, ComponentType<IconProps>> = {
  401: LockKey,
  403: ProhibitInset,
  404: Compass,
  429: Hourglass,
  500: WarningOctagon,
  503: Wrench,
  offline: WifiSlash,
}

const container: Variants = {
  hidden: {},
  show: { transition: { staggerChildren: 0.09, delayChildren: 0.05 } },
}
const item: Variants = {
  hidden: { opacity: 0, y: 14 },
  show: { opacity: 1, y: 0, transition: { type: 'spring', stiffness: 260, damping: 26 } },
}

/**
 * Full-page status screen. Always English (not the UI language), theme-aware through tokens, animated with staggered entrances,
 * reduced motion respected (MotionConfig in main.tsx plus the media query in the CSS).
 */
export default function StatusPage({ code, message, onRetry, primary, fullscreen = true }: Props) {
  const t = i18n.getFixedT('en', 'status')
  const Icon = ICONS[code]
  const main = primary ?? (code === 401 ? { label: t('signIn'), href: '/login' } : { label: t('home'), href: '/' })

  return (
    <section className={`cl-status ${fullscreen ? 'cl-status--full' : ''}`} data-code={String(code)} aria-labelledby="cl-status-title">
      {/* Full-page screens have no top bar: in the Windows program the strip is the window frame (always English like the page) */}
      {fullscreen && <DesktopFrameStrip labels={ENGLISH_WINDOW_LABELS} />}
      <div className="cl-status-glow" aria-hidden />
      <motion.div className="cl-status-card" variants={container} initial="hidden" animate="show">
        <motion.div className="cl-status-icon" variants={item} aria-hidden>
          <Icon size={44} weight="duotone" />
        </motion.div>
        <motion.div className="cl-status-code" variants={item} aria-hidden>
          {code === 'offline' ? t('offlineCode') : code}
        </motion.div>
        <motion.h1 id="cl-status-title" className="cl-status-title" variants={item}>{t(`${code}.title`)}</motion.h1>
        <motion.p className="cl-status-text" variants={item}>{message ?? t(`${code}.text`)}</motion.p>
        <motion.div className="cl-status-actions" variants={item}>
          {onRetry && (
            <button type="button" className="cl-btn cl-btn-primary" onClick={onRetry}>{t('retry')}</button>
          )}
          {main.href ? (
            <a className={`cl-btn ${onRetry ? 'cl-btn-ghost' : 'cl-btn-primary'}`} href={main.href} onClick={main.onClick}>{main.label}</a>
          ) : (
            <button type="button" className={`cl-btn ${onRetry ? 'cl-btn-ghost' : 'cl-btn-primary'}`} onClick={main.onClick}>{main.label}</button>
          )}
        </motion.div>
      </motion.div>
    </section>
  )
}
