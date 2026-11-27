import type { ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import { HEX_COLOR } from './colorRule'

/** Live preview of the entry being edited: icon tile in the chosen colour, name and colour code. */
export default function PreviewTile({ icon, name, color }: { icon: ReactNode; name: string; color: string }) {
  const { t } = useTranslation('categories')
  const valid = HEX_COLOR.test(color)
  return (
    <div className="cl-cm-preview" aria-label={t('form.preview')} role="group">
      <div className="cl-cm-tile cl-cm-tile--lg" style={{ background: valid ? color + '22' : 'var(--c-surface)', color: valid ? color : 'var(--c-text-3)' }}>
        {icon}
      </div>
      <div className="cl-cm-preview-text">
        <div className="cl-cm-preview-name">{name.trim() || t('form.previewName')}</div>
        <div className="cl-cm-preview-color">
          <span className="cl-dot" style={{ background: valid ? color : 'var(--c-border-strong)' }} />
          <span>{color || '–'}</span>
        </div>
      </div>
    </div>
  )
}
