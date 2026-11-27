import { useEffect, useRef, useState } from 'react'
import { Trans, useTranslation } from 'react-i18next'
import { Warning } from '@phosphor-icons/react'
import { useAuth } from '../../context/AuthContext'
import Modal from './Modal'

// After 8 minutes without any input a window warns for 2 minutes, then the user is signed out (10 minutes in total).
const IDLE_MS = 8 * 60 * 1000
const WARNING_MS = 2 * 60 * 1000
const ACTIVITY_EVENTS = ['mousedown', 'mousemove', 'keydown', 'scroll', 'touchstart'] as const

export default function SessionTimeout() {
  const { t } = useTranslation('shared')
  const { user, logout } = useAuth()
  const signedIn = user !== null
  // End of the warning period (ms timestamp) while the warning is open, null otherwise; `now` drives the visible countdown
  const [deadline, setDeadline] = useState<number | null>(null)
  const [now, setNow] = useState(0)
  const deadlineRef = useRef<number | null>(null)
  const lastActivity = useRef(0)

  useEffect(() => {
    if (!signedIn) return
    lastActivity.current = Date.now()
    deadlineRef.current = null

    // Input only counts while no warning is open: after the warning appears only "Fortsetzen" keeps the session
    const onActivity = () => { if (deadlineRef.current === null) lastActivity.current = Date.now() }
    ACTIVITY_EVENTS.forEach((e) => window.addEventListener(e, onActivity, { passive: true }))

    const tick = window.setInterval(() => {
      const t0 = Date.now()
      if (deadlineRef.current === null) {
        if (t0 - lastActivity.current >= IDLE_MS) {
          deadlineRef.current = t0 + WARNING_MS
          setNow(t0)
          setDeadline(deadlineRef.current)
        }
      } else if (t0 >= deadlineRef.current) {
        deadlineRef.current = null
        setDeadline(null)
        void logout()
      } else {
        setNow(t0)
      }
    }, 1000)

    return () => {
      window.clearInterval(tick)
      ACTIVITY_EVENTS.forEach((e) => window.removeEventListener(e, onActivity))
      deadlineRef.current = null
      setDeadline(null)
    }
  }, [signedIn, logout])

  const handleContinue = () => {
    lastActivity.current = Date.now()
    deadlineRef.current = null
    setDeadline(null)
  }

  if (!signedIn || deadline === null) return null

  const left = Math.max(0, Math.ceil((deadline - now) / 1000))
  const time = `${Math.floor(left / 60)}:${(left % 60).toString().padStart(2, '0')}`

  return (
    <Modal title={t('session.title')} onClose={handleContinue} width="400px">
      <div className="cl-session">
        <div className="cl-session-icon"><Warning size={28} aria-hidden /></div>
        <h3 className="cl-session-heading">{t('session.heading')}</h3>
        <p className="cl-session-text">
          <Trans t={t} i18nKey="session.text" values={{ time }} components={{ b: <strong className="cl-session-time" /> }} />
        </p>
        <button type="button" className="cl-btn cl-btn-primary cl-session-btn" onClick={handleContinue}>{t('session.continue')}</button>
      </div>
    </Modal>
  )
}
