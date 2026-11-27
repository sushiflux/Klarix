// Every password the specs use is generated, never written into a file. The two accounts of the run (the administrator and the
// standard user password) are random per run and kept in the run state (scripts/stack.ts), so every Playwright worker sees the same
// values; everything else is generated on the spot.
import { randomBytes } from 'node:crypto'

/** A valid password under the default rules (>= 8 characters, an upper-case letter, a digit). */
export const randomPassword = (): string => `P${randomBytes(12).toString('hex')}7`

/** A password that belongs to nobody: for "wrong password" cases. */
export const wrongPassword = (): string => `w${randomBytes(12).toString('hex')}x`

/** A filler text of the given length, for the "too short" and policy cases (no words, nothing that looks like a secret; made of a letter the specs never type as a mismatch probe). */
export const filler = (length: number, last = 'k'): string => 'k'.repeat(Math.max(0, length - last.length)) + last

/** A random numeric PIN for the bank-connection forms (no bank is ever contacted with it). */
export const randomPin = (): string => String(100000 + (randomBytes(4).readUInt32BE() % 900000))
