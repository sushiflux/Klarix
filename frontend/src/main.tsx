// First: sets the text size on <html> before anything is drawn (also for the crash page)
import './context/textSizeState'
import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { I18nextProvider } from 'react-i18next'
import { MotionConfig } from 'motion/react'
import i18n from './i18n'
import App from './App.tsx'
import ErrorBoundary from './components/crash/ErrorBoundary'
import { DialogProvider } from './components/dialogs/DialogProvider'
import ApiStatusGate from './components/status/ApiStatusGate'
import OverlayScroll from './components/scroll/OverlayScroll'
import EditionProvider from './desktop/EditionProvider'
// The only stylesheet import of the app: styles/index.css is the Tailwind entry and imports every CSS file in a fixed cascade order
import './styles/index.css'

// Order, outside in: crash page, i18n, motion (reduced motion follows the system), own dialogs, status layer (maintenance/offline),
// overlay scrollbars, the edition boot (waits for GET /api/version: server or Windows program), the app. The ErrorBoundary sits outermost so even a failing provider shows the crash page instead of a white one.
createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <ErrorBoundary>
      <I18nextProvider i18n={i18n}>
        <MotionConfig reducedMotion="user">
          <DialogProvider>
            <ApiStatusGate>
              <OverlayScroll />
              <EditionProvider>
                <App />
              </EditionProvider>
            </ApiStatusGate>
          </DialogProvider>
        </MotionConfig>
      </I18nextProvider>
    </ErrorBoundary>
  </StrictMode>,
)
