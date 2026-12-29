// Run with the directory containing an isolated node_modules installation of
// @deepseek-ai/cordis. Only the DSH services are fixtures.
import { strict as assert } from 'node:assert';
import { existsSync, mkdtempSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { resolve, join } from 'node:path';
import { createRequire } from 'node:module';
import { pathToFileURL } from 'node:url';
import { setTimeout as sleep } from 'node:timers/promises';
import * as bridge from '../bridge/lib/index.js';

if (!process.argv[2]) throw new Error('Pass a temporary Cordis installation directory.');
const require = createRequire(resolve(process.argv[2], 'fixture.cjs'));
const { Context } = await import(pathToFileURL(require.resolve('@deepseek-ai/cordis')));
const temp = mkdtempSync(join(tmpdir(), 'toolbox-cordis-'));
process.env.LOCALAPPDATA = temp;
const state = join(temp, 'dsh-toolbox', 'bridge.json');
const ctx = new Context();
let route;
ctx.provide('sessionController', { prompt: async () => assert.fail('unexpected prompt') });
ctx.provide('webServer', { register(value) {
  assert.equal(route, undefined);
  route = value;
  return () => { route = undefined; };
} });

async function discover() {
  for (let i = 0; i < 100 && !existsSync(state); i++) await sleep(20);
  const info = JSON.parse(readFileSync(state, 'utf8'));
  const response = await fetch('http://127.0.0.1:' + info.port + '/events', {
    headers: { 'x-toolbox-token': info.token }
  });
  assert.equal(response.status, 200);
  await response.json();
  assert.equal(route?.path, '/dsh-toolbox/open-session');
  return info;
}

const fiber = ctx.use(bridge, {});
try {
  await fiber;
  assert.ok(fiber.isReady);
  const first = await discover();
  console.log('PASS Cordis loads the bridge and registers the authenticated route');
  const previous = fiber.signal;
  const restart = fiber.restart();
  assert.ok(previous.aborted && !existsSync(state));
  await restart;
  const next = await discover();
  assert.ok(first.token !== next.token && !fiber.signal.aborted);
  console.log('PASS Cordis restart withdraws discovery synchronously and rotates the token');
} finally {
  await fiber.dispose();
  const clean = !existsSync(state) && !route;
  rmSync(temp, { recursive: true, force: true });
  assert.ok(clean);
}
console.log('PASS Cordis disposal releases the route and discovery file');
