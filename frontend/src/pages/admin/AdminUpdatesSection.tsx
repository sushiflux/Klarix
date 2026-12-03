import { useTranslation } from 'react-i18next'
import { Link } from 'react-router'
import { ArrowRight, RefreshCw, Sparkles } from 'lucide-react'
import type { UpdateCheckFrequency } from '../../api/updates'
import { useVersion } from '../../api/version'
import Segmented from '../../components/controls/Segmented'
import LoadingButton from '../../components/controls/LoadingButton'
import Tip from '../../components/Layout/Tip'
import VersionLabel, { ChannelBadge } from '../../components/brand/VersionLabel'
import { useUpdate } from '../../components/update/updateContext'
import { updateTexts } from '../../components/update/updateTexts'
import { channelFromTag, installFact } from '../../components/update/updateFacts'
import { useEdition } from '../../desktop/editionState'
import { openWhatsNew } from '../../components/whatsnew/openWhatsNew'
import { FIELD, HINT, LABEL } from './classes'

const FREQUENCIES: UpdateCheckFrequency[] = ['start', 'daily', 'weekly', 'manual']

interface Props {
  frequency: UpdateCheckFrequency
  onFrequency: (value: UpdateCheckFrequency) => void
  /** The stored frequency is not in yet: the choice is shown but cannot be changed (it would be overwritten by the answer). */
  frequencyLocked?: boolean
}

// Body of the "Updates" card (App-Administration, tab System): how often the server looks for a new version (saved with the page's
// save bar), what is fixed by the installation (channel, installation mode, read only), and the two actions that work at any time.
// The state of the update itself (and the install button) lives on Settings -> "Hilfe und Info"; the status line here only mirrors it.
export default function AdminUpdatesSection({ frequency, onFrequency, frequencyLocked = false }: Props) {
  const { t } = useTranslation('frame')
  const { t: td } = useTranslation('dialogs')
  const version = useVersion()
  const { ui, status, check, restartSeconds, unreachable, loaded } = useUpdate()
  const text = updateTexts(ui, status, td, { restartSeconds, unreachable })
  const busy = ui.check === 'busy'
  const disabled = ui.check === 'disabled'

  const { desktop: inProgram } = useEdition()
  const fact = installFact(status, inProgram)
  const installText =
    fact === 'oneClick' ? t('admin.installMode.oneClick', { version: status?.install?.updater?.version })
    : fact === 'manualAccessDenied' ? td('updates.manual.accessDeniedShort')
    : t(`admin.installMode.${fact}`)

  // The channel is the one of the installation: for Docker and Unraid the tag of the image decides, otherwise the installed build
  const tag = channelFromTag(status, inProgram)
  const channel = status?.currentChannel ?? version?.channel
  const channelWord = channel ? t(`version.channel.${channel}`, { defaultValue: channel }) : ''

  return (
    <>
      <div className={FIELD}>
        <span className={LABEL}>{t('admin.updateFrequency')}</span>
        <Segmented<UpdateCheckFrequency>
          ariaLabel={t('admin.updateFrequency')}
          value={frequency}
          onChange={onFrequency}
          options={FREQUENCIES.map(f => ({ value: f, label: t(`admin.frequency.${f}`), disabled: frequencyLocked }))}
          data-hint="admin-update-frequency"
        />
        <p className={HINT}>{t('admin.updateFrequencySub')}</p>
      </div>

      <dl className="cl-admin-updates-facts m-[1rem_0_0] grid grid-cols-[max-content_minmax(0,1fr)] gap-x-4 gap-y-2.5 text-[0.85rem]">
        <dt className="text-text-3">{t('admin.updateChannel')}</dt>
        <dd className="m-0 min-w-0 text-text wrap-anywhere" data-fact="channel">
          <span className="flex flex-wrap items-center gap-x-2 gap-y-1">
            {channel && channel !== 'release' && version ? <ChannelBadge channel={version.channel} symbol={version.symbol} /> : <span className="font-semibold">{channelWord}</span>}
            <span className="text-text-2">
              {tag ? <>{t('admin.updateChannelBy')} <code className="bg-surface-2 p-[0.05rem_0.35rem] text-text [border-radius:var(--r-sm)] [font-family:ui-monospace,SFMono-Regular,Menlo,Consolas,monospace]">{tag}</code></> : t('admin.updateChannelByInstall')}
            </span>
          </span>
        </dd>
        <dt className="text-text-3">{t('admin.updateVersion')}</dt>
        <dd className="m-0 min-w-0 text-text wrap-anywhere" data-fact="version"><VersionLabel className="text-[0.85rem] text-text" /></dd>
        <dt className="text-text-3">{t('admin.updateInstall')}</dt>
        <dd className="m-0 min-w-0 text-text wrap-anywhere" data-fact="install">{installText}</dd>
      </dl>

      <div className="cl-admin-updates-actions mt-5 flex flex-wrap items-center gap-[0.625rem_0.75rem]">
        <Tip label={text.checkReason} side="top" disabled={!disabled || !text.checkReason}>
          <LoadingButton
            type="button"
            className="cl-btn cl-btn-ghost"
            loading={busy}
            disabled={disabled}
            onClick={() => void check()}
            data-act="check-now"
          >
            <RefreshCw size={14} aria-hidden="true" /> {t('admin.updateCheckNow')}
          </LoadingButton>
        </Tip>
        <button type="button" className="cl-btn cl-btn-ghost" onClick={() => openWhatsNew()} data-act="whats-new">
          <Sparkles size={14} aria-hidden="true" /> {t('admin.updateWhatsNew')}
        </button>
      </div>

      {/* The state of the update, always present once known (two lines reserved), so a check result moves nothing */}
      <div className="cl-admin-updates-state mt-4 min-h-[2.75rem] text-[0.82rem] text-text-2" role="status" data-fact="state">
        {loaded && ui.state !== 'hidden' && (
          <>
            <span className="text-text">{text.status}</span>
            {ui.hasWindow && (
              <> <Link className="cl-update-link inline-flex min-h-0 gap-1 text-[0.82rem]" to="/profile?tab=help">{t('admin.updateToSlot')} <ArrowRight size={13} aria-hidden="true" /></Link></>
            )}
          </>
        )}
      </div>
    </>
  )
}
