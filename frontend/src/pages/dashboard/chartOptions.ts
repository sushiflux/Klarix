import type { EChartsCoreOption } from 'echarts/core'
import { escapeHtml, withAlpha, type ChartTokens } from '../../components/charts/chartTokens'
import type { Formatters } from './format'
import { axisAroundZero, toCents, type CategoryLine } from './series'

// Pure option builders for the dashboard charts (types only from echarts, so this file stays in the page chunk without pulling the library in).

export interface TrendPoint {
  label: string
  income: number
  expenses: number
}

export interface PieItem {
  name: string
  /** Main category of a sub-category, shown quietly next to the name */
  parent?: string
  color: string
  amount: number
}

interface TipRow {
  color: string
  label: string
  value: string
  share?: string
}

// The tooltip is an HTML string. Every user-controlled text (category names, month labels) goes through escapeHtml.
function tooltipHtml(title: string, rows: TipRow[], tk: ChartTokens, note?: string, rowPad = 5): string {
  const head = `<div style="padding:6px 10px;background:${tk.surface2};color:${tk.text};border-bottom:1px solid ${tk.border};font-weight:500">${escapeHtml(title)}` +
    (note ? `<span style="margin-left:8px;font-weight:400;color:${tk.text3}">${escapeHtml(note)}</span>` : '') + `</div>`
  const body = rows
    .map(
      (r) =>
        `<div style="display:flex;align-items:center;gap:8px;padding:${rowPad}px 10px">` +
        `<span style="width:10px;height:10px;border-radius:2px;flex-shrink:0;background:${escapeHtml(r.color)}"></span>` +
        (r.label ? `<span style="color:${tk.text2}">${escapeHtml(r.label)}</span>` : '') +
        `<span style="margin-left:auto;padding-left:14px;font-weight:600;color:${tk.text};font-variant-numeric:tabular-nums">${escapeHtml(r.value)}` +
        (r.share ? ` <span style="font-weight:400;color:${tk.text3}">(${escapeHtml(r.share)})</span>` : '') +
        `</span></div>`,
    )
    .join('')
  return `<div style="min-width:170px">${head}${body}</div>`
}

function tooltipBase(tk: ChartTokens) {
  return {
    confine: true,
    backgroundColor: tk.surface,
    borderColor: tk.border,
    borderWidth: 1,
    padding: 0,
    textStyle: { color: tk.text, fontFamily: tk.font, fontSize: tk.fontSm },
    extraCssText: 'box-shadow:var(--s-md);border-radius:var(--r-sm);overflow:hidden;',
  }
}

/** Income against expenses per month, as grouped bars or as two smooth areas. */
export function trendOption(
  kind: 'bar' | 'area',
  points: TrendPoint[],
  text: { income: string; expenses: string },
  tk: ChartTokens,
  fmt: Formatters,
): EChartsCoreOption {
  const textStyle = { color: tk.text2, fontFamily: tk.font, fontSize: tk.fontSm }
  const series = (key: 'income' | 'expenses', name: string, color: string) =>
    kind === 'bar'
      ? {
          type: 'bar',
          name,
          data: points.map((p) => p[key]),
          itemStyle: { color, borderRadius: [2, 2, 0, 0] },
          barMaxWidth: 28,
          emphasis: { focus: 'none' },
        }
      : {
          type: 'line',
          name,
          data: points.map((p) => p[key]),
          smooth: true,
          showSymbol: false,
          symbolSize: 7,
          lineStyle: { width: 2.5, color },
          itemStyle: { color },
          areaStyle: {
            color: {
              type: 'linear', x: 0, y: 0, x2: 0, y2: 1,
              colorStops: [{ offset: 0, color: withAlpha(color, 0.32) }, { offset: 1, color: withAlpha(color, 0.02) }],
            },
          },
          emphasis: { focus: 'none' },
        }

  return {
    backgroundColor: 'transparent',
    textStyle: { fontFamily: tk.font, color: tk.text2 },
    color: [tk.income, tk.expense],
    legend: {
      top: 0, left: 0, icon: 'roundRect', itemWidth: 10, itemHeight: 10, itemGap: 18,
      textStyle, inactiveColor: tk.border,
    },
    grid: { left: 4, right: 12, top: 34, bottom: 4, outerBoundsMode: 'same', outerBoundsContain: 'axisLabel' },
    xAxis: {
      type: 'category',
      data: points.map((p) => p.label),
      boundaryGap: kind === 'bar',
      axisTick: { show: false },
      axisLine: { lineStyle: { color: tk.border } },
      axisLabel: { color: tk.text3, fontFamily: tk.font, fontSize: tk.fontXs },
    },
    yAxis: {
      type: 'value',
      axisLabel: { color: tk.text3, fontFamily: tk.font, fontSize: tk.fontXs, formatter: (v: number) => fmt.moneyRounded(v) },
      splitLine: { lineStyle: { color: tk.border, type: 'dashed' } },
    },
    tooltip: {
      ...tooltipBase(tk),
      trigger: 'axis',
      axisPointer:
        kind === 'bar'
          ? { type: 'shadow', shadowStyle: { color: withAlpha(tk.text, 0.05) } }
          : { type: 'line', lineStyle: { color: tk.borderStrong, type: 'dashed' } },
      formatter: (params: unknown) => {
        const list = params as { dataIndex: number }[]
        const p = points[list[0]?.dataIndex ?? 0]
        if (!p) return ''
        const total = p.income + p.expenses
        return tooltipHtml(
          p.label,
          [
            { color: tk.income, label: text.income, value: fmt.money(p.income), share: fmt.percent(total > 0 ? p.income / total : 0, 1) },
            { color: tk.expense, label: text.expenses, value: fmt.money(p.expenses), share: fmt.percent(total > 0 ? p.expenses / total : 0, 1) },
          ],
          tk,
        )
      },
    },
    series: [series('income', text.income, tk.income), series('expenses', text.expenses, tk.expense)],
  }
}

/**
 * Donut, or a rose chart (polar area). The rose uses log-scaled radii so a small category next to a dominant one stays visible;
 * the tooltip always shows the real amount. The slices are separated by a gap in the surface colour, so neighbours of one colour stay apart.
 */
export function pieOption(
  kind: 'donut' | 'rose',
  items: PieItem[],
  tk: ChartTokens,
  fmt: Formatters,
): EChartsCoreOption {
  const total = items.reduce((s, i) => s + Math.max(0, i.amount), 0)
  return {
    backgroundColor: 'transparent',
    textStyle: { fontFamily: tk.font, color: tk.text2 },
    tooltip: {
      ...tooltipBase(tk),
      trigger: 'item',
      formatter: (params: unknown) => {
        const item = items[(params as { dataIndex: number }).dataIndex]
        if (!item) return ''
        return tooltipHtml(item.name, [{ color: item.color, label: '', value: fmt.money(item.amount), share: fmt.percent(total > 0 ? item.amount / total : 0, 1) }], tk, item.parent)
      },
    },
    series: [
      {
        type: 'pie',
        radius: kind === 'donut' ? ['58%', '90%'] : ['8%', '90%'],
        center: ['50%', '50%'],
        roseType: kind === 'rose' ? 'area' : undefined,
        startAngle: 90,
        avoidLabelOverlap: false,
        label: { show: false },
        labelLine: { show: false },
        itemStyle: { borderColor: tk.surface, borderWidth: 2, borderRadius: 2 },
        emphasis: { scaleSize: 4, label: { show: false } },
        data: items.map((it) => ({
          name: it.name,
          value: kind === 'rose' ? Math.log(Math.max(0, it.amount) + 1) : Math.max(0, it.amount),
          itemStyle: { color: it.color },
          cursor: 'default',
        })),
      },
    ],
  }
}

/** "+12,00 €" / "−12,00 €" with a real minus sign; zero has no sign. */
export function signed(value: number, format: (n: number) => string): string {
  if (toCents(value) === 0) return format(0)
  return `${value > 0 ? '+' : '−'}${format(Math.abs(value))}`
}

/** Room per bar (px) from which a figure carries the cents, and from which it still stands upright. */
const EXACT_FROM = 92
const UPRIGHT_FROM = 62
const AXIS_WIDTH = 64

// Figures at the bars or points: how they are written depends on the room per bucket; below that they are turned by 90 degrees.
function figures(count: number, width: number, fmt: Formatters) {
  const room = (width - AXIS_WIDTH) / Math.max(1, count)
  const upright = room >= UPRIGHT_FROM
  const text = (v: number) => signed(v, room >= EXACT_FROM || Math.abs(v) < 1 ? fmt.money : fmt.moneyRounded)
  return { room, upright, text }
}

const labelPlace = (below: boolean, upright: boolean) => ({
  position: below ? 'bottom' : 'top',
  rotate: upright ? 0 : 90,
  ...(upright ? {} : { align: below ? 'right' : 'left', verticalAlign: 'middle' }),
})

// Shared frame of the two charts that run above and below zero
function zeroFrame(labels: string[], values: number[], upright: boolean, height: number, tk: ChartTokens, fmt: Formatters) {
  const plot = Math.max(80, height - 40)
  const axis = axisAroundZero(values, Math.min(0.35, (upright ? 24 : 56) / plot))
  return {
    backgroundColor: 'transparent',
    textStyle: { fontFamily: tk.font, color: tk.text2 },
    grid: { left: 4, right: 12, top: 8, bottom: 4, outerBoundsMode: 'same', outerBoundsContain: 'axisLabel' },
    xAxis: {
      type: 'category',
      data: labels,
      axisTick: { show: false },
      axisLine: { show: false, onZero: false },
      axisLabel: { color: tk.text3, fontFamily: tk.font, fontSize: tk.fontXs, hideOverlap: true },
    },
    yAxis: {
      type: 'value',
      ...axis,
      axisLabel: { color: tk.text3, fontFamily: tk.font, fontSize: tk.fontXs, formatter: (v: number) => fmt.moneyRounded(v) },
      splitLine: { lineStyle: { color: tk.border, type: 'dashed' } },
    },
  }
}

const zeroLine = (tk: ChartTokens) => ({
  silent: true,
  symbol: 'none',
  animation: false,
  label: { show: false },
  lineStyle: { color: tk.text3, width: 1.5, type: 'solid' },
  data: [{ yAxis: 0 }],
})

const figureStyle = (tk: ChartTokens) => ({ show: true, color: tk.text, fontFamily: tk.font, fontSize: tk.fontXs })

/** Income minus expenses per bucket: one column each, upwards in the income colour, downwards in the expense colour. */
export function netOption(
  labels: string[],
  values: number[],
  text: { net: string },
  size: { width: number; height: number },
  tk: ChartTokens,
  fmt: Formatters,
): EChartsCoreOption {
  const f = figures(values.length, size.width, fmt)
  const colorOf = (v: number) => (v < 0 ? tk.expense : tk.income)
  return {
    ...zeroFrame(labels, values, f.upright, size.height, tk, fmt),
    tooltip: {
      ...tooltipBase(tk),
      trigger: 'axis',
      axisPointer: { type: 'shadow', shadowStyle: { color: withAlpha(tk.text, 0.05) } },
      formatter: (params: unknown) => {
        const i = (params as { dataIndex: number }[])[0]?.dataIndex ?? 0
        if (values[i] === undefined) return ''
        return tooltipHtml(labels[i], [{ color: colorOf(values[i]), label: text.net, value: signed(values[i], fmt.money) }], tk)
      },
    },
    series: [
      {
        type: 'bar',
        name: text.net,
        barMaxWidth: 48,
        barCategoryGap: '30%',
        emphasis: { focus: 'none' },
        label: { ...figureStyle(tk), formatter: (p: { value: number }) => f.text(p.value) },
        markLine: zeroLine(tk),
        data: values.map((v) => ({
          value: v,
          itemStyle: { color: colorOf(v), borderRadius: v < 0 ? [0, 0, 2, 2] : [2, 2, 0, 0] },
          label: labelPlace(v < 0, f.upright),
        })),
      },
    ],
  }
}

/**
 * The differences added up over the period, starting from 0 (not the account balance). The first point is that start, so that even a
 * single bucket is a line. Points above zero carry the income colour, below it the expense colour, each figure its sign.
 */
export function savedOption(
  labels: string[],
  totals: number[],
  steps: number[],
  text: { start: string; saved: string; step: string },
  size: { width: number; height: number },
  tk: ChartTokens,
  fmt: Formatters,
): EChartsCoreOption {
  const xs = [text.start, ...labels]
  const values = [0, ...totals]
  const f = figures(values.length, size.width, fmt)
  const colorOf = (v: number) => (v < 0 ? tk.expense : v > 0 ? tk.income : tk.text3)
  // Without room for every figure only the end result stands at its point; the others are in the tooltip
  const showAll = f.upright
  // A figure stands on the side the line does not take: below a low point, above any other (never below near the axis)
  const low = Math.min(0, ...values)
  const span = Math.max(...values) - low || 1
  const below = (i: number) => {
    const v = values[i]
    const isLow = values[i - 1] >= v && (i === values.length - 1 || values[i + 1] >= v)
    return isLow && (v - low) / span > 0.2
  }
  return {
    ...zeroFrame(xs, values, true, size.height, tk, fmt),
    grid: { left: 4, right: 28, top: 8, bottom: 4, outerBoundsMode: 'same', outerBoundsContain: 'axisLabel' },
    tooltip: {
      ...tooltipBase(tk),
      trigger: 'axis',
      axisPointer: { type: 'line', lineStyle: { color: tk.borderStrong, type: 'dashed' } },
      formatter: (params: unknown) => {
        const i = (params as { dataIndex: number }[])[0]?.dataIndex ?? 0
        if (values[i] === undefined) return ''
        const rows: TipRow[] = [{ color: colorOf(values[i]), label: text.saved, value: signed(values[i], fmt.money) }]
        if (i > 0) rows.push({ color: colorOf(steps[i - 1]), label: text.step, value: signed(steps[i - 1], fmt.money) })
        return tooltipHtml(xs[i], rows, tk)
      },
    },
    series: [
      {
        type: 'line',
        name: text.saved,
        symbol: 'circle',
        symbolSize: 9,
        lineStyle: { width: 2.5, color: tk.action },
        areaStyle: { color: withAlpha(tk.action, 0.16) },
        emphasis: { focus: 'none' },
        label: {
          ...figureStyle(tk),
          // A rim in the card colour keeps the figure readable where the line passes
          textBorderColor: tk.surface,
          textBorderWidth: 3,
          formatter: (p: { value: number }) => signed(p.value, f.room >= EXACT_FROM ? fmt.money : fmt.moneyRounded),
        },
        markLine: zeroLine(tk),
        data: values.map((v, i) => ({
          value: v,
          itemStyle: { color: colorOf(v), borderColor: tk.surface, borderWidth: 1 },
          label: {
            show: i > 0 && (showAll || i === values.length - 1),
            position: below(i) || (v < 0 && i === values.length - 1) ? 'bottom' : 'top',
            ...(i === values.length - 1 && !showAll ? { align: 'right' } : {}),
          },
        })),
      },
    ],
  }
}

/** Outline of the plus sign of "others", in a box from -1 to 1. */
export const CROSS_PATH = 'M-1,-0.35H-0.35V-1H0.35V-0.35H1V0.35H0.35V1H-0.35V0.35H-1Z'

export interface LineStyle {
  symbol: 'circle' | 'rect' | 'triangle' | 'diamond' | 'cross'
  hollow: boolean
  /** SVG dash array; empty = solid. */
  dash: number[]
}

const line = (symbol: LineStyle['symbol'], hollow: boolean, dash: number[] = []): LineStyle => ({ symbol, hollow, dash })

// Category colours can be equal, so every line also differs in symbol and stroke. One entry per own line, the last for "others".
export const LINE_STYLES: LineStyle[] = [
  line('circle', false), line('rect', false, [8, 4]), line('triangle', false, [2, 3]), line('diamond', false, [10, 3, 2, 3]),
  line('circle', true, [8, 4]), line('rect', true), line('triangle', true, [10, 3, 2, 3]), line('diamond', true, [2, 3]),
  line('cross', false, [16, 6]),
]

export interface ShownLine extends CategoryLine {
  label: string
  /** Colour with enough contrast on the card (categoryLines gives the user's colour). */
  stroke: string
  style: LineStyle
}

function symbolName({ symbol, hollow }: LineStyle): string {
  if (symbol === 'cross') return `path://${CROSS_PATH}`
  return hollow ? `empty${symbol[0].toUpperCase()}${symbol.slice(1)}` : symbol
}

/** One line per category over the period. `lines` holds the ones that are switched on. */
export function categoryLineOption(labels: string[], lines: ShownLine[], tk: ChartTokens, fmt: Formatters): EChartsCoreOption {
  return {
    backgroundColor: 'transparent',
    textStyle: { fontFamily: tk.font, color: tk.text2 },
    grid: { left: 4, right: 16, top: 12, bottom: 4, outerBoundsMode: 'same', outerBoundsContain: 'axisLabel' },
    xAxis: {
      type: 'category',
      data: labels,
      // A single bucket stands in the middle
      boundaryGap: labels.length === 1,
      axisTick: { show: false },
      axisLine: { lineStyle: { color: tk.border } },
      axisLabel: { color: tk.text3, fontFamily: tk.font, fontSize: tk.fontXs, hideOverlap: true },
    },
    yAxis: {
      type: 'value',
      min: 0,
      axisLabel: { color: tk.text3, fontFamily: tk.font, fontSize: tk.fontXs, formatter: (v: number) => fmt.moneyRounded(v) },
      splitLine: { lineStyle: { color: tk.border, type: 'dashed' } },
    },
    tooltip: {
      ...tooltipBase(tk),
      trigger: 'axis',
      axisPointer: { type: 'line', lineStyle: { color: tk.borderStrong, type: 'dashed' } },
      formatter: (params: unknown) => {
        const i = (params as { dataIndex: number }[])[0]?.dataIndex ?? 0
        if (labels[i] === undefined) return ''
        const rows = [...lines]
          .sort((a, b) => b.amounts[i] - a.amounts[i])
          .map((l) => ({ color: l.stroke, label: l.label, value: fmt.money(l.amounts[i]) }))
        return tooltipHtml(labels[i], rows, tk, undefined, 2)
      },
    },
    series: lines.map((l) => ({
      id: l.key,
      type: 'line',
      name: l.label,
      data: l.amounts,
      symbol: symbolName(l.style),
      symbolSize: (labels.length === 1 ? 13 : 9) + (l.style.symbol === 'cross' ? 2 : 0),
      showAllSymbol: true,
      lineStyle: { width: 2, color: l.stroke, type: l.style.dash.length ? l.style.dash : 'solid' },
      itemStyle: { color: l.stroke, borderColor: l.stroke, borderWidth: l.style.hollow ? 2 : 0 },
      emphasis: { focus: 'none' },
    })),
  }
}
