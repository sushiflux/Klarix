import { useState } from 'react'
import CrashCopy from './CrashCopy'
import CrashFrameStrip from '../../desktop/CrashFrameStrip'
import { buildCrashReport, describeThrower, environmentInfo, type CrashInfo } from './report'

/**
 * Calm crash page for nightly, beta and release builds. Deliberately free of theme tokens, i18n and app components: it must stay
 * legible even when the theming or the translations are what broke. Light or dark follows the system through the media query.
 */
export default function CrashPage({ crash }: { crash: CrashInfo }) {
  const [open, setOpen] = useState(false)
  const { error } = crash

  return (
    <main className="cl-crash-calm">
      <CrashFrameStrip />
      <div className="cl-crash-calm-card">
        <div className="cl-crash-calm-mark" aria-hidden>!</div>
        <h1>Something went wrong</h1>
        <p className="cl-crash-calm-lead">Klarix could not display this page. Reload to continue; input that was not saved yet on this page may be lost.</p>
        <p className="cl-crash-calm-message">
          <strong>{error.name || 'Error'}:</strong> {error.message || 'No message available.'}
        </p>
        <div className="cl-crash-calm-actions">
          <button type="button" className="cl-crash-calm-btn cl-crash-calm-btn--primary" onClick={() => window.location.reload()}>Reload page</button>
          <CrashCopy text={() => buildCrashReport(crash)} className="cl-crash-calm-btn" />
          <button
            type="button"
            className="cl-crash-calm-btn"
            aria-expanded={open}
            aria-controls="cl-crash-details"
            onClick={() => setOpen((v) => !v)}
          >
            {open ? 'Hide details' : 'Show details'}
          </button>
        </div>
        {open && (
          <div id="cl-crash-details" className="cl-crash-calm-details">
            <dl>
              <dt>Thrown by</dt>
              <dd>{describeThrower(error)}</dd>
              <dt>Time</dt>
              <dd>{crash.time}</dd>
              {environmentInfo().map(([k, v]) => (
                <div key={k} className="cl-crash-calm-row">
                  <dt>{k}</dt>
                  <dd>{v}</dd>
                </div>
              ))}
            </dl>
            <h2>Stack</h2>
            <pre>{error.stack ?? '(no stack)'}</pre>
            <h2>React component stack</h2>
            <pre>{crash.componentStack.trim() || '(none)'}</pre>
          </div>
        )}
        <p className="cl-crash-calm-foot">If this keeps happening, copy the details and send them to your administrator.</p>
      </div>
    </main>
  )
}
