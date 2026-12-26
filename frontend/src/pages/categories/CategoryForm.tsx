import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import * as catApi from '../../api/categories'
import Field from '../../components/form/Field'
import LoadingButton from '../../components/controls/LoadingButton'
import ErrorNotice from '../../components/feedback/ErrorNotice'
import MaterialIconPicker from '../../components/shared/MaterialIconPicker'
import CategoryIcon from '../../components/shared/CategoryIcon'
import { useFormValidation } from '../../hooks/useFormValidation'
import { maxLength, required } from '../../lib/rules'
import { nextColor } from '../../lib/nextColor'
import ColorField from './ColorField'
import PreviewTile from './PreviewTile'
import { hexColorRule } from './colorRule'
import { splitServerError } from './serverErrors'
import { CM_FORM, CM_FORM_ACTIONS, CM_SERVER_MSG } from './classes'

type Cat = catApi.Category

interface Props {
  cat?: Cat
  categories: Cat[]
  /** Pre-selected parent for "Neue Unterkategorie" from the right-hand panel. */
  defaultParentId?: number | null
  onSave: (data: catApi.CategoryInput) => Promise<void>
  onClose: () => void
}

const KNOWN_FIELDS = ['name', 'color', 'icon', 'parentCategoryId']

export default function CategoryForm({ cat, categories, defaultParentId, onSave, onClose }: Props) {
  const { t } = useTranslation('categories')
  const [form, setForm] = useState<catApi.CategoryInput>(() => ({
    name: cat?.name ?? '',
    color: cat?.color ?? nextColor(categories.map((c) => c.color)),
    icon: cat?.icon ?? 'receipt',
    isDefault: false,
    parentCategoryId: cat?.parentCategoryId ?? defaultParentId ?? null,
  }))
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [serverFields, setServerFields] = useState<Record<string, string>>({})
  const set = <K extends keyof catApi.CategoryInput>(k: K, v: catApi.CategoryInput[K]) => setForm((f) => ({ ...f, [k]: v }))

  const v = useFormValidation(
    { name: [required(), maxLength(200)], color: [required(), hexColorRule(t('form.colorInvalid'))] },
    { name: form.name, color: form.color },
  )

  // Every main category may be a parent (two levels only); the edited category cannot be its own parent.
  const parentOptions = categories.filter((c) => !c.parentCategoryId && c.id !== cat?.id)
  // A category that has children of its own cannot become a child (the server refuses it with the same reason).
  const hasChildren = !!cat && categories.some((c) => c.parentCategoryId === cat.id)

  const submit = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!v.attempt()) return
    setSaving(true)
    setError(null)
    setServerFields({})
    try {
      await onSave({ ...form, name: form.name.trim() })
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
    <form onSubmit={submit} noValidate className={CM_FORM}>
      <Field {...v.field('name')} label={t('form.name')} value={form.name} onChange={(x) => set('name', x)} autoFocus autoComplete="off" serverError={serverFields.name} />
      <div className="cl-field">
        <label htmlFor="cl-cm-parent">{t('form.parent')}</label>
        <select
          id="cl-cm-parent"
          className="cl-input"
          value={form.parentCategoryId ?? ''}
          disabled={hasChildren}
          aria-describedby={hasChildren ? 'cl-cm-parent-note' : undefined}
          onChange={(e) => set('parentCategoryId', e.target.value ? parseInt(e.target.value, 10) : null)}
        >
          <option value="">{t('form.parentNone')}</option>
          {parentOptions.map((p) => (
            <option key={p.id} value={p.id}>{p.name}</option>
          ))}
        </select>
        {hasChildren && <div id="cl-cm-parent-note" className="cl-field-hint">{t('form.parentLockedChildren')}</div>}
        {serverFields.parentCategoryId && <div className={CM_SERVER_MSG}>{serverFields.parentCategoryId}</div>}
      </div>
      <ColorField binding={v.field('color')} value={form.color} onChange={(x) => set('color', x)} serverError={serverFields.color} placeholder="#51c273" />
      <div className="cl-field">
        <label>{t('form.icon')}</label>
        <MaterialIconPicker value={form.icon} onChange={(ic) => set('icon', ic)} activeColor={form.color} nameHint={form.name} />
        {serverFields.icon && <div className={CM_SERVER_MSG}>{serverFields.icon}</div>}
      </div>
      <PreviewTile icon={<CategoryIcon icon={form.icon} color={form.color} size={22} />} name={form.name} color={form.color} />
      {error != null && <ErrorNotice error={error} title={t('errors.saveCategory')} />}
      <div className={CM_FORM_ACTIONS}>
        <button type="button" className="cl-btn cl-btn-ghost" onClick={onClose}>{t('form.cancel')}</button>
        <LoadingButton type="submit" className="cl-btn cl-btn-primary" loading={saving}>{t('form.save')}</LoadingButton>
      </div>
    </form>
  )
}
