import { useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'
import InfoIcon from './InfoIcon'
import UpdateSlotCard from './UpdateSlotCard'
import { DEMO_STATE_KEYS, demoInputs, type DemoStateKey } from './updateDemo'
import { mapUpdateState } from './updateState'

/**
 * Demo gallery (`?updateDemo=gallery`, dev server and e2e builds only): every state of the info icon and the update slot side by side,
 * built by the real mapping from made-up server data. Nothing is requested, nothing is clickable.
 */
export default function UpdateDemoGallery() {
  const { i18n } = useTranslation('dialogs')
  const [, force] = useState(0)
  // The made-up texts follow the UI language
  useEffect(() => {
    const on = () => force((n) => n + 1)
    i18n.on('languageChanged', on)
    return () => { i18n.off('languageChanged', on) }
  }, [i18n])
  const noop = () => {}

  return (
    <div className="cl-update-gallery" data-demo-gallery>
      {DEMO_STATE_KEYS.map((key: DemoStateKey) => {
        const d = demoInputs(key)
        const ui = mapUpdateState({ admin: true, status: d.status, run: d.run, checking: d.checking, requestError: d.requestError, connectionLost: d.connectionLost })
        return (
          <section key={key} className="cl-update-gallery-cell" data-demo-state={key}>
            <h3 className="cl-update-gallery-t">
              <span>{key}</span>
              <InfoIcon stateOverride={ui} onClick={noop} />
            </h3>
            <UpdateSlotCard ui={ui} status={d.status} context={{ restartSeconds: d.restartSeconds }} onCheck={noop} onMain={noop} />
          </section>
        )
      })}
    </div>
  )
}
