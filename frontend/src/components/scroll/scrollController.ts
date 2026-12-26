// Overlay scrollbars: the native scrollbar is hidden by CSS (scroll.css, same selector list) and a slim draggable thumb is drawn over
// the content in a fixed layer, so a scrollbar never takes layout space and nothing shifts sideways when something becomes scrollable.
// The thumb shows only while scrolling, while the pointer is near the edge, or while it is dragged, then fades out.
// No DOM of the tracked elements is touched (React keeps owning it): the thumbs live in their own layer on <body>.

import { layoutRect, layoutViewport, uiScale } from '../../lib/layoutPx'

/** Keep in sync with the "native scrollbar hidden" rule in components/scroll/scroll.css. */
export const OVERLAY_SELECTOR = '.cl-main, .cl-sidebar, .cl-modal-body, .cl-dialog-body, .cl-scroll, [data-overlay-scroll]'

const SHOW_AFTER_SCROLL_MS = 900
const EDGE_PX = 28
const MIN_THUMB = 36
const INSET = 3
const BAR = 6

type Axis = 'y' | 'x'

interface Bar {
  axis: Axis
  track: HTMLDivElement
  thumb: HTMLDivElement
  hover: boolean
  dragging: boolean
  visibleUntil: number
}

class Tracked {
  readonly bars: Record<Axis, Bar>
  private ro?: ResizeObserver

  readonly el: HTMLElement
  readonly isPage: boolean
  private readonly layer: HTMLElement
  private readonly schedule: () => void

  constructor(el: HTMLElement, isPage: boolean, layer: HTMLElement, schedule: () => void) {
    this.el = el
    this.isPage = isPage
    this.layer = layer
    this.schedule = schedule
    this.bars = { y: this.makeBar('y'), x: this.makeBar('x') }
    const scrollTarget: EventTarget = isPage ? window : el
    scrollTarget.addEventListener('scroll', this.onScroll, { passive: true })
    if (typeof ResizeObserver !== 'undefined') {
      this.ro = new ResizeObserver(() => this.schedule())
      this.ro.observe(el)
      for (const child of Array.from(el.children)) this.ro.observe(child)
    }
  }

  private makeBar(axis: Axis): Bar {
    const track = document.createElement('div')
    track.className = `cl-oscroll-track cl-oscroll-track--${axis}`
    track.setAttribute('aria-hidden', 'true')
    const thumb = document.createElement('div')
    thumb.className = 'cl-oscroll-thumb'
    track.appendChild(thumb)
    this.layer.appendChild(track)
    const bar: Bar = { axis, track, thumb, hover: false, dragging: false, visibleUntil: 0 }

    thumb.addEventListener('pointerenter', () => { bar.hover = true; this.schedule() })
    thumb.addEventListener('pointerleave', () => { bar.hover = false; this.schedule() })
    thumb.addEventListener('pointerdown', (e) => this.startDrag(e, bar))
    return bar
  }

  private get metrics() {
    const s = this.isPage ? (document.scrollingElement as HTMLElement) : this.el
    return {
      scrollTop: s.scrollTop,
      scrollLeft: s.scrollLeft,
      scrollHeight: s.scrollHeight,
      scrollWidth: s.scrollWidth,
      clientHeight: this.isPage ? window.innerHeight : s.clientHeight,
      clientWidth: this.isPage ? document.documentElement.clientWidth : s.clientWidth,
      scroller: s,
    }
  }

  private overflowAllowed(axis: Axis): boolean {
    const style = getComputedStyle(this.isPage ? document.documentElement : this.el)
    const v = axis === 'y' ? style.overflowY : style.overflowX
    return v === 'auto' || v === 'scroll' || v === 'overlay' || (this.isPage && v === 'visible')
  }

  private startDrag(e: PointerEvent, bar: Bar) {
    e.preventDefault()
    const m = this.metrics
    const startPos = bar.axis === 'y' ? e.clientY : e.clientX
    const startScroll = bar.axis === 'y' ? m.scrollTop : m.scrollLeft
    bar.dragging = true
    bar.thumb.setPointerCapture(e.pointerId)
    this.schedule()

    const move = (ev: PointerEvent) => {
      const mm = this.metrics
      const trackLen = bar.axis === 'y' ? bar.track.clientHeight : bar.track.clientWidth
      const thumbLen = bar.axis === 'y' ? bar.thumb.offsetHeight : bar.thumb.offsetWidth
      const range = trackLen - thumbLen
      if (range <= 0) return
      const total = bar.axis === 'y' ? mm.scrollHeight - mm.clientHeight : mm.scrollWidth - mm.clientWidth
      const delta = ((bar.axis === 'y' ? ev.clientY : ev.clientX) - startPos) / uiScale() / range * total
      if (bar.axis === 'y') mm.scroller.scrollTop = startScroll + delta
      else mm.scroller.scrollLeft = startScroll + delta
    }
    const up = () => {
      bar.dragging = false
      bar.thumb.removeEventListener('pointermove', move)
      bar.thumb.removeEventListener('pointerup', up)
      bar.thumb.removeEventListener('pointercancel', up)
      bar.visibleUntil = performance.now() + 600
      this.schedule()
    }
    bar.thumb.addEventListener('pointermove', move)
    bar.thumb.addEventListener('pointerup', up)
    bar.thumb.addEventListener('pointercancel', up)
  }

  private onScroll = () => {
    const until = performance.now() + SHOW_AFTER_SCROLL_MS
    this.bars.y.visibleUntil = until
    this.bars.x.visibleUntil = until
    this.schedule()
  }

  /** Positions both thumbs and decides their visibility. Returns the time until which something must stay visible (0 = nothing). */
  update(pointer: { x: number; y: number } | null, modalRoot: Element | null): number {
    const m = this.metrics
    // Everything below is written into styles, so it counts in layout pixels (the text size setting zooms the page)
    const view = layoutViewport()
    const rect = this.isPage
      ? { left: 0, top: 0, right: view.width, bottom: view.height, width: view.width, height: view.height }
      : layoutRect(this.el)
    const shown = rect.width > 0 && rect.height > 0 && getComputedStyle(this.el).visibility !== 'hidden'
    // While a dialog is open only the scroll areas inside it get a thumb (the page behind is dimmed and inert).
    const covered = modalRoot !== null && !modalRoot.contains(this.el)
    const canY = shown && !covered && this.overflowAllowed('y') && m.scrollHeight > m.clientHeight + 1
    const canX = shown && !covered && this.overflowAllowed('x') && m.scrollWidth > m.clientWidth + 1

    const now = performance.now()
    let keep = 0
    for (const bar of [this.bars.y, this.bars.x]) {
      const can = bar.axis === 'y' ? canY : canX
      if (!can) {
        bar.track.dataset.visible = 'false'
        bar.track.style.display = 'none'
        continue
      }
      bar.track.style.display = ''
      const other = bar.axis === 'y' ? canX : canY
      const gap = other ? BAR + INSET * 2 : 0

      if (bar.axis === 'y') {
        const len = Math.max(0, rect.height - INSET * 2 - gap)
        Object.assign(bar.track.style, { left: `${rect.right - BAR - INSET - 4}px`, top: `${rect.top + INSET}px`, height: `${len}px`, width: `${BAR + 4}px` })
        const thumbLen = Math.max(MIN_THUMB, (len * m.clientHeight) / m.scrollHeight)
        const range = len - thumbLen
        const total = m.scrollHeight - m.clientHeight
        bar.thumb.style.height = `${Math.min(thumbLen, len)}px`
        bar.thumb.style.transform = `translateY(${total > 0 ? (m.scrollTop / total) * Math.max(0, range) : 0}px)`
      } else {
        const len = Math.max(0, rect.width - INSET * 2 - gap)
        Object.assign(bar.track.style, { top: `${rect.bottom - BAR - INSET - 4}px`, left: `${rect.left + INSET}px`, width: `${len}px`, height: `${BAR + 4}px` })
        const thumbLen = Math.max(MIN_THUMB, (len * m.clientWidth) / m.scrollWidth)
        const range = len - thumbLen
        const total = m.scrollWidth - m.clientWidth
        bar.thumb.style.width = `${Math.min(thumbLen, len)}px`
        bar.thumb.style.transform = `translateX(${total > 0 ? (m.scrollLeft / total) * Math.max(0, range) : 0}px)`
      }

      let nearEdge = false
      if (pointer) {
        const inside = pointer.x >= rect.left && pointer.x <= rect.right && pointer.y >= rect.top && pointer.y <= rect.bottom
        nearEdge = inside && (bar.axis === 'y' ? pointer.x >= rect.right - EDGE_PX : pointer.y >= rect.bottom - EDGE_PX)
      }
      const visible = bar.dragging || bar.hover || nearEdge || bar.visibleUntil > now
      bar.track.dataset.visible = String(visible)
      bar.track.dataset.active = String(bar.dragging || bar.hover)
      if (!visible && bar.visibleUntil <= now) bar.visibleUntil = 0
      if (bar.visibleUntil > now) keep = Math.max(keep, bar.visibleUntil)
    }
    return keep
  }

  destroy() {
    ;(this.isPage ? window : this.el).removeEventListener('scroll', this.onScroll)
    this.ro?.disconnect()
    this.bars.y.track.remove()
    this.bars.x.track.remove()
  }
}

/** Starts the overlay scrollbars for the page and every element matching OVERLAY_SELECTOR. Returns the cleanup. */
export function startOverlayScroll(): () => void {
  const layer = document.createElement('div')
  layer.className = 'cl-oscroll-layer'
  layer.setAttribute('aria-hidden', 'true')
  document.body.appendChild(layer)

  const tracked = new Map<Element, Tracked>()
  let pointer: { x: number; y: number } | null = null
  let raf = 0
  let hideTimer: ReturnType<typeof setTimeout> | undefined
  let lastScan = 0

  const run = () => {
    raf = 0
    const now = performance.now()
    if (now - lastScan > 150) {
      lastScan = now
      scan()
    }
    const modalRoot = document.querySelector('[aria-modal="true"]')
    let keep = 0
    for (const t of tracked.values()) keep = Math.max(keep, t.update(pointer, modalRoot))
    clearTimeout(hideTimer)
    if (keep > now) hideTimer = setTimeout(schedule, keep - now + 30)
  }
  const schedule = () => {
    if (!raf) raf = requestAnimationFrame(run)
  }

  const scan = () => {
    const found = new Set<Element>(document.querySelectorAll(OVERLAY_SELECTOR))
    const page = document.scrollingElement
    if (page) found.add(page)
    for (const el of found) {
      if (!tracked.has(el)) tracked.set(el, new Tracked(el as HTMLElement, el === page, layer, schedule))
    }
    for (const [el, t] of tracked) {
      if (!found.has(el) || !document.contains(el)) {
        t.destroy()
        tracked.delete(el)
      }
    }
  }

  const onPointerMove = (e: PointerEvent) => {
    const s = uiScale()
    pointer = { x: e.clientX / s, y: e.clientY / s }
    schedule()
  }
  const onPointerLeave = () => {
    pointer = null
    schedule()
  }

  const mo = new MutationObserver(schedule)
  mo.observe(document.body, { childList: true, subtree: true })
  window.addEventListener('resize', schedule)
  // Scrolling of any ancestor moves the rect of nested areas
  window.addEventListener('scroll', schedule, { capture: true, passive: true })
  window.addEventListener('pointermove', onPointerMove, { passive: true })
  document.addEventListener('pointerleave', onPointerLeave)

  scan()
  schedule()

  return () => {
    mo.disconnect()
    window.removeEventListener('resize', schedule)
    window.removeEventListener('scroll', schedule, { capture: true })
    window.removeEventListener('pointermove', onPointerMove)
    document.removeEventListener('pointerleave', onPointerLeave)
    cancelAnimationFrame(raf)
    clearTimeout(hideTimer)
    for (const t of tracked.values()) t.destroy()
    tracked.clear()
    layer.remove()
  }
}
