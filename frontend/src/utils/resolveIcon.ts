// Übersetzt einen gespeicherten Material-Icon-Namen ins aktuell aktive Pack. Der kanonische
// Speicherraum bleibt IMMER Material Icons (siehe iconPackMapping.ts) — resolveIconName() ist die
// einzige Stelle, die diesen Namen für die Anzeige in ein anderes Pack übersetzt. Ein Wechsel
// zurück auf Material Icons braucht deshalb keine Rückübersetzung: der Rohwert war die ganze Zeit
// unverändert vorhanden.
import type { IconPackId } from '../data/iconPacks'
import { ICON_PACKS } from '../data/iconPacks'
import { ICON_MAPPING } from '../data/iconPackMapping'

export function resolveIconName(materialName: string, pack: IconPackId): string {
  if (pack === 'material' || pack === 'material-symbols') return materialName
  const mapped = ICON_MAPPING[materialName]?.[pack]
  return mapped ?? ICON_PACKS[pack].fallbackName
}
