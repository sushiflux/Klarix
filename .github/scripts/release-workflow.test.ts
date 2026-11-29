// Run with: node --test .github/scripts/
// Guards the release workflow against publishing build metadata: every docker/build-push-action step attaches no provenance
// or SBOM attestation to the public image and uploads no build record artifact.
import test from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'

const workflowPath = fileURLToPath(new URL('../workflows/release.yml', import.meta.url))

// Returns the text of every step that uses docker/build-push-action (from its "- " line up to the next step or job).
export function buildPushSteps(yaml: string): string[] {
  const lines = yaml.replace(/\r\n/g, '\n').split('\n')
  const steps: string[] = []
  for (let i = 0; i < lines.length; i++) {
    if (!/^\s*-\s/.test(lines[i])) continue
    const indent = lines[i].search(/-/)
    let end = i + 1
    while (end < lines.length) {
      const l = lines[end]
      if (l.trim() !== '' && l.search(/\S/) <= indent) break
      end++
    }
    const step = lines.slice(i, end).join('\n')
    if (/^\s*-?\s*uses:\s*docker\/build-push-action@/m.test(step)) steps.push(step)
  }
  return steps
}

export function problems(step: string): string[] {
  const out: string[] = []
  if (!/^\s+provenance:\s*false\s*$/m.test(step)) out.push('provenance: false is missing')
  if (!/^\s+sbom:\s*false\s*$/m.test(step)) out.push('sbom: false is missing')
  if (!/^\s+DOCKER_BUILD_RECORD_UPLOAD:\s*"?false"?\s*$/m.test(step)) out.push('DOCKER_BUILD_RECORD_UPLOAD: "false" is missing')
  return out
}

test('every image build in release.yml has no attestations and no build record upload', () => {
  const steps = buildPushSteps(readFileSync(workflowPath, 'utf8'))
  assert.ok(steps.length > 0, 'release.yml has no docker/build-push-action step')
  for (const step of steps) assert.deepEqual(problems(step), [], step)
})

test('a build step without the settings is reported', () => {
  const yaml = [
    'jobs:',
    '  image:',
    '    steps:',
    '      - name: Build',
    '        uses: docker/build-push-action@v7',
    '        with:',
    '          push: true',
    '      - name: Next',
    '        run: echo next',
  ].join('\n')
  const steps = buildPushSteps(yaml)
  assert.equal(steps.length, 1)
  assert.equal(problems(steps[0]).length, 3)
  assert.ok(!steps[0].includes('echo next'), 'the step ends at the next step')
})
