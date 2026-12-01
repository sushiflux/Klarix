import { useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Plus, Pencil, Trash2, KeyRound, ShieldCheck, ShieldOff, User, PlusCircle, CheckCircle } from 'lucide-react'
import { parseItems, type CountdownItem } from '../../api/countdown'
import { extractApiError } from '../../api/errors'
import { resetUserTwoFactor } from '../../api/twoFactor'
import {
  getUsers, createUser, updateUser, resetPassword, deleteUser, ASSIGNABLE_ROLES,
  type UserItem, type CreateUserData, type UpdateUserData,
} from '../../api/users'
import { useAuth } from '../../context/AuthContext'
import { useSearchParams } from 'react-router'
import { useUrlPatch } from '../../hooks/useUrlParams'
import { useAuthRules } from '../../hooks/useAuthRules'
import { useFormValidation } from '../../hooks/useFormValidation'
import { USERNAME_SERVER_RESERVE, canonicalUsername, displayNameRules, email as emailRule, passwordRules, usernameRules } from '../../lib/rules'
import { formatDate, formatDateTime } from '../../i18n/format'
import { useConfirm, useInform } from '../../components/dialogs/useConfirm'
import { useStepUp, isStepUpCancelled } from '../../components/dialogs/useStepUp'
import Modal from '../../components/shared/Modal'
import Field from '../../components/form/Field'
import Toggle from '../../components/controls/Toggle'
import Segmented from '../../components/controls/Segmented'
import LoadingButton from '../../components/controls/LoadingButton'
import ErrorNotice from '../../components/feedback/ErrorNotice'
import { COUNT, EMPTY, FIELD, HINT, HINT_WARN, LABEL, MUTED_CELL, TOOLBAR } from './classes'

// ── Helpers ───────────────────────────────────────────────────────────────────

function initials(name: string) {
  const p = name.trim().split(/\s+/).filter(Boolean)
  return (p.length > 1 ? p[0][0] + p[p.length - 1][0] : (p[0] ?? '?').slice(0, 2)).toUpperCase()
}

// Role badge on .cl-badge: one full string per role (the admin one swaps fill, text and frame colour)
const ROLE_BADGE = 'cl-badge cl-role-badge gap-[0.3rem] text-text-2 [background:var(--c-surface-2)] [border:1px_solid_var(--c-border)] [font-weight:600]'
const ROLE_BADGE_ADMIN = 'cl-badge cl-role-badge cl-role-badge--admin gap-[0.3rem] text-text [background:var(--c-primary-l)] [border:1px_solid_var(--c-border-strong)] [font-weight:600]'
const FORM = 'cl-admin-form flex flex-col gap-2'
const FORM_ACTIONS = 'cl-admin-form-actions mt-2 flex justify-end gap-3'

function RoleBadge({ role }: { role: string }) {
  const { t } = useTranslation('frame')
  const admin = role === 'Administrator'
  return (
    <span className={admin ? ROLE_BADGE_ADMIN : ROLE_BADGE}>
      {admin ? <ShieldCheck size={11} aria-hidden="true" /> : <User size={11} aria-hidden="true" />}
      {admin ? t('user.roleAdmin') : t('user.roleUser')}
    </span>
  )
}

// A field answer of the server (400 validation_failed) goes to its field; anything else is shown as a notice
function splitServerError(err: unknown): { fields: Record<string, string>; rest: unknown } {
  const e = extractApiError(err)
  if (e.code === 'validation_failed' && e.fields && Object.keys(e.fields).some(k => k !== '')) return { fields: e.fields, rest: e.fields[''] ? err : null }
  if (e.code === 'user.username_taken' || e.code === 'user.username_invalid' || e.code === 'user.username_mixed_scripts') return { fields: { username: e.message }, rest: null }
  if (e.code === 'password.policy') return { fields: { password: e.message }, rest: null }
  return { fields: {}, rest: err }
}

const roleOptions = (t: (k: string) => string) =>
  ASSIGNABLE_ROLES.map(r => ({ value: r, label: r === 'Administrator' ? t('user.roleAdmin') : t('user.roleUser') }))

// ── Create ────────────────────────────────────────────────────────────────────

// "Passwort bei erster Anmeldung ändern" is on by default: the admin knows the password, the user should not keep it
const EMPTY_CREATE: CreateUserData = { username: '', password: '', displayName: '', email: '', role: 'Benutzer', mustChangePassword: true }

function CreateModal({ onClose, onSaved }: { onClose: () => void; onSaved: (u: UserItem) => void }) {
  const { t } = useTranslation('frame')
  const { run } = useStepUp()
  const authRules = useAuthRules()
  const [form, setForm] = useState<CreateUserData>(EMPTY_CREATE)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [serverFields, setServerFields] = useState<Record<string, string>>({})

  const v = useFormValidation(
    { username: usernameRules(authRules), password: passwordRules(authRules), displayName: displayNameRules(authRules), email: form.email ? [emailRule()] : [] },
    { username: form.username, password: form.password, displayName: form.displayName, email: form.email },
  )
  const set = <K extends keyof CreateUserData>(k: K, val: CreateUserData[K]) => setForm(f => ({ ...f, [k]: val }))

  const submit = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!v.attempt()) return
    setSaving(true); setError(null); setServerFields({})
    try {
      onSaved(await run(() => createUser({ ...form, displayName: form.displayName || canonicalUsername(form.username) })))
    } catch (err) {
      if (isStepUpCancelled(err)) return
      const s = splitServerError(err)
      setServerFields(s.fields); setError(s.rest)
    } finally { setSaving(false) }
  }

  return (
    <Modal title={t('admin.users.newTitle')} onClose={onClose} width="520px">
      <form onSubmit={submit} noValidate className={FORM}>
        <div className="cl-form-row">
          <Field {...v.field('username')} label={t('login.username')} value={form.username} onChange={x => set('username', x)} autoComplete="off" autoFocus serverError={serverFields.username} reserve={[USERNAME_SERVER_RESERVE]} />
          <Field {...v.field('password')} label={t('login.password')} type="password" revealable value={form.password} onChange={x => set('password', x)} autoComplete="new-password" serverError={serverFields.password} />
        </div>
        <div className="cl-form-row">
          <Field {...v.field('displayName')} label={t('account.displayName')} value={form.displayName} onChange={x => set('displayName', x)} serverError={serverFields.displayName} />
          <Field {...v.field('email')} label={t('account.email')} type="email" value={form.email} onChange={x => set('email', x)} serverError={serverFields.email} />
        </div>
        <div className={FIELD}>
          <span className={LABEL}>{t('admin.users.role')}</span>
          <Segmented ariaLabel={t('admin.users.role')} value={form.role} onChange={x => set('role', x)} options={roleOptions(t)} />
        </div>
        <div className="cl-switch-row">
          <span className="cl-switch-row-text">{t('admin.users.mustChange')}</span>
          <Toggle checked={form.mustChangePassword} onChange={x => set('mustChangePassword', x)} aria-label={t('admin.users.mustChange')} />
        </div>
        {error != null && <ErrorNotice error={error} title={t('admin.users.createFailed')} />}
        <div className={FORM_ACTIONS}>
          <button type="button" className="cl-btn cl-btn-ghost" onClick={onClose}>{t('common.cancel')}</button>
          <LoadingButton type="submit" className="cl-btn cl-add-accent" loading={saving}><Plus size={15} aria-hidden="true" /> {t('admin.users.create')}</LoadingButton>
        </div>
      </form>
    </Modal>
  )
}

// ── Edit ──────────────────────────────────────────────────────────────────────

function EditModal({ target, isLastAdmin, onClose, onSaved }: {
  target: UserItem; isLastAdmin: boolean; onClose: () => void; onSaved: (u: UserItem) => void
}) {
  const { t } = useTranslation('frame')
  const { run } = useStepUp()
  const authRules = useAuthRules()
  const [form, setForm] = useState<UpdateUserData>({
    displayName: target.displayName, email: target.email, role: target.role,
    mustChangePassword: target.mustChangePassword,
    countdownEnabled: target.countdownEnabled,
    countdownItemsJson: target.countdownItemsJson,
  })
  const [items, setItems] = useState<CountdownItem[]>(() => parseItems(target.countdownItemsJson).map(it => ({ ...it, time: it.time || '' })))
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [serverFields, setServerFields] = useState<Record<string, string>>({})

  const v = useFormValidation(
    { displayName: displayNameRules(authRules), email: form.email ? [emailRule()] : [] },
    { displayName: form.displayName, email: form.email },
  )
  const set = <K extends keyof UpdateUserData>(k: K, val: UpdateUserData[K]) => setForm(f => ({ ...f, [k]: val }))

  const submit = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!v.attempt()) return
    setSaving(true); setError(null); setServerFields({})
    try {
      const payload = { ...form, countdownItemsJson: items.length ? JSON.stringify(items) : null }
      // After saving, the dialog (which only exists to edit this one user) closes and the list behind it stays as it was
      onSaved(await run(() => updateUser(target.id, payload)))
    } catch (err) {
      if (isStepUpCancelled(err)) return
      const s = splitServerError(err)
      setServerFields(s.fields); setError(s.rest)
    } finally { setSaving(false) }
  }

  const addItem = () => setItems(p => [...p, { date: '', time: '', title: '', note: '' }])
  const removeItem = (i: number) => setItems(p => p.filter((_, idx) => idx !== i))
  const setItem = (i: number, k: keyof CountdownItem, val: string) => setItems(p => p.map((it, idx) => idx === i ? { ...it, [k]: val } : it))
  const lockedRole = isLastAdmin && target.role === 'Administrator'

  return (
    <Modal title={t('admin.users.editTitle', { name: target.username })} onClose={onClose} width="560px">
      <form onSubmit={submit} noValidate className={FORM}>
        <div className="cl-form-row">
          <Field {...v.field('displayName')} label={t('account.displayName')} value={form.displayName} onChange={x => set('displayName', x)} serverError={serverFields.displayName} />
          <Field {...v.field('email')} label={t('account.email')} type="email" value={form.email} onChange={x => set('email', x)} serverError={serverFields.email} />
        </div>
        <div className={FIELD}>
          <span className={LABEL}>{t('admin.users.role')}</span>
          <Segmented ariaLabel={t('admin.users.role')} value={form.role} onChange={x => set('role', x)}
            options={roleOptions(t).map(o => ({ ...o, disabled: lockedRole && o.value !== 'Administrator', tip: lockedRole && o.value !== 'Administrator' ? t('admin.users.lastAdmin') : undefined }))} />
          {lockedRole && <div className={HINT_WARN}>{t('admin.users.lastAdmin')}</div>}
        </div>
        <div className="cl-switch-row">
          <span className="cl-switch-row-text">{t('admin.users.mustChangeNext')}</span>
          <Toggle checked={form.mustChangePassword} onChange={x => set('mustChangePassword', x)} aria-label={t('admin.users.mustChangeNext')} />
        </div>

        <div className="cl-admin-countdown flex flex-col gap-2 pt-3.5 [border-top:1px_solid_var(--c-border-l)]">
          <div className="cl-section-label">{t('admin.users.countdown')}</div>
          <div className="cl-switch-row">
            <span className="cl-switch-row-text">{t('admin.users.countdownShow')}</span>
            <Toggle checked={form.countdownEnabled} onChange={x => set('countdownEnabled', x)} aria-label={t('admin.users.countdownShow')} />
          </div>
          {form.countdownEnabled && (
            <div className="cl-admin-items flex flex-col gap-3">
              {items.map((item, i) => (
                <div key={i} className="cl-admin-item flex flex-col gap-2.5 rounded-md p-3.5 [background:var(--c-surface-2)]">
                  <div className="cl-admin-item-head flex items-center justify-between text-[0.78rem] text-text-2 [font-weight:600]">
                    <span>{t('admin.users.entry', { n: i + 1 })}</span>
                    <button type="button" className="cl-icon-btn cl-icon-btn--danger cl-icon-btn--target" aria-label={t('admin.users.entryRemove', { n: i + 1 })} onClick={() => removeItem(i)}>
                      <Trash2 size={14} aria-hidden="true" />
                    </button>
                  </div>
                  <div className="cl-form-row">
                    <div className="cl-field"><label>{t('admin.users.date')}</label><input type="date" value={item.date} onChange={e => setItem(i, 'date', e.target.value)} /></div>
                    <div className="cl-field"><label>{t('admin.users.time')}</label><input type="time" value={item.time} onChange={e => setItem(i, 'time', e.target.value)} /></div>
                  </div>
                  <div className="cl-field"><label>{t('admin.users.itemTitle')}</label><input value={item.title} onChange={e => setItem(i, 'title', e.target.value)} /></div>
                  <div className="cl-field"><label>{t('admin.users.itemNote')}</label><textarea rows={2} value={item.note} onChange={e => setItem(i, 'note', e.target.value)} /></div>
                </div>
              ))}
              <button type="button" className="cl-btn cl-btn-ghost cl-admin-additem self-start" onClick={addItem}><PlusCircle size={15} aria-hidden="true" /> {t('admin.users.addEntry')}</button>
            </div>
          )}
        </div>

        {error != null && <ErrorNotice error={error} title={t('admin.users.saveFailed')} />}
        <div className={FORM_ACTIONS}>
          <button type="button" className="cl-btn cl-btn-ghost" onClick={onClose}>{t('common.cancel')}</button>
          <LoadingButton type="submit" className="cl-btn cl-btn-primary" loading={saving}><Pencil size={14} aria-hidden="true" /> {t('admin.save')}</LoadingButton>
        </div>
      </form>
    </Modal>
  )
}

// ── Reset password ────────────────────────────────────────────────────────────

function ResetPasswordModal({ target, onClose }: { target: UserItem; onClose: () => void }) {
  const { t } = useTranslation('frame')
  const { run } = useStepUp()
  const authRules = useAuthRules()
  const [pw, setPw] = useState('')
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [serverError, setServerError] = useState<string | null>(null)
  const [done, setDone] = useState(false)
  const v = useFormValidation({ password: passwordRules(authRules) }, { password: pw })

  const submit = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!v.attempt()) return
    setSaving(true); setError(null); setServerError(null)
    try { await run(() => resetPassword(target.id, pw)); setDone(true) } catch (err) {
      if (isStepUpCancelled(err)) return
      const s = splitServerError(err)
      setServerError(s.fields.password ?? s.fields.newPassword ?? null); setError(s.rest)
    } finally { setSaving(false) }
  }

  return (
    <Modal title={t('admin.users.resetTitle', { name: target.username })} onClose={onClose} width="440px">
      {done ? (
        <div className="cl-admin-done flex flex-col items-center gap-2 p-[0.5rem_0_1rem] text-center text-[0.875rem] text-income [font-weight:600]">
          <CheckCircle size={28} aria-hidden="true" />
          <div>{t('admin.users.resetDone')}</div>
          <button className="cl-btn cl-btn-ghost" onClick={onClose}>{t('common.close')}</button>
        </div>
      ) : (
        <form onSubmit={submit} noValidate className={FORM}>
          <Field {...v.field('password')} label={t('password.new')} type="password" revealable value={pw} onChange={setPw} autoComplete="new-password" autoFocus serverError={serverError} />
          <p className={HINT}>{t('admin.users.resetHint')}</p>
          {error != null && <ErrorNotice error={error} title={t('admin.users.resetFailed')} />}
          <div className={FORM_ACTIONS}>
            <button type="button" className="cl-btn cl-btn-ghost" onClick={onClose}>{t('common.cancel')}</button>
            <LoadingButton type="submit" className="cl-btn cl-btn-primary" loading={saving}><KeyRound size={14} aria-hidden="true" /> {t('admin.users.reset')}</LoadingButton>
          </div>
        </form>
      )}
    </Modal>
  )
}

// ── Main ──────────────────────────────────────────────────────────────────────

// The open dialog and its user live in the URL (?dialog=create|edit|password and ?user=<id>), so F5 keeps the view.
export default function AdminUsers() {
  const { t } = useTranslation('frame')
  const { user: me } = useAuth()
  const confirm = useConfirm()
  const inform = useInform()
  const { run } = useStepUp()
  const [users, setUsers] = useState<UserItem[]>([])
  const [loading, setLoading] = useState(true)
  const [loadError, setLoadError] = useState<unknown>(null)
  // dialog and user live in ONE query update: two separate setters in the same tick would overwrite each other
  const [params] = useSearchParams()
  const patchUrl = useUrlPatch()
  const dialog = params.get('dialog') ?? ''
  const userParam = params.get('user') ?? ''

  useEffect(() => { getUsers().then(setUsers).catch(setLoadError).finally(() => setLoading(false)) }, [])

  const adminCount = users.filter(u => u.role === 'Administrator').length
  const isLastAdmin = (u: UserItem) => u.role === 'Administrator' && adminCount === 1
  const target = users.find(u => String(u.id) === userParam) ?? null

  const update = (d: string, u?: UserItem) => patchUrl({ dialog: d, user: u ? String(u.id) : null })
  const open = (d: string, u?: UserItem) => update(d, u)
  const close = () => update('')

  const name = (u: UserItem) => u.displayName || u.username

  const handleDelete = async (u: UserItem) => {
    const ok = await confirm({
      title: t('admin.users.deleteTitle'),
      message: t('admin.users.deleteMessage', { name: name(u) }),
      confirmLabel: t('admin.users.delete'), tone: 'danger',
    })
    if (!ok) return
    try {
      await run(() => deleteUser(u.id))
      setUsers(prev => prev.filter(x => x.id !== u.id))
    } catch (err) {
      if (!isStepUpCancelled(err)) await inform({ title: t('admin.users.deleteFailed'), error: err, tone: 'error' })
    }
  }

  const handleResetTwoFactor = async (u: UserItem) => {
    const ok = await confirm({
      title: t('admin.users.twofaTitle'),
      message: t('admin.users.twofaMessage', { name: name(u) }),
      confirmLabel: t('admin.users.reset'), tone: 'danger',
    })
    if (!ok) return
    try {
      await run(() => resetUserTwoFactor(u.id))
      await inform({ title: t('admin.users.twofaDone'), message: t('admin.users.twofaDoneText', { name: name(u) }), tone: 'success' })
    } catch (err) {
      if (!isStepUpCancelled(err)) await inform({ title: t('admin.users.twofaFailed'), error: err, tone: 'error' })
    }
  }

  return (
    <div>
      <div className={TOOLBAR}>
        <div className={COUNT}>{t('admin.users.count', { users: users.length, admins: adminCount })}</div>
        <button className="cl-btn cl-add-accent" onClick={() => open('create')}><Plus size={15} aria-hidden="true" /> {t('admin.users.new')}</button>
      </div>

      {loadError != null && <ErrorNotice error={loadError} title={t('admin.users.loadFailed')} />}

      <div className="cl-card">
        {loading ? (
          <div className={EMPTY}>{t('common.loading')}</div>
        ) : users.length === 0 ? (
          <div className={EMPTY}>{t('admin.users.none')}</div>
        ) : (
          <div className="cl-table-scroll">
          <table className="cl-table">
            <thead>
              <tr>
                <th>{t('admin.users.colUser')}</th><th>{t('account.email')}</th><th>{t('admin.users.role')}</th>
                <th>{t('admin.users.colLastLogin')}</th><th>{t('admin.users.colCreated')}</th><th><span className="cl-sr-only">{t('admin.users.colActions')}</span></th>
              </tr>
            </thead>
            <tbody>
              {users.map(u => (
                <tr key={u.id}>
                  <td>
                    <div className="cl-admin-usercell flex items-center gap-3">
                      <span className="cl-avatar" aria-hidden="true">{initials(name(u))}</span>
                      <div>
                        <div className="cl-admin-username text-[0.875rem] text-text [font-weight:600]">{name(u)}{u.id === me?.userId && <span className="cl-admin-you ml-2 text-[0.72rem] text-text-3 [font-weight:400]">{t('admin.users.you')}</span>}</div>
                        <div className="cl-admin-handle text-[0.75rem] text-text-3">@{u.username}</div>
                      </div>
                    </div>
                  </td>
                  <td className={MUTED_CELL}>{u.email || '—'}</td>
                  <td><RoleBadge role={u.role} /></td>
                  <td className={MUTED_CELL}>{u.lastLoginAt ? formatDateTime(u.lastLoginAt) : '—'}</td>
                  <td className={MUTED_CELL}>{formatDate(u.createdAt)}</td>
                  <td>
                    <div className="cl-admin-actions flex justify-end gap-0">
                      <button className="cl-icon-btn cl-icon-btn--target" aria-label={t('admin.users.editLabel', { name: name(u) })} onClick={() => open('edit', u)}><Pencil size={15} aria-hidden="true" /></button>
                      <button className="cl-icon-btn cl-icon-btn--target" aria-label={t('admin.users.resetLabel', { name: name(u) })} onClick={() => open('password', u)}><KeyRound size={15} aria-hidden="true" /></button>
                      <button className="cl-icon-btn cl-icon-btn--target" aria-label={t('admin.users.twofaLabel', { name: name(u) })} onClick={() => handleResetTwoFactor(u)}><ShieldOff size={15} aria-hidden="true" /></button>
                      <button className="cl-icon-btn cl-icon-btn--danger cl-icon-btn--target"
                        aria-label={u.id === me?.userId ? t('admin.users.noSelfDelete') : isLastAdmin(u) ? t('admin.users.lastAdmin') : t('admin.users.deleteLabel', { name: name(u) })}
                        disabled={u.id === me?.userId || isLastAdmin(u)} onClick={() => handleDelete(u)}>
                        <Trash2 size={15} aria-hidden="true" />
                      </button>
                    </div>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
          </div>
        )}
      </div>

      {dialog === 'create' && <CreateModal onClose={close} onSaved={u => { setUsers(prev => [...prev, u].sort((a, b) => a.username.localeCompare(b.username))); close() }} />}
      {dialog === 'edit' && target && <EditModal target={target} isLastAdmin={isLastAdmin(target)} onClose={close} onSaved={u => { setUsers(prev => prev.map(x => x.id === u.id ? u : x)); close() }} />}
      {dialog === 'password' && target && <ResetPasswordModal target={target} onClose={close} />}
    </div>
  )
}
