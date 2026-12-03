import { useMemo, useState } from 'react'
import CrashCopy from './CrashCopy'
import CrashFrameStrip from '../../desktop/CrashFrameStrip'
import { buildCrashReport, describeThrower, environmentInfo, type CrashInfo } from './report'
import { formatLocation, parseStack, throwingFrame, type StackFrame } from './stack'

type Tab = 'stack' | 'components' | 'environment' | 'raw'

/**
 * Diagnostic console of the dev build: error, throwing function, every parsed stack frame in a clickable list, the React component
 * stack, user agent, URL, viewport. Fixed dark and deliberately not theme-aware (it has to work when theming is what broke).
 */
export default function DevConsole({ crash }: { crash: CrashInfo }) {
  const { error } = crash
  const frames = useMemo(() => parseStack(error.stack), [error.stack])
  const components = useMemo(() => parseStack(crash.componentStack), [crash.componentStack])
  const thrower = useMemo(() => throwingFrame(frames), [frames])
  const [tab, setTab] = useState<Tab>('stack')
  const [selected, setSelected] = useState<number>(thrower ? frames.indexOf(thrower) : 0)

  const tabs: { id: Tab; label: string; count?: number }[] = [
    { id: 'stack', label: 'Stack frames', count: frames.length },
    { id: 'components', label: 'Component stack', count: components.length },
    { id: 'environment', label: 'Environment' },
    { id: 'raw', label: 'Raw' },
  ]

  return (
    <div className="cl-devconsole" role="alert">
      <CrashFrameStrip />
      <header className="cl-devconsole-head">
        <div className="cl-devconsole-badge">DEV</div>
        <div className="cl-devconsole-headtext">
          <div className="cl-devconsole-name">{error.name || 'Error'}</div>
          <h1 className="cl-devconsole-message">{error.message || '(no message)'}</h1>
          <div className="cl-devconsole-thrower">
            Thrown by <code>{describeThrower(error)}</code>
          </div>
        </div>
        <div className="cl-devconsole-actions">
          <button type="button" className="cl-devconsole-btn cl-devconsole-btn--primary" onClick={() => window.location.reload()}>Reload</button>
          <CrashCopy text={() => buildCrashReport(crash)} className="cl-devconsole-btn" />
        </div>
      </header>

      <nav className="cl-devconsole-tabs" role="tablist" aria-label="Diagnostics">
        {tabs.map((t) => (
          <button
            key={t.id}
            type="button"
            role="tab"
            aria-selected={tab === t.id}
            className="cl-devconsole-tab"
            data-active={tab === t.id || undefined}
            onClick={() => setTab(t.id)}
          >
            {t.label}
            {t.count !== undefined && <span className="cl-devconsole-count">{t.count}</span>}
          </button>
        ))}
      </nav>

      <div className="cl-devconsole-body" role="tabpanel">
        {tab === 'stack' && (
          <div className="cl-devconsole-split">
            <ol className="cl-devconsole-frames">
              {frames.length === 0 && <li className="cl-devconsole-empty">No parsable frames. See the Raw tab.</li>}
              {frames.map((f, i) => (
                <li key={i}>
                  <button type="button" className="cl-devconsole-frame" data-selected={i === selected || undefined} data-library={f.library || undefined} onClick={() => setSelected(i)}>
                    <span className="cl-devconsole-fn">{f.fn}</span>
                    <span className="cl-devconsole-loc">{formatLocation(f)}</span>
                  </button>
                </li>
              ))}
            </ol>
            <FrameDetail frame={frames[selected]} />
          </div>
        )}
        {tab === 'components' && (
          <ol className="cl-devconsole-frames cl-devconsole-frames--plain">
            {components.length === 0 && <li className="cl-devconsole-empty">No component stack was reported.</li>}
            {components.map((f, i) => (
              <li key={i} className="cl-devconsole-component">
                <span className="cl-devconsole-fn">&lt;{f.fn}&gt;</span>
                <span className="cl-devconsole-loc">{formatLocation(f)}</span>
              </li>
            ))}
          </ol>
        )}
        {tab === 'environment' && (
          <dl className="cl-devconsole-env">
            <dt>Time</dt>
            <dd>{crash.time}</dd>
            {environmentInfo().map(([k, v]) => (
              <div key={k} className="cl-devconsole-envrow">
                <dt>{k}</dt>
                <dd>{v}</dd>
              </div>
            ))}
          </dl>
        )}
        {tab === 'raw' && (
          <pre className="cl-devconsole-raw">{`${error.stack ?? '(no stack)'}\n\nReact component stack:${crash.componentStack}`}</pre>
        )}
      </div>
    </div>
  )
}

function FrameDetail({ frame }: { frame: StackFrame | undefined }) {
  if (!frame) return <div className="cl-devconsole-detail" />
  const loc = formatLocation(frame)
  const canOpen = /^https?:\/\//.test(frame.file)
  return (
    <div className="cl-devconsole-detail">
      <div className="cl-devconsole-detail-label">Function</div>
      <code>{frame.fn}</code>
      <div className="cl-devconsole-detail-label">Location</div>
      <code>{loc || '(none)'}</code>
      {frame.library && <div className="cl-devconsole-note">Inside a dependency; look at the nearest frame of your own code above or below.</div>}
      <div className="cl-devconsole-detail-label">Original line</div>
      <code>{frame.raw}</code>
      <div className="cl-devconsole-detail-actions">
        {canOpen && (
          <a className="cl-devconsole-btn" href={frame.file} target="_blank" rel="noreferrer">Open source</a>
        )}
        {loc && <CrashCopy text={() => loc} className="cl-devconsole-btn" />}
      </div>
    </div>
  )
}
