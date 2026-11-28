import { Component, type ErrorInfo, type ReactNode } from 'react'
import CrashPage from './CrashPage'
import DevConsole from './DevConsole'
import type { CrashInfo } from './report'

interface State {
  crash: CrashInfo | null
}

/**
 * Root error boundary (a class component, React has no hook for this). Catches render and lifecycle errors only; event handlers and
 * async code need their own handling (ErrorNotice). Dev builds get the diagnostic console, nightly/beta/release the calm page.
 * Both are English, independent of theme and i18n, and offer reload and copy.
 */
export default class ErrorBoundary extends Component<{ children: ReactNode }, State> {
  state: State = { crash: null }

  static getDerivedStateFromError(error: unknown): State {
    const err = error instanceof Error ? error : new Error(typeof error === 'string' ? error : 'Unknown error')
    return { crash: { error: err, componentStack: '', time: new Date().toISOString() } }
  }

  componentDidCatch(error: unknown, info: ErrorInfo) {
    const err = error instanceof Error ? error : new Error(String(error))
    console.error('[Klarix] Render error caught by the root ErrorBoundary:', err, info.componentStack)
    this.setState({ crash: { error: err, componentStack: info.componentStack ?? '', time: new Date().toISOString() } })
  }

  render() {
    const { crash } = this.state
    if (!crash) return this.props.children
    return __APP_CHANNEL__ === 'dev' ? <DevConsole crash={crash} /> : <CrashPage crash={crash} />
  }
}
