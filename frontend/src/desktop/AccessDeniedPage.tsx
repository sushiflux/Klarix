import StatusPage from '../components/status/StatusPage'

/**
 * Shown instead of the app when the program's window guard answers 403 `desktop.access_denied`: the page was not opened by the Klarix
 * window (another browser, a copied address, a restarted program with an old tab). Like every full-page status screen it is English
 * and carries the frame strip, so the window can still be moved and closed. The server's message and code stay visible and selectable.
 */
export default function AccessDeniedPage({ message }: { message: string }) {
  const text = message || 'This request did not come from the Klarix window.'
  return (
    <StatusPage
      code={403}
      message={`${text} (desktop.access_denied) Close this window and start Klarix again, or reload to try once more.`}
      primary={{ label: 'Reload', onClick: () => window.location.reload() }}
    />
  )
}
