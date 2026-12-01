import { useCallback, useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { ArrowCircleUp, ArrowsClockwise, ArrowSquareOut } from '@phosphor-icons/react'
import DialogShell from '../dialogs/DialogShell'
import Tip from '../Layout/Tip'
import ErrorNotice from '../feedback/ErrorNotice'
import CopyButton from '../feedback/CopyButton'
import LoadingButton from '../controls/LoadingButton'
import { renderMarkdownLite } from '../whatsnew/richText'
import { checkForUpdates, getUpdateStatus, type UpdateStatus } from '../../api/updates'
import { formatDateTime } from '../../i18n/format'
import { selectUpdateSteps } from './updateSteps'

/**
 * Update notice for administrators (mount in the top bar). A quiet icon button; a chip with the version when an update is available.
 * The dialog shows the notes, the link, the steps and "Nach Updates suchen"; errors are shown in full and are copyable.
 * Installing the update is not part of the app: only the steps are shown.
 */
export default function UpdateNotice() {
  const { t } = useTranslation('dialogs')
  const [status, setStatus] = useState<UpdateStatus | null>(null)
  const [open, setOpen] = useState(false)
  const [checking, setChecking] = useState(false)
  const [requestError, setRequestError] = useState<unknown>(null)

  useEffect(() => {
    let alive = true
    getUpdateStatus()
      .then((s) => alive && setStatus(s))
      .catch(() => {
        /* background: a non-admin or an unreachable server simply shows no update button */
      })
    return () => {
      alive = false
    }
  }, [])

  const check = useCallback(async () => {
    setChecking(true)
    setRequestError(null)
    try {
      setStatus(await checkForUpdates())
    } catch (e) {
      setRequestError(e)
    } finally {
      setChecking(false)
    }
  }, [])

  if (!status || status.status === 'disabled') return null

  const available = status.status === 'update_available' && status.latest
  const label = available ? t('update.available', { version: status.latest!.display }) : t('update.open')
  const steps = selectUpdateSteps(status)
  const safeUrl = status.latest?.url?.startsWith('https://') ? status.latest.url : undefined

  return (
    <>
      <Tip label={label} side="bottom">
        <button
          type="button"
          className={'cl-icon-btn cl-topbtn cl-update-trigger' + (available ? ' cl-update-trigger--available' : '')}
          onClick={() => setOpen(true)}
          aria-label={label}
        >
          {available ? <ArrowCircleUp size={18} weight="fill" aria-hidden /> : <ArrowsClockwise size={18} aria-hidden />}
          {available && <span className="cl-update-trigger-text">{status.latest!.display}</span>}
        </button>
      </Tip>

      <DialogShell
        open={open}
        onClose={() => setOpen(false)}
        size="md"
        title={t('update.title')}
        footer={
          <>
            <button type="button" className="cl-btn cl-btn-ghost" onClick={() => setOpen(false)}>{t('close')}</button>
            <LoadingButton className="cl-btn cl-btn-primary" loading={checking} onClick={() => void check()}>
              {t('update.check')}
            </LoadingButton>
          </>
        }
      >
        <dl className="cl-update-facts">
          <dt>{t('update.current')}</dt>
          <dd>{status.currentDisplay}</dd>
          {status.checkChannel && (<><dt>{t('update.channel')}</dt><dd>{status.checkChannel}</dd></>)}
          <dt>{t('update.lastCheck')}</dt>
          <dd>{status.checkedAt ? formatDateTime(status.checkedAt) : t('update.never')}</dd>
        </dl>

        {status.status === 'up_to_date' && <p className="cl-update-state">{t('update.upToDate')}</p>}
        {status.status === 'never' && <p className="cl-update-state">{t('update.notChecked')}</p>}

        {requestError !== null && <ErrorNotice error={requestError} title={t('update.checkFailed')} />}
        {status.status === 'error' && status.error && <ErrorNotice error={status.error} title={t('update.checkFailed')} />}

        {available && status.latest && (
          <section className="cl-update-latest">
            <h3 className="cl-update-latest-title">{t('update.availableTitle', { version: status.latest.display })}</h3>
            {status.latest.publishedAt && <div className="cl-update-published">{formatDateTime(status.latest.publishedAt)}</div>}
            {status.latest.notes && <div className="cl-update-notes cl-scroll">{renderMarkdownLite(status.latest.notes)}</div>}
            {safeUrl && (
              <a className="cl-update-link" href={safeUrl} target="_blank" rel="noreferrer noopener">
                {t('update.releasePage')} <ArrowSquareOut size={14} aria-hidden />
              </a>
            )}
            <div className="cl-update-steps">
              <h4>{t('update.stepsTitle')}</h4>
              {steps.kind === 'unraid' && (
                <>
                  <p>{t('update.stepsUnraid')}</p>
                  {steps.imageRef && (
                    <>
                      <p>{t('update.imageUnraid')}</p>
                      <div className="cl-update-command"><code>{steps.imageRef}</code><CopyButton text={steps.imageRef} /></div>
                    </>
                  )}
                </>
              )}
              {steps.kind === 'docker' && (
                <>
                  <p>{t('update.stepsDocker')}</p>
                  <div className="cl-update-command"><code>{steps.command}</code><CopyButton text={steps.command} /></div>
                  {steps.imageRef && (
                    <>
                      <p className="mt-2">{t('update.imageDocker')}</p>
                      <div className="cl-update-command"><code>image: {steps.imageRef}</code><CopyButton text={`image: ${steps.imageRef}`} /></div>
                    </>
                  )}
                </>
              )}
              {steps.kind === 'windows' && <p>{t('update.stepsWindows')}</p>}
              {steps.kind === 'generic' && <p>{t('update.stepsGeneric')}</p>}
            </div>
          </section>
        )}
      </DialogShell>
    </>
  )
}
