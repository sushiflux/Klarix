import { useCallback, useEffect, useState } from 'react'
import * as profileApi from '../../api/profile'
import { extractApiError } from '../../api/errors'
import { useAuth } from '../../context/AuthContext'
import { useIconPack } from '../../context/IconPackContext'
import type { IconPackId } from '../../data/iconPacks'
import { STORAGE_KEYS } from '../../storage/keys'

export type ProfileSection = 'profile' | 'prefs'

interface Values { displayName: string; email: string; animDash: boolean; iconPack: IconPackId }

export interface SectionStatus { saving: boolean; saved: boolean; error: unknown; fields: Record<string, string> }
const IDLE: SectionStatus = { saving: false, saved: false, error: null, fields: {} }

/**
 * The profile data of the settings page, loaded once and kept in the page, so edits survive a switch between tabs.
 * The server stores all four values in one call; each section ("Profil", "In deinem Konto") saves only its own values and sends the
 * last SAVED values of the other section, so an unsaved edit of the other tab is never written by accident.
 */
export function useProfileSettings() {
  const { user, setDisplayName: setAuthDisplayName } = useAuth()
  const { setIconPack } = useIconPack()
  const [draft, setDraft] = useState<Values>({ displayName: '', email: '', animDash: true, iconPack: 'material' })
  const [base, setBase] = useState<Values>(draft)
  const [loadError, setLoadError] = useState<unknown>(null)
  const [status, setStatus] = useState<Record<ProfileSection, SectionStatus>>({ profile: IDLE, prefs: IDLE })

  useEffect(() => {
    let alive = true
    profileApi.getProfile().then(p => {
      if (!alive) return
      const v: Values = { displayName: p.displayName, email: p.email, animDash: p.playDashboardAnimations, iconPack: (p.iconPack as IconPackId) || 'material' }
      setDraft(v); setBase(v)
      localStorage.setItem(STORAGE_KEYS.animDashboard, p.playDashboardAnimations ? 'true' : 'false')
    }).catch(e => { if (alive) setLoadError(e) })
    return () => { alive = false }
  }, [user?.userId])

  const patchStatus = (section: ProfileSection, s: Partial<SectionStatus>) => setStatus(prev => ({ ...prev, [section]: { ...prev[section], ...s } }))

  // An edit clears the confirmation of its own section
  const edit = useCallback(<K extends keyof Values>(section: ProfileSection, key: K, value: Values[K]) => {
    setDraft(d => ({ ...d, [key]: value }))
    setStatus(prev => ({ ...prev, [section]: { ...prev[section], saved: false } }))
  }, [])

  const save = async (section: ProfileSection) => {
    const own = section === 'profile'
    patchStatus(section, { saving: true, saved: false, error: null, fields: {} })
    try {
      const result = await profileApi.updateProfile({
        displayName: own ? draft.displayName : base.displayName,
        email: own ? draft.email : base.email,
        playDashboardAnimations: own ? base.animDash : draft.animDash,
        iconPack: own ? base.iconPack : draft.iconPack,
      })
      if (own) {
        setAuthDisplayName(result.displayName || draft.displayName)
        setBase(b => ({ ...b, displayName: draft.displayName, email: draft.email }))
      } else {
        localStorage.setItem(STORAGE_KEYS.animDashboard, draft.animDash ? 'true' : 'false')
        setIconPack(draft.iconPack)
        setBase(b => ({ ...b, animDash: draft.animDash, iconPack: draft.iconPack }))
      }
      patchStatus(section, { saving: false, saved: true })
    } catch (err) {
      const apiError = extractApiError(err)
      if (own && apiError.code === 'validation_failed' && apiError.fields && (apiError.fields.displayName || apiError.fields.email)) {
        patchStatus(section, { saving: false, fields: apiError.fields })
      } else patchStatus(section, { saving: false, error: err })
    }
  }

  return { draft, edit, save, status, loadError }
}

export type ProfileSettings = ReturnType<typeof useProfileSettings>
