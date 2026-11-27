// RFC 6238 time-based one-time passwords (HMAC-SHA1, 6 digits, 30 s) for the authenticator-app tests, without a dependency.
import { createHmac } from 'node:crypto'

const ALPHABET = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'
const PERIOD_SECONDS = 30

function base32Decode(input: string): Buffer {
  const clean = input.replace(/[\s=-]/g, '').toUpperCase()
  let bits = 0
  let value = 0
  const bytes: number[] = []
  for (const char of clean) {
    const index = ALPHABET.indexOf(char)
    if (index < 0) throw new Error(`not a base32 character: ${char}`)
    value = (value << 5) | index
    bits += 5
    if (bits >= 8) {
      bytes.push((value >>> (bits - 8)) & 255)
      bits -= 8
    }
  }
  return Buffer.from(bytes)
}

/** The code of one time step (RFC 4226 dynamic truncation of HMAC-SHA1 over the step counter). */
export function totpAtStep(secretBase32: string, step: number): string {
  const counter = Buffer.alloc(8)
  counter.writeBigUInt64BE(BigInt(step))
  const hmac = createHmac('sha1', base32Decode(secretBase32)).update(counter).digest()
  const offset = hmac[hmac.length - 1] & 0x0f
  const binary = ((hmac[offset] & 0x7f) << 24) | (hmac[offset + 1] << 16) | (hmac[offset + 2] << 8) | hmac[offset + 3]
  return String(binary % 1_000_000).padStart(6, '0')
}

const currentStep = () => Math.floor(Date.now() / 1000 / PERIOD_SECONDS)

/**
 * The code `offset` steps away from the current one. The server accepts one step before and one after its own clock (and refuses a step it has
 * already accepted or an older one), so a test that needs several distinct valid codes of one secret uses -1, 0 and +1 in that order.
 */
export function totpCode(secretBase32: string, offset = 0): string {
  return totpAtStep(secretBase32, currentStep() + offset)
}

/** Seconds left in the current 30-second step. */
export function secondsLeftInStep(): number {
  return PERIOD_SECONDS - ((Date.now() / 1000) % PERIOD_SECONDS)
}

/**
 * Resolves once at least `seconds` remain in the current step. Tests that use the codes -1/0/+1 of one secret call this first, so the server's
 * clock cannot cross a step boundary while the codes are in use (a code is only valid within one step of the server's own clock).
 */
export async function waitForStepRoom(seconds = 10): Promise<void> {
  while (secondsLeftInStep() < seconds) await new Promise((resolve) => setTimeout(resolve, 250))
}
