import { test } from 'node:test'
import assert from 'node:assert/strict'
import { createServer } from 'node:http'
import { once } from 'node:events'
import { mkdtempSync, mkdirSync, readFileSync, readdirSync, rmSync, symlinkSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { apply } from '../index.js'

async function fixture(t) {
  const root = mkdtempSync(join(tmpdir(), 'dsh-profile-'))
  const file = join(root, 'package.json')
  const original = JSON.stringify({ dependencies: { demo: '1' }, dsh: { profile: { bundles: [] } } })
  writeFileSync(file, original)
  const old = process.env.DSH_PROFILE_DIR
  let route
  try {
    process.env.DSH_PROFILE_DIR = root
    apply({ inject(_, use) { use({ effect: run => run(), webServer: { register(entry) { route = entry } } }) } })
  } finally {
    if (old === undefined) delete process.env.DSH_PROFILE_DIR
    else process.env.DSH_PROFILE_DIR = old
  }
  const server = createServer(route.handler)
  t.after(() => {
    server.close()
    rmSync(root, { recursive: true, force: true })
  })
  server.listen(0, '127.0.0.1')
  await once(server, 'listening')
  const origin = 'http://127.0.0.1:' + server.address().port
  const update = () => fetch(origin + route.path + '/set', {
    method: 'POST', headers: { origin, 'x-dsh-external-tools': '1' },
    body: JSON.stringify({ bundle: 'demo', enabled: true }),
  })
  return { root, file, original, update }
}

test('host applies one edit with an exact backup, then reports no change', async t => {
  const { update, original } = await fixture(t)
  const first = await (await update()).json()
  assert.equal(first.result.changed, true)
  assert.equal(readFileSync(first.result.backupPath, 'utf8'), original)
  const second = await (await update()).json()
  assert.equal(second.result.changed, false)
  assert.equal(second.state.backupCount, 1)
})

for (const nested of [false, true]) {
  test('host refuses redirected ' + (nested ? 'backups' : 'tools') + ' directory', async t => {
    const { root, file, original, update } = await fixture(t)
    const tools = join(root, '.dsh-external-tools')
    const outside = join(root, 'unrelated')
    mkdirSync(outside)
    if (nested) mkdirSync(tools)
    symlinkSync(outside, nested ? join(tools, 'backups') : tools, 'junction')
    const response = await update()
    assert.equal(response.status, 409)
    assert.equal((await response.json()).error.code, 'UNSAFE_PROFILE_PATH')
    assert.equal(readFileSync(file, 'utf8'), original)
    assert.deepEqual(readdirSync(outside), [])
  })
}
