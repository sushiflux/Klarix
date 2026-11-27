import { useEffect } from 'react'
import { startOverlayScroll } from './scrollController'

/** Mount once (main.tsx). Draws the overlay scrollbars for the page and for the scroll areas listed in scrollController.ts. Renders nothing. */
export default function OverlayScroll() {
  useEffect(() => startOverlayScroll(), [])
  return null
}
