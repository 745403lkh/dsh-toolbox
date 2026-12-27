// Unit harness for the dsh-toolbox-bridge host plugin: stubs the cordis ctx,
// starts the real HTTP server and exercises send / events / approval lease.
import { mkdtempSync, readFileSync, existsSync } from 'node:fs';
import { join } from 'node:path';
import { apply } from '../lib/index.js';

import { tmpdir } from 'node:os';
import http from 'node:http';
process.env.LOCALAPPDATA = mkdtempSync(join(tmpdir(), 'dsh-bridge-test-'));
const stateFile = join(process.env.LOCALAPPDATA, 'dsh-toolbox', 'bridge.json');
const listeners = {};
const prompts = [];
const timelineView = {
  activeTreeId: 'tree-1',
  trees: [{
    id: 'tree-1', title: '测试任务树',
    tasks: [{ id: 'task-1', parent: null, title: '第一步', status: 'active', priority: 'P1', done: [1, 2], timeShare: 1, mode: 'serial' }],
  }],
};
const ctx = {
  on(name, fn) { (listeners[name] ||= []).push(fn); return () => { listeners[name] = listeners[name].filter((f) => f !== fn); }; },
  effect() {},
  get(name) { return name === 'sessionProjections' ? { getProjections() { return { values: { timeline: timelineView } }; } } : undefined; },
  sessionController: {
    async prompt(request, signal) { prompts.push({ request, aborted: signal?.aborted }); },
  },
};

apply(ctx, { approvalLeaseMs: 1500 });
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
let bridge;
for (let i = 0; i < 40; i++) {
  if (existsSync(stateFile)) { bridge = JSON.parse(readFileSync(stateFile, 'utf8')); break; }
  await sleep(100);
}
if (!bridge) throw new Error('bridge.json was not written');
const bridgeManifest = JSON.parse(readFileSync(new URL('../package.json', import.meta.url), 'utf8'));
if (bridge.version !== bridgeManifest.version) throw new Error('Bridge runtime version differs from package.json');
console.log('PASS runtime version matches package');
console.log('bridge port', bridge.port, 'version', bridge.version);
const base = `http://127.0.0.1:${bridge.port}`;
const h = { 'x-toolbox-token': bridge.token };
const j = (r) => r.json();
let failures = 0;
function check(name, ok) { console.log((ok ? 'PASS ' : 'FAIL ') + name); if (!ok) failures++; }

check('health without token', (await fetch(base + '/health')).status === 200);
const healthInfo = await fetch(base + '/health').then(j);
check('settings protocol discovery', bridge.settingsProtocol === 1 && healthInfo.settingsProtocol === 1 && !healthInfo.token);
check('events without token is 401', (await fetch(base + '/events')).status === 401);
// Settings clients do not consume approval events. Only polling may acquire a lease.
const approvalRequest = { toolName: 'pwsh', command: 'rm -rf ./tmp', agent: { session: { id: 'session-test' } } };
const requestApproval = listeners['approval/request'][0];
const post = (route, body) => fetch(base + route, { method: 'POST', headers: h, body: JSON.stringify(body) });
await post('/settings', { action: 'list' });
await requestApproval(approvalRequest, async () => 'rejected');
let ev = await fetch(base + '/events?since=0', { headers: h }).then(j);
check('settings alone cannot claim an approval', !ev.events.some(e => e.type === 'approval'));
check('events authorized', ev.ok === true);
const settingsCall = (data, headers = h) => fetch(base + '/settings', {
  method: 'POST', headers: { ...headers, 'content-type': 'application/json' }, body: JSON.stringify(data),
});
check('settings authentication', (await settingsCall({action:'list'}, {})).status === 401);
check('optional settings service', (await settingsCall({action:'list'})).status === 501);
const writes = [];
const fallbackGet = ctx.get;
const settings = {
  describe(options) {
    if (!options.redactSecrets) throw new Error('unredacted read');
    return [
      { ns:'agent-default-model', revision:2, value:{ model:'test', provider:'mock', token:'never-show' }, user:{model:'test'} },
      { ns:'llm-deepseek', revision:4, value:{ baseURL:'https://example.org/?key=never-show' } },
      { ns:'mcp-manager', revision:3, value:{servers:{demo:{enabled:true,command:'never-show'}}} },
    ];
  },
  async mutate(ns, ops, rev) { writes.push({ns, ops, rev}); },
};
ctx.get = key => key === 'settings' ? settings : key === 'mcpManager' ?
  { list:()=>[{name:'demo',status:{state:'ready'}}], probe:async name=>({ok:name==='demo'}) } : fallbackGet(key);
const form = await settingsCall({ action:'list' }).then(j);
check('allowlisted settings only', form.protocol===1 && !JSON.stringify(form).includes('never-show'));
const update = {action:'set',instance:form.instance,ns:'agent-default-model',revision:2,path:['model'],value:'next'};
check('reject stale host', (await settingsCall({...update,instance:'stale'})).status===409);
check('reject stale form', (await settingsCall({...update,revision:0})).status===409);
check('refuse unlisted field', (await settingsCall({...update,path:['token']})).status===409 && !writes.length);
check('model mutation', (await settingsCall(update)).ok && writes[0].ops[0].value==='next' && writes[0].rev===2);
check('reset inherited value', (await settingsCall({...update,action:'reset'})).ok && writes[1].ops[0].op==='unset');
check('MCP connectivity probe', (await settingsCall({...update,action:'probe',ns:'mcp-manager',revision:3,path:['servers','demo','enabled']}).then(j)).connected);

let sent = await fetch(base + '/send', { method: 'POST', headers: { ...h, 'content-type': 'application/json' }, body: JSON.stringify({ sessionId: 'session-test', text: '你好 DSH' }) }).then(j);
check('send ok', sent.ok === true && prompts.length === 1);
check('prompt shape', prompts[0].request.sessionId === 'session-test' && prompts[0].request.mode === 'queue' && prompts[0].request.content[0].text === '你好 DSH' && prompts[0].request.content[0].type === 'text');
const guided = await fetch(base + '/send', { method: 'POST', headers: { ...h, 'content-type': 'application/json' }, body: JSON.stringify({ sessionId: 'session-test', text: '补充指令', mode: 'steer' }) }).then(j);
check('steer once in the requested session', guided.ok && prompts.length === 2 && prompts[1].request.mode === 'steer' && prompts[1].request.sessionId === 'session-test' && prompts[1].request.content[0].text === '补充指令');
check('send needs both fields', (await fetch(base + '/send', { method: 'POST', headers: { ...h, 'content-type': 'application/json' }, body: JSON.stringify({ sessionId: 'session-test' }) }).then(j)).ok === false);

for (const fn of listeners['agent/assistant-stream']) fn({ agent: { session: { id: 'session-test' } }, frame: { chunk: { type: 'text-delta', text: '你好，' } } });
for (const fn of listeners['agent/assistant-stream']) fn({ agent: { session: { id: 'session-test' } }, frame: { chunk: { type: 'text-delta', text: '世界' } } });
for (const fn of listeners['agent/assistant-stream']) fn({ agent: { session: { id: 'session-test' } }, frame: { type: 'end' } });
ev = await fetch(base + '/events?since=' + (ev.lastId || 0), { headers: h }).then(j);
const types = ev.events.filter((e) => ["user-sent", "approval", "approval-ended"].indexOf(e.type) < 0).map((e) => e.type).join(',');
check('stream events', types === 'assistant-delta,assistant-delta' && ev.events.filter((e) => e.type === 'assistant-delta').map((e) => e.text).join('') === '你好，世界');

for (const fn of listeners['agent/assistant-stream']) fn({ agent: { session: { id: 'session-test' } }, frame: { chunk: { type: 'reasoning-delta', text: '想一下' } } });
const sess = { id: 'session-test' };
for (const fn of listeners['session/event']) fn(sess, { type: 'tool/call', data: { callId: 'c1', name: 'pwsh', arguments: '{"command":"dir"}' } });
for (const fn of listeners['session/event']) fn(sess, { type: 'tool/result', data: { message: { toolCallId: 'c1', content: [{ type: 'text', text: 'out1' }] } } });
for (const fn of listeners['session/event']) fn(sess, { type: 'turn/end', time: Date.now(), data: { turn: 1, reason: { kind: 'completed' } } });
for (const fn of listeners['session/event']) fn(sess, { type: 'turn/end', time: Date.now(), data: { turn: 1, reason: { kind: 'aborted' } } });
ev = await fetch(base + '/events?since=' + (ev.lastId || 0), { headers: h }).then(j);
const rich = ev.events.map((e) => e.type).join(',');
check('reasoning + tool events', rich === 'reasoning-delta,tool-call,tool-result,turn-end,turn-end' && ev.events[0].text === '想一下' && ev.events[1].name === 'pwsh' && ev.events[1].arguments.includes('dir') && ev.events[2].text === 'out1' && ev.events[2].callId === 'c1');
check('turn-end carries the reason', ev.events[3].reason === 'completed' && ev.events[4].reason === 'aborted');

// Timeline: a plugin:timeline/* event pushes the compact projection view; GET /timeline returns it on demand.
for (const fn of listeners['session/event']) fn(sess, { type: 'plugin:timeline/tree', time: Date.now(), seq: 7001, data: {} });
await sleep(60);
ev = await fetch(base + '/events?since=' + (ev.lastId || 0), { headers: h }).then(j);
const timelineEvent = ev.events.find((e) => e.type === 'timeline');
check('timeline event pushed', !!timelineEvent && timelineEvent.sessionId === 'session-test' && timelineEvent.view.trees.length === 1 && timelineEvent.view.trees[0].tasks[0].status === 'active' && timelineEvent.view.trees[0].tasks[0].priority === 'P1');
const timelineReply = await fetch(base + '/timeline?sessionId=session-test', { headers: h }).then(j);
check('timeline endpoint returns the view', timelineReply.ok === true && timelineReply.view && timelineReply.view.activeTreeId === 'tree-1' && timelineReply.view.trees[0].tasks[0].title === '第一步');
check('timeline endpoint needs session', (await fetch(base + '/timeline', { headers: h }).then(j)).ok === false);

// Approval: the listener claims and waits; the HTTP answer resolves it.
let nextCalled = 0;
const pendingOutcome = listeners['approval/request'][0](approvalRequest, async () => { nextCalled++; return 'rejected'; });
await sleep(200);
ev = await fetch(base + '/events?since=' + (ev.lastId || 0), { headers: h }).then(j);
const ask = ev.events.find((e) => e.type === 'approval');
check('approval event has tool/reason', !!ask && ask.toolName === 'pwsh' && ask.reason === 'rm -rf ./tmp' && ask.sessionId === 'session-test');
let ans = await fetch(base + '/approval', { method: 'POST', headers: { ...h, 'content-type': 'application/json' }, body: JSON.stringify({ id: ask.approvalId, outcome: 'allowed-once' }) }).then(j);
check('approval accepted', ans.ok === true);
check('outcome returned', (await pendingOutcome) === 'allowed-once' && nextCalled === 0);
check('second answer is rejected', (await fetch(base + '/approval', { method: 'POST', headers: { ...h, 'content-type': 'application/json' }, body: JSON.stringify({ id: ask.approvalId, outcome: 'rejected' }) }).then(j)).ok === false);

// No answer: the lease expires and the request is delegated to the desktop prompt.
const started = Date.now();
const delegated = await listeners['approval/request'][0]({ ...approvalRequest, toolName: 'second' }, async () => { nextCalled++; return 'rejected'; });
check('lease delegates to next()', delegated === 'rejected' && nextCalled === 1 && Date.now() - started >= 1400);

// The host can be busy or suspended past expiresAt before its timer runs.
const late = requestApproval(approvalRequest, async () => 'rejected');
const expired = (await fetch(base + '/events', { headers: h }).then(j)).events.at(-1);
const now = Date.now;
try {
  Date.now = () => expired.expiresAt;
  const response = await post('/approval', { id: expired.approvalId, outcome: 'allowed-once' });
  check('expired answer refused before timer callback', response.status === 404 && await late === 'rejected');
} finally { Date.now = now; }

// Turning off notifications should release outstanding leases immediately.
let handoffs = 0;
const open = requestApproval(approvalRequest, async () => { handoffs++; return 'rejected'; });
const active = (await fetch(base + '/events', { headers: h }).then(j)).events.at(-1);
let cfg = await fetch(base + '/config', { method: 'POST', headers: { ...h, 'content-type': 'application/json' }, body: JSON.stringify({ notifications: false }) }).then(j);
check('config notifications off', cfg.ok === true && cfg.notifications === false);
check('notifications off hands pending request back immediately', handoffs === 1);
const stale = await post('/approval', { id: active.approvalId, outcome: 'allowed-once' });
check('no late approval after handoff', stale.status === 404 && await open === 'rejected' && handoffs === 1);
const beforeOff = nextCalled;
const delegatedOff = await listeners['approval/request'][0]({ ...approvalRequest, toolName: 'third' }, async () => { nextCalled++; return 'rejected'; });
check('notify off delegates immediately', delegatedOff === 'rejected' && nextCalled === beforeOff + 1);
await fetch(base + '/config', { method: 'POST', headers: { ...h, 'content-type': 'application/json' }, body: JSON.stringify({ notifications: true }) });

// Abort: cancelled, no next().
const ac2 = new AbortController();
const aborted = listeners['approval/request'][0]({ ...approvalRequest, signal: ac2.signal }, async () => 'rejected');
setTimeout(() => ac2.abort(), 50);
check('abort cancels', (await aborted) === 'cancelled');

const invalidCursor = (await fetch(base + '/events', { headers: h }).then(j)).lastId;
for (const invalid of [{ toolName: ' ' }, { agent: { session: { id: '  ' } } }, { agent: { session: { id: 42 } } }]) {
  await requestApproval({ ...approvalRequest, ...invalid }, async () => 'rejected');
}
check('missing session or tool delegates without a lease',
  (await fetch(base + '/events', { headers: h }).then(j)).lastId === invalidCursor);

let calls = 0;
try {
  await listeners['approval/request'][0]({ ...approvalRequest, command: '' }, () => { calls++; throw Error('host'); });
} catch {}
check('throwing downstream invoked once', calls === 1);

const concurrent = ['A', 'B'].map(id => listeners['approval/request'][0]({
  ...approvalRequest, command: 'test-' + id, agent: { session: { id } }
}, async () => 'delegated'));
await sleep(20);
const requests = (await fetch(base + '/events', { headers: h }).then(j)).events
  .filter(e => e.type === 'approval' && ['A', 'B'].includes(e.sessionId));
for (const item of requests.reverse()) {
  await fetch(base + '/approval', { method: 'POST', headers: h,
    body: JSON.stringify({ id: item.approvalId, outcome: item.sessionId === 'A' ? 'rejected' : 'allowed-once' }) });
}
check('concurrent approvals preserve identity', (await Promise.all(concurrent)).join() === 'rejected,allowed-once');

const payload = Buffer.from(JSON.stringify({ sessionId: 'session-test', text: '你🙂' }));
for (let split = payload.indexOf('你') + 1; split < payload.indexOf('你') + 7; split++) {
  await new Promise((resolve, reject) => {
    const req = http.request(base + '/send', { method: 'POST', headers: h }, res => { res.resume(); res.on('end', resolve); });
    req.on('error', reject);
    req.write(payload.subarray(0, split));
    setTimeout(() => req.end(payload.subarray(split)), 10);
  });
  check('split UTF-8 ' + split, prompts.at(-1).request.content[0].text === '你🙂');
}

for (const route of ['/send', '/approval', '/config', '/settings']) {
  check('reject null body ' + route, (await post(route, null)).status === 400);
}
const cursor = (await fetch(base + '/events', { headers: h }).then(j)).lastId;
const malformed = await fetch(base + '/config', { method: 'POST', headers: h, body: '{' });
const invalid = await post('/config', { notifications: 'false' });
check('bad config cannot emit events', malformed.status === 400 && invalid.status === 400 &&
  (await fetch(base + '/events', { headers: h }).then(j)).lastId === cursor);
const beforeLarge = prompts.length;
const large = await post('/send', { sessionId: 'session-test', text: '你'.repeat(350000) }).catch(() => null);
check('oversize body returns 413 without sending', large?.status === 413 && prompts.length === beforeLarge);

const onDispose = requestApproval(approvalRequest, async () => 'delegated');
for (const fn of listeners['dispose'] || []) fn();
check('dispose returns pending approval to host', await onDispose === 'delegated');
await sleep(100);
check('bridge.json removed on dispose', !existsSync(stateFile));
console.log(failures === 0 ? 'ALL PASS' : failures + ' FAILURES');
process.exit(failures === 0 ? 0 : 1);
