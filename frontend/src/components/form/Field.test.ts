import { createElement } from 'react'
import { renderToStaticMarkup } from 'react-dom/server'
import { describe, expect, it } from 'vitest'
import Field from './Field'

// The select variant of the shared field (the optional account of savings goals and loans), rendered without a browser.
const OPTIONS = [
  { value: '', label: 'Kein Konto' },
  { value: '4', label: 'Alltag' },
  { value: '7', label: 'Rücklagen' },
]

const render = (value: string, extra: Record<string, unknown> = {}) =>
  renderToStaticMarkup(
    createElement(Field, { name: 'account', as: 'select', label: 'Konto (optional)', value, onChange: () => {}, options: OPTIONS, ...extra }),
  )

describe('Field as a select', () => {
  it('renders the label, one select with the shared control class and every option in the given order', () => {
    const html = render('')
    expect(html).toContain('<label')
    expect(html).toContain('Konto (optional)')
    expect(html.match(/<select/g)).toHaveLength(1)
    expect(html).not.toContain('<input')
    expect(html).toContain('class="cl-field-control"')
    expect(html.indexOf('Kein Konto')).toBeLessThan(html.indexOf('Alltag'))
    expect(html.indexOf('Alltag')).toBeLessThan(html.indexOf('Rücklagen'))
  })

  it('marks the option of the value as selected, "no account" for the empty value', () => {
    expect(render('7')).toMatch(/<option value="7" selected="">Rücklagen<\/option>/)
    expect(render('')).toMatch(/<option value="" selected="">Kein Konto<\/option>/)
  })

  it('keeps a calm, valid look until something is wrong (no aria-invalid)', () => {
    const html = render('4')
    expect(html).not.toContain('aria-invalid')
    expect(html).toContain('data-field-name="account"')
  })

  it('can be disabled', () => {
    expect(render('4', { disabled: true })).toContain('disabled=""')
  })
})
