// Run with: node --test .github/scripts/
// Guards the release workflow against publishing build metadata: every docker/build-push-action step attaches no provenance
// or SBOM attestation to the public image and uploads no build record artifact. Also pins the shape of the two-image release (the app
// and the updater are scanned in parallel and promoted together) and of the customer Compose assets, and the supply chain rules of all
// workflows: actions pinned by commit, no stored checkout credentials, tokens and secrets only in the steps that need them, locked restores.
import test from 'node:test'
import assert from 'node:assert/strict'
import { spawnSync } from 'node:child_process'
import { readdirSync, readFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'

const workflowPath = fileURLToPath(new URL('../workflows/release.yml', import.meta.url))
const repoFile = (path: string) => readFileSync(fileURLToPath(new URL(`../../${path}`, import.meta.url)), 'utf8').replace(/\r\n/g, '\n')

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
  assert.match(push, /^    needs: \[prepare, image-scan, updater-scan, sources, windows-desktop\]$/m)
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
  assert.match(publish, /^    needs: \[prepare, quality, windows-desktop, sources, image-push\]$/m)
  assert.match(publish, /artifact-ids: \$\{\{ needs\.prepare\.outputs\.compose_files_artifact \}\}/)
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
  assert.match(push, /^    needs: \[prepare, image-scan, updater-scan, sources, windows-desktop\]$/m)
  const pushCondition = /^    if: (.*)$/m.exec(push)?.[1] ?? ''
  assert.ok(pushCondition.includes("needs.sources.result == 'success'"), 'the images are promoted only after the sources job succeeded')

  const publish = jobBlock(yaml, 'publish')!
  assert.match(publish, /^    needs: \[prepare, quality, windows-desktop, sources, image-push\]$/m)
  const publishCondition = /^    if: (.*)$/m.exec(publish)?.[1] ?? ''
  // a selected image target needs its sources; "skipped" counts only when the tag selected no image (see the job graph test below)
  assert.ok(publishCondition.includes("needs.prepare.outputs.build_image == 'true' && needs.sources.result == 'success'"), 'a failed sources job stops the release')
  assert.ok(publishCondition.includes("needs.prepare.outputs.build_image != 'true' && needs.sources.result == 'skipped'"), 'skipped sources only without images')
  assert.match(publish, /artifact-ids: \$\{\{ needs\.sources\.outputs\.artifact \}\}/)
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
  // the Compose findings (accepted by the owner, expire 2027-01-31) are in the updater file and not in the shared one
  assert.deepEqual(entries(updaterOnly), ['CVE-2026-78661 exp:2027-01-31', 'CVE-2026-97044 exp:2027-01-31', 'CVE-2026-97048 exp:2027-01-31', 'CVE-2026-97049 exp:2027-01-31', 'CVE-2026-97050 exp:2027-01-31', 'CVE-2026-97053 exp:2027-01-31'])
  assert.deepEqual(entries(shared), [])
  assert.match(updaterOnly, /Accepted by the owner on 2026-12-26/)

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
  // with the one tag check of the pipeline; "grep" looks at single lines and would let a second line through
  assert.match(backfill, /if ! node \.github\/scripts\/release-context\.ts "\$TAG" - > \/dev\/null; then/)
  assert.doesNotMatch(backfill, /grep -Eq/)
  // contents: write is given to the upload job only, which does nothing but attach the archives
  assert.equal(backfill.match(/contents: write/g)?.length, 1)
  const upload = backfill.slice(backfill.indexOf('\n  upload:'))
  assert.match(upload, /permissions:\n      contents: write/)
  assert.match(upload, /gh release upload "\$TAG" "\$\{archives\[@\]\}" --repo "\$GITHUB_REPOSITORY" --clobber/)
  assert.doesNotMatch(backfill, /build-push-action|imagetools create|gh release (create|delete|edit)/, 'nothing is rebuilt, retagged or recreated')
})

// ---- the Windows program (Velopack) and the publishing gate

test('there is no installer job any more: the old Windows Server installer (IIS, Inno Setup) is gone from the workflow', () => {
  assert.equal(jobBlock(yaml, 'installer'), undefined)
  // comments may name the removed target (the header says so); no key, command or value may
  const withoutComments = yaml.split('\n').filter((l) => !/^\s*#/.test(l)).join('\n')
  assert.doesNotMatch(withoutComments, /windows_server|windows-server|Inno Setup|INNO_|iscc|build_installer/i)
})

test('the windows-build job builds and tests the program on Windows after the quality gate, only for the target, without any secret', () => {
  const job = jobBlock(yaml, 'windows-build')
  assert.ok(job, 'windows-build must exist')
  assert.match(job, /^    needs: \[prepare, quality\]$/m)
  assert.match(job, /^    if: needs\.prepare\.outputs\.build_desktop == 'true'$/m)
  assert.match(job, /^    runs-on: windows-latest$/m)
  assert.match(job, /^      contents: read$/m)
  assert.doesNotMatch(job, /write/)
  assert.match(job, /\.\/deploy\/windows_desktop\/build\.ps1 -Tag \$env:TAG -Smoke -NoPack$/m)
  assert.match(job, /^          TAG: \$\{\{ github\.ref_name \}\}$/m, 'the tag reaches the script as an environment variable, never as an expression in the command')
  // the fresh notices come from an earlier job; nothing but nightly and release has a Windows program
  assert.match(job, /name: third-party-notices/)
  assert.match(job, /\$env:CHANNEL -ne 'nightly' -and \$env:CHANNEL -ne 'release'/)
  // npm, NuGet, MSBuild and the self test run here: neither the certificate nor any other secret may be named in this job
  assert.doesNotMatch(job, /secrets\.|SIGN_PFX|github\.token|GH_TOKEN/)
  // the finished files and their manifest are handed over, the hash of the manifest past the artifact
  assert.match(job, /^      manifest_sha256: \$\{\{ steps\.handover\.outputs\.manifest_sha256 \}\}$/m)
  assert.match(job, /name: desktop-publish\n\s+path: \|\n\s+artifacts\/desktop\/publish\/\n\s+artifacts\/desktop\/publish-manifest\.json\n/)
  assert.match(job, /include-hidden-files: true\n\s+if-no-files-found: error/)
  // no image build here: the attestation rules of the build steps do not apply, and none may slip in
  assert.doesNotMatch(job, /build-push-action|docker\//)
})

test('the windows-desktop job only checks, signs and packs the files of windows-build', () => {
  const job = jobBlock(yaml, 'windows-desktop')
  assert.ok(job, 'windows-desktop must exist')
  assert.match(job, /^    needs: \[prepare, windows-build\]$/m)
  assert.match(job, /^    if: needs\.prepare\.outputs\.build_desktop == 'true'$/m)
  assert.match(job, /^    runs-on: windows-latest$/m)
  // read-only: the job publishes nothing, the publish job does
  assert.match(job, /^      contents: read$/m)
  assert.doesNotMatch(job, /write/)
  assert.match(job, /name: desktop-publish\n\s+path: artifacts\/desktop\n/)
  assert.match(job, /artifact-ids: \$\{\{ needs\.prepare\.outputs\.release_notes_artifact \}\}\n\s+path: notes\n/)
  assert.match(job, /^          MANIFEST_SHA256: \$\{\{ needs\.windows-build\.outputs\.manifest_sha256 \}\}$/m)
  assert.match(job, /\.\/deploy\/windows_desktop\/build\.ps1 -Tag \$env:TAG -PackOnly -ManifestHash \$env:MANIFEST_SHA256 -ReleaseNotes notes\/release-notes\.md$/m)
  assert.match(job, /^          TAG: \$\{\{ github\.ref_name \}\}$/m)
  // nothing is built and no cache of another run is restored next to the certificate
  const code = job.split('\n').filter((l) => !/^\s*#/.test(l)).join('\n')
  assert.doesNotMatch(code, /npm|npx|dotnet (?:restore|build|publish|test)|-Smoke|actions\/cache|^\s+cache:/m)
  assert.match(code, /package-manager-cache: false/)
  // one artifact with the five files; a missing file fails the job
  assert.match(job, /name: desktop-release\n\s+path: artifacts\/desktop\/release\/\n\s+if-no-files-found: error/)
  // the signing secrets live in the environment of the one step that signs, nowhere else in any workflow
  const steps = stepsOf(job)
  const signing = steps.filter((s) => /WINDOWS_SIGN/.test(s))
  assert.equal(signing.length, 1)
  assert.match(signing[0], /build\.ps1 -Tag \$env:TAG -PackOnly/)
  const everything = WORKFLOWS.map((w) => w.text).join('\n')
  assert.equal(everything.match(/WINDOWS_SIGN_PFX_BASE64/g)?.length, 1)
  assert.equal(everything.match(/WINDOWS_SIGN_PFX_PASSWORD/g)?.length, 1)
  assert.match(job, /ALLOW_UNSIGNED: \$\{\{ vars\.ALLOW_UNSIGNED_INSTALLER \}\}/)
  assert.doesNotMatch(job, /build-push-action|docker\//)
})

test('the prepare job passes build_desktop on and the notes of the version are an artifact the Windows job can use', () => {
  const prepare = jobBlock(yaml, 'prepare')!
  assert.match(prepare, /build_desktop: \$\{\{ steps\.ctx\.outputs\.build_desktop \}\}/)
  assert.match(prepare, /name: release-notes/)
})

test('the publishing gate: files checked before any release exists, a draft, the upload compared, only then published', () => {
  const publish = jobBlock(yaml, 'publish')!
  // one publication per channel at a time
  assert.match(publish, /concurrency:\n\s+group: release-publish-\$\{\{ needs\.prepare\.outputs\.channel \}\}\n\s+cancel-in-progress: false/)
  const order = [
    'node .github/scripts/desktop-release.ts check desktop-release "$TAG"',
    'name: Create the release as a draft',
    'name: Compare the draft with the uploaded files',
    'name: Publish the release',
    'name: The public update feed answers',
  ].map((marker) => publish.indexOf(marker))
  assert.ok(order.every((i) => i >= 0), `a step of the gate is missing: ${order.join(', ')}`)
  assert.deepEqual([...order].sort((a, b) => a - b), order, 'the steps run in the order check, draft, compare, publish, feed')
  // the release is created as a draft and never published by the create call
  assert.match(publish, /gh release create "\$TAG" --repo "\$GITHUB_REPOSITORY" --verify-tag --draft/)
  assert.doesNotMatch(publish, /gh release create[^\n]*--latest/)
  // publishing is the one PATCH that clears the draft flag; the latest flag only for a full release
  assert.match(publish, /-X PATCH[^\n]*-F draft=false -F prerelease=true/)
  assert.match(publish, /-X PATCH[^\n]*-F draft=false -F prerelease=false -f make_latest=true/)
  // a difference between the draft and the uploaded files deletes the draft and fails
  assert.match(publish, /verify-upload --remote/)
  assert.match(publish, /drop_draft\n\s+exit 1/)
  assert.match(publish, /the draft is deleted and nothing was published/)
  // a re-run of the same tag replaces published and draft releases of it, and fails when one stays
  assert.match(publish, /an earlier release of \$\{TAG\} could not be removed/)
  // the public feed address is requested anonymously, and the Windows steps run only when the Windows job did
  assert.match(publish, /releases\/download\/\$\{TAG\}\/releases\.\$\{CHANNEL\}\.json/)
  assert.match(publish, /curl -fsSIL/)
  assert.equal(publish.match(/if: needs\.windows-desktop\.result == 'success'/g)?.length, 3, 'download, check and feed check')
  // the build record stays out of the release, the Windows files are attached
  assert.match(publish, /build-result\.json\) ;;/)
  assert.match(publish, /for f in desktop-release\/\*; do/)
  // no build step and no signing secret in the publish job
  assert.doesNotMatch(publish, /build-push-action|WINDOWS_SIGN|secrets\./)
})

test('the publish job needs the repository scripts: checkout and Node are there', () => {
  const publish = jobBlock(yaml, 'publish')!
  assert.match(publish, /- uses: actions\/checkout@/)
  assert.match(publish, /- uses: actions\/setup-node@/)
  // the finished update package is looked into once more before a release exists
  const check = publish.indexOf('check-publish-output.ts desktop-release/*-full.nupkg --require-sqlite=windows')
  assert.ok(check > 0 && check < publish.indexOf('gh release create'))
})

test('both workflows build the server side with the solution filter on Linux and the desktop projects only on Windows', () => {
  const ci = readFileSync(fileURLToPath(new URL('../workflows/ci.yml', import.meta.url)), 'utf8').replace(/\r\n/g, '\n')
  const backend = jobBlock(ci, 'backend')!
  assert.match(backend, /dotnet restore Klarix\.Server\.slnf/)
  assert.match(backend, /dotnet build Klarix\.Server\.slnf --configuration Release --no-restore -warnaserror/)
  assert.doesNotMatch(backend, /Klarix\.slnx/)
  const filter = JSON.parse(readFileSync(fileURLToPath(new URL('../../Klarix.Server.slnf', import.meta.url)), 'utf8')) as { solution: { path: string; projects: string[] } }
  assert.equal(filter.solution.path, 'Klarix.slnx')
  assert.ok(filter.solution.projects.length >= 4)
  assert.ok(filter.solution.projects.every((p) => !/desktop/i.test(p)), 'the server filter holds no desktop project')

  const desktop = jobBlock(ci, 'desktop')!
  assert.match(desktop, /^    runs-on: windows-latest$/m)
  assert.match(desktop, /^    needs: frontend$/m)
  assert.match(desktop, /-warnaserror/)
  assert.match(desktop, /dotnet test desktop\/Klarix\.Desktop\.Tests\/Klarix\.Desktop\.Tests\.csproj/)
  assert.match(desktop, /build\.ps1 -SkipFrontend -NoPack -Smoke/)
  // the frontend job hands its build over
  assert.match(jobBlock(ci, 'frontend')!, /name: frontend-dist\n\s+path: frontend\/dist\n\s+if-no-files-found: error/)
  // no other job touches the desktop projects, so Linux never needs the Windows targeting pack for a build
  for (const name of ['backend', 'backend-tests', 'updater', 'e2e', 'image-restart', 'image-import', 'tests']) {
    const text = jobBlock(ci, name)
    assert.ok(text, name)
    // comments between two jobs belong to the block above them; only commands and values count
    const code = text.split('\n').filter((l) => !/^\s*#/.test(l)).join('\n')
    assert.doesNotMatch(code, /Klarix\.Desktop|desktop\//, name)
  }
})

// ---- the job graph: what really runs when a job fails

type JobResult = 'success' | 'failure' | 'skipped'

interface JobSpec {
  needs: string[]
  condition: string | undefined
}

/** The jobs of a workflow in file order with their needs and their job-level "if" (one line, with or without ${{ }}). */
export function jobGraph(text: string): Map<string, JobSpec> {
  const lines = text.replace(/\r\n/g, '\n').split('\n')
  const start = lines.indexOf('jobs:')
  const jobs = new Map<string, JobSpec>()
  for (let i = start + 1; i < lines.length; i++) {
    const m = /^  ([A-Za-z0-9_-]+):\s*$/.exec(lines[i])
    if (!m) continue
    const block = jobBlock(text, m[1])!
    const needsLine = /^    needs: (.*)$/m.exec(block)?.[1]
    const needs = needsLine === undefined ? [] : needsLine.replace(/^\[|\]$/g, '').split(',').map((s) => s.trim()).filter(Boolean)
    const condition = /^    if: (.*)$/m.exec(block)?.[1]?.trim().replace(/^\$\{\{\s*([\s\S]*?)\s*\}\}$/, '$1')
    jobs.set(m[1], { needs, condition })
  }
  return jobs
}

/**
 * Plays the workflow through the way GitHub Actions decides it: a job without a status function in its "if" runs only when every job it
 * needs succeeded (a failed or skipped dependency skips it); a false condition gives "skipped"; a job that runs fails only when it is in
 * failing. Docs: https://docs.github.com/en/actions/writing-workflows/workflow-syntax-for-github-actions#jobsjob_idneeds
 */
export function simulate(jobs: Map<string, JobSpec>, outputs: Record<string, Record<string, string>>, failing: Set<string>): Map<string, JobResult> {
  const results = new Map<string, JobResult>()
  for (const [name, job] of jobs) {
    for (const n of job.needs) assert.ok(results.has(n), `${name} needs ${n}, which is not defined before it`)
    const allSucceeded = job.needs.every((n) => results.get(n) === 'success')
    let runs: boolean
    if (!job.condition) runs = allSucceeded
    else {
      const usesStatus = /\b(?:success|failure|always|cancelled)\(\)/.test(job.condition)
      const js = job.condition
        .replace(/!cancelled\(\)/g, 'true')
        .replace(/\balways\(\)/g, 'true')
        .replace(/\bsuccess\(\)/g, String(allSucceeded))
        .replace(/\bfailure\(\)/g, String(job.needs.some((n) => results.get(n) === 'failure')))
        .replace(/needs\.([A-Za-z0-9_-]+)\.result/g, (_, n: string) => JSON.stringify(results.get(n) ?? ''))
        .replace(/needs\.([A-Za-z0-9_-]+)\.outputs\.([A-Za-z0-9_]+)/g, (_, n: string, o: string) =>
          JSON.stringify(results.get(n) === 'success' ? (outputs[n]?.[o] ?? '') : ''))
        .replace(/([!=])=/g, '$1==')
      // Only literals, comparisons, parentheses and the boolean operators may be left; anything else is a form this model does not know.
      assert.match(js, /^(?:\s|true|false|"[^"]*"|'[^']*'|===|!==|&&|\|\||!|\(|\))*$/, `${name}: cannot evaluate "${job.condition}"`)
      const value = Boolean(new Function(`return (${js})`)())
      runs = usesStatus ? value : allSucceeded && value
    }
    results.set(name, !runs ? 'skipped' : failing.has(name) ? 'failure' : 'success')
  }
  return results
}

test('the publishing gate holds for every target selection and every failing job: a release is published only when nothing failed', () => {
  const jobs = jobGraph(yaml)
  const names = [...jobs.keys()]
  for (const required of ['prepare', 'quality', 'windows-build', 'windows-desktop', 'image-scan', 'updater-scan', 'sources', 'image-push', 'publish']) {
    assert.ok(names.includes(required), `job ${required} is missing`)
  }
  const selections = [
    { build_image: 'true', build_desktop: 'true' },
    { build_image: 'true', build_desktop: 'false' },
    { build_image: 'false', build_desktop: 'true' },
  ]
  for (const selection of selections) {
    const outputs = { prepare: selection }
    for (const failed of [undefined, ...names.filter((n) => n !== 'publish')]) {
      const results = simulate(jobs, outputs, new Set(failed ? [failed] : []))
      const label = `image ${selection.build_image}, desktop ${selection.build_desktop}, failing: ${failed ?? 'none'} -> ${JSON.stringify(Object.fromEntries(results))}`
      // a job that fails while it runs stops the release; a failing job that did not run (target not selected) changes nothing
      const somethingFailed = [...results.values()].includes('failure')
      assert.equal(results.get('publish'), somethingFailed ? 'skipped' : 'success', label)
      // the images reach their release tags only when every selected part succeeded, and never for a target without images
      const pushExpected = selection.build_image === 'true' && !somethingFailed ? 'success' : 'skipped'
      if (failed !== 'image-push') assert.equal(results.get('image-push'), pushExpected, label)
      // a selected target really ran when nothing failed
      if (!somethingFailed) {
        assert.equal(results.get('windows-build'), selection.build_desktop === 'true' ? 'success' : 'skipped', label)
        assert.equal(results.get('windows-desktop'), selection.build_desktop === 'true' ? 'success' : 'skipped', label)
        assert.equal(results.get('sources'), selection.build_image === 'true' ? 'success' : 'skipped', label)
      }
    }
  }
})

test('the job graph model knows how GitHub skips: a failed dependency skips a plain job, a status function lets it decide', () => {
  const jobs = jobGraph(['jobs:', '  a:', '    runs-on: x', '  b:', '    needs: a', '  c:', '    needs: [a, b]', "    if: ${{ !cancelled() && needs.b.result == 'skipped' }}", ''].join('\n'))
  const r = simulate(jobs, {}, new Set(['a']))
  assert.deepEqual(Object.fromEntries(r), { a: 'failure', b: 'skipped', c: 'success' })
})

test('every scanner, lint and build image of the workflows is pinned by version and digest', () => {
  const ci = repoFile('.github/workflows/ci.yml')
  const pins = [...`${yaml}\n${ci}`.matchAll(/^  ([A-Z_]+_IMAGE): (.*)$/gm)].map((m) => ({ name: m[1], value: m[2].trim() }))
  for (const name of ['TRIVY_IMAGE', 'GITLEAKS_IMAGE', 'ACTIONLINT_IMAGE', 'BINFMT_IMAGE', 'BUILDKIT_IMAGE']) assert.ok(pins.some((p) => p.name === name), `${name} is missing`)
  for (const p of pins) assert.match(p.value, /^[a-z0-9./_-]+:[A-Za-z0-9._-]+@sha256:[0-9a-f]{64}$/, `${p.name} is not pinned by digest: ${p.value}`)
  // the two Docker actions would pull a moving tag without these inputs
  for (const step of WORKFLOWS.flatMap((w) => w.steps)) {
    if (/uses: docker\/setup-qemu-action@/.test(step)) assert.match(step, /^\s+image: \$\{\{ env\.BINFMT_IMAGE \}\}$/m)
    if (/uses: docker\/setup-buildx-action@/.test(step)) assert.match(step, /^\s+driver-opts: image=\$\{\{ env\.BUILDKIT_IMAGE \}\}$/m)
  }
})

// ---- supply chain: actions, credentials, tokens, package locks

/** The text of every step of a workflow or job: from its "      - " line up to the next line at that depth or further out. */
export function stepsOf(text: string): string[] {
  const steps: string[] = []
  let current: string[] | undefined
  for (const line of text.replace(/\r\n/g, '\n').split('\n')) {
    const first = /^      - /.test(line)
    if (first || (line.trim() !== '' && line.search(/\S/) <= 6)) {
      if (current) steps.push(current.join('\n'))
      current = first ? [] : undefined
    }
    current?.push(line)
  }
  if (current) steps.push(current.join('\n'))
  return steps
}

/** Every "uses:" of a workflow that is not pinned as owner/name@<40 hex digits> # v<major>.<minor>.<patch>; workflows of this repository (./) are exempt. */
export function unpinnedUses(text: string): string[] {
  const out: string[] = []
  for (const line of text.replace(/\r\n/g, '\n').split('\n')) {
    // also the forms this repository does not use (quoted key, flow mapping), so that none slips past the guard; comments do not count
    const m = /^(?!\s*#).*?(?:^|[\s{,-])["']?uses["']?\s*:\s*(.*)$/.exec(line)
    if (!m) continue
    if (/^\.\/[\w./-]+$/.test(m[1].trim())) continue
    if (!/^[\w.-]+(?:\/[\w.-]+)+@[0-9a-f]{40} # v\d+\.\d+\.\d+$/.test(m[1])) out.push(line.trim())
  }
  return out
}

const WORKFLOWS = readdirSync(fileURLToPath(new URL('../workflows/', import.meta.url)))
  .filter((name) => /\.ya?ml$/.test(name))
  .map((name) => {
    const text = repoFile(`.github/workflows/${name}`)
    return { name, text, steps: stepsOf(text) }
  })

test('every action is pinned to a full commit SHA with its exact version behind it', () => {
  assert.ok(WORKFLOWS.length >= 3)
  for (const w of WORKFLOWS) assert.deepEqual(unpinnedUses(w.text), [], w.name)
  // one action has one pin in all workflows
  const pins = new Map<string, Set<string>>()
  for (const m of WORKFLOWS.map((w) => w.text).join('\n').matchAll(/uses: ([\w.-]+(?:\/[\w.-]+)+)@(.*)$/gm)) pins.set(m[1], (pins.get(m[1]) ?? new Set()).add(m[2]))
  assert.ok(pins.size >= 10)
  for (const [action, versions] of pins) assert.equal(versions.size, 1, `${action} is used in different versions: ${[...versions].join(', ')}`)
})

test('the pin guard sees tags, branches, short hashes, missing versions and unusual spellings', () => {
  const sha = 'a'.repeat(40)
  for (const bad of [
    '      - uses: actions/checkout@v7', '        uses: actions/checkout@main', `      - uses: actions/checkout@${sha}`, `      - uses: actions/checkout@${sha} # v7`,
    `      - uses: actions/checkout@${sha.slice(0, 12)} # v7.0.1`, '      - uses: "actions/checkout@v7"', '      - "uses": actions/checkout@v7', '      - { uses: actions/checkout@v7 }',
    '      - uses: docker://alpine:3', `      - uses: other/repo/.github/workflows/x.yml@v1`, '      - uses: actions/checkout',
  ]) assert.equal(unpinnedUses(bad).length, 1, bad)
  for (const good of [`      - uses: actions/checkout@${sha} # v7.0.1`, `        uses: a/b/sub/dir@${sha} # v1.2.3`, '    uses: ./.github/workflows/ci.yml', '      # uses: actions/checkout@v7']) {
    assert.deepEqual(unpinnedUses(good), [], good)
  }
})

test('no checkout leaves its credentials behind, except the one that fetches the tag object', () => {
  for (const w of WORKFLOWS) {
    const checkouts = w.steps.filter((s) => /uses: actions\/checkout@/.test(s))
    const keeping = checkouts.filter((s) => !/^\s+persist-credentials: false$/m.test(s))
    assert.equal(keeping.length, w.name === 'release.yml' ? 1 : 0, w.name)
  }
  const prepare = stepsOf(jobBlock(yaml, 'prepare')!)
  assert.ok(prepare.some((s) => /uses: actions\/checkout@/.test(s) && !/persist-credentials/.test(s)))
  assert.ok(prepare.some((s) => /git fetch --force --no-tags origin/.test(s)))
  // no other step talks to the remote with git
  const others = WORKFLOWS.flatMap((w) => w.steps).filter((s) => /\bgit (?:fetch|push|pull|clone|ls-remote)\b/.test(s))
  assert.equal(others.length, 1)
})

test('no artifact is unpacked over the checkout, where it could replace the scripts and Dockerfiles that run afterwards', () => {
  // the folders of the checkout that hold nothing of the repository; everything else goes below the runner's temporary folder
  const own = ['artifacts/desktop', 'notes', 'out', 'desktop-release', 'frontend/dist']
  let seen = 0
  for (const w of WORKFLOWS) {
    for (const step of w.steps.filter((s) => /uses: actions\/download-artifact@/.test(s))) {
      seen++
      const path = /^          path: (.*)$/m.exec(step)?.[1] ?? '.'
      assert.ok(own.includes(path) || /^\$\{\{ runner\.temp \}\}\/[\w-]+$/.test(path), `${w.name}: an artifact is unpacked to "${path}"`)
    }
  }
  assert.ok(seen >= 11)
  // the notices are made by a job that runs npm and NuGet packages: exactly this one file is taken over
  for (const name of ['windows-build', 'image-scan', 'updater-scan']) {
    const job = jobBlock(yaml, name)!
    assert.match(job, /name: third-party-notices\n\s+path: \$\{\{ runner\.temp \}\}\/third-party-notices\n/, name)
    assert.match(job, /^\s+run: (?:cp|Copy-Item) .*third-party-notices\/THIRD-PARTY-NOTICES\.md/m, name)
  }
})

test('what is published or signed is taken by artifact ID or hash, never by a name another job could have uploaded again', () => {
  const jobs = [...jobGraph(yaml).keys()]
  const downloads = jobs.flatMap((job) => stepsOf(jobBlock(yaml, job)!).filter((s) => /uses: actions\/download-artifact@/.test(s)).map((step) => ({ job, step })))
  // by name only: the notices (one text file) and the publish folder (checked against the manifest hash of the job output)
  const byName = downloads.filter(({ step }) => /^          name: /m.test(step)).map(({ job, step }) => `${job}: ${/^          name: (.*)$/m.exec(step)![1]}`)
  assert.deepEqual(byName.sort(), ['image-scan: third-party-notices', 'updater-scan: third-party-notices', 'windows-build: third-party-notices', 'windows-desktop: desktop-publish'])
  // every ID is the output of the upload step in the job that made the artifact
  const ids = downloads.flatMap(({ job, step }) => [...step.matchAll(/^          artifact-ids: (.*)$/gm)].map((m) => ({ job, id: m[1] })))
  assert.equal(ids.length, downloads.length - byName.length)
  assert.deepEqual(ids.filter((i) => i.job === 'publish').length, 4)
  for (const { job, id } of ids) {
    const [, source, output] = /^\$\{\{ needs\.([\w-]+)\.outputs\.(\w+) \}\}$/.exec(id) ?? []
    assert.ok(source, `${job}: ${id}`)
    const block = jobBlock(yaml, source)!
    const step = new RegExp(`^      ${output}: \\$\\{\\{ steps\\.(\\w+)\\.outputs\\.artifact-id \\}\\}$`, 'm').exec(block)?.[1]
    assert.ok(step, `${source} has no output ${output} with an artifact ID`)
    const upload = stepsOf(block).filter((s) => new RegExp(`^        id: ${step}$`, 'm').test(s))
    assert.equal(upload.length, 1, `${source}: ${step}`)
    assert.match(upload[0], /uses: actions\/upload-artifact@/)
    assert.ok(jobGraph(yaml).get(job)!.needs.includes(source), `${job} must need ${source}`)
  }
})

test('the published images are built without a layer cache that other jobs could have written', () => {
  for (const step of buildPushSteps(yaml)) assert.doesNotMatch(step, /^\s+cache-(?:from|to):/m)
})

test('files with certificates, keys or settings never enter the build context of the app image', () => {
  const ignored = repoFile('.dockerignore').split('\n')
  for (const pattern of ['**/.env', '**/.env.*', '**/*.pfx', '**/*.p12', '**/*.snk', '**/*.pem', '**/*.key']) assert.ok(ignored.includes(pattern), pattern)
})

test('GH_TOKEN is only in the environment of the steps that call gh', () => {
  for (const w of WORKFLOWS) {
    const inSteps = w.steps.filter((s) => /^          GH_TOKEN: /m.test(s))
    assert.equal(w.text.match(/^\s*GH_TOKEN:/gm)?.length ?? 0, inSteps.length, `${w.name}: GH_TOKEN is set for a job or the whole workflow`)
    for (const s of w.steps) assert.equal(/^          GH_TOKEN: /m.test(s), /(?:^|[\s(])gh (?:api|release)\b/m.test(s.replace(/^\s*#.*$/gm, '')), s)
    // the default of every workflow is read-only
    assert.match(w.text, /^permissions:\n  contents: read\n\n/m, w.name)
  }
})

test('every restore is locked: lock files for all projects, locked mode in GitHub Actions and in both images', () => {
  const props = repoFile('Directory.Build.props')
  assert.match(props, /<RestorePackagesWithLockFile>true<\/RestorePackagesWithLockFile>/)
  assert.match(props, /<RestoreLockedMode Condition="'\$\(GITHUB_ACTIONS\)' == 'true'">true<\/RestoreLockedMode>/)
  const projects = [...repoFile('Klarix.slnx').matchAll(/<Project Path="([^"]+)"/g)].map((m) => m[1])
  assert.ok(projects.length >= 6)
  for (const project of projects) {
    const lock = JSON.parse(repoFile(`${project.replace(/[^/]+$/, '')}packages.lock.json`)) as { version: number; dependencies: Record<string, Record<string, { type: string; contentHash?: string }>> }
    assert.ok(Object.keys(lock.dependencies).length > 0, project)
    for (const [target, packages] of Object.entries(lock.dependencies)) {
      for (const [id, entry] of Object.entries(packages)) if (entry.type !== 'Project') assert.ok(entry.contentHash, `${project} ${target}: ${id} has no content hash`)
    }
  }
  for (const dockerfile of ['Dockerfile', 'updater/Dockerfile']) {
    const restores = repoFile(dockerfile).split('\n').filter((l) => !/^#/.test(l) && /dotnet restore/.test(l))
    assert.equal(restores.length, 1, dockerfile)
    assert.match(restores[0], /--locked-mode/, dockerfile)
    assert.match(repoFile(dockerfile), /^COPY Directory\.Build\.props /m, dockerfile)
  }
  for (const line of WORKFLOWS.flatMap((w) => w.text.split('\n')).filter((l) => !/^\s*#/.test(l) && /dotnet restore/.test(l))) {
    assert.equal(line.match(/dotnet restore/g)?.length, line.match(/--locked-mode/g)?.length, line)
  }
})

test('the packages of every npm folder of the repository are audited', () => {
  const list = spawnSync('git', ['ls-files', '*package-lock.json'], { cwd: fileURLToPath(new URL('../../', import.meta.url)), encoding: 'utf8' })
  assert.equal(list.status, 0, list.stderr)
  const folders = list.stdout.split('\n').filter(Boolean).map((f) => f.replace(/\/package-lock\.json$/, ''))
  assert.ok(folders.includes('frontend') && folders.includes('tests/e2e') && folders.includes('tests/e2e-desktop'))
  const dependencies = jobBlock(repoFile('.github/workflows/ci.yml'), 'dependencies')!
  for (const folder of folders) assert.match(dependencies, new RegExp(`npm audit --prefix ${folder}(?: --package-lock-only)? --audit-level=high$`, 'm'), folder)
})

test('build.ps1 takes the signing secrets out of the environment before npm, MSBuild or the self test run', () => {
  const script = readFileSync(fileURLToPath(new URL('../../deploy/windows_desktop/build.ps1', import.meta.url)), 'utf8').replace(/\r\n/g, '\n')
  const code = script.split('\n').filter((l) => !/^\s*#/.test(l)).join('\n')
  const removal = code.search(/^Remove-Item -Path Env:\\SIGN_PFX_BASE64, Env:\\SIGN_PFX_PASSWORD\b/m)
  assert.ok(removal >= 0, 'the two secrets must be removed from the environment')
  for (const marker of ['& node $helper', '& npm ci', '& dotnet @publishArgs', 'Start-Process', '& node $handover', '& node $contentCheck', '& dotnet tool restore', '& dotnet @vpkArgs']) {
    const at = code.indexOf(marker)
    assert.ok(at > removal, `${marker} must run after the secrets left the environment`)
  }
  // read exactly once, before the removal; later steps use the script variables
  assert.equal(code.match(/\$env:SIGN_PFX_BASE64/g)?.length, 1)
  assert.equal(code.match(/\$env:SIGN_PFX_PASSWORD/g)?.length, 1)
  assert.ok(code.indexOf('$env:SIGN_PFX_BASE64') < removal && code.indexOf('$env:SIGN_PFX_PASSWORD') < removal)
})

test('build.ps1 leaves the libfintx DLLs unsigned: NOTICE promises them unmodified', () => {
  const script = repoFile('deploy/windows_desktop/build.ps1')
  const pattern = /'--signExclude', '([^']+)'/.exec(script)?.[1]
  assert.ok(pattern, 'vpk gets --signExclude')
  const excluded = new RegExp(pattern)
  for (const name of ['libfintx.FinTS.dll', 'libfintx.Globals.dll']) assert.match(`C:\\publish\\${name}`, excluded)
  for (const name of ['Klarix.exe', 'Klarix.Api.dll', 'libfintx.exe']) assert.doesNotMatch(`C:\\publish\\${name}`, excluded)
})

test('build.ps1 checks the vpk package and the handed-over files before the certificate is written, and removes it afterwards', () => {
  const script = repoFile('deploy/windows_desktop/build.ps1')
  const code = script.split('\n').filter((l) => !/^\s*#/.test(l)).join('\n')
  const order = ['& node $handover @verifyArgs', '& dotnet tool restore', 'if ($vpkHash -cne $VpkContentHash)', '[IO.File]::WriteAllBytes($pfx', '& dotnet @vpkArgs', 'Remove-Item -LiteralPath $pfx'].map((m) => code.indexOf(m))
  assert.ok(order.every((i) => i >= 0), order.join(', '))
  assert.deepEqual([...order].sort((a, b) => a - b), order)
  assert.match(code, /\} finally \{\n\s+Pop-Location\n\s+if \(\$pfx -and/)
  assert.match(code, /\$VpkContentHash = '[A-Za-z0-9+/]{86}=='/)
  // the build half ends before the first line of the signing half
  assert.ok(code.indexOf('if (-not $PackOnly) {') < code.indexOf('& npm ci') && code.indexOf('Start-Process') < code.indexOf('$needed in $publishDir, $manifest'))
})
