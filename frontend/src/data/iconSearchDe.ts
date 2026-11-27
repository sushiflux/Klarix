// Deutsch → Suchbegriffe für die Material-Icons-Namen (die selbst nur englisch sind).
// Kuratiert für Finanz-/Alltags-Kategorien, Kreditgeber und Zahlungsarten — kein
// Anspruch auf Vollständigkeit, erweiterbar bei Bedarf.
const DE_TO_EN: Record<string, string[]> = {
  kredit:        ['credit', 'account_balance', 'money'],
  darlehen:      ['credit', 'account_balance'],
  bank:          ['account_balance', 'bank'],
  geld:          ['money', 'euro', 'payments', 'cash'],
  auto:          ['car', 'directions_car'],
  wagen:         ['car', 'directions_car'],
  fahrzeug:      ['car', 'directions_car'],
  haus:          ['home', 'house'],
  wohnung:       ['home', 'apartment'],
  miete:         ['home', 'apartment', 'rent'],
  sport:         ['sports', 'fitness'],
  fitness:       ['fitness_center', 'sports'],
  essen:         ['restaurant', 'food', 'dining'],
  lebensmittel:  ['shopping_cart', 'grocery', 'food'],
  einkaufen:     ['shopping', 'shopping_cart', 'shopping_bag'],
  restaurant:    ['restaurant', 'dining'],
  reise:         ['flight', 'travel', 'luggage'],
  urlaub:        ['flight', 'beach', 'travel'],
  flug:          ['flight', 'airplane'],
  gesundheit:    ['health', 'hospital', 'medical'],
  arzt:          ['medical', 'hospital', 'doctor'],
  apotheke:      ['pharmacy', 'medication'],
  versicherung:  ['shield', 'security', 'policy', 'health_and_safety'],
  arbeit:        ['work', 'business'],
  job:           ['work', 'business_center'],
  gehalt:        ['payments', 'money', 'work'],
  freizeit:      ['sports_esports', 'celebration', 'weekend'],
  unterhaltung:  ['movie', 'theaters', 'sports_esports'],
  film:          ['movie', 'theaters'],
  musik:         ['music_note', 'audiotrack'],
  bildung:       ['school', 'education'],
  schule:        ['school'],
  studium:       ['school', 'university'],
  kind:          ['child_care', 'baby'],
  kinder:        ['child_care', 'family_restroom'],
  haustier:      ['pets'],
  tier:          ['pets'],
  strom:         ['electric_bolt', 'bolt'],
  energie:       ['electric_bolt', 'bolt', 'solar_power'],
  wasser:        ['water_drop', 'water'],
  internet:      ['wifi', 'router'],
  telefon:       ['phone', 'smartphone'],
  handy:         ['smartphone', 'phone_android'],
  computer:      ['computer', 'laptop'],
  technik:       ['devices', 'computer'],
  spende:        ['volunteer_activism', 'favorite'],
  geschenk:      ['card_giftcard', 'gift'],
  transport:     ['directions_car', 'train', 'local_shipping'],
  zug:           ['train', 'directions_railway'],
  bus:           ['directions_bus'],
  fahrrad:       ['pedal_bike', 'directions_bike'],
  tanken:        ['local_gas_station', 'gas'],
  benzin:        ['local_gas_station', 'gas'],
  bar:           ['local_bar', 'nightlife'],
  kaffee:        ['coffee', 'local_cafe'],
  kleidung:      ['checkroom', 'shopping_bag'],
  moebel:        ['chair', 'weekend'],
  garten:        ['yard', 'grass', 'park'],
  bau:           ['construction', 'build'],
  handwerk:      ['construction', 'build', 'handyman'],
  sparen:        ['savings', 'account_balance_wallet'],
  ziel:          ['flag', 'stars'],
  sonstiges:     ['more_horiz', 'category'],
  unbekannt:     ['help', 'question_mark'],
  buero:         ['work', 'business_center'],
  karte:         ['credit_card', 'card'],
  bargeld:       ['payments', 'money', 'cash'],
  ueberweisung:  ['payments', 'account_balance', 'swap_horiz'],
  lastschrift:   ['account_balance', 'sync_alt'],
}

// Auch ohne Umlaute erreichbar machen (ä/ö/ü/ß-Varianten der Keys).
const NORMALIZE: Record<string, string> = { ä: 'ae', ö: 'oe', ü: 'ue', ß: 'ss' }
const deAscii = (s: string) => s.toLowerCase().replace(/[äöüß]/g, c => NORMALIZE[c] ?? c)

const LOOKUP: Record<string, string[]> = {}
for (const [de, en] of Object.entries(DE_TO_EN)) {
  LOOKUP[deAscii(de)] = en
}

// Liefert zusätzliche englische Suchbegriffe für ein deutsches Wort/Fragment im Text —
// z. B. "kredit" im Kategorienamen "Kredit-Rate" löst auch 'credit' als Suchbegriff aus.
export function germanSearchTerms(text: string): string[] {
  const norm = deAscii(text)
  const words = norm.split(/[^a-z]+/).filter(Boolean)
  const terms = new Set<string>()
  for (const w of words) {
    const hit = LOOKUP[w]
    if (hit) hit.forEach(t => terms.add(t))
    // Auch Teilwort-Treffer zulassen (z. B. "kredite" enthält "kredit").
    for (const key of Object.keys(LOOKUP)) {
      if (w.length >= 4 && (w.includes(key) || key.includes(w))) {
        LOOKUP[key]!.forEach(t => terms.add(t))
      }
    }
  }
  return [...terms]
}
