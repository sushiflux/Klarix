import { formatLocation, parseStack, throwingFrame } from './stack'

export interface CrashInfo {
  error: Error
  componentStack: string
  time: string
}

/** Everything about the browser and the page; the crash pages never depend on i18n or app state. */
export function environmentInfo(): [string, string][] {
  return [
    ['App version', `${__APP_VERSION__} (${__APP_CHANNEL__})`],
    ['URL', window.location.href],
    ['User agent', navigator.userAgent],
    ['Language', `${navigator.language} (page: ${document.documentElement.lang || '-'})`],
    ['Viewport', `${window.innerWidth} x ${window.innerHeight} @${window.devicePixelRatio}x`],
    ['Online', String(navigator.onLine)],
  ]
}

export function describeThrower(error: Error): string {
  const frame = throwingFrame(parseStack(error.stack))
  if (!frame) return 'unknown'
  const loc = formatLocation(frame)
  return loc ? `${frame.fn} (${loc})` : frame.fn
}

/** The complete text of the copy button. */
export function buildCrashReport({ error, componentStack, time }: CrashInfo): string {
  return [
    `${error.name || 'Error'}: ${error.message}`,
    '',
    `Thrown by: ${describeThrower(error)}`,
    `Time: ${time}`,
    ...environmentInfo().map(([k, v]) => `${k}: ${v}`),
    '',
    'Stack:',
    error.stack ?? '(no stack)',
    '',
    'React component stack:',
    componentStack.trim() || '(none)',
  ].join('\n')
}
