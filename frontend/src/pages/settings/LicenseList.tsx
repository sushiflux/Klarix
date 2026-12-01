import { useState } from 'react'
import { renderInline } from '../../components/whatsnew/richText'
import type { LicenseBlock, LicenseComponent } from './licenses'

function LicenseRow({ c }: { c: LicenseComponent }) {
  // The licence text is only put into the page while its row is open (the full list is large)
  const [open, setOpen] = useState(false)
  return (
    <details className="cl-lic [border-bottom:1px_solid_var(--c-border-l)]" onToggle={e => setOpen((e.currentTarget as HTMLDetailsElement).open)}>
      <summary className="cl-lic-sum flex min-h-(--target) cursor-pointer items-center gap-3 text-[0.875rem] text-text [list-style:none]">
        <span className="cl-lic-name min-w-0 flex-[1_1_auto] wrap-anywhere [font-weight:500]">{c.name}</span>
        {c.licence && <span className="cl-badge cl-lic-badge flex-none text-text-2 [background:var(--c-surface-2)] [border:1px_solid_var(--c-border)] [font-weight:600]">{c.licence}</span>}
      </summary>
      {open && (
        <div className="cl-lic-body flex flex-col gap-2 p-[0_0_0.875rem_1.5rem]">
          {c.meta.length > 0 && <ul className="cl-lic-meta m-0 p-0 text-[0.8rem] text-text-2 wrap-anywhere [list-style:none]">{c.meta.map((m, i) => <li key={i}>{m}</li>)}</ul>}
          {c.text && <pre className="cl-lic-pre cl-scroll m-0 max-h-[280px] overflow-auto rounded-sm p-3 text-[0.76rem] whitespace-pre-wrap text-text wrap-anywhere [background:var(--c-surface-2)] [border:1px_solid_var(--c-border)] [font-family:ui-monospace,SFMono-Regular,Menlo,Consolas,monospace] [line-height:1.55]" tabIndex={0}>{c.text}</pre>}
        </div>
      )}
    </details>
  )
}

export default function LicenseList({ blocks }: { blocks: LicenseBlock[] }) {
  return (
    <div className="cl-lic-list cl-scroll max-h-[70vh] overflow-y-auto rounded-md p-[0_1rem_0.5rem] [background:var(--c-surface)] [border:1px_solid_var(--c-border)]">
      {blocks.map((b, i) => {
        if (b.kind === 'heading') return <h3 key={i} className="cl-lic-heading m-[1.25rem_0_0.5rem] text-[0.95rem] text-heading [font-weight:600]">{b.text}</h3>
        if (b.kind === 'paragraph') return <p key={i} className="cl-lic-p m-[0.5rem_0] text-[0.875rem] text-text-2 wrap-anywhere [line-height:1.6]">{renderInline(b.text)}</p>
        if (b.kind === 'list') return <ul key={i} className="cl-lic-ul m-[0.5rem_0_0.5rem_1.1rem] text-[0.85rem] text-text-2 wrap-anywhere [line-height:1.6]">{b.items.map((it, j) => <li key={j}>{renderInline(it)}</li>)}</ul>
        if (b.kind === 'table') {
          const [head, ...rows] = b.rows
          return (
            <div key={i} className="cl-table-scroll">
              <table className="cl-lic-table">
                <thead><tr>{head.map((h, j) => <th key={j}>{h}</th>)}</tr></thead>
                <tbody>{rows.map((r, j) => <tr key={j}>{r.map((c, k) => <td key={k}>{c}</td>)}</tr>)}</tbody>
              </table>
            </div>
          )
        }
        return <LicenseRow key={i} c={b} />
      })}
    </div>
  )
}
