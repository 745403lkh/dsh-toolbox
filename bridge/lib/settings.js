// Only expose explicitly supported scalar fields, never whole settings documents.
const fields = new Map([
  ['agent-default-model', { provider: 'text', model: 'text', reasoningEffort: 'text' }],
  ['llm-deepseek', { baseURL: 'url', thinking: 'enabled|disabled', reasoningEffort: 'off|low|high|max',
    maxTokens: 'number', streamIdleTimeoutMs: 'number', filesApiTimeoutMs: 'number' }],
  ['permission', { defaultPreset: 'read-only|workspace-write|danger-full-access' }],
]);

function safeUrl(value) {
  try {
    const u = new URL(value);
    return !u.username && !u.password && !u.search && !u.hash &&
      (u.protocol === 'https:' || (u.protocol === 'http:' && ['localhost','127.0.0.1','[::1]'].includes(u.hostname)));
  } catch { return false; }
}

function valid(type, value) {
  if (type === 'number') return Number.isSafeInteger(value) && value > 0 && value <= 2147483647;
  if (type === 'boolean') return typeof value === 'boolean';
  if (typeof value !== 'string' || !value || value.length > 512 || /[\r\n\0]/.test(value)) return false;
  if (type === 'url') return safeUrl(value);
  return type === 'text' || type.split('|').includes(value);
}

export async function settingsRequest(ctx, body) {
  const settings = ctx.get?.('settings');
  if (typeof settings?.describe !== 'function' || typeof settings.mutate !== 'function')
    return [501, { ok: false, error: 'settings-unavailable' }];
  const forms = settings.describe({ redactSecrets: true });
  const list = [];
  const add = (form, path, type, state = '') => {
    const read = root => path.reduce((x, key) => x && Object.hasOwn(x, key) ? x[key] : undefined, root);
    const current = read(form.value);
    if (current !== undefined && current !== null && current !== '' && !valid(type, current)) return;
    const inherited = read(form.base);
    list.push({ ns: form.ns, path, type, state, revision: form.revision, current: current ?? null,
      inherited: valid(type, inherited) ? inherited : null, overridden: read(form.user) !== undefined });
  };
  const mcp = ctx.get?.('mcpManager');
  for (const form of forms) {
    const allowed = fields.get(form.ns);
    if (allowed) for (const [key, type] of Object.entries(allowed)) add(form, [key], type);
    if (form.ns !== 'mcp-manager') continue;
    const servers = mcp?.list?.() ?? [];
    for (const name of Object.keys(form.value?.servers ?? {})) {
      if (['__proto__','prototype','constructor'].includes(name)) continue;
      const state = servers.find(s => s.name === name)?.status?.state ?? 'unknown';
      for (const [key, type] of [['enabled','boolean'],['startupTimeoutMs','number'],['toolCallTimeoutMs','number']])
        add(form, ['servers', name, key], type, state);
    }
  }
  if (body.action === 'list') return [200, { ok: true, protocol: 1, fields: list }];
  const row = list.find(item => item.ns === body.ns && JSON.stringify(item.path) === JSON.stringify(body.path));
  if (!row || !Number.isInteger(body.revision) || row.revision !== body.revision)
    return [409, { ok: false, error: 'settings-changed' }];
  if (row.ns === 'mcp-manager' && ['probe','restart'].includes(body.action)) {
    const name = row.path[1];
    if (typeof mcp?.[body.action] !== 'function') return [501, { ok: false, error: 'mcp-unavailable' }];
    const result = await mcp[body.action](name);
    return [200, { ok: true, connected: body.action === 'probe' ? result?.ok === true : undefined }];
  }
  if (body.action !== 'reset' && (body.action !== 'set' || !valid(row.type, body.value)))
    return [400, { ok: false, error: 'invalid-value' }];
  const op = body.action === 'reset' ? { op: 'unset', path: row.path } : { op: 'set', path: row.path, value: body.value };
  await settings.mutate(row.ns, [op], row.revision);
  return [200, { ok: true }];
}
