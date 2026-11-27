import { useMemo, useState, type CSSProperties } from 'react'
import { useTranslation } from 'react-i18next'
import { Search } from 'lucide-react'
import ALL_ICON_NAMES from '../../data/materialIconNames.json'
import { germanSearchTerms } from '../../data/iconSearchDe'

const MAX_RESULTS = 120

function search(query: string): string[] {
  const q = query.trim().toLowerCase().replace(/\s+/g, '_')
  if (!q) return ALL_ICON_NAMES as string[]

  const terms = new Set([q, ...germanSearchTerms(query)])
  const matches = new Set<string>()
  for (const name of ALL_ICON_NAMES as string[]) {
    for (const t of terms) {
      if (name.includes(t)) { matches.add(name); break }
    }
  }
  return [...matches]
}

// nameHint: the category / lender / payment-method name from which icon suggestions are derived automatically (German terms through
// iconSearchDe.ts, e.g. "Kredit" also finds "credit"). As long as the user has not touched the icon search, the effective search
// term is derived straight from nameHint (no effect needed); as soon as they type, their text takes over.
export default function MaterialIconPicker({ value, onChange, activeColor, nameHint }: {
  value: string
  onChange: (icon: string) => void
  activeColor?: string
  nameHint?: string
}) {
  const { t } = useTranslation('shared')
  const [manualQuery, setManualQuery] = useState<string | null>(null)
  const query = manualQuery ?? nameHint ?? ''

  const results = useMemo(() => search(query).slice(0, MAX_RESULTS), [query])

  return (
    <div className="cl-icon-picker-wrap">
      <div className="cl-icon-picker-search">
        <Search size={14} aria-hidden />
        <input
          type="text"
          className="cl-icon-picker-input"
          aria-label={t('icons.searchLabel')}
          placeholder={t('icons.searchPlaceholder')}
          value={query}
          onChange={(e) => setManualQuery(e.target.value)}
        />
        {manualQuery !== null && nameHint && (
          <button type="button" className="cl-icon-picker-reset" onClick={() => setManualQuery(null)}>
            {t('icons.suggestion')}
          </button>
        )}
      </div>
      <div className="cl-icon-picker" role="group" aria-label={t('icons.group')}>
        {results.length === 0 ? (
          <div className="cl-icon-picker-empty">{t('icons.none')}</div>
        ) : results.map((ic) => (
          <button
            key={ic}
            type="button"
            aria-label={ic.replace(/_/g, ' ')}
            aria-pressed={value === ic}
            className={`cl-icon-picker-btn${value === ic ? ' active' : ''}`}
            style={value === ic && activeColor ? ({ '--pick-color': activeColor } as CSSProperties) : undefined}
            onClick={() => onChange(ic)}
          >
            <span className="material-icons" aria-hidden>{ic}</span>
          </button>
        ))}
      </div>
      {results.length === MAX_RESULTS && <div className="cl-icon-picker-limit">{t('icons.limit', { count: MAX_RESULTS })}</div>}
    </div>
  )
}
