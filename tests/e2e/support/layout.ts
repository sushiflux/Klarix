// "Nothing moves": position and size of the cards, headings, labels, fields, buttons and links, and the page
// width, before and after a message appears, changes or disappears. Every element that exists in both snapshots must have the same box.
import { expect, type Locator, type Page } from '@playwright/test'

export interface Box {
  x: number
  y: number
  w: number
  h: number
}

export interface LayoutSnapshot {
  boxes: Record<string, Box>
  /** Width of the document and of the viewport: the page must never become wider than the window. */
  page: { scrollWidth: number; clientWidth: number }
}

/**
 * Waits until the text of the page is in its final font. The faces load with font-display: swap and only when text that uses them has been laid
 * out: waiting for document.fonts.ready alone can return before that (nothing has asked for a face yet), and a face that arrives after the
 * measurement widens every text box. So style and layout are forced first (which starts the load of every face the page uses), then the faces are awaited,
 * twice, for text that only rendered meanwhile. Under load (several browsers at once) this is what keeps "nothing moves" measurements stable.
 */
export async function fontsLoaded(page: Page): Promise<void> {
  await page.evaluate(async () => {
    for (let round = 0; round < 2; round += 1) {
      document.body.getBoundingClientRect()
      await document.fonts.ready
    }
  })
}

const SELECTOR = 'h1, h2, h3, label, input, textarea, select, button, a[href], [role="switch"], [role="radio"], .cl-card, .cl-field, .cl-notice, .cl-modal, .cl-dialog, .cl-set-panel, .cl-set-row, .cl-set-foot'

/** Boxes of everything visible inside the scope (the whole page when no scope is given). */
export async function snapshot(page: Page, scope?: Locator): Promise<LayoutSnapshot> {
  const root = scope ? await scope.elementHandle() : null
  return page.evaluate(
    async ({ root, selector }) => {
      // Measure text in its final font: the faces load with font-display: swap, so a face still on its way would change every text box
      // later. Reading a box first forces style and layout, which starts the load of every face the page uses; then wait for them.
      document.body.getBoundingClientRect()
      await document.fonts.ready
      const base: ParentNode = root ?? document
      const seen = new Map<string, number>()
      const boxes: Record<string, { x: number; y: number; w: number; h: number }> = {}
      for (const el of Array.from(base.querySelectorAll<HTMLElement>(selector))) {
        const rect = el.getBoundingClientRect()
        if (rect.width === 0 || rect.height === 0) continue
        const style = getComputedStyle(el)
        if (style.visibility === 'hidden' || style.display === 'none') continue
        // The copy button swaps its label in place: one key for both states
        const container = el.matches('.cl-card, .cl-field, .cl-notice, .cl-modal, .cl-dialog, .cl-set-panel, .cl-set-row, .cl-set-foot') && !el.hasAttribute('data-field-name')
        const label = el.classList.contains('cl-copy-btn')
          ? 'copy-button'
          : container
            ? el.className.toString().split(/\s+/).filter((c) => c.startsWith('cl-')).join('.')
            : (el.getAttribute('aria-label') ?? el.getAttribute('name') ?? el.getAttribute('data-field-name') ?? el.textContent ?? '').replace(/\s+/g, ' ').trim().slice(0, 40)
        // Scroll-independent position: add what every scrolled ancestor has scrolled (a click into a lower field scrolls the page)
        let scrollX = 0
        let scrollY = 0
        for (let a: HTMLElement | null = el.parentElement; a; a = a.parentElement) {
          scrollX += a.scrollLeft
          scrollY += a.scrollTop
        }
        const base_key = `${el.tagName.toLowerCase()}|${el.getAttribute('role') ?? ''}|${label}`
        const n = (seen.get(base_key) ?? 0) + 1
        seen.set(base_key, n)
        boxes[`${base_key}#${n}`] = { x: Math.round((rect.x + scrollX) * 100) / 100, y: Math.round((rect.y + scrollY) * 100) / 100, w: Math.round(rect.width * 100) / 100, h: Math.round(rect.height * 100) / 100 }
      }
      return { boxes, page: { scrollWidth: document.documentElement.scrollWidth, clientWidth: document.documentElement.clientWidth } }
    },
    { root, selector: SELECTOR },
  )
}

/**
 * Nothing that was on the page before has moved or changed size (tolerance: half a pixel for sub-pixel rounding), and the page did not get
 * wider. Elements that are new (the message itself) are not compared.
 */
export function expectNothingMoved(before: LayoutSnapshot, after: LayoutSnapshot, what: string) {
  const moved: string[] = []
  for (const [key, a] of Object.entries(before.boxes)) {
    const b = after.boxes[key]
    if (!b) {
      moved.push(`${key}: gone`)
      continue
    }
    if (Math.abs(a.x - b.x) > 0.5 || Math.abs(a.y - b.y) > 0.5 || Math.abs(a.w - b.w) > 0.5 || Math.abs(a.h - b.h) > 0.5) {
      moved.push(`${key}: ${JSON.stringify(a)} -> ${JSON.stringify(b)}`)
    }
  }
  expect(moved, `${what}: elements moved or changed size`).toEqual([])
  expect(after.page.scrollWidth, `${what}: the page became wider than the window`).toBeLessThanOrEqual(after.page.clientWidth)
  expect(after.page.scrollWidth, `${what}: page width changed`).toBe(before.page.scrollWidth)
}
