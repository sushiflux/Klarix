import { createContext, useContext } from 'react'
import { HIDDEN_UI } from './updateState'
import type { UpdateController } from './useUpdateState'

export const UpdateContext = createContext<UpdateController | null>(null)

/** What a component sees without <UpdateProvider> (and a non-administrator): the plain icon, nothing to do. */
const NONE: UpdateController = {
  ui: HIDDEN_UI, status: null, loaded: true, restartSeconds: 0, unreachable: false, demo: false,
  check: async () => {}, install: async () => '', refresh: async () => {}, loadHistory: async () => [],
  desktop: {
    lostWork: () => [], serverWork: null, clearServerWork: () => {}, busy: null, closing: false, error: null, clearError: () => {},
    restart: async () => 'failed', setApplyOnExit: async () => 'failed', retryDownload: async () => false,
  },
}

/** The one update state of the page (info icon, slot, window all read the same). */
export const useUpdate = (): UpdateController => useContext(UpdateContext) ?? NONE
