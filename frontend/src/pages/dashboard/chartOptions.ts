import type { EChartsCoreOption } from 'echarts/core'
import { escapeHtml, withAlpha, type ChartTokens } from '../../components/charts/chartTokens'
import type { Formatters } from './format'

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
function tooltipHtml(title: string, rows: TipRow[], tk: ChartTokens, note?: string): string {
  const head = `<div style="padding:6px 10px;background:${tk.surface2};color:${tk.text};border-bottom:1px solid ${tk.border};font-weight:500">${escapeHtml(title)}` +
    (note ? `<span style="margin-left:8px;font-weight:400;color:${tk.text3}">${escapeHtml(note)}</span>` : '') + `</div>`
  const body = rows
    .map(
      (r) =>
        `<div style="display:flex;align-items:center;gap:8px;padding:5px 10px">` +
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
