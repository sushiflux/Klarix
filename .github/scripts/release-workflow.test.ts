// Run with: node --test .github/scripts/
// Guards the release workflow against publishing build metadata: every docker/build-push-action step attaches no provenance
// or SBOM attestation to the public image and uploads no build record artifact. Also pins the shape of the two-image release (the app
// and the updater are scanned in parallel and promoted together) and of the customer Compose assets.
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
  // Without it the action prints Buildx's metadata (minimal provenance with the pusher's e-mail address) into the public Actions log.
  if (!/^\s+BUILDX_METADATA_PROVENANCE:\s*"?disabled"?\s*$/m.test(step)) out.push('BUILDX_METADATA_PROVENANCE: disabled is missing')
  return out
}

/** The text of one job (from its "  <name>:" line up to the next job), or undefined. */
export function jobBlock(yaml: string, name: string): string | undefined {
  const lines = yaml.replace(/\r\n/g, '\n').split('\n')
  const start = lines.findIndex((l) => l === `  ${name}:`)
  if (start < 0) return undefined
  let end = start + 1
  while (end < lines.length && !/^  [A-Za-z0-9_-]+:\s*$/.test(lines[end]) && !/^\S/.test(lines[end])) end++
  return lines.slice(start, end).join('\n')
}

const yaml = readFileSync(workflowPath, 'utf8')

test('every image build in release.yml has no attestations and no build record upload', () => {
  const steps = buildPushSteps(yaml)
  assert.ok(steps.length > 0, 'release.yml has no docker/build-push-action step')
  for (const step of steps) assert.deepEqual(problems(step), [], step)
})

test('both images (app and updater) are built by a step that is checked', () => {
  // one build step per image: the guard above must see both, or a new image could slip in unchecked
  assert.equal(buildPushSteps(yaml).length, 2)
})

test('a build step without the settings is reported', () => {
  const sample = [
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
  const steps = buildPushSteps(sample)
  assert.equal(steps.length, 1)
  assert.equal(problems(steps[0]).length, 4)
  assert.ok(!steps[0].includes('echo next'), 'the step ends at the next step')
})

test('the updater image is scanned in its own job, parallel to the app image scan', () => {
  const app = jobBlock(yaml, 'image-scan')
  const updater = jobBlock(yaml, 'updater-scan')
  assert.ok(app && updater, 'image-scan and updater-scan must both exist')
  // parallel: neither waits for the other
  assert.match(updater, /^    needs: \[prepare, quality\]$/m)
  assert.match(app, /^    needs: \[prepare, quality\]$/m)
  assert.match(updater, /file: \.\/updater\/Dockerfile/)
  assert.match(updater, /needs\.prepare\.outputs\.updater_image/)
  assert.doesNotMatch(updater, /needs\.prepare\.outputs\.image\b/, 'the updater job must not touch the app image name')
})

test('both scan jobs push only to a staging tag, never to a release tag', () => {
  for (const name of ['image-scan', 'updater-scan']) {
    const job = jobBlock(yaml, name)!
    assert.match(job, /^\s+STAGING: \$\{\{ needs\.prepare\.outputs\.(image|updater_image) \}\}:scan-\$\{\{ github\.sha \}\}$/m, name)
    assert.match(job, /^\s+tags: \$\{\{ env\.STAGING \}\}$/m, name)
    assert.doesNotMatch(job, /docker_tags/, `${name} must not know the release tags`)
  }
})

test('both images are scanned on both platforms with the shared ignore file, failing on fixable findings', () => {
  for (const name of ['image-scan', 'updater-scan']) {
    const job = jobBlock(yaml, name)!
    assert.match(job, /for platform in linux\/amd64 linux\/arm64; do[\s\S]*image --image-src remote --platform "\$platform"/, name)
    assert.match(job, /--ignorefile \/cfg\/trivy\.ignore --exit-code 1/, name)
    assert.match(job, /--severity HIGH,CRITICAL --ignore-unfixed/, name)
    assert.match(job, /^\s+platforms: linux\/amd64,linux\/arm64$/m, name)
  }
})

test('the images are promoted only when both scans succeeded, with the same tags and without a rebuild', () => {
  const push = jobBlock(yaml, 'image-push')
  assert.ok(push, 'image-push must exist')
  assert.match(push, /^    needs: \[prepare, image-scan, updater-scan, sources, installer\]$/m)
  const condition = /^    if: (.*)$/m.exec(push)?.[1] ?? ''
  assert.ok(condition.includes("needs.image-scan.result == 'success'"), 'the app scan must have succeeded')
  assert.ok(condition.includes("needs.updater-scan.result == 'success'"), 'the updater scan must have succeeded')
  assert.ok(condition.includes('!cancelled()'))
  // promotion by digest of the scanned image, for both images, with the one tag list of the release
  assert.match(push, /imagetools create[^\n]*"\$\{IMAGE\}@\$\{DIGEST\}"/)
  assert.equal(push.match(/DIGEST: \$\{\{ needs\.updater-scan\.outputs\.digest \}\}/g)?.length, 1)
  assert.equal(push.match(/DIGEST: \$\{\{ needs\.image-scan\.outputs\.digest \}\}/g)?.length, 1)
  assert.equal(push.match(/TAGS: \$\{\{ needs\.prepare\.outputs\.docker_tags \}\}/g)?.length, 2)
  assert.doesNotMatch(push, /build-push-action/, 'promotion must not rebuild')
  // the updater image of a version exists before the app's tag announces that version
  assert.ok(push.indexOf('updater-scan.outputs.digest') < push.indexOf('image-scan.outputs.digest'), 'the updater is promoted first')
})

test('the GitHub release waits for the image promotion and carries the customer Compose files', () => {
  const publish = jobBlock(yaml, 'publish')
  assert.ok(publish, 'publish must exist')
  assert.match(publish, /^    needs: \[prepare, quality, installer, sources, image-push\]$/m)
  assert.match(publish, /name: compose-files/)
  assert.match(publish, /out\/klarix-compose\.yaml/)
  assert.match(publish, /out\/klarix\.env\.example/)
})

test('the prepare job builds the Compose assets from deploy/compose with the channel as default tag', () => {
  const prepare = jobBlock(yaml, 'prepare')
  assert.ok(prepare, 'prepare must exist')
  assert.match(prepare, /cp deploy\/compose\/compose\.yaml compose-assets\/klarix-compose\.yaml/)
  assert.match(prepare, /cp deploy\/compose\/\.env\.example compose-assets\/klarix\.env\.example/)
  assert.match(prepare, /name: compose-files/)
  // a wrong default tag fails the job instead of shipping a file for the wrong channel
  assert.match(prepare, /the default image tag of the Compose file is not/)
  assert.match(prepare, /updater_image: \$\{\{ steps\.image\.outputs\.updater_image \}\}/)
})

test('the release notes of the version carry the newest entries of the channel', () => {
  const prepare = jobBlock(yaml, 'prepare')!
  assert.match(prepare, /node \.github\/scripts\/release-notes\.ts "\$FILE" "\$VERSION" release-notes\.md/)
  assert.match(prepare, /newest entries of the channel/)
})

test('job helper: a missing job is reported as missing', () => {
  const sample = 'jobs:\n  a:\n    steps: []\n  b:\n    steps: []\n'
  assert.equal(jobBlock(sample, 'c'), undefined)
  assert.match(jobBlock(sample, 'a')!, /steps/)
  assert.doesNotMatch(jobBlock(sample, 'a')!, /^  b:/m)
})

// ---- the source code of the GPL, LGPL and MPL packages in the two images

test('the sources job collects the source of both images from the scanned digests, before the images are promoted', () => {
  const job = jobBlock(yaml, 'sources')
  assert.ok(job, 'the sources job must exist')
  // after both images were pushed to their staging tags (and scanned), not before
  assert.match(job, /^    needs: \[prepare, image-scan, updater-scan\]$/m)
  assert.match(job, /^    if: needs\.prepare\.outputs\.build_image == 'true'$/m)
  // exactly the scanned bytes: by digest, never by a moving tag
  assert.match(job, /DIGEST: \$\{\{ needs\.updater-scan\.outputs\.digest \}\}/)
  assert.match(job, /DIGEST: \$\{\{ needs\.image-scan\.outputs\.digest \}\}/)
  assert.match(job, /--image "\$\{IMAGE\}@\$\{DIGEST\}" --name klarix-updater --tag "\$TAG"/)
  assert.match(job, /--image "\$\{IMAGE\}@\$\{DIGEST\}" --name klarix --tag "\$TAG"/)
  // the Go programs of the updater image come with their licence tables
  assert.match(job, /--go \/usr\/local\/bin\/docker=updater\/licenses\/go-modules-docker-cli\.tsv/)
  assert.match(job, /--go \/usr\/local\/libexec\/docker\/cli-plugins\/docker-compose=updater\/licenses\/go-modules-docker-compose\.tsv/)
  // read-only access: the job neither pushes an image nor writes to the repository
  assert.match(job, /^      contents: read$/m)
  assert.match(job, /^      packages: read$/m)
  assert.doesNotMatch(job, /write/)
  assert.doesNotMatch(job, /build-push-action|imagetools create/, 'collecting must not rebuild or retag anything')
  // both archives are uploaded; a missing one fails the job
  assert.match(job, /name: image-sources/)
  assert.match(job, /path: sources\/\*\.tar\.gz/)
  assert.match(job, /if-no-files-found: error/)
  assert.match(job, /expected one source archive per image/)
})

test('no image reaches a release tag without its source code, and no release is created without it', () => {
  const push = jobBlock(yaml, 'image-push')!
  assert.match(push, /^    needs: \[prepare, image-scan, updater-scan, sources, installer\]$/m)
  const pushCondition = /^    if: (.*)$/m.exec(push)?.[1] ?? ''
  assert.ok(pushCondition.includes("needs.sources.result == 'success'"), 'the images are promoted only after the sources job succeeded')

  const publish = jobBlock(yaml, 'publish')!
  assert.match(publish, /^    needs: \[prepare, quality, installer, sources, image-push\]$/m)
  const publishCondition = /^    if: (.*)$/m.exec(publish)?.[1] ?? ''
  assert.ok(publishCondition.includes("needs.sources.result == 'success' || needs.sources.result == 'skipped'"), 'a failed sources job stops the release')
  assert.match(publish, /name: image-sources/)
  // the two archives (klarix-<tag>-sources.tar.gz and klarix-updater-<tag>-sources.tar.gz) are release assets; a missing one is an error
  assert.match(publish, /archives=\(out\/klarix-\*-sources\.tar\.gz\)\n\s+ASSETS\+=\("\$\{archives\[@\]\}"\)/)
  assert.match(publish, /the source archives of the two images are missing/)
})

test('the sources job is the only place that collects source code, and it runs the script of the repository', () => {
  assert.equal(yaml.match(/scripts\/notices\/collect-sources\.ts/g)?.length, 3, 'two calls and the comment that names the script')
  // the image labels and attestations rules of the build steps stay: the sources job builds nothing
  assert.equal(buildPushSteps(yaml).length, 2)
})

test('the libfintx libraries are collected from the app image by their package prefix', () => {
  const job = jobBlock(yaml, 'sources')!
  assert.match(job, /--name klarix --tag "\$TAG" --out sources \\\n\s+--nuget \/app\/Klarix\.Api\.deps\.json=libfintx\./)
})

test('an exception for the updater image applies to the updater scan only', () => {
  const ignoreDir = fileURLToPath(new URL('../', import.meta.url))
  const shared = readFileSync(ignoreDir + 'trivy.ignore', 'utf8')
  const updaterOnly = readFileSync(ignoreDir + 'trivy-updater.ignore', 'utf8')
  const entries = (text: string) => text.split('\n').filter((l) => l.trim() !== '' && !l.startsWith('#'))
  // the Compose finding (accepted by the owner, expires 2026-12-22) is in the updater file and not in the shared one
  assert.deepEqual(entries(updaterOnly), ['CVE-2026-78661 exp:2026-12-22'])
  assert.deepEqual(entries(shared), [])
  assert.match(updaterOnly, /Accepted by the owner on 2026-12-01/)

  // the app scan reads the shared file; the updater scan reads the shared file followed by the updater-only file
  const app = jobBlock(yaml, 'image-scan')!
  const updater = jobBlock(yaml, 'updater-scan')!
  assert.match(app, /-v "\$\{PWD\}\/\.github:\/cfg:ro"[\s\S]*--ignorefile \/cfg\/trivy\.ignore/)
  assert.doesNotMatch(app, /trivy-updater\.ignore/, 'the app scan must not see the updater exceptions')
  assert.match(updater, /cat \.github\/trivy\.ignore \.github\/trivy-updater\.ignore > "\$\{RUNNER_TEMP\}\/trivy-updater\.ignore"/)
  assert.match(updater, /-v "\$\{RUNNER_TEMP\}\/trivy-updater\.ignore:\/cfg\/trivy\.ignore:ro"[\s\S]*--ignorefile \/cfg\/trivy\.ignore/)
  assert.doesNotMatch(updater, /\$\{PWD\}\/\.github:\/cfg/, 'the updater scan must not mount the whole folder')
})

// ---- the one-time backfill of the source archives for releases that were published before the sources job existed

test('the backfill workflow is started by hand for one tag, collects with the same script and writes only in its upload job', () => {
  const backfill = readFileSync(fileURLToPath(new URL('../workflows/sources-backfill.yml', import.meta.url)), 'utf8').replace(/\r\n/g, '\n')
  assert.match(backfill, /^on:\n  workflow_dispatch:\n    inputs:\n      tag:\n[\s\S]*?required: true/m)
  assert.doesNotMatch(backfill, /^  (push|pull_request|schedule|workflow_call):/m, 'only a manual start')
  // the same collection script as the release workflow, for both images, by digest
  assert.equal(backfill.match(/node scripts\/notices\/collect-sources\.ts/g)?.length, 2)
  assert.match(backfill, /--nuget \/app\/Klarix\.Api\.deps\.json=libfintx\./)
  assert.match(backfill, /--go \/usr\/local\/bin\/docker=updater\/licenses\/go-modules-docker-cli\.tsv/)
  assert.match(backfill, /--image "\$\{IMAGE\}@\$\{digest\}"/)
  // the tag input never reaches a shell as an expression: it travels as an environment variable and is validated
  assert.doesNotMatch(backfill.replace(/^\s*(TAG|group): .*$/gm, ''), /\$\{\{ inputs\.tag \}\}/)
  assert.match(backfill, /is not a release tag of this repository/)
  // contents: write is given to the upload job only, which does nothing but attach the archives
  assert.equal(backfill.match(/contents: write/g)?.length, 1)
  const upload = backfill.slice(backfill.indexOf('\n  upload:'))
  assert.match(upload, /permissions:\n      contents: write/)
  assert.match(upload, /gh release upload "\$TAG" "\$\{archives\[@\]\}" --repo "\$GITHUB_REPOSITORY" --clobber/)
  assert.doesNotMatch(backfill, /build-push-action|imagetools create|gh release (create|delete|edit)/, 'nothing is rebuilt, retagged or recreated')
})
