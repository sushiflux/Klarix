import { useTranslation } from 'react-i18next'
import { useVersion, type Channel } from '../../api/version'

// Channel as a small badge with symbol and word (never colour alone): </> Dev, α Nightly, β Beta; a release shows none.
// Colours come from the --c-ch-* tokens (text >= 4.5:1 in light and dark).
export function ChannelBadge({ channel, symbol }: { channel: Channel; symbol?: string }) {
  const { t } = useTranslation('frame')
  if (channel === 'release' || !symbol) return null
  return (
    <span className={`cl-channel cl-channel--${channel}`}>
      <span aria-hidden="true">{symbol}</span>
      <span>{t(`version.channel.${channel}`)}</span>
    </span>
  )
}

// The running version exactly as the server writes it (GET /api/version `display`: five segments, symbol in parentheses).
// With `badge` the channel badge follows (About page); without it only the string is shown (login page, small).
export default function VersionLabel({ className, badge = false }: { className?: string; badge?: boolean }) {
  const v = useVersion()
  const cls = 'cl-version' + (className ? ' ' + className : '')
  // Reserve the line while the answer is on its way so nothing shifts when it arrives
  if (!v) return <span className={cls} aria-hidden="true">&nbsp;</span>
  return (
    <span className={cls}>
      <span className="cl-version-text">{v.display}</span>
      {badge && <ChannelBadge channel={v.channel} symbol={v.symbol} />}
    </span>
  )
}
