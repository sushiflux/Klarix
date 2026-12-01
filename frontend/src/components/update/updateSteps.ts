import type { UpdateStatus } from '../../api/updates'

/** What the update window shows as steps; chosen from the platform the server reports. */
export type UpdateSteps =
  | { kind: 'unraid'; imageRef?: string }
  | { kind: 'docker'; command: string; imageRef?: string }
  | { kind: 'windows' }
  | { kind: 'generic' }

/** The image the container must use, `<image>:<tag>` (the tag decides which versions arrive); undefined with an older backend. */
export function imageReference(status: Pick<UpdateStatus, 'image' | 'imageTag'>): string | undefined {
  return status.image && status.imageTag ? `${status.image}:${status.imageTag}` : undefined
}

export function selectUpdateSteps(status: Pick<UpdateStatus, 'platform' | 'command' | 'image' | 'imageTag'>): UpdateSteps {
  const imageRef = imageReference(status)
  if (status.platform === 'unraid') return { kind: 'unraid', imageRef }
  if (status.platform === 'docker' && status.command) return { kind: 'docker', command: status.command, imageRef }
  if (status.platform === 'windows') return { kind: 'windows' }
  return { kind: 'generic' }
}
