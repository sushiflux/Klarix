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
// Building-block styles come after the app styles (App.tsx imports the rest), so they win at equal specificity
import './styles/blocks.css'
import './styles/helper.css'
// The look "Leicht" (scoped under html[data-design="leicht"]) comes last so it can restyle everything above
import './styles/design-leicht.css'

// Order, outside in: crash page, i18n, motion (reduced motion follows the system), own dialogs, status layer (maintenance/offline),
// overlay scrollbars, the app. The ErrorBoundary sits outermost so even a failing provider shows the crash page instead of a white one.
createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <ErrorBoundary>
      <I18nextProvider i18n={i18n}>
        <MotionConfig reducedMotion="user">
          <DialogProvider>
            <ApiStatusGate>
              <OverlayScroll />
              <App />
            </ApiStatusGate>
          </DialogProvider>
        </MotionConfig>
      </I18nextProvider>
    </ErrorBoundary>
  </StrictMode>,
)
