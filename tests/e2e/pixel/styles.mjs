// Second channel of the pixel harness: computed styles. Pixels do not show cursor, transitions, pointer-events, user-select or the hover
// and focus look of elements that are not in an interaction state, so every element's getComputedStyle (and its ::before/::after) is recorded
// for a fixed list of properties, and every interactive element once more with :hover and once with :focus-visible forced through the
// DevTools protocol (CSS.forcePseudoState). Runs inside capture.mjs (Chromium only).

/** Rendering and interaction properties that are recorded (computed values). */
export const PROPS = [
  // box and layout
  'display', 'position', 'top', 'right', 'bottom', 'left', 'z-index', 'float', 'clear', 'box-sizing', 'width', 'height', 'min-width', 'min-height',
  'max-width', 'max-height', 'margin-top', 'margin-right', 'margin-bottom', 'margin-left', 'padding-top', 'padding-right', 'padding-bottom',
  'padding-left', 'overflow-x', 'overflow-y', 'overflow-wrap', 'overscroll-behavior', 'scrollbar-width', 'scrollbar-gutter', 'contain', 'container-type',
  'aspect-ratio', 'vertical-align',
  // flex and grid
  'flex-direction', 'flex-wrap', 'flex-grow', 'flex-shrink', 'flex-basis', 'order', 'justify-content', 'justify-items', 'justify-self', 'align-content',
  'align-items', 'align-self', 'row-gap', 'column-gap', 'grid-template-columns', 'grid-template-rows', 'grid-template-areas', 'grid-auto-flow',
  'grid-auto-columns', 'grid-auto-rows', 'grid-column-start', 'grid-column-end', 'grid-row-start', 'grid-row-end',
  // borders and backgrounds
  'border-top-width', 'border-right-width', 'border-bottom-width', 'border-left-width', 'border-top-style', 'border-right-style', 'border-bottom-style',
  'border-left-style', 'border-top-color', 'border-right-color', 'border-bottom-color', 'border-left-color', 'border-top-left-radius',
  'border-top-right-radius', 'border-bottom-right-radius', 'border-bottom-left-radius', 'background-color', 'background-image', 'background-size',
  'background-position', 'background-repeat', 'background-clip', 'box-shadow', 'outline-color', 'outline-style', 'outline-width', 'outline-offset',
  'opacity', 'visibility', 'filter', 'backdrop-filter', 'mix-blend-mode', 'clip-path', 'mask-image', 'mask-size', 'mask-position', 'mask-repeat',
  'transform', 'transform-origin', 'isolation',
  // type
  'color', 'font-family', 'font-size', 'font-weight', 'font-style', 'font-variant-numeric', 'font-feature-settings', 'line-height', 'letter-spacing',
  'word-spacing', 'text-align', 'text-decoration-line', 'text-decoration-color', 'text-decoration-thickness', 'text-underline-offset',
  'text-transform', 'text-overflow', 'text-indent', 'text-shadow', 'white-space-collapse', 'text-wrap-mode', 'word-break', 'hyphens',
  '-webkit-line-clamp', 'list-style-type', 'list-style-position', 'caret-color', 'accent-color', 'color-scheme', 'content', 'direction',
  // interaction and motion
  'cursor', 'pointer-events', 'user-select', 'touch-action', 'resize', 'appearance', 'transition-property', 'transition-duration',
  'transition-timing-function', 'transition-delay', 'animation-name', 'animation-duration', 'animation-timing-function', 'animation-delay',
  'animation-iteration-count', 'animation-direction', 'animation-fill-mode', 'will-change', 'object-fit', 'object-position', 'fill', 'stroke',
  'stroke-width', 'table-layout', 'border-collapse', 'border-spacing',
]

/** Elements whose :hover and :focus-visible look is recorded. */
export const INTERACTIVE = 'a, button, input, select, textarea, summary, [role="switch"], [role="radio"], [role="tab"], [role="menuitem"], [role="option"], [tabindex]:not([tabindex="-1"]), .cl-nav-item, tr.cl-row-clickable'

/** At most this many elements of an interactive element's subtree are read in a forced state (icons, labels, accent lines). */
const SUBTREE = 40

/**
 * Documented normalisation of computed values before the compare. Each entry says why two different strings render the same.
 * Keep this list short; every addition needs a reason.
 */
export const NORMALISE = [
  {
    prop: 'box-shadow',
    why: 'Tailwind composes box-shadow from several --tw-* layers; unused layers serialise as transparent zero shadows that draw nothing',
    fn: (v) => {
      const parts = v.split(/,(?![^(]*\))/).map((s) => s.trim()).filter((s) => !/^rgba\(0, 0, 0, 0\) 0px 0px 0px 0px$/.test(s))
      return parts.length ? parts.join(', ') : 'none'
    },
  },
]

/**
 * Normalisations applied while capturing (not at compare time); listed in every report next to NORMALISE. Same for every dist.
 */
export const CAPTURE_NORMALISATION = [
  {
    prop: '(capture) dev console text',
    why: 'The component stack and raw stack of the developer console show asset file hashes (/assets/<name>-<hash>.js), :line:col and minified frame names, which change with every build. They become /assets/<name>.js, :L:C and "fn" (frames with a source location, and one- or two-letter minified names of frames without one; HTML tags and real component names stay); lines, named and <anonymous> frames and tabs stay, so layout and styling of the console are still compared (capture.mjs normaliseDevConsole)',
  },
  {
    prop: '(compare) element identity ignores Tailwind utility classes',
    why: 'The identity of a recorded element is its tag plus its classes. Classes that are emitted in the utilities layer of the dist under test (read from that dist, escaped variant tokens included, minus every class that also occurs as a class selector outside that layer) are left out, because a utility class carries no meaning of its own: what it does shows in the computed styles, which are compared in full. Still reported: any added, dropped or renamed other class (every cl- class), a changed tag and a changed element count (utilities.mjs, compare.mjs compareStyles)',
  },
  {
    prop: '(style channel) hidden overlay scrollbar tracks',
    why: 'Tracks of the overlay scrollbar with display:none (area does not overflow) are not recorded: which areas the scrollbar has registered so far, and the inline geometry left from the last overflow, is history, not a look. Shown tracks are recorded in full (styles.mjs recordStyles)',
  },
]

export function normalise(prop, value) {
  let v = value
  for (const n of NORMALISE) if (n.prop === prop) v = n.fn(v)
  return v
}

/**
 * Records the computed styles of the whole document. Returns
 *   { elements: [{ k, s, b?, a? }], sigs: [{ prop: value }], forced: { <element index>: { hover?: diff, 'focus-visible'?: diff } } }
 * k is tag plus classes, s/b/a index into sigs (element, ::before, ::after); a diff maps "<offset in subtree><pseudo>" to the changed properties.
 */
export async function recordStyles(page, clockInstalled = false) {
  const cdp = await page.context().newCDPSession(page)
  try {
    // with an installed (stopped) fake clock requestAnimationFrame never fires: the waits below then use a message-channel turn
    await page.evaluate((f) => { window.__pxsNoRaf = f }, clockInstalled)
    await cdp.send('DOM.enable')
    await cdp.send('CSS.enable')

    // 1. Base styles of every element. Interactive elements get a numbered marker for the protocol calls, and the base look of their subtree is
    //    kept in the page for the forced-state differences.
    const base = await page.evaluate(([PROPS, INTERACTIVE, SUBTREE]) => {
      const read = (cs) => { const o = {}; for (const p of PROPS) o[p] = cs.getPropertyValue(p); return o }
      const sigs = []
      const sigIndex = new Map()
      const sig = (o) => {
        const key = JSON.stringify(o)
        let i = sigIndex.get(key)
        if (i === undefined) { i = sigs.length; sigs.push(o); sigIndex.set(key, i) }
        return i
      }
      const hasContent = (cs) => cs.content !== 'none' && cs.content !== 'normal'
      // Overlay scrollbar tracks of an area that does not overflow are display:none; which areas the scrollbar has registered so far, and the inline geometry left from the last
      // time one overflowed, is history (a scan every 150 ms), not a look, and nothing of them is drawn. They are left out; the tracks that are shown are recorded in full.
      const all = [...document.body.querySelectorAll('*')].filter((el) => !['SCRIPT', 'STYLE', 'TEMPLATE', 'NOSCRIPT'].includes(el.tagName) && el.closest('.cl-oscroll-track')?.style.display !== 'none')
      const elements = []
      const baseMap = new WeakMap()
      window.__pxsBase = baseMap
      all.forEach((el, i) => {
        const cls = (el.getAttribute('class') ?? '').trim().split(/\s+/).filter(Boolean).join('.')
        const e = { k: el.tagName.toLowerCase() + (cls ? '.' + cls : '') }
        const cs = getComputedStyle(el)
        e.s = sig(read(cs))
        const before = getComputedStyle(el, '::before')
        if (hasContent(before)) e.b = sig(read(before))
        const after = getComputedStyle(el, '::after')
        if (hasContent(after)) e.a = sig(read(after))
        elements.push(e)
        if (el.matches(INTERACTIVE)) {
          el.setAttribute('data-pxs', String(i))
          for (const node of [el, ...el.querySelectorAll('*')].slice(0, SUBTREE)) {
            if (!baseMap.has(node)) baseMap.set(node, { '': read(getComputedStyle(node)), '::before': read(getComputedStyle(node, '::before')), '::after': read(getComputedStyle(node, '::after')) })
          }
        }
      })
      return { elements, sigs }
    }, [PROPS, INTERACTIVE, SUBTREE])

    // 2. Forced :hover and :focus-visible on every interactive element
    const { root } = await cdp.send('DOM.getDocument', { depth: 0 })
    const { nodeIds } = await cdp.send('DOM.querySelectorAll', { nodeId: root.nodeId, selector: '[data-pxs]' })
    const forced = {}
    for (const nodeId of nodeIds) {
      const { object } = await cdp.send('DOM.resolveNode', { nodeId })
      for (const state of ['hover', 'focus-visible']) {
        await cdp.send('CSS.forcePseudoState', { nodeId, forcedPseudoClasses: [state] })
        const { result, exceptionDetails } = await cdp.send('Runtime.callFunctionOn', {
          objectId: object.objectId,
          awaitPromise: true,
          returnByValue: true,
          arguments: [{ value: PROPS }, { value: SUBTREE }],
          functionDeclaration: READ_FORCED,
        })
        await cdp.send('CSS.forcePseudoState', { nodeId, forcedPseudoClasses: [] })
        if (exceptionDetails) throw new Error(`styles: forced ${state} failed: ${exceptionDetails.text}`)
        const { index, diff } = result.value
        if (Object.keys(diff).length) (forced[index] ??= {})[state] = diff
      }
      await cdp.send('Runtime.releaseObject', { objectId: object.objectId })
    }
    // let the last un-forced state settle before anything else reads the page
    await page.evaluate(async () => {
      for (const el of document.querySelectorAll('[data-pxs]')) el.removeAttribute('data-pxs')
      delete window.__pxsBase
      const frame = () => new Promise((r) => { if (window.__pxsNoRaf) { const ch = new MessageChannel(); ch.port1.onmessage = () => r(); ch.port2.postMessage(0) } else requestAnimationFrame(() => r()) })
      await frame(); await frame()
      delete window.__pxsNoRaf
    })
    return { elements: base.elements, sigs: base.sigs, forced }
  } finally {
    await cdp.detach().catch(() => {})
  }
}

// Runs with `this` = the forced element: waits for transitions (0.01 ms under reduced motion) and returns the changed properties of its subtree
const READ_FORCED = `async function (PROPS, SUBTREE) {
  for (let i = 0; i < 2 || (i < 60 && document.getAnimations().some((a) => a.playState === 'running')); i++) await new Promise((r) => { if (window.__pxsNoRaf) { const ch = new MessageChannel(); ch.port1.onmessage = () => r(); ch.port2.postMessage(0) } else requestAnimationFrame(() => r()) })
  // transitions run on the document timeline (also while the page's fake clock stands still, when the frames above are only message turns): wait until they are finished
  for (let i = 0; i < 3; i++) {
    void getComputedStyle(this).opacity
    const running = document.getAnimations().filter((a) => a.effect?.getComputedTiming().iterations !== Infinity && (a.pending || a.playState === 'running'))
    if (!running.length) break
    await Promise.all(running.map((a) => a.finished.catch(() => null)))
  }
  const read = (cs) => { const o = {}; for (const p of PROPS) o[p] = cs.getPropertyValue(p); return o }
  const diff = {}
  ;[this, ...this.querySelectorAll('*')].slice(0, SUBTREE).forEach((node, off) => {
    const before = window.__pxsBase.get(node)
    if (!before) return
    for (const pseudo of ['', '::before', '::after']) {
      const now = read(getComputedStyle(node, pseudo || null))
      for (const p of PROPS) if (before[pseudo][p] !== now[p]) (diff[off + pseudo] ??= {})[p] = now[p]
    }
  })
  return { index: Number(this.getAttribute('data-pxs')), diff }
}`
