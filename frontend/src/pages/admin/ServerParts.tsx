import type { ReactNode } from 'react'

// Small parts of the cards on the server tab, shared with the database card of the Windows program tab (pages/admin/DatabaseCard.tsx).

export type Level = 'ok' | 'warn' | 'crit'

export function StatRow({ label, value, level }: { label: string; value: string; level?: Level }) {
  return (
    <div className="cl-srv-row flex items-baseline justify-between gap-4 p-[0.45rem_0] [border-bottom:1px_solid_var(--c-border-l)]">
      <span className="cl-srv-label text-[0.85rem] text-text-2">{label}</span>
      <span className="cl-srv-value text-right text-[0.85rem] wrap-anywhere [font-family:ui-monospace,SFMono-Regular,Menlo,Consolas,monospace] [font-weight:600]" data-level={level}>{value}</span>
    </div>
  )
}

// A calm note with a thin accent line at its left edge (warning or information); the text keeps the normal text colour
export function Note({ kind, children }: { kind: 'warn' | 'info'; children: ReactNode }) {
  return (
    <p className="cl-srv-note relative mt-3 overflow-hidden rounded-sm p-[0.6rem_0.75rem_0.6rem_1rem] text-[0.82rem] text-text wrap-anywhere" data-kind={kind}>
      {children}
    </p>
  )
}

export function SectionCard({ icon, title, sub, children, action }: {
  icon: ReactNode; title: string; sub: string; children: ReactNode; action?: ReactNode
}) {
  return (
    <section className="cl-card cl-card-pad">
      <div className="cl-srv-head mb-5 flex items-center justify-between gap-4">
        <div className="cl-srv-headmain flex min-w-0 items-center gap-2.5">
          <div className="cl-srv-icon flex h-[34px] w-[34px] shrink-0 items-center justify-center rounded-sm text-text-2 [background:var(--c-surface-2)]" aria-hidden="true">{icon}</div>
          <div>
            <h2 className="cl-srv-title text-[0.925rem] text-text [font-weight:600] [line-height:1.3]">{title}</h2>
            <div className="cl-srv-sub text-[0.78rem] text-text-2">{sub}</div>
          </div>
        </div>
        {action}
      </div>
      {children}
    </section>
  )
}
