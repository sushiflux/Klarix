import { useId } from 'react'
import { useTranslation } from 'react-i18next'
import CategoryIcon from '../../components/shared/CategoryIcon'

interface Props {
  label: string
  value: string
  onChange: (icon: string) => void
  icons: readonly string[]
}

/** Symbol choice as a row of icon buttons (instead of a drop-down with raw icon names). */
export default function IconField({ label, value, onChange, icons }: Props) {
  const { t } = useTranslation('goals')
  const id = useId()
  return (
    <div className="cl-field" role="group" aria-labelledby={id}>
      <span id={id} className="cl-field-label">{label}</span>
      <div className="cl-pick-row">
        {icons.map((icon) => (
          <button
            key={icon}
            type="button"
            className="cl-pick-btn cl-pick-btn--icon"
            aria-pressed={value === icon}
            aria-label={t(`icons.${icon}`)}
            onClick={() => onChange(icon)}
          >
            <CategoryIcon icon={icon} size={20} />
          </button>
        ))}
      </div>
    </div>
  )
}
