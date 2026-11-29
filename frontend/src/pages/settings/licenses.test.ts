import { describe, expect, it } from 'vitest'
import { countComponents, parseLicenses } from './licenses'

// Invented sample in the shape of THIRD-PARTY-NOTICES.md
const SAMPLE = [
  '# Third-party notices',
  '',
  'Intro line one',
  'and line two.',
  '',
  '## Summary by licence',
  '',
  '| Licence | Components |',
  '| --- | --- |',
  '| MIT | 2 |',
  '',
  '### example-lib 1.2.3',
  '',
  '- Licence: `MIT`',
  '- Source: `https://example.org/lib`',
  '',
  '```',
  'Permission is hereby granted ...',
  '```',
  '',
  '### other-lib 0.1.0',
  '- Licence: `ISC`',
].join('\n')

describe('parseLicenses', () => {
  it('reads headings, paragraphs, tables and one block per component', () => {
    const blocks = parseLicenses(SAMPLE)
    expect(blocks.map(b => b.kind)).toEqual(['heading', 'paragraph', 'heading', 'table', 'component', 'component'])
    const first = blocks[4]
    expect(first).toMatchObject({ kind: 'component', name: 'example-lib 1.2.3', licence: 'MIT', meta: ['Source: https://example.org/lib'] })
    expect(first.kind === 'component' && first.text).toBe('Permission is hereby granted ...')
  })

  it('counts the components (the number shown while the list is collapsed)', () => {
    expect(countComponents(parseLicenses(SAMPLE))).toBe(2)
    expect(countComponents(parseLicenses(''))).toBe(0)
  })
})
