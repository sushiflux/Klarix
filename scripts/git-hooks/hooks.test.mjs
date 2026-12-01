// Run with: node --test scripts/git-hooks/
// Exercises the real pre-commit and post-commit hooks in a throwaway repository (no remote, no intern.sync, nothing leaves the temp folder).
import test from 'node:test'
import assert from 'node:assert/strict'
import { execFileSync, spawnSync } from 'node:child_process'
import { mkdtempSync, mkdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { dirname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const HOOKS = resolve(dirname(fileURLToPath(import.meta.url)))

function makeRepo() {
  const dir = mkdtempSync(join(tmpdir(), 'klarix-hooks-'))
  const git = (...args) => spawnSync('git', args, { cwd: dir, encoding: 'utf8', env: { ...process.env, GIT_CONFIG_GLOBAL: '', GIT_CONFIG_SYSTEM: '' } })
  execFileSync('git', ['init', '-q'], { cwd: dir })
  git('config', 'user.name', 'Hook Test')
  git('config', 'user.email', 'hooktest@example.invalid')
  git('config', 'core.hooksPath', HOOKS)
  git('config', 'core.autocrlf', 'false')
  return { dir, git, write: (name, text) => { mkdirSync(dirname(join(dir, name)), { recursive: true }); writeFileSync(join(dir, name), text) } }
}

test('a clean commit writes the five-segment version and stamps the changelog heading', () => {
  const r = makeRepo()
  try {
    r.write('.run/devbuild.json', '{\n  "prompts": 4\n}\n')
    r.write('CHANGELOG.md', '# Changelog\n\n## vNEXT\n\n- something\n')
    r.write('a.txt', 'one\ntwo\n')
    r.git('add', 'CHANGELOG.md', 'a.txt')
    const commit = r.git('commit', '-q', '-m', 'test')
    assert.equal(commit.status, 0, commit.stderr)
    const [short, full] = readFileSync(join(r.dir, 'version.txt'), 'utf8').trim().split('\n')
    assert.match(short, /^v\d{4}\.\d{1,2}\.1$/)
    assert.equal(full, `${short}.4.${2 + 5}`) // 4 prompts; changed lines = a.txt (2) + CHANGELOG.md (5, counted before stamping)
    assert.ok(r.git('show', 'HEAD:CHANGELOG.md').stdout.includes(`## ${full}\n`), 'heading is stamped inside the commit')
    assert.ok(!r.git('show', 'HEAD:CHANGELOG.md').stdout.includes('vNEXT'))
    assert.equal(JSON.parse(readFileSync(join(r.dir, '.run/devbuild.json'), 'utf8')).prompts, 0, 'post-commit resets the prompt counter')
  } finally {
    rmSync(r.dir, { recursive: true, force: true })
  }
})

test('privacy check: a staged intern/ file stops the commit', () => {
  const r = makeRepo()
  try {
    r.write('intern/notes.md', 'private\n')
    r.git('add', '-f', 'intern/notes.md')
    const commit = r.git('commit', '-q', '-m', 'test')
    assert.notEqual(commit.status, 0)
    assert.match(commit.stderr, /intern\/notes\.md/)
  } finally {
    rmSync(r.dir, { recursive: true, force: true })
  }
})

test('privacy check: a developer machine path or a private mail address in an added line stops the commit, with file and line', () => {
  const bs = String.fromCharCode(92)
  for (const [text, what] of [[`// see C:${bs}Users${bs}Someone${bs}x\n`, 'user path'], ['x\n# mail: someone@gmail.com\n', 'mail']]) {
    const r = makeRepo()
    try {
      r.write('src.txt', text)
      r.git('add', 'src.txt')
      const commit = r.git('commit', '-q', '-m', 'test')
      assert.notEqual(commit.status, 0, what)
      assert.match(commit.stderr, /src\.txt:\d+:/, what)
    } finally {
      rmSync(r.dir, { recursive: true, force: true })
    }
  }
})

test('privacy check: third-party authors in licence texts are no private mail addresses', () => {
  for (const file of ['THIRD-PARTY-NOTICES.md', 'updater/licenses/go-modules.txt']) {
    const r = makeRepo()
    try {
      r.write(file, 'Copyright 2013 Some Author <someone@gmail.com>\n')
      r.git('add', file)
      const commit = r.git('commit', '-q', '-m', 'test')
      assert.equal(commit.status, 0, `${file}: ${commit.stderr}`)
    } finally {
      rmSync(r.dir, { recursive: true, force: true })
    }
  }
})

test('privacy check: a licenses folder does not exempt machine paths', () => {
  const bs = String.fromCharCode(92)
  const r = makeRepo()
  try {
    r.write('updater/licenses/x.txt', `see C:${bs}Users${bs}Someone${bs}x\n`)
    r.git('add', 'updater/licenses/x.txt')
    const commit = r.git('commit', '-q', '-m', 'test')
    assert.notEqual(commit.status, 0)
    assert.match(commit.stderr, /updater\/licenses\/x\.txt:\d+:/)
  } finally {
    rmSync(r.dir, { recursive: true, force: true })
  }
})

test('privacy check: real user paths without a drive letter or in lower case stop the commit', () => {
  const bs = String.fromCharCode(92)
  for (const text of ['cd /c/Users/Someone/x\n', 'see /mnt/c/Users/Someone/x\n', `// c:${bs}users${bs}someone${bs}x\n`, 'home /Users/jdoe/x\n']) {
    const r = makeRepo()
    try {
      r.write('src.txt', text)
      r.git('add', 'src.txt')
      const commit = r.git('commit', '-q', '-m', 'test')
      assert.notEqual(commit.status, 0, text)
      assert.match(commit.stderr, /src\.txt:\d+:/, text)
    } finally {
      rmSync(r.dir, { recursive: true, force: true })
    }
  }
})

test('privacy check: lower-case "users/" in a URL or route is not a machine path', () => {
  const r = makeRepo()
  try {
    r.write('api.ts', "get('/api/users/42')\n")
    r.git('add', 'api.ts')
    const commit = r.git('commit', '-q', '-m', 'test')
    assert.equal(commit.status, 0, commit.stderr)
  } finally {
    rmSync(r.dir, { recursive: true, force: true })
  }
})

test('privacy check: placeholder user names in a path are allowed', () => {
  const r = makeRepo()
  try {
    r.write('doc.txt', 'path /Users/<user>/x and /Users/username/y\n')
    r.git('add', 'doc.txt')
    const commit = r.git('commit', '-q', '-m', 'test')
    assert.equal(commit.status, 0, commit.stderr)
  } finally {
    rmSync(r.dir, { recursive: true, force: true })
  }
})

test('privacy check: a single private IP only warns, a CIDR network is not reported', () => {
  const r = makeRepo()
  try {
    r.write('net.txt', 'host 192.168.1.20\nnet 172.16.0.0/12\n')
    r.git('add', 'net.txt')
    const commit = r.git('commit', '-q', '-m', 'test')
    assert.equal(commit.status, 0, commit.stderr)
    assert.match(commit.stderr, /net\.txt:1:/)
    assert.doesNotMatch(commit.stderr, /net\.txt:2:/)
  } finally {
    rmSync(r.dir, { recursive: true, force: true })
  }
})
