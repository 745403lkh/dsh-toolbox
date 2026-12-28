/**
 * dsh-toolbox-bridge — host half of DSH 工具箱 (DSH Toolbox).
 *
 * Runs inside the DSH host (cordis plugin) and exposes a token-protected
 * loopback HTTP API for the standalone toolbox process:
 *
 *   GET  /events?since=<id>   -> assistant deltas, turn end, approval requests
 *   POST /send                -> { sessionId, text, mode? }  one-line prompt
 *   POST /approval            -> { id, outcome }             allowed-once | rejected | cancelled
 *   GET  /health              -> { ok, version, pid }
 *
 * Approvals go through the harness's `approval/request` waterfall. The bridge
 * only claims a request when a toolbox client has polled recently; it leases
 * the decision for `approvalLeaseMs` and delegates with next() when nobody
 * answers, so the desktop prompt still appears. It never allows or denies on
 * its own.
 *
 * The version of this package stays in lockstep with the toolbox.
 */
import http from 'node:http';
import os from 'node:os';
import { randomUUID } from 'node:crypto';
import { mkdirSync, writeFileSync, rmSync, existsSync, readFileSync, appendFileSync } from 'node:fs';
import { join } from 'node:path';
import { settingsRequest } from './settings.js';
import { composerRequest } from './composer.js';

export const name = 'dsh-toolbox-bridge';
export const inject = ['sessionController'];
export const VERSION = '1.5.5';

const MAX_EVENTS = 400;

// Diagnostics for approval claiming: %LOCALAPPDATA%\dsh-toolbox\bridge.log
function dbgLog(line) {
  try {
    const dir = join(process.env.LOCALAPPDATA || join(os.homedir(), 'AppData', 'Local'), 'dsh-toolbox');
    mkdirSync(dir, { recursive: true });
    appendFileSync(join(dir, 'bridge.log'), new Date().toISOString() + ' ' + line + '\n');
  } catch { }
}
const DEFAULT_LEASE_MS = 12000;
/** A toolbox client that has not polled for this long no longer owns approvals. */
const CLIENT_FRESH_MS = 15000;

const MAX_BODY_BYTES = 1024 * 1024;

async function readJson(req, res, limit = MAX_BODY_BYTES) {
  const chunks = [];
  let bytes = 0;
  // Leave the socket open on overflow so the client receives the HTTP error.
  for await (const chunk of req.iterator({ destroyOnReturn: false })) {
    bytes += chunk.length;
    if (bytes > limit) {
      req.resume();
      sendJson(res, 413, { ok: false, error: 'body-too-large' });
      return null;
    }
    chunks.push(chunk);
  }
  try {
    const body = JSON.parse(Buffer.concat(chunks).toString('utf8'));
    if (body && typeof body === 'object' && !Array.isArray(body)) return body;
  } catch { }
  sendJson(res, 400, { ok: false, error: 'invalid-json-object' });
  return null;
}

function sendJson(res, status, value) {
  if (res.writableEnded) return;
  const payload = JSON.stringify(value);
  res.writeHead(status, {
    'content-type': 'application/json; charset=utf-8',
    'content-length': Buffer.byteLength(payload),
    'cache-control': 'no-store',
  });
  res.end(payload);
}

function sessionIdOf(agent) {
  if (!agent) return undefined;
  if (typeof agent === 'string') return agent;
  return agent.session?.id ?? agent.sessionId ?? agent.id;
}

function textOf(request) {
  const value = [request?.displayReason, request?.reason, request?.command]
    .find((item) => typeof item === 'string' && item !== '');
  return value ?? '';
}

export function apply(ctx, config = {}) {
  const leaseMs = Number(config.approvalLeaseMs) > 0 ? Number(config.approvalLeaseMs) : DEFAULT_LEASE_MS;
  const stateDir = join(process.env.LOCALAPPDATA || join(os.homedir(), 'AppData', 'Local'), 'dsh-toolbox');
  const stateFile = join(stateDir, 'bridge.json');
  const token = randomUUID().replace(/-/g, '');
  const events = [];
  const pending = new Map();
  let nextId = 1;
  let lastPoll = 0;
  let disposed = false;
  // Toolbox-side "notifications" toggle. When off the bridge does not claim
  // approval/request at all, so the desktop prompt answers as before.
  let notifyEnabled = true;

  function push(event) {
    const item = { id: nextId++, t: Date.now(), ...event };
    events.push(item);
    while (events.length > MAX_EVENTS) events.shift();
    return item;
  }

  const knownSessions = new Map();

  // ---- task tree (dsh-timeline session projection) -------------------------

  /** Compact view of Timeline's task tree state; null when the plugin is not enabled. */
  function timelinePayload(session) {
    try {
      if (!session) return null;
      const registry = typeof ctx.get === 'function' ? ctx.get('sessionProjections') : ctx.sessionProjections;
      if (!registry || typeof registry.getProjections !== 'function') return null;
      const result = registry.getProjections(session, ['timeline']);
      const view = result && result.values ? result.values.timeline : null;
      if (!view || !Array.isArray(view.trees)) return null;
      return {
        activeTreeId: view.activeTreeId ?? null,
        trees: view.trees.map((tree) => ({
          id: tree.id,
          title: tree.title,
          tasks: Array.isArray(tree.tasks) ? tree.tasks.map((task) => ({
            id: task.id,
            parent: task.parent ?? null,
            title: task.title,
            status: task.status,
            priority: task.priority ?? null,
            done: task.done,
            timeShare: task.timeShare,
            mode: task.mode,
          })) : [],
        })),
      };
    } catch (error) {
      dbgLog('timeline read error: ' + (error && error.message ? error.message : String(error)));
      return null;
    }
  }

  // ---- events from the harness -------------------------------------------

  const streamListener = (payload) => {
    try {
      const sessionId = payload?.agent?.session?.id;
      const frame = payload?.frame;
      if (!sessionId || !frame) return;
      // Completion comes from session/event turn/end (with a reason); the stream 'end'
      // frame also fires for steps that are not a finished turn.
      if (frame.type === 'end') return;
      const chunk = frame.chunk;
      if (!chunk) return;
      if (chunk.type === 'text-delta' && typeof chunk.text === 'string' && chunk.text !== '') {
        push({ type: 'assistant-delta', sessionId, text: chunk.text });
      }
      if (chunk.type === 'reasoning-delta' && typeof chunk.text === 'string' && chunk.text !== '') {
        push({ type: 'reasoning-delta', sessionId, text: chunk.text });
      }
    } catch {
      // A malformed frame must never break the host's stream dispatch.
    }
  };

  function contentText(content) {
    if (!Array.isArray(content)) return '';
    const parts = [];
    for (const block of content) {
      if (block && block.type === 'text' && typeof block.text === 'string' && block.text !== '') parts.push(block.text);
    }
    return parts.join('\n');
  }

  // Persisted session events give the tool calls / results (and are more reliable
  // than the stream for the "what is it doing" view).
  const MAX_TOOL_RESULT = 1200;
  // session/event may be delivered from both the global hook and the root hook: drop duplicates by seq.
  const seenSessionEvents = new Set();
  const sessionListener = (session, event) => {
    try {
      if (!event || typeof event !== 'object') return;
      const sessionId = sessionIdOf(session);
      if (!sessionId) return;
      knownSessions.set(sessionId, session);
      if (knownSessions.size > 80) {
        const first = knownSessions.keys().next().value;
        knownSessions.delete(first);
      }
      if (typeof event.seq === 'number') {
        const key = `${sessionId}:${event.seq}:${event.type}`;
        if (seenSessionEvents.has(key)) return;
        seenSessionEvents.add(key);
        if (seenSessionEvents.size > 600) {
          const first = seenSessionEvents.values().next().value;
          seenSessionEvents.delete(first);
        }
      }
      // Skip replayed/seeded history: only events from the last 30 seconds.
      if (typeof event.time === 'number' && Math.abs(Date.now() - event.time) > 30000) return;
      const data = event.data && typeof event.data === 'object' ? event.data : {};
      if (['model/selection', 'permission/preset', 'approval/policy', 'sandbox/mode'].includes(event.type)) push({ type: 'composer-changed', sessionId });
      if (event.type === 'tool/call') {
        const callId = typeof data.callId === 'string' ? data.callId : '';
        const name = typeof data.name === 'string' ? data.name : 'tool';
        let args = typeof data.arguments === 'string' ? data.arguments : '';
        if (args.length > 600) args = `${args.slice(0, 600)}…`;
        push({ type: 'tool-call', sessionId, callId, name, arguments: args });
      } else if (event.type === 'tool/result') {
        const message = data.message && typeof data.message === 'object' ? data.message : {};
        const callId = typeof message.toolCallId === 'string' ? message.toolCallId : (typeof data.callId === 'string' ? data.callId : '');
        let text = contentText(message.content);
        if (text.length > MAX_TOOL_RESULT) text = text.slice(text.length - MAX_TOOL_RESULT);
        const error = data.error && typeof data.error === 'object'
          ? String(data.error.message || data.error.code || 'tool error')
          : (typeof data.error === 'string' ? data.error : '');
        push({ type: 'tool-result', sessionId, callId, text, error });
      } else if (event.type === 'turn/end') {
        const kind = data.reason && typeof data.reason === 'object' ? data.reason.kind : data.reason;
        push({ type: 'turn-end', sessionId, reason: typeof kind === 'string' && kind ? kind : 'completed' });
      }
      if (typeof event.type === 'string' && event.type.startsWith('plugin:timeline/')) {
        const sid = sessionId;
        setImmediate(() => {
          try {
            const view = timelinePayload(session);
            if (view) push({ type: 'timeline', sessionId: sid, view });
          } catch { }
        });
      }
    } catch {
      // Session events are best effort; never break the host's dispatch.
    }
  };

  const approvalListener = async (request, next) => {
    let delegated;
    const delegate = () => (delegated ??= Promise.resolve().then(() => next()));
    try {
      if (disposed) return delegate();
      // No toolbox listening lately: the desktop prompt answers as before.
      const clientAge = Date.now() - lastPoll;
      if (!lastPoll || clientAge < 0 || clientAge > CLIENT_FRESH_MS) { dbgLog('approval delegated: client stale age=' + clientAge); return delegate(); }
      if (config.notifyApprovals === false) { dbgLog('approval delegated: notifyApprovals=false'); return delegate(); }
      if (!notifyEnabled) { dbgLog('approval delegated: notifications off'); return delegate(); }

      const id = randomUUID();
      const sessionId = sessionIdOf(request?.agent) ?? null;
      const toolName = typeof request?.toolName === 'string' ? request.toolName : '';
      const command = typeof request?.command === 'string' ? request.command : '';
      // Without a complete operation and a session, let the host own the prompt.
      if (typeof sessionId !== 'string' || !sessionId.trim() || !toolName.trim() ||
          !command.trim() || command.length > 32768) return delegate();
      const reason = textOf(request);
      const signal = request?.signal;
      dbgLog('approval claimed id=' + id + ' tool=' + toolName + ' clientAge=' + clientAge);

      const outcome = await new Promise((resolve) => {
        let settled = false;
        const finish = (value) => {
          if (settled) return;
          settled = true;
          clearTimeout(timer);
          try { signal?.removeEventListener?.('abort', onAbort); } catch { }
          pending.delete(id);
          if (value === undefined) {
            dbgLog('approval handed back -> delegated id=' + id);
            push({ type: 'approval-ended', approvalId: id, outcome: 'delegated' });
            delegate().then(resolve, () => resolve('rejected'));
          } else {
            dbgLog('approval finished id=' + id + ' outcome=' + value);
            push({ type: 'approval-ended', approvalId: id, outcome: value });
            resolve(value);
          }
        };
        const onAbort = () => finish('cancelled');
        const expiresAt = Date.now() + leaseMs;
        const timer = setTimeout(() => finish(undefined), leaseMs);
        if (signal) {
          if (signal.aborted) { finish('cancelled'); return; }
          signal.addEventListener('abort', onAbort, { once: true });
        }
        pending.set(id, { finish, expiresAt });
        push({
          type: 'approval',
          approvalId: id,
          sessionId,
          toolName,
          command,
          reason,
          expiresAt,
        });
      });
      return outcome;
    } catch {
      return delegate();
    }
  };

  // ---- loopback HTTP API --------------------------------------------------
  const settingsInstance = randomUUID();

  const server = http.createServer(async (req, res) => {
    try {
      const url = new URL(req.url || '/', 'http://127.0.0.1');
      if (url.pathname === '/health') {
        return sendJson(res, 200, { ok: true, name, version: VERSION, pid: process.pid, settingsProtocol: 1, notifications: notifyEnabled });
      }
      if (req.headers['x-toolbox-token'] !== token) {
        return sendJson(res, 401, { ok: false, error: 'unauthorized' });
      }

      if (url.pathname === '/composer' && req.method === 'POST') {
        const body = await readJson(req, res, 18 * MAX_BODY_BYTES);
        if (!body) return;
        const abort = new AbortController();
        res.once('close', () => { if (!res.writableEnded) abort.abort(); });
        try {
          const reply = await composerRequest(ctx, body, push, abort.signal);
          return sendJson(res, 200, { ok: true, ...reply });
        } catch (error) {
          return sendJson(res, 400, { ok: false, error: String(error?.message || error).slice(0, 512) });
        }
      }

      if (url.pathname === '/settings' && req.method === 'POST') {
        try {
          const body = await readJson(req, res);
          if (!body) return;
          if (body.action !== 'list' && body.instance !== settingsInstance)
            return sendJson(res, 409, { ok: false, error: 'host-changed' });
          const [status, response] = await settingsRequest(ctx, body);
          return sendJson(res, status, { ...response, instance: settingsInstance });
        } catch {
          return sendJson(res, 400, { ok: false, error: 'settings-rejected' });
        }
      }

      if (url.pathname === '/events' && req.method === 'GET') {
        const since = Number(url.searchParams.get('since') || 0) || 0;
        const list = events.filter((event) => event.id > since);
        sendJson(res, 200, { ok: true, version: VERSION, lastId: nextId - 1, events: list });
        lastPoll = Date.now();
        return;
      }

      if (url.pathname === '/timeline' && req.method === 'GET') {
        const sid = url.searchParams.get('sessionId') || '';
        if (!sid) return sendJson(res, 400, { ok: false, error: 'sessionId required' });
        let session = knownSessions.get(sid);
        if (!session) {
          try {
            const sessions = typeof ctx.get === 'function' ? ctx.get('sessions') : ctx.sessions;
            session = sessions && typeof sessions.get === 'function' ? sessions.get(sid) : undefined;
          } catch { }
        }
        if (!session) return sendJson(res, 200, { ok: true, view: null });
        return sendJson(res, 200, { ok: true, view: timelinePayload(session) });
      }

      if (url.pathname === '/config' && req.method === 'POST') {
        const body = await readJson(req, res);
        if (!body) return;
        if (typeof body.notifications !== 'boolean')
          return sendJson(res, 400, { ok: false, error: 'notifications must be boolean' });
        notifyEnabled = body.notifications;
        if (!notifyEnabled) {
          for (const entry of pending.values()) entry.finish(undefined);
        }
        push({ type: 'config', notifications: notifyEnabled });
        return sendJson(res, 200, { ok: true, notifications: notifyEnabled });
      }

      if (url.pathname === '/send' && req.method === 'POST') {
        const body = await readJson(req, res);
        if (!body) return;
        const sessionId = typeof body.sessionId === 'string' ? body.sessionId : '';
        const text = typeof body.text === 'string' ? body.text.trim() : '';
        const mode = body.mode === 'steer' ? 'steer' : 'queue';
        if (!sessionId || !text) {
          return sendJson(res, 400, { ok: false, error: 'sessionId and text are required' });
        }
        try {
          await ctx.sessionController.prompt({
            content: [{ type: 'text', text }],
            requestId: `toolbox-${randomUUID()}`,
            sessionId,
            mode,
          }, new AbortController().signal);
          push({ type: 'user-sent', sessionId, text, mode });
          return sendJson(res, 200, { ok: true });
        } catch (error) {
          return sendJson(res, 500, { ok: false, error: String(error?.message || error) });
        }
      }

      if (url.pathname === '/approval' && req.method === 'POST') {
        const body = await readJson(req, res);
        if (!body) return;
        const entry = pending.get(body.id);
        // A delayed timer (e.g. after resume) must not extend the displayed deadline.
        if (!entry || Date.now() >= entry.expiresAt) {
          entry?.finish(undefined);
          return sendJson(res, 404, { ok: false, error: 'not-pending' });
        }
        const outcome = ['allowed-once', 'rejected', 'cancelled'].includes(body.outcome) ? body.outcome : null;
        if (!outcome) return sendJson(res, 400, { ok: false, error: 'invalid outcome' });
        entry.finish(outcome);
        return sendJson(res, 200, { ok: true, outcome });
      }

      return sendJson(res, 404, { ok: false, error: 'not-found' });
    } catch (error) {
      return sendJson(res, 500, { ok: false, error: String(error?.message || error) });
    }
  });

  server.on('clientError', (_error, socket) => { try { socket.destroy(); } catch { } });

  // ---- wiring -------------------------------------------------------------

  let detachStream = () => { };
  let detachApproval = () => { };
  let detachSession = () => { };
  try {
    detachStream = ctx.on('agent/assistant-stream', streamListener, { global: true });
    // `global` + `prepend`: host scope and first in the waterfall, like the WeChat
    // channel. Without prepend the desktop answerer would already be waiting.
    detachApproval = ctx.on('approval/request', approvalListener, { global: true, prepend: true });
  } catch (error) {
    // Registration failure leaves the server off; the toolbox shows "未连接".
    push({ type: 'bridge-error', error: String(error?.message || error) });
  }
  try {
    // `global: true`: turn/end and tool events from every conversation in DSH, not only the active one.
    detachSession = ctx.on('session/event', sessionListener, { global: true });
  } catch (error) {
    push({ type: 'bridge-error', error: `session/event: ${String(error?.message || error)}` });
  }

  let disposedOnce = false;
  const cleanup = () => {
    if (disposedOnce) return;
    disposedOnce = true;
    disposed = true;
    try { detachStream(); } catch { }
    try { detachApproval(); } catch { }
    try { detachSession(); } catch { }
    for (const [, entry] of pending) {
      try { entry.finish(undefined); } catch { }
    }
    pending.clear();
    try { server.close(); } catch { }
    try {
      if (existsSync(stateFile)) {
        const current = JSON.parse(readFileSync(stateFile, 'utf8'));
        if (current?.token === token) rmSync(stateFile, { force: true });
      }
    } catch { }
  };

  server.listen(0, '127.0.0.1', () => {
    try {
      const address = server.address();
      mkdirSync(stateDir, { recursive: true });
      writeFileSync(stateFile, JSON.stringify({
        name,
        version: VERSION,
        settingsProtocol: 1,
        port: address.port,
        token,
        pid: process.pid,
        startedAt: Date.now(),
      }, null, 2), 'utf8');
    } catch (error) {
      try { console.error('[dsh-toolbox-bridge] cannot write bridge.json:', error); } catch { }
    }
  });

  if (typeof ctx.effect === 'function') {
    try { ctx.effect(() => cleanup); } catch { }
  }
  try {
    if (typeof ctx.on === 'function') ctx.on('dispose', cleanup);
  } catch { }
}
