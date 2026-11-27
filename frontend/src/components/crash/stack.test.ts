import { describe, expect, it } from 'vitest'
import { formatLocation, parseStack, throwingFrame } from './stack'

const chrome = `Error: boom
    at Broken (http://localhost:5320/src/pages/Broken.tsx:12:9)
    at renderWithHooks (http://localhost:5320/node_modules/.vite/deps/react-dom_client.js?v=1:5000:24)
    at http://localhost:5320/src/main.tsx:20:5`

describe('parseStack', () => {
  it('parses V8 frames', () => {
    const frames = parseStack(chrome)
    expect(frames).toHaveLength(3)
    expect(frames[0]).toMatchObject({ fn: 'Broken', file: 'http://localhost:5320/src/pages/Broken.tsx', line: 12, col: 9, library: false })
    expect(frames[1].library).toBe(true)
    expect(frames[2]).toMatchObject({ fn: '<anonymous>', line: 20 })
  })

  it('parses SpiderMonkey frames', () => {
    const frames = parseStack('Broken@http://localhost/src/Broken.tsx:3:4\nrender@http://localhost/node_modules/react/index.js:9:1')
    expect(frames.map((f) => f.fn)).toEqual(['Broken', 'render'])
  })

  it('parses a production React component stack without locations', () => {
    const frames = parseStack('\n    at Dashboard\n    at AppLayout')
    expect(frames.map((f) => f.fn)).toEqual(['Dashboard', 'AppLayout'])
  })

  it('picks the throwing function of your own code', () => {
    const frames = parseStack(chrome)
    expect(throwingFrame(frames)?.fn).toBe('Broken')
    expect(formatLocation(frames[0])).toBe('http://localhost:5320/src/pages/Broken.tsx:12:9')
  })

  it('survives empty input', () => {
    expect(parseStack(undefined)).toEqual([])
    expect(parseStack('')).toEqual([])
  })
})
