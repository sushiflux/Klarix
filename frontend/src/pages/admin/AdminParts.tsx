import type { ReactNode } from 'react'
import Toggle from '../../components/controls/Toggle'

// Building blocks of the settings tabs of the App-Administration (cards with a title and switch rows), shared with the program tab.

// Columns of a settings tab: as many 360 px columns as fit (never wider than the container, so a phone gets one column), one column on phones
export const COLS = 'cl-admin-cols grid grid-cols-[repeat(auto-fit,minmax(min(360px,100%),1fr))] gap-5 [align-items:start] to-600:grid-cols-[minmax(0,1fr)]'

export function Section({ icon, title, sub, children, hint, id }: { icon: ReactNode; title: string; sub: string; children: ReactNode; hint?: string; id?: string }) {
  return (
    <section id={id} className="cl-card cl-card-pad cl-admin-section min-w-0" data-hint={hint}>
      <h2 className="cl-card-title mb-1">{icon} {title}</h2>
      <p className="cl-admin-sub m-[0_0_1.25rem] text-[0.82rem] text-text-2">{sub}</p>
      {children}
    </section>
  )
}

export function SwitchRow({ label, sub, value, onChange, disabled }: { label: string; sub?: string; value: boolean; onChange: (v: boolean) => void; disabled?: boolean }) {
  return (
    <div className="cl-switch-row cl-switch-row--bordered">
      <div>
        <div className="cl-switch-row-title text-[0.875rem] text-text [font-weight:600]">{label}</div>
        {sub && <div className="cl-switch-row-sub mt-[2px] text-[0.78rem] text-text-2">{sub}</div>}
      </div>
      <Toggle checked={value} onChange={onChange} aria-label={label} disabled={disabled} />
    </div>
  )
}
