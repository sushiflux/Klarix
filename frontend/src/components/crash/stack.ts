export interface StackFrame {
  /** Function name as printed by the engine ("<anonymous>" when there is none). */
  fn: string
  /** Script URL or file (without line and column). */
  file: string
  line?: number
  col?: number
  /** The original line. */
  raw: string
  /** Frames from dependencies (react-dom, node_modules) are dimmed in the console. */
  library: boolean
}

const CHROME = /^\s*at\s+(?:(.*?)\s+\()?(.*?):(\d+):(\d+)\)?\s*$/
const CHROME_NOLOC = /^\s*at\s+(.+?)\s*$/
const GECKO = /^\s*(.*?)@(.*?):(\d+):(\d+)\s*$/

const isLibrary = (file: string) => /node_modules|\/\.vite\/deps\/|react-dom|chunk-[A-Z0-9]+/i.test(file)

/** Parses a V8 / SpiderMonkey / JavaScriptCore stack (or a React component stack) into frames. Lines that are not frames are skipped. */
export function parseStack(stack: string | undefined | null): StackFrame[] {
  if (!stack) return []
  const frames: StackFrame[] = []
  for (const raw of stack.split(/\r?\n/)) {
    if (!raw.trim()) continue
    let m = CHROME.exec(raw)
    if (m) {
      frames.push({ fn: m[1] || '<anonymous>', file: m[2], line: Number(m[3]), col: Number(m[4]), raw: raw.trim(), library: isLibrary(m[2]) })
      continue
    }
    m = GECKO.exec(raw)
    if (m) {
      frames.push({ fn: m[1] || '<anonymous>', file: m[2], line: Number(m[3]), col: Number(m[4]), raw: raw.trim(), library: isLibrary(m[2]) })
      continue
    }
    // React component stack in a production build: "    at Dashboard" without a location
    m = CHROME_NOLOC.exec(raw)
    if (m && raw.trimStart().startsWith('at ')) frames.push({ fn: m[1], file: '', raw: raw.trim(), library: false })
  }
  return frames
}

/** The function that most likely threw: the first frame that is not inside a dependency, else the very first frame. */
export function throwingFrame(frames: StackFrame[]): StackFrame | undefined {
  return frames.find((f) => !f.library && f.file) ?? frames[0]
}

export const formatLocation = (f: StackFrame) => (f.file ? `${f.file}${f.line ? `:${f.line}${f.col ? `:${f.col}` : ''}` : ''}` : '')
