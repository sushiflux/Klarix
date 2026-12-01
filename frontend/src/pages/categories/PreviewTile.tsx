import type { ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import { HEX_COLOR } from './colorRule'
import { CM_TILE_LG } from './classes'

/** Live preview of the entry being edited: icon tile in the chosen colour, name and colour code. */
export default function PreviewTile({ icon, name, color }: { icon: ReactNode; name: string; color: string }) {
  const { t } = useTranslation('categories')
  const valid = HEX_COLOR.test(color)
  return (
    <div className="cl-cm-preview flex items-center gap-3 rounded-sm p-3 [background:var(--c-surface-2)]" aria-label={t('form.preview')} role="group">
      <div className={CM_TILE_LG} style={{ background: valid ? color + '22' : 'var(--c-surface)', color: valid ? color : 'var(--c-text-3)' }}>
        {icon}
      </div>
      <div className="cl-cm-preview-text min-w-0">
        <div className="cl-cm-preview-name text-[0.9rem] text-text wrap-anywhere [font-weight:600]">{name.trim() || t('form.previewName')}</div>
        <div className="cl-cm-preview-color mt-[0.2rem] flex items-center gap-[0.4rem] text-[0.75rem] text-text-2 [font-family:ui-monospace,SFMono-Regular,Menlo,Consolas,monospace]">
          <span className="cl-dot" style={{ background: valid ? color : 'var(--c-border-strong)' }} />
          <span>{color || '–'}</span>
        </div>
      </div>
    </div>
  )
}
