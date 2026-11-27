// Zentrale Icon-Pack-Registry — ein "Pack" definiert, mit welcher Icon-Bibliothek Kategorie-/
// Zahlungsart-/Kreditgeber-/Sparziel-Icons app-weit gerendert werden. Gespeicherte Icon-Namen
// (Category.icon usw.) sind IMMER Material-Icon-Ligatur-Namen, unabhängig vom aktiven Pack — die
// Übersetzung in ein anderes Pack passiert rein beim Rendern über resolveIcon.ts, siehe dort für
// die Begründung (Material bleibt kanonischer Speicherraum).
import { createElement, type ComponentType, type ReactNode } from 'react'
import {
  Home, ShoppingCart, Car, Utensils, Film, HeartPulse, Briefcase, Landmark,
  Wallet, CreditCard, Banknote, Plane, GraduationCap, Baby, PawPrint, Zap,
  Droplet, Wifi, Smartphone, Laptop, Gift, HandCoins, Train, Bus, Bike, Fuel,
  Wine, Coffee, Shirt, Armchair, Trees, Hammer, PiggyBank, Flag, HelpCircle,
  Building2, Receipt, Shield, Music, ArrowLeftRight, Heart, Umbrella, Star,
} from 'lucide-react'
import {
  House, ShoppingCartSimple, Car as PhCar, ForkKnife, FilmSlate, Heartbeat,
  Briefcase as PhBriefcase, Bank, Wallet as PhWallet, CreditCard as PhCreditCard,
  Money, Airplane, GraduationCap as PhGraduationCap, Baby as PhBaby, PawPrint as PhPawPrint, Lightning,
  Drop, WifiHigh, DeviceMobile, Laptop as PhLaptop, Gift as PhGift, HandCoins as PhHandCoins,
  Train as PhTrain, Bus as PhBus, Bicycle, GasPump, Wine as PhWine, Coffee as PhCoffee,
  TShirt, Armchair as PhArmchair, Tree, Hammer as PhHammer, PiggyBank as PhPiggyBank,
  Flag as PhFlag, Question, Buildings, Receipt as PhReceipt, ShieldCheck, MusicNote,
  ArrowsLeftRight, Heart as PhHeart, Umbrella as PhUmbrella, Star as PhStar,
} from '@phosphor-icons/react'
import type { Icon as PhIcon } from '@phosphor-icons/react'
import {
  FaHome, FaShoppingCart, FaCar, FaUtensils, FaFilm, FaHeartbeat, FaBriefcase,
  FaLandmark, FaWallet, FaCreditCard, FaMoneyBillWave, FaPlane, FaGraduationCap,
  FaBaby, FaPaw, FaBolt, FaTint, FaWifi, FaMobileAlt, FaLaptop, FaGift, FaHandHoldingUsd,
  FaTrain, FaBus, FaBicycle, FaGasPump, FaWineGlass, FaCoffee, FaTshirt, FaChair,
  FaTree, FaHammer, FaPiggyBank, FaFlag, FaQuestion, FaBuilding, FaReceipt, FaShieldAlt,
  FaMusic, FaExchangeAlt, FaHeart, FaUmbrellaBeach, FaStar,
} from 'react-icons/fa'

export type IconPackId = 'material' | 'material-symbols' | 'lucide' | 'phosphor' | 'fa-solid'

export interface RenderOpts { size: number; color?: string }

export interface IconPackDef {
  id: IconPackId
  label: string
  render: (name: string, opts: RenderOpts) => ReactNode
  fallbackName: string
}

type LucideIcon = ComponentType<{ size?: number; color?: string }>

// Lucide-Lookup — Schlüssel sind die von resolveIcon.ts gelieferten pack-nativen Namen
// (siehe iconPackMapping.ts), nicht die rohen Material-Namen.
const LUCIDE_MAP: Record<string, LucideIcon> = {
  Home, ShoppingCart, Car, Utensils, Film, HeartPulse, Briefcase, Landmark,
  Wallet, CreditCard, Banknote, Plane, GraduationCap, Baby, PawPrint, Zap,
  Droplet, Wifi, Smartphone, Laptop, Gift, HandCoins, Train, Bus, Bike, Fuel,
  Wine, Coffee, Shirt, Armchair, Trees, Hammer, PiggyBank, Flag, HelpCircle,
  Building2, Receipt, Shield, Music, ArrowLeftRight, Heart, Umbrella, Star,
}

const PHOSPHOR_MAP: Record<string, PhIcon> = {
  House, ShoppingCartSimple, Car: PhCar, ForkKnife, FilmSlate, Heartbeat,
  Briefcase: PhBriefcase, Bank, Wallet: PhWallet, CreditCard: PhCreditCard,
  Money, Airplane, GraduationCap: PhGraduationCap, Baby: PhBaby, PawPrint: PhPawPrint, Lightning,
  Drop, WifiHigh, DeviceMobile, Laptop: PhLaptop, Gift: PhGift, HandCoins: PhHandCoins,
  Train: PhTrain, Bus: PhBus, Bicycle, GasPump, Wine: PhWine, Coffee: PhCoffee,
  TShirt, Armchair: PhArmchair, Tree, Hammer: PhHammer, PiggyBank: PhPiggyBank,
  Flag: PhFlag, Question, Buildings, Receipt: PhReceipt, ShieldCheck, MusicNote,
  ArrowsLeftRight, Heart: PhHeart, Umbrella: PhUmbrella, Star: PhStar,
}

type FaIcon = ComponentType<{ size?: number; color?: string }>

const FA_SOLID_MAP: Record<string, FaIcon> = {
  FaHome, FaShoppingCart, FaCar, FaUtensils, FaFilm, FaHeartbeat, FaBriefcase,
  FaLandmark, FaWallet, FaCreditCard, FaMoneyBillWave, FaPlane, FaGraduationCap,
  FaBaby, FaPaw, FaBolt, FaTint, FaWifi, FaMobileAlt, FaLaptop, FaGift, FaHandHoldingUsd,
  FaTrain, FaBus, FaBicycle, FaGasPump, FaWineGlass, FaCoffee, FaTshirt, FaChair,
  FaTree, FaHammer, FaPiggyBank, FaFlag, FaQuestion, FaBuilding, FaReceipt, FaShieldAlt,
  FaMusic, FaExchangeAlt, FaHeart, FaUmbrellaBeach, FaStar,
}

function reactIconRender(map: Record<string, ComponentType<{ size?: number; color?: string }>>, fallback: string) {
  return (name: string, { size, color }: RenderOpts): ReactNode => {
    const Comp = map[name] ?? map[fallback]
    if (!Comp) return null
    return createElement(Comp, { size, color: color ?? 'currentColor' })
  }
}

export const ICON_PACKS: Record<IconPackId, IconPackDef> = {
  material: {
    id: 'material',
    label: 'Material Icons',
    fallbackName: 'help',
    render: (name, { size, color }) => createElement('span', { className: 'material-icons', style: { fontSize: size, color } }, name),
  },
  'material-symbols': {
    id: 'material-symbols',
    label: 'Material Symbols',
    fallbackName: 'help',
    render: (name, { size, color }) => createElement('span', { className: 'material-symbols-outlined', style: { fontSize: size, color } }, name),
  },
  lucide: {
    id: 'lucide',
    label: 'Lucide',
    fallbackName: 'HelpCircle',
    render: reactIconRender(LUCIDE_MAP, 'HelpCircle'),
  },
  phosphor: {
    id: 'phosphor',
    label: 'Phosphor',
    fallbackName: 'Question',
    render: (name, { size, color }) => {
      const Comp = PHOSPHOR_MAP[name] ?? PHOSPHOR_MAP.Question
      if (!Comp) return null
      return createElement(Comp, { size, color: color ?? 'currentColor', weight: 'regular' })
    },
  },
  'fa-solid': {
    id: 'fa-solid',
    label: 'Font Awesome',
    fallbackName: 'FaQuestion',
    render: reactIconRender(FA_SOLID_MAP, 'FaQuestion'),
  },
}
