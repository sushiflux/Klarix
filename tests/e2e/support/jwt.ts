// Mints access tokens the way the backend does (HS256, issuer klarix-api, audience klarix-ui) but with a lifetime that already ended, so a spec can
// show what the app does with an EXPIRED token without waiting 15 minutes. The signing secret of the run is kept in the run state.
import { createHmac } from 'node:crypto'
import { readState } from '../scripts/config.ts'

const b64url = (value: Buffer | string) => Buffer.from(value).toString('base64url')

/** A correctly signed access token of the given user whose `exp` lies `agoSeconds` in the past (default one hour, beyond the 30 s clock skew). */
export function expiredAccessToken(user: { userId: number; username: string }, agoSeconds = 3600): string {
  const now = Math.floor(Date.now() / 1000)
  const header = b64url(JSON.stringify({ alg: 'HS256', typ: 'JWT' }))
  const payload = b64url(JSON.stringify({
    sub: String(user.userId), name: user.username, role: 'Benutzer',
    nbf: now - agoSeconds - 900, iat: now - agoSeconds - 900, exp: now - agoSeconds, iss: 'klarix-api', aud: 'klarix-ui',
  }))
  const signature = createHmac('sha256', readState().jwtSecret).update(`${header}.${payload}`).digest('base64url')
  return `${header}.${payload}.${signature}`
}
