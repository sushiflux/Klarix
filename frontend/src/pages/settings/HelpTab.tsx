import { useEffect, useMemo, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { BookOpen, ExternalLink, Info, LifeBuoy, Scale, Sparkles } from 'lucide-react'
import { getLicenses } from '../../api/about'
import { useVersion } from '../../api/version'
import { useUrlState } from '../../hooks/useUrlState'
import { useLanguage } from '../../hooks/useLanguage'
import { useHelper } from '../../components/helper/useHelper'
import { manualHref } from '../../components/helper/helperConfig'
import { openWhatsNew } from '../../components/whatsnew/openWhatsNew'
import CreditLine from '../../components/brand/CreditLine'
import VersionLabel from '../../components/brand/VersionLabel'
import { Wordmark } from '../../components/brand/Logo'
import ErrorNotice from '../../components/feedback/ErrorNotice'
import CopyButton from '../../components/feedback/CopyButton'
import SettingsSection, { SettingsBlock, SettingsNotice, SettingsRow } from '../../components/settings/SettingsSection'
import { APP_NAME, APP_REPOSITORY } from '../../constants'
import { countComponents, parseLicenses } from './licenses'
import LicenseList from './LicenseList'

// The licence text is one request per page load, shared by every visit of this tab
let licensesRequest: Promise<string> | null = null
const loadLicenses = () => {
  licensesRequest ??= getLicenses().catch(err => { licensesRequest = null; throw err })
  return licensesRequest
}

// Tab "Hilfe und Info": the help (restart the intro and hints, manual) and "Über Klarix" (version, what's new, project, credit,
// third-party licences, collapsed at first with its count). No copyright notice anywhere. Whether the licence list is open lives in
// the URL (?licenses=1), so F5 keeps it. Updates are announced in the top bar for administrators and live in the app administration.
export default function HelpTab() {
  const { t } = useTranslation('frame')
  const { t: ta } = useTranslation('account')
  const { language } = useLanguage()
  const helper = useHelper()
  const version = useVersion()
  const [licensesParam, setLicensesParam] = useUrlState('licenses', '0')
  const open = licensesParam === '1'
  const [text, setText] = useState<string | null>(null)
  const [error, setError] = useState<unknown>(null)

  // The count is shown while the list is still closed, so the text is loaded when the tab opens
  useEffect(() => {
    let alive = true
    loadLicenses().then(v => { if (alive) setText(v) }).catch(e => { if (alive) setError(e) })
    return () => { alive = false }
  }, [])

  const blocks = useMemo(() => (text === null ? null : parseLicenses(text)), [text])
  const count = blocks ? countComponents(blocks) : null
  const manual = manualHref('account', language)

  return (
    <>
      <SettingsSection icon={<LifeBuoy size={17} aria-hidden="true" />} title={ta('settings.help.title')} hint="account-helper">
        <SettingsRow label={ta('settings.help.introTitle')} description={ta('settings.help.introDesc')}>
          <button type="button" className="cl-btn cl-btn-ghost" onClick={helper.restartAll}>
            <LifeBuoy size={15} aria-hidden="true" /> {ta('settings.help.restart')}
          </button>
        </SettingsRow>
        <SettingsRow label={ta('settings.help.manualTitle')} description={ta('settings.help.manualDesc')}>
          {manual
            ? (
              <a className="cl-btn cl-btn-ghost" href={manual} target="_blank" rel="noopener noreferrer">
                <BookOpen size={15} aria-hidden="true" /> {ta('settings.help.manual')}
              </a>
            )
            : <button type="button" className="cl-btn cl-btn-ghost" disabled><BookOpen size={15} aria-hidden="true" /> {ta('settings.help.manual')}</button>}
        </SettingsRow>
      </SettingsSection>

      <SettingsSection icon={<Info size={17} aria-hidden="true" />} title={t('about.title', { app: APP_NAME })}>
        <SettingsRow label={ta('settings.about.product')} description={t('about.description')}>
          <Wordmark width={150} className="cl-set-wordmark h-auto" />
        </SettingsRow>
        <SettingsRow label={t('about.version')} description={ta('settings.about.versionDesc')}>
          <VersionLabel badge className="cl-set-version flex-wrap text-[1rem] text-text" />
          <button type="button" className="cl-btn cl-btn-ghost" onClick={() => openWhatsNew()} disabled={!version}>
            <Sparkles size={15} aria-hidden="true" /> {t('about.whatsNew')}
          </button>
        </SettingsRow>
        <SettingsRow label={ta('settings.about.project')} description={ta('settings.about.projectDesc')}>
          <a className="cl-btn cl-btn-ghost" href={APP_REPOSITORY} target="_blank" rel="noopener noreferrer">
            <ExternalLink size={15} aria-hidden="true" /> {t('about.repository')}
          </a>
        </SettingsRow>
        <SettingsRow label={t('about.madeBy')} description={ta('settings.about.madeByDesc')}>
          <span className="cl-set-credit"><CreditLine /></span>
        </SettingsRow>
      </SettingsSection>

      <SettingsSection icon={<Scale size={17} aria-hidden="true" />} title={t('about.licenses')}>
        <SettingsRow
          label={ta('settings.licenses.title')}
          description={count === null ? ta('settings.licenses.loading') : ta('settings.licenses.count', { count })}
        >
          <button type="button" className="cl-btn cl-btn-ghost" aria-expanded={open} onClick={() => setLicensesParam(open ? '0' : '1')}>
            {open ? t('about.hideLicenses') : t('about.showLicenses')}
          </button>
          {open && text !== null && <CopyButton text={text} />}
        </SettingsRow>
        {error != null && <SettingsNotice><ErrorNotice error={error} title={t('about.licensesFailed')} /></SettingsNotice>}
        {open && blocks && (
          <SettingsBlock>
            <LicenseList blocks={blocks} />
          </SettingsBlock>
        )}
      </SettingsSection>
    </>
  )
}
