import { useTranslation } from 'react-i18next'
import Field, { type FieldProps } from '../../components/form/Field'
import { HEX_COLOR } from './colorRule'

type Binding = Pick<FieldProps, 'name' | 'rules' | 'submitted' | 'onValidity' | 'resetKey'>

interface Props {
  binding: Binding
  value: string
  onChange: (next: string) => void
  serverError?: string | null
  placeholder?: string
}

/** Hex text field with live validation and the native colour picker inside the field (the picker only ever receives a valid colour). */
export default function ColorField({ binding, value, onChange, serverError, placeholder }: Props) {
  const { t } = useTranslation('categories')
  return (
    <Field
      {...binding}
      label={t('form.color')}
      value={value}
      onChange={onChange}
      serverError={serverError}
      placeholder={placeholder}
      maxLength={7}
      autoComplete="off"
      suffix={
        <input
          type="color"
          className="cl-cm-colorpick"
          aria-label={t('form.colorPick')}
          value={HEX_COLOR.test(value) ? value : '#000000'}
          onChange={(e) => onChange(e.target.value)}
        />
      }
    />
  )
}
