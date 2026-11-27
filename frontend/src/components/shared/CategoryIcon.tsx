// Zentrale Render-Komponente für jedes Icon aus Nutzerdaten (Kategorie/Zahlungsart/Kreditgeber/
// Sparziel) — ersetzt die früher überall verstreuten <span className="material-icons">{icon}</span>.
// Nutzt automatisch das aktuell im Profil gewählte Icon-Pack (IconPackContext) und übersetzt den
// gespeicherten Material-Icon-Namen dorthin (resolveIcon.ts). Statische UI-Chrome-Icons (feste
// Strings wie "arrow_back", KPI-Karten-Icons) bleiben bewusst hartcodiertes material-icons und
// werden NICHT über diese Komponente gerendert.
import { useIconPack } from '../../context/IconPackContext'
import { ICON_PACKS } from '../../data/iconPacks'
import { resolveIconName } from '../../utils/resolveIcon'

interface Props {
  icon: string
  size?: number
  color?: string
  // Nur für den Lender-Sonderfall '__initials__' relevant — Namensinitialen statt Icon.
  name?: string
}

function getInitials(name: string): string {
  const words = name.trim().split(/\s+/).filter(Boolean)
  if (words.length >= 2) return words.slice(0, 2).map(w => w[0].toUpperCase()).join('')
  return name.slice(0, 3).toUpperCase()
}

export default function CategoryIcon({ icon, size = 20, color, name }: Props) {
  const { iconPack } = useIconPack()

  if (icon === '__initials__') {
    // Pack-unabhängig — Initialen sind kein Icon-Name, der übersetzt werden könnte, und sollen in
    // jedem Pack gleich aussehen.
    const initials = getInitials(name || '??')
    return (
      <span style={{ fontSize: size * (initials.length > 2 ? 0.42 : 0.5), fontWeight: 600, color: color ?? 'currentColor', letterSpacing: '-0.03em', lineHeight: 1 }}>
        {initials}
      </span>
    )
  }

  const resolved = resolveIconName(icon, iconPack)
  return <>{ICON_PACKS[iconPack].render(resolved, { size, color })}</>
}
