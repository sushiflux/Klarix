import { useState } from 'react'
import { renderInline } from '../../components/whatsnew/richText'
import type { LicenseBlock, LicenseComponent } from './licenses'

function LicenseRow({ c }: { c: LicenseComponent }) {
  // The licence text is only put into the page while its row is open (the full list is large)
  const [open, setOpen] = useState(false)
  return (
    <details className="cl-lic" onToggle={e => setOpen((e.currentTarget as HTMLDetailsElement).open)}>
      <summary className="cl-lic-sum">
        <span className="cl-lic-name">{c.name}</span>
        {c.licence && <span className="cl-badge cl-lic-badge">{c.licence}</span>}
      </summary>
      {open && (
        <div className="cl-lic-body">
          {c.meta.length > 0 && <ul className="cl-lic-meta">{c.meta.map((m, i) => <li key={i}>{m}</li>)}</ul>}
          {c.text && <pre className="cl-lic-pre cl-scroll" tabIndex={0}>{c.text}</pre>}
        </div>
      )}
    </details>
  )
}

export default function LicenseList({ blocks }: { blocks: LicenseBlock[] }) {
  return (
    <div className="cl-lic-list cl-scroll">
      {blocks.map((b, i) => {
        if (b.kind === 'heading') return <h3 key={i} className="cl-lic-heading">{b.text}</h3>
        if (b.kind === 'paragraph') return <p key={i} className="cl-lic-p">{renderInline(b.text)}</p>
        if (b.kind === 'list') return <ul key={i} className="cl-lic-ul">{b.items.map((it, j) => <li key={j}>{renderInline(it)}</li>)}</ul>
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
