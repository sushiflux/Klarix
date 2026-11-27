// Kuratierte Mapping-Tabelle: Schlüssel = der in der DB gespeicherte Material-Icon-Ligatur-Name
// (der einzige Namensraum, in dem Icon-Namen jemals gespeichert werden — siehe resolveIcon.ts),
// Wert = pro Nicht-Material-Pack der äquivalente native Name. Fehlt ein Eintrag für ein Pack,
// greift dessen IconPackDef.fallbackName (generisches Platzhalter-Icon), das ist laut Anforderung
// explizit akzeptiert und erwartet für exotische, frei gesuchte Icons.
//
// Volle Abdeckung von materialIconNames.json (2122 Einträge) ist nicht das Ziel — kuratiert sind
// nur: PM_MI_ICONS/LENDER_ICONS (Categories.tsx), die Standard-Kategorien aus
// backend/Data/DatabaseSeeder.cs, und die Icons, die über die deutschen Suchbegriffe in
// iconSearchDe.ts am wahrscheinlichsten frei ausgewählt werden.
import type { IconPackId } from './iconPacks'

type NonMaterialPack = Exclude<IconPackId, 'material' | 'material-symbols'>

export const ICON_MAPPING: Record<string, Partial<Record<NonMaterialPack, string>>> = {
  // — Seed-Standardkategorien (backend/Data/DatabaseSeeder.cs) —
  help:             { lucide: 'HelpCircle', phosphor: 'Question', 'fa-solid': 'FaQuestion' },
  payments:         { lucide: 'Banknote', phosphor: 'Money', 'fa-solid': 'FaMoneyBillWave' },
  work:             { lucide: 'Briefcase', phosphor: 'Briefcase', 'fa-solid': 'FaBriefcase' },
  shopping_cart:    { lucide: 'ShoppingCart', phosphor: 'ShoppingCartSimple', 'fa-solid': 'FaShoppingCart' },
  home:             { lucide: 'Home', phosphor: 'House', 'fa-solid': 'FaHome' },
  directions_car:   { lucide: 'Car', phosphor: 'Car', 'fa-solid': 'FaCar' },
  restaurant:       { lucide: 'Utensils', phosphor: 'ForkKnife', 'fa-solid': 'FaUtensils' },
  movie:            { lucide: 'Film', phosphor: 'FilmSlate', 'fa-solid': 'FaFilm' },
  local_hospital:   { lucide: 'HeartPulse', phosphor: 'Heartbeat', 'fa-solid': 'FaHeartbeat' },
  more_horiz:       { lucide: 'HelpCircle', phosphor: 'Question', 'fa-solid': 'FaQuestion' },

  // — PM_MI_ICONS (Zahlungsarten, Categories.tsx) —
  credit_card:           { lucide: 'CreditCard', phosphor: 'CreditCard', 'fa-solid': 'FaCreditCard' },
  account_balance:       { lucide: 'Landmark', phosphor: 'Bank', 'fa-solid': 'FaLandmark' },
  account_balance_wallet: { lucide: 'Wallet', phosphor: 'Wallet', 'fa-solid': 'FaWallet' },
  local_atm:             { lucide: 'Banknote', phosphor: 'Money', 'fa-solid': 'FaMoneyBillWave' },
  contactless:           { lucide: 'CreditCard', phosphor: 'CreditCard', 'fa-solid': 'FaCreditCard' },
  savings:               { lucide: 'PiggyBank', phosphor: 'PiggyBank', 'fa-solid': 'FaPiggyBank' },
  smartphone:            { lucide: 'Smartphone', phosphor: 'DeviceMobile', 'fa-solid': 'FaMobileAlt' },
  qr_code_2:             { lucide: 'Smartphone', phosphor: 'DeviceMobile', 'fa-solid': 'FaMobileAlt' },
  currency_exchange:     { lucide: 'ArrowLeftRight', phosphor: 'ArrowsLeftRight', 'fa-solid': 'FaExchangeAlt' },
  receipt_long:          { lucide: 'Receipt', phosphor: 'Receipt', 'fa-solid': 'FaReceipt' },
  euro:                  { lucide: 'Banknote', phosphor: 'Money', 'fa-solid': 'FaMoneyBillWave' },
  attach_money:          { lucide: 'Banknote', phosphor: 'Money', 'fa-solid': 'FaMoneyBillWave' },

  // — LENDER_ICONS (Kreditgeber, Categories.tsx) —
  apartment:             { lucide: 'Home', phosphor: 'House', 'fa-solid': 'FaHome' },
  business:              { lucide: 'Briefcase', phosphor: 'Briefcase', 'fa-solid': 'FaBriefcase' },
  real_estate_agent:     { lucide: 'Home', phosphor: 'House', 'fa-solid': 'FaHome' },
  corporate_fare:        { lucide: 'Building2', phosphor: 'Buildings', 'fa-solid': 'FaBuilding' },
  store:                 { lucide: 'Building2', phosphor: 'Buildings', 'fa-solid': 'FaBuilding' },
  domain:                { lucide: 'Building2', phosphor: 'Buildings', 'fa-solid': 'FaBuilding' },

  // — Deutsche Suchbegriffe (iconSearchDe.ts) — häufig frei gewählte Icons —
  flight:                { lucide: 'Plane', phosphor: 'Airplane', 'fa-solid': 'FaPlane' },
  school:                { lucide: 'GraduationCap', phosphor: 'GraduationCap', 'fa-solid': 'FaGraduationCap' },
  child_care:            { lucide: 'Baby', phosphor: 'Baby', 'fa-solid': 'FaBaby' },
  pets:                  { lucide: 'PawPrint', phosphor: 'Paw', 'fa-solid': 'FaPaw' },
  electric_bolt:         { lucide: 'Zap', phosphor: 'Lightning', 'fa-solid': 'FaBolt' },
  water_drop:            { lucide: 'Droplet', phosphor: 'Drop', 'fa-solid': 'FaTint' },
  wifi:                  { lucide: 'Wifi', phosphor: 'WifiHigh', 'fa-solid': 'FaWifi' },
  phone:                 { lucide: 'Smartphone', phosphor: 'DeviceMobile', 'fa-solid': 'FaMobileAlt' },
  phone_android:         { lucide: 'Smartphone', phosphor: 'DeviceMobile', 'fa-solid': 'FaMobileAlt' },
  computer:              { lucide: 'Laptop', phosphor: 'Laptop', 'fa-solid': 'FaLaptop' },
  devices:               { lucide: 'Laptop', phosphor: 'Laptop', 'fa-solid': 'FaLaptop' },
  laptop:                { lucide: 'Laptop', phosphor: 'Laptop', 'fa-solid': 'FaLaptop' },
  card_giftcard:         { lucide: 'Gift', phosphor: 'Gift', 'fa-solid': 'FaGift' },
  volunteer_activism:    { lucide: 'HandCoins', phosphor: 'HandCoins', 'fa-solid': 'FaHandHoldingUsd' },
  directions_railway:    { lucide: 'Train', phosphor: 'Train', 'fa-solid': 'FaTrain' },
  train:                 { lucide: 'Train', phosphor: 'Train', 'fa-solid': 'FaTrain' },
  directions_bus:        { lucide: 'Bus', phosphor: 'Bus', 'fa-solid': 'FaBus' },
  directions_bike:       { lucide: 'Bike', phosphor: 'Bicycle', 'fa-solid': 'FaBicycle' },
  pedal_bike:            { lucide: 'Bike', phosphor: 'Bicycle', 'fa-solid': 'FaBicycle' },
  local_gas_station:     { lucide: 'Fuel', phosphor: 'GasPump', 'fa-solid': 'FaGasPump' },
  local_bar:             { lucide: 'Wine', phosphor: 'Wine', 'fa-solid': 'FaWineGlass' },
  local_cafe:            { lucide: 'Coffee', phosphor: 'Coffee', 'fa-solid': 'FaCoffee' },
  checkroom:             { lucide: 'Shirt', phosphor: 'TShirt', 'fa-solid': 'FaTshirt' },
  chair:                 { lucide: 'Armchair', phosphor: 'Armchair', 'fa-solid': 'FaChair' },
  yard:                  { lucide: 'Trees', phosphor: 'Tree', 'fa-solid': 'FaTree' },
  construction:          { lucide: 'Hammer', phosphor: 'Hammer', 'fa-solid': 'FaHammer' },
  handyman:              { lucide: 'Hammer', phosphor: 'Hammer', 'fa-solid': 'FaHammer' },
  flag:                  { lucide: 'Flag', phosphor: 'Flag', 'fa-solid': 'FaFlag' },
  category:              { lucide: 'HelpCircle', phosphor: 'Question', 'fa-solid': 'FaQuestion' },
  question_mark:         { lucide: 'HelpCircle', phosphor: 'Question', 'fa-solid': 'FaQuestion' },
  shield:                { lucide: 'Shield', phosphor: 'ShieldCheck', 'fa-solid': 'FaShieldAlt' },
  health_and_safety:     { lucide: 'Shield', phosphor: 'ShieldCheck', 'fa-solid': 'FaShieldAlt' },
  music_note:            { lucide: 'Music', phosphor: 'MusicNote', 'fa-solid': 'FaMusic' },
  audiotrack:            { lucide: 'Music', phosphor: 'MusicNote', 'fa-solid': 'FaMusic' },
  sync_alt:              { lucide: 'ArrowLeftRight', phosphor: 'ArrowsLeftRight', 'fa-solid': 'FaExchangeAlt' },
  swap_horiz:            { lucide: 'ArrowLeftRight', phosphor: 'ArrowsLeftRight', 'fa-solid': 'FaExchangeAlt' },

  // — Sparziele (Goals.tsx: ICON_OPTIONS) —
  favorite:              { lucide: 'Heart', phosphor: 'Heart', 'fa-solid': 'FaHeart' },
  beach_access:          { lucide: 'Umbrella', phosphor: 'Umbrella', 'fa-solid': 'FaUmbrellaBeach' },
  star:                  { lucide: 'Star', phosphor: 'Star', 'fa-solid': 'FaStar' },
}
