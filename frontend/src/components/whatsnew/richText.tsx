import type { ReactNode } from 'react'

// Tiny, safe text renderer: **bold**, `code` and https links become elements, everything else stays text. No HTML is ever injected.

const INLINE = /(\*\*[^*]+\*\*|`[^`]+`|\[[^\]]+\]\(https:\/\/[^)\s]+\))/g

export function renderInline(text: string): ReactNode[] {
  return text.split(INLINE).map((part, i) => {
    if (part.startsWith('**') && part.endsWith('**') && part.length > 4) return <strong key={i}>{part.slice(2, -2)}</strong>
    if (part.startsWith('`') && part.endsWith('`') && part.length > 2) return <code key={i}>{part.slice(1, -1)}</code>
    const link = /^\[([^\]]+)\]\((https:\/\/[^)\s]+)\)$/.exec(part)
    if (link) return <a key={i} href={link[2]} target="_blank" rel="noreferrer noopener">{link[1]}</a>
    return part
  })
}

/** Markdown subset for release notes: headings, bullet lists, paragraphs. Rendered as React elements. */
export function renderMarkdownLite(markdown: string): ReactNode {
  const blocks: ReactNode[] = []
  let list: string[] = []
  let para: string[] = []
  const flushList = () => {
    if (list.length) blocks.push(<ul key={blocks.length}>{list.map((l, i) => <li key={i}>{renderInline(l)}</li>)}</ul>)
    list = []
  }
  const flushPara = () => {
    if (para.length) blocks.push(<p key={blocks.length}>{renderInline(para.join(' '))}</p>)
    para = []
  }
  for (const raw of markdown.split(/\r?\n/)) {
    const line = raw.trim()
    const heading = /^#{1,6}\s+(.*)$/.exec(line)
    const bullet = /^[-*]\s+(.*)$/.exec(line)
    if (!line) {
      flushList()
      flushPara()
    } else if (heading) {
      flushList()
      flushPara()
      blocks.push(<h4 key={blocks.length}>{renderInline(heading[1])}</h4>)
    } else if (bullet) {
      flushPara()
      list.push(bullet[1])
    } else {
      flushList()
      para.push(line)
    }
  }
  flushList()
  flushPara()
  return blocks
}
