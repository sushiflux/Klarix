import CategoryIcon from '../../components/shared/CategoryIcon'
import { FA_MAP } from './iconData'

/** Brand logos render as they are; general Material icon names go through CategoryIcon (icon-pack aware). */
export default function PmIcon({ icon, size = 20, color }: { icon: string; size?: number; color?: string }) {
  const Comp = FA_MAP[icon]
  if (Comp) return <Comp size={size} color={color ?? 'currentColor'} />
  return <CategoryIcon icon={icon} size={size} color={color} />
}
