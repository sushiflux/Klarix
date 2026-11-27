import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import type { PaymentMethod } from '../../api/paymentMethods'
import Field from '../../components/form/Field'
import LoadingButton from '../../components/controls/LoadingButton'
import ErrorNotice from '../../components/feedback/ErrorNotice'
import { useFormValidation } from '../../hooks/useFormValidation'
import { maxLength, required } from '../../lib/rules'
import ColorField from './ColorField'
import IconChoice from './IconChoice'
import PmIcon from './PmIcon'
import PreviewTile from './PreviewTile'
import { hexColorRule } from './colorRule'
import { FA_MAP, PM_FA_ICONS, PM_MI_ICONS, randomPresetColor } from './iconData'
import { splitServerError } from './serverErrors'

interface Props {
  pm?: PaymentMethod
  onSave: (name: string, icon: string, color: string) => Promise<void>
  onClose: () => void
}

const KNOWN_FIELDS = ['name', 'icon', 'color']

export default function PaymentMethodForm({ pm, onSave, onClose }: Props) {
  const { t } = useTranslation('categories')
  const [name, setName] = useState(pm?.name ?? '')
  const [icon, setIcon] = useState(pm?.icon ?? 'credit_card')
  const [color, setColor] = useState(() => pm?.color ?? randomPresetColor())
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
      <ColorField binding={v.field('color')} value={color} onChange={setColor} serverError={serverFields.color} placeholder="#6366f1" />
      <div className="cl-field">
        <label>{t('form.icon')}</label>
        <div className="cl-cm-icon-groups">
          <div className="cl-section-label">{t('form.general')}</div>
          <div className="cl-icon-picker">
            {PM_MI_ICONS.map((ic) => (
              <IconChoice key={ic} name={ic} active={icon === ic} color={color} onSelect={() => setIcon(ic)}>
                <span className="material-icons" aria-hidden>{ic}</span>
              </IconChoice>
            ))}
          </div>
          <div className="cl-section-label">{t('form.brands')}</div>
          <div className="cl-icon-picker">
            {PM_FA_ICONS.map((ic) => {
              const Comp = FA_MAP[ic]
              return (
                <IconChoice key={ic} name={ic} active={icon === ic} color={color} onSelect={() => setIcon(ic)}>
                  {Comp && <Comp size={20} />}
                </IconChoice>
              )
            })}
          </div>
        </div>
        {serverFields.icon && <div className="cl-cm-server-msg">{serverFields.icon}</div>}
      </div>
      <PreviewTile icon={<PmIcon icon={icon} size={22} color={color} />} name={name} color={color} />
      {error != null && <ErrorNotice error={error} title={t('errors.savePm')} />}
      <div className="cl-cm-form-actions">
        <button type="button" className="cl-btn cl-btn-ghost" onClick={onClose}>{t('form.cancel')}</button>
        <LoadingButton type="submit" className="cl-btn cl-btn-primary" loading={saving}>{t('form.save')}</LoadingButton>
      </div>
    </form>
  )
}
