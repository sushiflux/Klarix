import { useEffect, useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import * as bankApi from '../api/bankConnections'
import { extractApiError } from '../api/errors'
import BankSearchInput from '../components/shared/BankSearchInput'
import type { BankEntry } from '../components/shared/bankData'
import Modal from '../components/shared/Modal'
import Field from '../components/form/Field'
import LoadingButton from '../components/controls/LoadingButton'
import ErrorNotice from '../components/feedback/ErrorNotice'
import { useScreenHints } from '../components/helper/useScreenHints'
import type { ScreenHints } from '../components/helper/types'
import { useFormValidation } from '../hooks/useFormValidation'
import { useUrlState } from '../hooks/useUrlState'
import { maxLength, required } from '../lib/rules'
import ColorPicker from './accounts/ColorPicker'
import SyncProgress from './accounts/SyncProgress'
import { PRESET_COLORS } from './accounts/constants'
import { clearDraft, readDraft, writeDraft } from './accounts/draft'
import { bicRule, blzRule, finTsUrlRule, ibanRule } from './accounts/rules'
import { useBankSync } from './accounts/useBankSync'
import { BANK_ACTIONS } from './accounts/accountClasses'

const SCREEN_HINTS: ScreenHints = {
  screen: 'bank-setup',
  steps: [
    { id: 'bank', target: 'bank-name', titleKey: 'bank:hints.bank.title', bodyKey: 'bank:hints.bank.body' },
    { id: 'blz', target: 'bank-blz', titleKey: 'bank:hints.blz.title', bodyKey: 'bank:hints.blz.body' },
    { id: 'url', target: 'bank-url', titleKey: 'bank:hints.url.title', bodyKey: 'bank:hints.url.body' },
    { id: 'credentials', target: 'bank-credentials', titleKey: 'bank:hints.credentials.title', bodyKey: 'bank:hints.credentials.body' },
    { id: 'iban', target: 'bank-iban', titleKey: 'bank:hints.iban.title', bodyKey: 'bank:hints.iban.body' },
  ],
}

// Rules are module-level: the messages are produced when a value is checked, so they follow the UI language
const NAME_RULES = [required(), maxLength(200)]
const BLZ_RULES = [required(), blzRule()]
const BIC_RULES = [bicRule()]
const URL_RULES = [required(), maxLength(500), finTsUrlRule()]
const SECRET_RULES = [required(), maxLength(256)]
const IBAN_RULES = [required(), ibanRule()]
const ACCOUNT_NAME_RULES = [maxLength(200)]

// Step cells: the active one carries the accent line on its bottom edge (::after in pages/accounts/accounts-page.css)
const STEP = 'relative flex flex-1 items-center justify-center gap-2 p-[0.625rem_0.5rem] text-[0.875rem] text-text-2 [font-weight:500] data-active:text-text data-active:[font-weight:600]'
const STEP_NO = 'cl-bank-step-no inline-flex h-6 w-6 items-center justify-center rounded-sm text-[0.78rem] [border:1px_solid_var(--c-border-strong)] [li[data-active]_&]:text-primary-text [li[data-active]_&]:[border-color:var(--c-primary)]'
const BANK_INTRO = 'cl-bank-intro m-0 text-[0.85rem] text-text-2 [line-height:1.5]'
// The panels stay mounted and are switched with [hidden]: their display stays in pages/accounts/accounts-page.css, where [hidden] wins over it
const BANK_PANEL = 'cl-bank-panel flex-col gap-[0.875rem]'

// Which form field a server answer about a request property belongs to, and on which step that field sits
const SERVER_FIELD: Record<string, { field: string; step: 'bank' | 'access' }> = {
  bankName: { field: 'bankName', step: 'bank' },
  blzCode: { field: 'blz', step: 'bank' },
  bic: { field: 'bic', step: 'bank' },
  finTsUrl: { field: 'url', step: 'bank' },
  username: { field: 'bankUser', step: 'access' },
  pin: { field: 'bankPin', step: 'access' },
  iban: { field: 'iban', step: 'access' },
  accountName: { field: 'accountName', step: 'access' },
}

// IBAN shown in blocks of four ("DE00 0000 ...") for easier reading and checking while typing. The state always holds the IBAN without
// spaces: a space inside makes the bank reject the account query (9210 "data element invalid"), reproduced and verified.
const formatIban = (raw: string) => raw.match(/.{1,4}/g)?.join(' ') ?? raw

interface Props {
  /** Closes the setup without a new account (cancel, X, Esc). */
  onClose: () => void
  /** The account exists and the dialog is finished: leave and show the list. */
  onDone: () => void
  /** The bank connection and account were just created (the list should reload) while the dialog stays open for the first sync. */
  onCreated?: () => void
}

// Account setup in two steps (bank, access data), then the first synchronisation. The step lives in the URL (?step=access), the
// non-secret entries survive F5 in the session storage. A connection serves exactly one account: a second account at the same bank
// means "add account" once more with the same access data and another IBAN.
export default function BankConnectionSetup({ onClose, onDone, onCreated }: Props) {
  const { t } = useTranslation('bank')
  useScreenHints(SCREEN_HINTS)
  const [step, setStep] = useUrlState('step', 'bank')

  const [draft] = useState(readDraft)
  const [bankName, setBankName] = useState(draft.bankName)
  const [blz, setBlz] = useState(draft.blz)
  const [bic, setBic] = useState(draft.bic)
  const [url, setUrl] = useState(draft.url)
  const [accountName, setAccountName] = useState(draft.accountName)
  const [color, setColor] = useState(draft.color || PRESET_COLORS[0])
  const [username, setUsername] = useState('')
  const [pin, setPin] = useState('')
  const [iban, setIban] = useState('')

  const [creating, setCreating] = useState(false)
  const [createdId, setCreatedId] = useState<number | null>(null)
  const [createError, setCreateError] = useState<unknown>(null)
  const [serverFields, setServerFields] = useState<Record<string, string>>({})
  const sync = useBankSync()
  const alive = useRef(true)

  useEffect(() => {
    alive.current = true
    return () => { alive.current = false }
  }, [])
  useEffect(() => {
    writeDraft({ bankName, blz, bic, url, accountName, color })
  }, [bankName, blz, bic, url, accountName, color])

  const bankForm = useFormValidation(
    { bankName: NAME_RULES, blz: BLZ_RULES, bic: BIC_RULES, url: URL_RULES },
    { bankName, blz, bic, url },
  )
  const accessForm = useFormValidation(
    { bankUser: SECRET_RULES, bankPin: SECRET_RULES, iban: IBAN_RULES, accountName: ACCOUNT_NAME_RULES },
    { bankUser: username, bankPin: pin, iban, accountName },
  )

  const view: 'bank' | 'access' | 'progress' =
    createdId !== null ? 'progress' : step === 'access' && bankForm.valid ? 'access' : 'bank'

  // Moving to another step puts the focus on its first field (the button that was pressed disappears with its panel)
  const formRef = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (view === 'progress') return
    formRef.current?.querySelector<HTMLElement>('.cl-bank-panel:not([hidden]) input')?.focus({ preventScroll: true })
  }, [view])

  const finish = () => {
    clearDraft()
    onDone()
  }

  const handleClose = () => {
    if (createdId !== null) {
      sync.cancel()
      finish()
      return
    }
    alive.current = false
    clearDraft()
    onClose()
  }

  const runSync = async (id: number) => {
    const result = await sync.start(id)
    if (result.ok && alive.current) finish()
  }

  const selectBank = (b: BankEntry) => {
    setBankName(b.name)
    setUrl(b.url)
    // Values of the previously chosen bank must not stay behind: BLZ and BIC come from the entry or stay empty
    setBlz(b.blz ?? '')
    setBic(b.bic ?? '')
  }

  const next = () => {
    if (bankForm.attempt()) setStep('access')
  }

  const submit = async () => {
    if (!accessForm.attempt()) return
    setCreating(true)
    setCreateError(null)
    setServerFields({})
    let id: number
    try {
      const conn = await bankApi.create({
        bankName: bankName.trim() || url,
        blzCode: parseInt(blz, 10) || 0,
        finTsUrl: url,
        username,
        pin,
        bic: bic || undefined,
        iban,
        accountName: accountName.trim() || undefined,
        accountColor: color,
      })
      id = conn.id
    } catch (err) {
      setCreating(false)
      const e = extractApiError(err)
      const mapped: Record<string, string> = {}
      let backToBank = false
      for (const [key, message] of Object.entries(e.code === 'validation_failed' && e.fields ? e.fields : {})) {
        const target = SERVER_FIELD[key]
        if (!target) continue
        mapped[target.field] = message
        if (target.step === 'bank') backToBank = true
      }
      // A refused FinTS address belongs to the URL field (the server text says what to check)
      if (e.code === 'bank.url_not_allowed') { mapped.url = e.message; backToBank = true }
      setServerFields(mapped)
      const leftover = Object.keys(mapped).length === 0 || Boolean(e.fields?.[''])
      setCreateError(leftover ? err : null)
      if (backToBank) setStep('bank')
      return
    }
    setCreatedId(id)
    setCreating(false)
    onCreated?.()
    if (alive.current) void runSync(id)
  }

  const intro = view === 'bank' ? t('setup.introBank') : view === 'access' ? t('setup.introAccess') : null

  return (
    <Modal title={t('setup.title')} onClose={handleClose} width="520px">
      <div className="cl-bank-form flex flex-col gap-[0.875rem]" ref={formRef}>
        <span className="cl-sr-only" role="status">{creating ? t('setup.creating') : ''}</span>
        {view !== 'progress' && (
          <ol className="cl-bank-steps m-0 flex p-0 [border-bottom:1px_solid_var(--c-border)] [list-style:none]" aria-label={t('setup.steps')}>
            <li className={STEP} data-active={view === 'bank' || undefined} aria-current={view === 'bank' ? 'step' : undefined}>
              <span className={STEP_NO}>1</span> {t('setup.stepBank')}
            </li>
            <li className={STEP} data-active={view === 'access' || undefined} aria-current={view === 'access' ? 'step' : undefined}>
              <span className={STEP_NO}>2</span> {t('setup.stepAccess')}
            </li>
          </ol>
        )}
        {intro && <p className={BANK_INTRO}>{intro}</p>}

        <div className={BANK_PANEL} hidden={view !== 'bank'}>
          <div data-hint="bank-name">
            <BankSearchInput
              {...bankForm.field('bankName')}
              label={t('setup.bankName')}
              value={bankName}
              onChange={setBankName}
              onSelectBank={selectBank}
              placeholder={t('setup.bankNamePh')}
              serverError={serverFields.bankName}
            />
        </div>
        <div className="cl-form-row" data-hint="bank-blz">
          <Field
            {...bankForm.field('blz')}
            label={t('setup.blz')}
            value={blz}
            onChange={(v) => setBlz(v.replace(/\s+/g, ''))}
            inputMode="numeric"
            placeholder={t('setup.blzPh')}
            hint={t('setup.blzHint')}
            autoComplete="off"
            serverError={serverFields.blz}
          />
          <Field
            {...bankForm.field('bic')}
            label={t('setup.bic')}
            value={bic}
            onChange={(v) => setBic(v.toUpperCase().replace(/\s+/g, ''))}
            placeholder={t('setup.bicPh')}
            autoComplete="off"
            serverError={serverFields.bic}
          />
        </div>
        <div data-hint="bank-url">
          <Field
            {...bankForm.field('url')}
            label={t('setup.url')}
            type="url"
            value={url}
            onChange={(v) => setUrl(v.trim())}
            placeholder={t('setup.urlPh')}
            hint={t('setup.urlHint')}
            autoComplete="off"
            serverError={serverFields.url}
          />
        </div>
        <div className={BANK_ACTIONS}>
          <button type="button" className="cl-btn cl-btn-ghost" onClick={handleClose}>{t('setup.cancel')}</button>
          <button type="button" className="cl-btn cl-btn-primary" onClick={next}>{t('setup.next')}</button>
        </div>
        </div>

        <div className={BANK_PANEL} hidden={view !== 'access'}>
          <div className="cl-form-row" data-hint="bank-credentials">
            <Field
              {...accessForm.field('bankUser')}
                  disabled={creating}
              label={t('setup.username')}
              value={username}
              onChange={setUsername}
              placeholder={t('setup.usernamePh')}
              autoComplete="off"
              serverError={serverFields.bankUser}
            />
            <Field
              {...accessForm.field('bankPin')}
                  disabled={creating}
              label={t('setup.pin')}
              type="password"
              revealable
              value={pin}
              onChange={setPin}
              placeholder={t('setup.pinPh')}
              autoComplete="new-password"
              serverError={serverFields.bankPin}
            />
        </div>
        <div data-hint="bank-iban">
          <Field
            {...accessForm.field('iban')}
                disabled={creating}
            label={t('setup.iban')}
            value={formatIban(iban)}
            onChange={(v) => setIban(v.toUpperCase().replace(/\s+/g, ''))}
            placeholder={t('setup.ibanPh')}
            autoComplete="off"
            serverError={serverFields.iban}
          />
        </div>
        <div className="cl-form-row">
          <Field
            {...accessForm.field('accountName')}
                disabled={creating}
            label={t('setup.accountName')}
            value={accountName}
            onChange={setAccountName}
            placeholder={t('setup.accountNamePh')}
            autoComplete="off"
            serverError={serverFields.accountName}
          />
          <div className="cl-field">
            <span className="cl-field-label">{t('setup.color')}</span>
            <ColorPicker disabled={creating} value={color} onChange={setColor} label={t('setup.color')} optionLabel={(c) => t('setup.colorOption', { color: c })} />
          </div>
        </div>
        <div className={BANK_ACTIONS}>
          <button type="button" className="cl-btn cl-btn-ghost" disabled={creating} onClick={() => setStep('bank')}>{t('setup.back')}</button>
          <LoadingButton type="button" className="cl-btn cl-add-accent" loading={creating} onClick={submit}>{t('setup.create')}</LoadingButton>
        </div>
        {createError != null && <ErrorNotice error={createError} title={t('setup.createFailed')} />}
        </div>

        {view === 'progress' && (
          <div className={BANK_PANEL}>
            {sync.state.phase === 'error' && <p className={BANK_INTRO}>{t('setup.createdButSyncFailed')}</p>}
            <SyncProgress
              state={sync.state}
              onSubmitTan={(tan) => void sync.submitTan(tan)}
              onRetry={createdId !== null ? () => void runSync(createdId) : undefined}
            />
            {sync.state.phase !== 'error' && <p className={BANK_INTRO}>{t('setup.cancelHint')}</p>}
            <div className={BANK_ACTIONS}>
              <button
                type="button"
                className="cl-btn cl-btn-ghost"
                onClick={() => { sync.cancel(); finish() }}
              >
                {sync.state.phase === 'error' ? t('setup.close') : t('setup.cancel')}
              </button>
            </div>
          </div>
        )}
      </div>
    </Modal>
  )
}
