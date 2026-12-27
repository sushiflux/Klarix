import { useEffect, useRef, useState } from 'react'
import type { ECharts, EChartsCoreOption } from 'echarts/core'
import { echarts } from './echartsSetup'
import { usePrefersReducedMotion, useChartTokens, type ChartTokens } from './chartTokens'
import { uiScale } from '../../lib/layoutPx'

export interface ChartTable {
  caption: string
  head: string[]
  rows: string[][]
}

const POINTER_EVENTS = ['pointerdown', 'pointermove', 'pointerup', 'pointerout', 'mousedown', 'mousemove', 'mouseup', 'mouseout', 'click', 'wheel']

/** Size of the chart box in layout pixels, in steps of 20 so that dragging the window does not rebuild the option all the time. */
export interface ChartSize {
  width: number
  height: number
}

const STEP = 20
const sizeOf = (el: HTMLElement): ChartSize => ({
  width: Math.round(el.clientWidth / STEP) * STEP,
  height: Math.round(el.clientHeight / STEP) * STEP,
})

interface Props {
  /** Builds the option from the colours of the active theme. Memoise it (useMemo / useCallback) so the chart only updates when the data changes. */
  buildOption: (tokens: ChartTokens, size: ChartSize) => EChartsCoreOption
  /** The option depends on the size of the box (label form): build it again when the box changes. */
  sized?: boolean
  /** One sentence that sums the chart up for a screen reader. */
  ariaLabel: string
  /** The same data as a visually hidden table (text alternative). */
  table?: ChartTable
  /** Plays the entrance and update animation (the dashboard setting); the system's reduced-motion request always wins. */
  animate?: boolean
  className?: string
}

/**
 * Thin React wrapper around one Apache ECharts instance: created on mount, updated when the option changes, resized with its box,
 * disposed on unmount. Colours and font come from the CSS tokens and are re-read when `data-theme` or `data-design` changes.
 * Always loaded through React.lazy so the chart code stays out of the page chunk.
 */
export default function EChart({ buildOption, ariaLabel, table, animate = true, sized = false, className = '' }: Props) {
  const hostRef = useRef<HTMLDivElement>(null)
  const chartRef = useRef<ECharts | null>(null)
  const tokens = useChartTokens()
  const reduced = usePrefersReducedMotion()
  const [size, setSize] = useState<ChartSize>({ width: 0, height: 0 })

  useEffect(() => {
    const host = hostRef.current
    if (!host) return
    // With an enlarged text size the browser reports offsetX/offsetY in window pixels while the chart measures itself in layout
    // pixels: the pointer would hit the wrong bar. Without these two values the library derives the position from the element's box,
    // which is right at every size. The listener runs in the capture phase, so before the library's own.
    const hideOffset = (e: Event) => {
      if (uiScale() !== 1) Object.defineProperties(e, { offsetX: { value: undefined }, offsetY: { value: undefined } })
    }
    for (const type of POINTER_EVENTS) host.addEventListener(type, hideOffset, true)
    const chart = echarts.init(host, undefined, { renderer: 'svg' })
    chartRef.current = chart
    const observer = new ResizeObserver(() => {
      chart.resize()
      const next = sizeOf(host)
      setSize((old) => (old.width === next.width && old.height === next.height ? old : next))
    })
    observer.observe(host)
    return () => {
      for (const type of POINTER_EVENTS) host.removeEventListener(type, hideOffset, true)
      observer.disconnect()
      chart.dispose()
      chartRef.current = null
    }
  }, [])

  // Only a sized option is built again when the box changes
  const sizeKey = sized ? `${size.width}x${size.height}` : ''

  useEffect(() => {
    const chart = chartRef.current
    if (!chart) return
    const host = hostRef.current
    if (!host) return
    chart.setOption({ ...buildOption(tokens, sizeOf(host)), animation: animate && !reduced }, true)
  }, [buildOption, tokens, animate, reduced, sizeKey])

  return (
    <div className={`cl-chart relative min-h-[220px] min-w-0 flex-auto ${className}`.trim()}>
      <div ref={hostRef} className="cl-chart-host absolute inset-0" role="img" aria-label={ariaLabel} />
      {table && (
        <div className="cl-sr-only">
          <table>
            <caption>{table.caption}</caption>
            <thead>
              <tr>{table.head.map((h) => <th key={h} scope="col">{h}</th>)}</tr>
            </thead>
            <tbody>
              {table.rows.map((row, i) => (
                <tr key={i}>{row.map((cell, j) => (j === 0 ? <th key={j} scope="row">{cell}</th> : <td key={j}>{cell}</td>))}</tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  )
}
