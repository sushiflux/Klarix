// Third-party licence list: the server sends THIRD-PARTY-NOTICES.md; it is parsed into readable blocks, one expandable row per component.

export interface LicenseComponent { kind: 'component'; name: string; licence: string; meta: string[]; text: string }
export type LicenseBlock =
  | { kind: 'heading'; text: string }
  | { kind: 'paragraph'; text: string }
  | { kind: 'list'; items: string[] }
  | { kind: 'table'; rows: string[][] }
  | LicenseComponent


const stripTicks = (v: string) => v.replace(/`/g, '').trim()
const FENCE = '```'

export function parseLicenses(markdown: string): LicenseBlock[] {
  const blocks: LicenseBlock[] = []
  const lines = markdown.split(/\r?\n/)
  let list: string[] = []
  let table: string[][] = []
  let para: string[] = []
  const flush = () => {
    if (list.length) blocks.push({ kind: 'list', items: list })
    if (table.length) blocks.push({ kind: 'table', rows: table })
    if (para.length) blocks.push({ kind: 'paragraph', text: para.join(' ') })
    list = []; table = []; para = []
  }
  for (let i = 0; i < lines.length; i++) {
    const line = lines[i].trimEnd()
    const component = /^### (.+)$/.exec(line)
    if (component) {
      flush()
      const c: LicenseComponent = { kind: 'component', name: component[1], licence: '', meta: [], text: '' }
      for (i += 1; i < lines.length; i++) {
        const l = lines[i].trimEnd()
        if (/^#{1,3} /.test(l)) { i -= 1; break }
        if (l.startsWith(FENCE)) {
          const body: string[] = []
          for (i += 1; i < lines.length && !lines[i].startsWith(FENCE); i++) body.push(lines[i])
          c.text = body.join('\n').trim()
          continue
        }
        const meta = /^- ([^:]+): (.*)$/.exec(l)
        if (meta) {
          if (/^licen[cs]e$/i.test(meta[1])) c.licence = stripTicks(meta[2])
          else c.meta.push(meta[1] + ': ' + stripTicks(meta[2]))
        }
      }
      blocks.push(c)
      continue
    }
    const heading = /^#{1,2} (.+)$/.exec(line)
    if (heading) { flush(); blocks.push({ kind: 'heading', text: heading[1] }); continue }
    if (line.startsWith('|')) {
      if (list.length || para.length) flush()
      if (!/^\|[-\s|]+\|$/.test(line)) table.push(line.split('|').slice(1, -1).map(c => c.trim()))
      continue
    }
    const bullet = /^- (.*)$/.exec(line)
    if (bullet) { if (para.length || table.length) flush(); list.push(bullet[1]); continue }
    if (!line.trim()) { flush(); continue }
    para.push(line.trim())
  }
  flush()
  return blocks
}

/** Number of components in the list (the rows that open to a licence text). */
export const countComponents = (blocks: LicenseBlock[]): number => blocks.filter(b => b.kind === 'component').length
