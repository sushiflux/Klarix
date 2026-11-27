import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import type { Lender } from '../../api/lenders'
import Field from '../../components/form/Field'
import LoadingButton from '../../components/controls/LoadingButton'
import ErrorNotice from '../../components/feedback/ErrorNotice'
import CategoryIcon from '../../components/shared/CategoryIcon'
import { useFormValidation } from '../../hooks/useFormValidation'
import { maxLength, required } from '../../lib/rules'
import ColorField from './ColorField'
import IconChoice from './IconChoice'
import PreviewTile from './PreviewTile'
import { hexColorRule } from './colorRule'
import { LENDER_ICONS, getInitials, randomPresetColor } from './iconData'
import { splitServerError } from './serverErrors'

interface Props {
  lender?: Lender
  onSave: (name: string, icon: string, color: string) => Promise<void>
  onClose: () => void
}

const KNOWN_FIELDS = ['name', 'icon', 'color']

export default function LenderForm({ lender, onSave, onClose }: Props) {
  const { t } = useTranslation('categories')
  const [name, setName] = useState(lender?.name ?? '')
  const [icon, setIcon] = useState(lender?.icon ?? 'account_balance')
  const [color, setColor] = useState(() => lender?.color ?? randomPresetColor())
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [serverFields, setServerFields] = useState<Record<string, string>>({})

  const v = useFormValidation(
    { name: [required(), maxLength(200)], color: [required(), hexColorRule(t('form.colorInvalid'))] },
    { name, color },
  )

  const submit = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!v.attempt()) return
    setSaving(true)
    setError(null)
    setServerFields({})
    try {
      await onSave(name.trim(), icon, color)
      onClose()
    } catch (err) {
      const s = splitServerError(err, KNOWN_FIELDS)
      setServerFields(s.fields)
      setError(s.rest)
    } finally {
      setSaving(false)
    }
  }

  return (
    <form onSubmit={submit} noValidate className="cl-cm-form">
      <Field {...v.field('name')} label={t('form.name')} value={name} onChange={setName} autoFocus autoComplete="off" serverError={serverFields.name} />
      <ColorField binding={v.field('color')} value={color} onChange={setColor} serverError={serverFields.color} placeholder="#0ea5e9" />
      <div className="cl-field">
        <label>{t('form.icon')}</label>
        <div className="cl-cm-icon-groups">
          <div className="cl-section-label">{t('form.initials')}</div>
          <div className="cl-icon-picker">
            <IconChoice name={t('form.initialsPick')} active={icon === '__initials__'} color={color} onSelect={() => setIcon('__initials__')}>
              <span className="cl-cm-initials">{name.trim() ? getInitials(name) : 'ABC'}</span>
            </IconChoice>
          </div>
          <div className="cl-section-label">{t('form.general')}</div>
          <div className="cl-icon-picker">
            {LENDER_ICONS.map((ic) => (
              <IconChoice key={ic} name={ic} active={icon === ic} color={color} onSelect={() => setIcon(ic)}>
                <span className="material-icons" aria-hidden>{ic}</span>
              </IconChoice>
            ))}
          </div>
        </div>
        {serverFields.icon && <div className="cl-cm-server-msg">{serverFields.icon}</div>}
      </div>
      <PreviewTile icon={<CategoryIcon icon={icon} name={name} size={22} color={color} />} name={name} color={color} />
      {error != null && <ErrorNotice error={error} title={t('errors.saveLender')} />}
      <div className="cl-cm-form-actions">
        <button type="button" className="cl-btn cl-btn-ghost" onClick={onClose}>{t('form.cancel')}</button>
        <LoadingButton type="submit" className="cl-btn cl-btn-primary" loading={saving}>{t('form.save')}</LoadingButton>
      </div>
    </form>
  )
}
