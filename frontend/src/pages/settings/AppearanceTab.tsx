import { useRef } from 'react'
import { useTranslation } from 'react-i18next'
import { Moon, Palette, Save, Sparkles, Sun } from 'lucide-react'
import { TEXT_SCALE, TEXT_SIZES, useTextSize, type TextSize } from '../../context/textSizeState'
import { layoutRect } from '../../lib/layoutPx'
import { useTheme } from '../../context/ThemeContext'
import { useLanguage } from '../../hooks/useLanguage'
import { useDesign, LEICHT_AVAILABLE, type Design } from '../../components/design/designContext'
import { useSidebarState } from '../../components/Layout/useSidebarState'
import { ICON_PACKS } from '../../data/iconPacks'
import { resolveIconName } from '../../utils/resolveIcon'
import Toggle from '../../components/controls/Toggle'
import Segmented from '../../components/controls/Segmented'
import LoadingButton from '../../components/controls/LoadingButton'
import ErrorNotice from '../../components/feedback/ErrorNotice'
import SettingsSection, { SettingsFooter, SettingsNotice, SettingsRow } from '../../components/settings/SettingsSection'
import type { ProfileSettings } from './useProfileSettings'

// Icon style tile; the selected one ("active", its accent line stays CSS) is filled
const ICON_TILE = 'cl-icon-pack-tile relative flex min-h-[4.9rem] cursor-pointer flex-col items-center justify-center gap-2 overflow-hidden rounded-sm p-[0.75rem_0.5rem] [border:1px_solid_var(--c-border)] [font:inherit] [transition:border-color_0.12s,background_0.12s] hover:[border-color:var(--c-border-strong)] disabled:cursor-default focus-visible:[outline:2px_solid_var(--c-focus)] focus-visible:[outline-offset:2px] motion-reduce:[transition:none] to-640:min-h-(--target) to-640:flex-row to-640:justify-start to-640:gap-[0.875rem] to-640:p-[0.5rem_0.875rem] to-640:text-left text-text-2 [background:var(--c-surface-2)]'
const ICON_TILE_ACTIVE = 'cl-icon-pack-tile active relative flex min-h-[4.9rem] cursor-pointer flex-col items-center justify-center gap-2 overflow-hidden rounded-sm p-[0.75rem_0.5rem] [border:1px_solid_var(--c-border)] [font:inherit] [transition:border-color_0.12s,background_0.12s] hover:[border-color:var(--c-border-strong)] focus-visible:[outline:2px_solid_var(--c-focus)] focus-visible:[outline-offset:2px] motion-reduce:[transition:none] to-640:min-h-(--target) to-640:flex-row to-640:justify-start to-640:gap-[0.875rem] to-640:p-[0.5rem_0.875rem] to-640:text-left text-text [background:var(--c-primary-l)]'

// A small preview of three typical category icons so the difference between the packs is visible without creating a category first.
const PREVIEW_ICONS = ['home', 'shopping_cart', 'directions_car']

// Tab "Darstellung": what applies at once in THIS browser (theme, language, design: no save) and what is stored in the account
// (dashboard animations, icon style: own save).
export default function AppearanceTab({ settings }: { settings: ProfileSettings }) {
  const { t } = useTranslation('frame')
  const { t: ta } = useTranslation('account')
  const { theme, setTheme } = useTheme()
  const { language, setLanguage } = useLanguage()
  const { design, setDesign } = useDesign()
  const { textSize, setTextSize } = useTextSize()
  const sizeRef = useRef<HTMLDivElement>(null)
  // On a narrow screen the sidebar is a drawer: the shortcut then lives in the menu on the left
  const { narrow } = useSidebarState()
  const { draft, edit, save, status, loaded } = settings
  const st = status.prefs
  const dark = theme === 'dark'

  // The whole page grows or shrinks around the control: scroll by the difference, so it stays under the pointer
  const changeTextSize = (size: TextSize) => {
    const row = sizeRef.current
    const before = row?.getBoundingClientRect().top ?? 0
    setTextSize(size)
    if (row) document.getElementById('cl-main')?.scrollBy({ top: layoutRect(row).top - before / TEXT_SCALE[size], behavior: 'instant' })
  }

  const themeHint = ta('settings.browser.themeDesc', {
    button: ta(dark ? 'settings.browser.sunButton' : 'settings.browser.moonButton'),
    place: ta(narrow ? 'settings.browser.placeMenu' : 'settings.browser.placeSidebar'),
  })

  return (
    <>
      <SettingsSection icon={<Palette size={17} aria-hidden="true" />} title={ta('settings.browser.title')} note={ta('settings.browser.note')} hint="account-appearance">
        <SettingsRow label={ta('settings.browser.themeTitle')} description={themeHint}>
          <Segmented<'light' | 'dark'>
            ariaLabel={ta('settings.browser.themeTitle')}
            value={dark ? 'dark' : 'light'}
            onChange={setTheme}
            options={[
              { value: 'light', label: t('user.light'), icon: <Sun size={14} aria-hidden="true" /> },
              { value: 'dark', label: t('user.dark'), icon: <Moon size={14} aria-hidden="true" /> },
            ]}
          />
        </SettingsRow>
        <SettingsRow label={ta('appearance.textSize')} description={ta('settings.browser.textSizeDesc')}>
          <div ref={sizeRef} className="min-w-0 max-w-full">
            <Segmented<TextSize>
              ariaLabel={ta('appearance.textSize')}
              value={textSize}
              onChange={changeTextSize}
              options={TEXT_SIZES.map(size => ({ value: size, label: ta(`appearance.textSizes.${size}`) }))}
            />
          </div>
        </SettingsRow>
        <SettingsRow label={t('user.language')} description={ta('settings.browser.languageDesc')}>
          <Segmented<'de' | 'en'>
            ariaLabel={t('user.language')}
            value={language}
            onChange={setLanguage}
            options={[{ value: 'de', label: 'DE' }, { value: 'en', label: 'EN' }]}
          />
        </SettingsRow>
        <SettingsRow label={ta('appearance.design')} description={LEICHT_AVAILABLE ? ta('settings.browser.designDesc') : ta('appearance.designSoon')}>
          <Segmented<Design>
            ariaLabel={ta('appearance.design')}
            value={design}
            onChange={setDesign}
            options={[
              { value: 'klassisch', label: ta('appearance.classic') },
              { value: 'leicht', label: ta('appearance.light'), disabled: !LEICHT_AVAILABLE && design !== 'leicht' },
            ]}
          />
        </SettingsRow>
      </SettingsSection>

      <SettingsSection
        icon={<Sparkles size={17} aria-hidden="true" />}
        title={ta('settings.account.title')}
        onSubmit={e => { e.preventDefault(); void save('prefs') }}
        footer={
          <SettingsFooter note={ta('settings.account.note')} saved={{ show: st.saved, text: t('account.saved') }}>
            <LoadingButton type="submit" className="cl-btn cl-btn-primary" loading={st.saving} disabled={!loaded}>
              <Save size={15} aria-hidden="true" /> {t('account.save')}
            </LoadingButton>
          </SettingsFooter>
        }
      >
        <SettingsRow label={ta('settings.account.animationsTitle')} description={ta('settings.account.animationsDesc')}>
          <Toggle checked={draft.animDash} disabled={!loaded} onChange={v => edit('prefs', 'animDash', v)} aria-label={t('account.animations')} />
        </SettingsRow>
        <SettingsRow label={t('account.iconStyle')} description={ta('settings.account.iconStyleDesc')}>
          <div className="cl-icon-pack-grid grid w-full max-w-160 grid-cols-[repeat(auto-fill,minmax(6.5rem,1fr))] gap-[0.625rem] to-640:max-w-none to-640:grid-cols-[minmax(0,1fr)]" role="radiogroup" aria-label={t('account.iconStyle')}>
            {Object.values(ICON_PACKS).map(pack => (
              <button
                key={pack.id}
                type="button"
                role="radio"
                disabled={!loaded}
                aria-checked={draft.iconPack === pack.id}
                className={draft.iconPack === pack.id ? ICON_TILE_ACTIVE : ICON_TILE}
                onClick={() => edit('prefs', 'iconPack', pack.id)}
              >
                <span className="cl-icon-pack-tile-preview flex gap-2">
                  {PREVIEW_ICONS.map(ic => (
                    <span key={ic}>{pack.render(resolveIconName(ic, pack.id), { size: 20 })}</span>
                  ))}
                </span>
                <span className="cl-icon-pack-tile-label text-center text-sm [font-weight:600] to-640:text-left">{pack.label}</span>
              </button>
            ))}
          </div>
        </SettingsRow>
        {st.error != null && <SettingsNotice><ErrorNotice error={st.error} title={t('account.saveFailed')} /></SettingsNotice>}
      </SettingsSection>
    </>
  )
}
