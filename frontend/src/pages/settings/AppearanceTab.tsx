import { useTranslation } from 'react-i18next'
import { Moon, Palette, Save, Sparkles, Sun } from 'lucide-react'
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
  // On a narrow screen the sidebar is a drawer: the shortcut then lives in the menu on the left
  const { narrow } = useSidebarState()
  const { draft, edit, save, status } = settings
  const st = status.prefs
  const dark = theme === 'dark'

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
            <LoadingButton type="submit" className="cl-btn cl-btn-primary" loading={st.saving}>
              <Save size={15} aria-hidden="true" /> {t('account.save')}
            </LoadingButton>
          </SettingsFooter>
        }
      >
        <SettingsRow label={ta('settings.account.animationsTitle')} description={ta('settings.account.animationsDesc')}>
          <Toggle checked={draft.animDash} onChange={v => edit('prefs', 'animDash', v)} aria-label={t('account.animations')} />
        </SettingsRow>
        <SettingsRow label={t('account.iconStyle')} description={ta('settings.account.iconStyleDesc')}>
          <div className="cl-icon-pack-grid" role="radiogroup" aria-label={t('account.iconStyle')}>
            {Object.values(ICON_PACKS).map(pack => (
              <button
                key={pack.id}
                type="button"
                role="radio"
                aria-checked={draft.iconPack === pack.id}
                className={`cl-icon-pack-tile${draft.iconPack === pack.id ? ' active' : ''}`}
                onClick={() => edit('prefs', 'iconPack', pack.id)}
              >
                <span className="cl-icon-pack-tile-preview">
                  {PREVIEW_ICONS.map(ic => (
                    <span key={ic}>{pack.render(resolveIconName(ic, pack.id), { size: 20 })}</span>
                  ))}
                </span>
                <span className="cl-icon-pack-tile-label">{pack.label}</span>
              </button>
            ))}
          </div>
        </SettingsRow>
        {st.error != null && <SettingsNotice><ErrorNotice error={st.error} title={t('account.saveFailed')} /></SettingsNotice>}
      </SettingsSection>
    </>
  )
}
