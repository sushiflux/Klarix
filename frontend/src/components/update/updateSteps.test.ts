import { describe, expect, it } from 'vitest'
import { imageReference, selectUpdateSteps } from './updateSteps'

const image = 'ghcr.io/sushiflux/klarix'

describe('update steps per platform', () => {
  it('Unraid: no command, the image reference of the channel', () => {
    expect(selectUpdateSteps({ platform: 'unraid', command: undefined, image, imageTag: 'nightly' })).toEqual({ kind: 'unraid', imageRef: `${image}:nightly` })
  })

  it('Unraid ignores a command and works with an older backend that sends no image', () => {
    expect(selectUpdateSteps({ platform: 'unraid', command: 'x' })).toEqual({ kind: 'unraid', imageRef: undefined })
  })

  it('Docker: the command plus the image line', () => {
    expect(selectUpdateSteps({ platform: 'docker', command: 'docker compose pull && docker compose up -d', image, imageTag: 'latest' }))
      .toEqual({ kind: 'docker', command: 'docker compose pull && docker compose up -d', imageRef: `${image}:latest` })
  })

  it('Docker without image fields (older backend) keeps the command only', () => {
    expect(selectUpdateSteps({ platform: 'docker', command: 'c' })).toEqual({ kind: 'docker', command: 'c', imageRef: undefined })
  })

  it('Docker without a command, the Windows program and other fall back to the generic steps', () => {
    expect(selectUpdateSteps({ platform: 'docker' })).toEqual({ kind: 'generic' })
    expect(selectUpdateSteps({ platform: 'windows-desktop', image, imageTag: 'beta' })).toEqual({ kind: 'generic' })
    expect(selectUpdateSteps({ platform: 'other' })).toEqual({ kind: 'generic' })
    expect(selectUpdateSteps({})).toEqual({ kind: 'generic' })
  })

  it('needs both image and tag for a reference', () => {
    expect(imageReference({ image })).toBeUndefined()
    expect(imageReference({ imageTag: 'beta' })).toBeUndefined()
    expect(imageReference({ image, imageTag: 'beta' })).toBe(`${image}:beta`)
  })
})
