// Shared by the PDF build (build-docs.mjs, runs in the Playwright container) and the HTML build (build-web.mjs, pure Node):
// Markdown rendering with the manual's extras and the HTML manual page itself. The Markdown parser is passed in by the caller,
// so each script resolves it from its own node_modules.
import { existsSync, readFileSync, writeFileSync, mkdirSync, copyFileSync, rmSync } from 'node:fs'
import { join, dirname, basename } from 'node:path'

export const escape = (text) => String(text).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;')
export const INTER_WEIGHTS = [400, 500, 600, 700, 800]
export const interFiles = (w) => [`inter-latin-${w}-normal.woff2`, `inter-latin-ext-${w}-normal.woff2`]

/** Returns render(markdown, imageSrc). `Marked` is the class from the "marked" package, `versionLine` line 1 of version.txt. */
export function createRenderer({ Marked, versionLine }) {
  const today = new Date().toISOString().slice(0, 10)
  // ── callouts
  const ICONS = {
    note: '<circle cx="12" cy="12" r="9"/><path d="M12 8h.01M11 12h1v4h1"/>',
    tip: '<path d="M9 18h6M10 21h4M12 3a6 6 0 0 0-4 10.5c.7.7 1 1.4 1 2.5h6c0-1.1.3-1.8 1-2.5A6 6 0 0 0 12 3z"/>',
    warn: '<path d="M12 9v4M12 17h.01"/><path d="M10.3 3.9 2.4 18a2 2 0 0 0 1.7 3h15.8a2 2 0 0 0 1.7-3L13.7 3.9a2 2 0 0 0-3.4 0z"/>',
    open: '<circle cx="12" cy="12" r="9"/><path d="M12 7v5l3 3"/>',
    decision: '<path d="M5 12l5 5L20 7"/>',
  }
  const icon = (name) => `<svg class="callout-icon" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">${ICONS[name]}</svg>`
  const CALLOUTS = {
    HINWEIS: ['note', 'Hinweis'], NOTE: ['note', 'Note'], TIPP: ['tip', 'Tipp'], TIP: ['tip', 'Tip'],
    WARNUNG: ['warn', 'Warnung'], WARNING: ['warn', 'Warning'], OFFEN: ['open', 'Offen'], OPEN: ['open', 'Open'],
    ENTSCHEIDUNG: ['decision', 'Entscheidung'], DECISION: ['decision', 'Decision'],
  }

  /** Markdown -> { meta, html, toc, figures }. `imageSrc(path)` decides where images point to (data URI for the PDF, relative for the web). */
  function render(markdownSource, imageSrc) {
    let markdown = markdownSource
    const meta = {}
    const fm = /^---\n([\s\S]*?)\n---\n/.exec(markdown)
    if (fm) {
      for (const line of fm[1].split('\n')) {
        const m = /^(\w+):\s*(.*)$/.exec(line)
        if (m) meta[m[1]] = m[2].trim()
      }
      markdown = markdown.slice(fm[0].length)
    }
    if (meta.version === 'auto') meta.version = versionLine
    if (meta.date === 'auto') meta.date = today
    const en = (meta.lang || 'de') === 'en'

    // Figures are numbered in document order; {{fig:x}} refers to bilder/x.png
    const figNo = new Map()
    for (const m of markdown.matchAll(/^!\[[^\]]*\]\(([^)\s]+)(?:\s+"[^"]*")?\)\s*$/gm)) figNo.set(basename(m[1]).replace(/\.\w+$/, ''), figNo.size + 1)
    markdown = markdown.replace(/\{\{fig:([\w-]+)\}\}/g, (_, id) => {
      if (!figNo.has(id)) throw new Error(`reference to unknown figure: ${id}`)
      return `<a href="#fig-${id}">${en ? 'Figure' : 'Abbildung'} ${figNo.get(id)}</a>`
    })

    // {{chapter:id}} becomes the number of the chapter whose heading carries {#id}
    const chapterNo = new Map()
    for (const m of markdown.matchAll(/^# (\d+) .*\{#([\w-]+)\}\s*$/gm)) chapterNo.set(m[2], m[1])
    markdown = markdown.replace(/\{\{chapter:([\w-]+)\}\}/g, (_, id) => {
      if (!chapterNo.has(id)) throw new Error(`reference to unknown chapter: ${id}`)
      return `<a href="#${id}">${chapterNo.get(id)}</a>`
    })

    const toc = []
    const used = new Set()
    const slugify = (text) => {
      let slug = text.toLowerCase().normalize('NFKD').replace(/[̀-ͯ]/g, '').replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '') || 'kapitel'
      while (used.has(slug)) slug += '-x'
      used.add(slug)
      return slug
    }
    const figures = []
    const marked = new Marked({
      renderer: {
        heading(token) {
          let text = token.text
          let explicit = null
          const idm = /\s*\{#([\w-]+)\}\s*$/.exec(text)
          if (idm) { explicit = idm[1]; text = text.slice(0, idm.index) }
          const id = explicit ?? slugify(text)
          if (explicit) used.add(explicit)
          if (token.depth === 1) {
            const numbered = /^(\d+)\s+(.*)$/.exec(text)
            const title = numbered ? numbered[2] : text
            const number = numbered ? numbered[1].padStart(2, '0') : ''
            toc.push({ level: 1, id, number, title: escape(title) })
            return `<h1 id="${id}" class="chapter">${number ? `<span class="chapter-no">${number}</span>` : ''}<span class="chapter-title">${escape(title)}</span></h1>\n`
          }
          const html = this.parser.parseInline(token.tokens.map((t) => (t.type === 'text' ? { ...t, text: t.text.replace(/\s*\{#[\w-]+\}\s*$/, ''), raw: t.raw.replace(/\s*\{#[\w-]+\}\s*$/, '') } : t)))
          const numbered = /^(\d+(?:\.\d+)+)\s+(.*)$/.exec(text)
          if (token.depth === 2) toc.push({ level: 2, id, title: numbered ? escape(numbered[2]) : html, number: numbered ? numbered[1] : '' })
          if (numbered) return `<h${token.depth} id="${id}"><span class="section-no">${numbered[1]}</span> ${escape(numbered[2])}</h${token.depth}>\n`
          return `<h${token.depth} id="${id}">${html}</h${token.depth}>\n`
        },
        paragraph(token) {
          const only = token.tokens.length === 1 && token.tokens[0].type === 'image' ? token.tokens[0] : null
          if (!only) return false
          const id = basename(only.href).replace(/\.\w+$/, '')
          const n = figNo.get(id)
          figures.push({ id, n, caption: only.text })
          return `<figure id="fig-${id}"><a class="fig-link" href="${escape(only.href)}"><img src="${escape(imageSrc(only.href))}" alt="${escape(only.title || only.text)}"></a>` +
            `<figcaption><span class="fig-label">${en ? 'Figure' : 'Abbildung'} ${n}:</span> ${escape(only.text)}</figcaption></figure>\n`
        },
        blockquote(token) {
          const marker = /^\s*\[!(\w+)\]\s*/.exec(token.text)
          const callout = marker ? CALLOUTS[marker[1].toUpperCase()] : null
          let inner = this.parser.parse(token.tokens)
          if (!callout) return `<blockquote>${inner}</blockquote>\n`
          inner = inner.replace(/\[!\w+\]\s*/, '')
          return `<blockquote class="callout ${callout[0]}"><div class="callout-head">${icon(callout[0])}<span>${callout[1]}</span></div>${inner}</blockquote>\n`
        },
      },
    })
    const html = marked.parse(markdown)
    return { meta, html, toc, figures, en }
  }
  return render
}

// ── HTML manual (part of the app: served from /handbuch/<lang>/index.html, strict CSP: no inline script, own fonts, own stylesheet)
const webCss = `
${INTER_WEIGHTS.filter((w) => w <= 700).flatMap((w) => interFiles(w).map((f, i) => `@font-face { font-family: Inter; src: url(fonts/${f}) format('woff2'); font-weight: ${w}; font-style: normal; font-display: swap;${i ? ' unicode-range: U+0100-02BA, U+02BD-02C5, U+02C7-02CC, U+02CE-02D7, U+02DD-02FF, U+0304, U+0308, U+0329, U+1D00-1DBF, U+1E00-1E9F, U+1EF2-1EFF, U+2020, U+20A0-20AB, U+20AD-20C0, U+2113, U+2C60-2C7F, U+A720-A7FF;' : ''} }`)).join('\n')}
/* Neutral surfaces: the values of the app's tokens (frontend/src/styles/tokens.css, light and dark), copied because the manual is standalone.
   The brand colours only accent (links, numbers, captions, the line of the current contents entry). data-theme is set by manual-web.js before first paint. */
:root { color-scheme: light; --top-h: 3.4rem; --bg: #ffffff; --panel: #f3f4f6; --ink: #111827; --ink-2: #4b5563; --muted: #5b6370; --line: #e5e7eb; --line-strong: #7d8590; --accent: #b3135a; --accent-2: #7a22cf;
  --note: #2c46b0; --note-bg: #eff6ff; --tip: #15803d; --tip-bg: #f0fdf4; --warn: #b01c1c; --warn-bg: #fef2f2; --open: #92400e; --open-bg: #fffbeb; --decision: #7a22cf; --decision-bg: #f3f4f6; --code-bg: #1a1a1a; --code-ink: #e8e8e8; --code-line: #ff7aad; }
:root[data-theme="dark"] { color-scheme: dark; --bg: #1c1c1c; --panel: #272727; --ink: #e8e8e8; --ink-2: #b4b4b4; --muted: #b4b4b4; --line: #414141; --line-strong: #7c7c7c; --accent: #ff7aad; --accent-2: #c79bff;
  --note: #8ea6f6; --note-bg: #192c4e; --tip: #4ade80; --tip-bg: #183124; --warn: #f87171; --warn-bg: #43201f; --open: #f0b25a; --open-bg: #39260c; --decision: #c79bff; --decision-bg: #272727; --code-bg: #272727; }
@media (prefers-reduced-motion: no-preference) { html { scroll-behavior: smooth; } }
* { box-sizing: border-box; }
html { scroll-padding-top: 5rem; }
body { margin: 0; background: var(--bg); color: var(--ink); font: 16px/1.65 Inter, system-ui, "Segoe UI", sans-serif; }
a { color: var(--accent); }
a:focus-visible, button:focus-visible { outline: 3px solid var(--accent-2); outline-offset: 2px; border-radius: 4px; }
.top { position: sticky; top: 0; z-index: 5; display: flex; align-items: center; gap: 1rem; min-height: var(--top-h); padding: 0.6rem 1rem; background: var(--bg); border-bottom: 1px solid var(--line); }
.top .brand { display: flex; align-items: center; gap: 0.6rem; font-weight: 700; color: var(--ink); text-decoration: none; }
.top .brand img { height: 28px; width: auto; }
.top .spacer { flex: 1; }
.top a.pill { padding: 0.35rem 0.8rem; border: 1px solid var(--line-strong); border-radius: 6px; color: var(--ink); text-decoration: none; font-size: 0.875rem; font-weight: 600; }
.top a.pill:hover { background: var(--panel); }
/* Full width: the contents sit at the left edge, the content column takes the rest; only running text keeps a readable measure. */
.layout { display: grid; grid-template-columns: 19rem minmax(0, 1fr); }
nav.toc { position: sticky; top: var(--top-h); align-self: start; height: calc(100vh - var(--top-h)); overflow: auto; padding: 1rem 0 2rem; background: var(--panel); border-right: 1px solid var(--line); font-size: 0.9rem; }
nav.toc ol { list-style: none; margin: 0; padding: 0; }
nav.toc a { position: relative; display: flex; gap: 0.5rem; padding: 0.25rem 1rem 0.25rem 1.1rem; color: var(--ink-2); text-decoration: none; }
nav.toc a:hover { color: var(--accent); }
/* current entry: thin straight accent line flush on the left edge, stronger text */
nav.toc a::before { content: ""; position: absolute; left: 0; top: 0; bottom: 0; width: 3px; background: transparent; }
nav.toc a.current { color: var(--ink); font-weight: 700; }
nav.toc a.current::before { background: var(--accent); }
nav.toc a.parent { color: var(--ink); }
nav.toc .l1 { margin-top: 0.7rem; font-weight: 700; } nav.toc .l1 a { color: var(--ink); }
nav.toc .l1 a:hover { color: var(--accent); }
nav.toc .no { min-width: 1.6rem; color: var(--accent-2); font-weight: 700; }
nav.toc .l2 a { padding-left: 3.2rem; font-size: 0.84rem; }
main { min-width: 0; padding: 1.5rem 2rem 5rem; }
main > :is(p, ul, ol, h2, h3, h4, blockquote, hr, dl, h1.chapter) { max-width: 52rem; }
h1.chapter { margin: 3.5rem 0 1.2rem; padding-bottom: 0.8rem; border-bottom: 1px solid var(--line); font-size: 2rem; line-height: 1.2; }
h1.chapter:first-child { margin-top: 0.5rem; }
.chapter-no { display: inline-block; margin-right: 0.6rem; color: var(--accent-2); font-weight: 700; }
.chapter-no::after { content: "."; color: var(--accent); }
h2 { margin: 2.2rem 0 0.6rem; font-size: 1.35rem; } h3 { margin: 1.6rem 0 0.4rem; font-size: 1.1rem; color: var(--ink-2); }
.section-no { color: var(--accent); margin-right: 0.3rem; }
li { margin: 0.3rem 0; } li::marker { color: var(--accent); font-weight: 700; }
code { font: 0.86em "JetBrains Mono", Consolas, monospace; font-variant-ligatures: none; background: var(--panel); border: 1px solid var(--line); border-radius: 4px; padding: 0.05rem 0.3rem; }
pre { background: var(--code-bg); color: var(--code-ink); border: 1px solid var(--line); border-left: 3px solid var(--code-line); border-radius: 6px; padding: 0.9rem 1.1rem; overflow-x: auto; }
:root[data-theme="dark"] pre { --code-ink: #e8e8e8; --code-line: #ff7aad; }
pre code { background: none; border: 0; padding: 0; color: inherit; }
table { width: 100%; border-collapse: separate; border-spacing: 0; margin: 1rem 0; border: 1px solid var(--line-strong); border-radius: 6px; overflow: hidden; font-size: 0.93rem; }
th { text-align: left; background: var(--panel); color: var(--ink); font-weight: 600; padding: 0.55rem 0.75rem; border-bottom: 1px solid var(--line-strong); } td { padding: 0.5rem 0.75rem; border-top: 1px solid var(--line); vertical-align: top; }
tbody tr:nth-child(even) td { background: var(--panel); }
blockquote { margin: 1.2rem 0; padding: 0.8rem 1rem; border-left: 3px solid var(--accent); background: var(--panel); border-radius: 0 6px 6px 0; }
blockquote p:last-child { margin-bottom: 0; }
.callout-head { display: flex; align-items: center; gap: 0.4rem; margin-bottom: 0.3rem; font-size: 0.78rem; font-weight: 700; text-transform: uppercase; letter-spacing: 0.1em; }
.callout-icon { width: 16px; height: 16px; }
.callout.note { border-color: var(--note); background: var(--note-bg); } .callout.note .callout-head { color: var(--note); }
.callout.tip { border-color: var(--tip); background: var(--tip-bg); } .callout.tip .callout-head { color: var(--tip); }
.callout.warn { border-color: var(--warn); background: var(--warn-bg); } .callout.warn .callout-head { color: var(--warn); }
.callout.open { border-color: var(--open); background: var(--open-bg); } .callout.open .callout-head { color: var(--open); }
.callout.decision { border-color: var(--decision); background: var(--decision-bg); } .callout.decision .callout-head { color: var(--decision); }
figure { margin: 1.6rem 0; }
figure img { display: block; max-width: 100%; height: auto; border: 1px solid var(--line-strong); border-radius: 6px; background: #fff; }
figcaption { margin-top: 0.5rem; font-size: 0.88rem; color: var(--muted); max-width: 52rem; }
.fig-label { font-weight: 700; color: var(--accent); }
@media (max-width: 62rem) { .layout { grid-template-columns: 1fr; } nav.toc { position: static; height: auto; max-height: none; border-right: 0; border-bottom: 1px solid var(--line); } main { padding: 1.2rem 1rem 4rem; } table { display: block; overflow-x: auto; } }
@media (max-width: 40rem) { .top { padding: 0.5rem 0.75rem; } .top .brand span { display: none; } .top a.pill { font-size: 0.8rem; padding: 0.3rem 0.55rem; } }
@media print { .top, nav.toc { display: none; } .layout { display: block; } main { padding: 0; } main > * { max-width: none; } }
`

function buildWeb(doc, pdfName, otherLang, otherLabel, outDir) {
  const { meta, html, toc, en } = doc
  const tocHtml = toc.map((e) => e.level === 1
    ? `<li class="l1"><a href="#${e.id}"><span class="no">${e.number}</span><span>${e.title}</span></a></li>`
    : `<li class="l2"><a href="#${e.id}">${e.title}</a></li>`).join('')
  return `<!doctype html>
<html lang="${meta.lang || 'de'}"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>${escape(meta.title)} ${escape(meta.subtitle)}</title><link rel="icon" href="favicon-32.png" type="image/png" sizes="32x32"><link rel="icon" href="favicon.ico" sizes="any"><link rel="stylesheet" href="manual.css"><script src="manual.js"></script></head>
<body>
<header class="top"><a class="brand" href="#start"><img src="logo.png" alt=""><span>${escape(meta.title)} · ${escape(meta.subtitle)}</span></a><span class="spacer"></span>
<a class="pill" href="${pdfName}">${en ? 'Download PDF' : 'Als PDF herunterladen'}</a><a class="pill" href="../${otherLang}/index.html" hreflang="${otherLang}">${otherLabel}</a></header>
<div class="layout"><nav class="toc" aria-label="${en ? 'Contents' : 'Inhalt'}"><ol>${tocHtml}</ol></nav><main>${html}</main></div>
</body></html>`
}

/**
 * Writes the HTML manual of one language into <root>/frontend/public/handbuch/<lang>/: page, stylesheet, logo, the pictures the
 * Markdown uses, the Inter font files and the PDF (copied from docs/handbuch, never rebuilt here).
 * `fontFile(file)` returns the path of an Inter woff2 file or null.
 */
export function writeWebManual({ root, render, fontFile, lang, mdPath, pdfFile, otherLang, otherLabel }) {
  const dir = dirname(join(root, mdPath))
  const md = readFileSync(join(root, mdPath), 'utf8').replace(/\r\n/g, '\n')
  const names = [...new Set([...md.matchAll(/!\[[^\]]*\]\((bilder\/[^)\s]+)/g)].map((m) => m[1]))]
  for (const n of names) if (!existsSync(join(dir, n))) throw new Error(`picture missing: ${join(dir, n)}`)
  if (!existsSync(join(dir, pdfFile))) throw new Error(`PDF missing: ${join(dir, pdfFile)} (build it with scripts/docs/docs.ps1 build and commit it)`)
  const web = join(root, 'frontend/public/handbuch', lang)
  rmSync(web, { recursive: true, force: true })
  mkdirSync(join(web, 'bilder'), { recursive: true })
  mkdirSync(join(web, 'fonts'), { recursive: true })
  const webDoc = render(md, (href) => href)
  writeFileSync(join(web, 'index.html'), buildWeb(webDoc, pdfFile, otherLang, otherLabel, web))
  writeFileSync(join(web, 'manual.css'), webCss)
  copyFileSync(join(root, 'scripts/docs/manual-web.js'), join(web, 'manual.js'))
  copyFileSync(join(root, 'branding/logo-256.png'), join(web, 'logo.png'))
  copyFileSync(join(root, 'branding/favicon-32.png'), join(web, 'favicon-32.png'))
  copyFileSync(join(root, 'branding/favicon.ico'), join(web, 'favicon.ico'))
  for (const n of names) copyFileSync(join(dir, n), join(web, n))
  for (const w of INTER_WEIGHTS.filter((x) => x <= 700)) for (const f of interFiles(w)) {
    const src = fontFile(f)
    if (src && existsSync(src)) copyFileSync(src, join(web, 'fonts', f))
  }
  copyFileSync(join(dir, pdfFile), join(web, pdfFile))
  console.log('HTML:', web, `(${webDoc.figures.length} figures, ${webDoc.toc.length} contents entries)`)
}
