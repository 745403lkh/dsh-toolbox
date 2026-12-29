import { randomUUID } from 'node:crypto';

const service = (ctx, key) => ctx.get?.(key) ?? ctx[key];
const fail = message => { throw new Error(message); };

async function receiver(ctx, id) {
  const found = await ctx.sessionController.resolveAgent(id);
  const agent = found?.agent;
  if (!agent || (agent.session.id ?? agent.session.header?.id) !== id) fail('session-unavailable');
  return agent;
}

// Browsing an older session must not activate an agent or write a selection.
async function snapshot(ctx, id) {
  const registry = service(ctx, 'sessionProjections');
  const session = service(ctx, 'sessions')?.get(id);
  if (session) {
    const read = registry?.snapshot ?? registry?.getProjections;
    return read?.call(registry, session, ['permissions', 'modelSelection', 'contextPressure', 'contextBreakdown'])?.values ?? {};
  }
  const query = service(ctx, 'sessionQuery');
  if (query?.observeSession) {
    const observation = await query.observeSession(id);
    try {
      if (observation.header?.id !== id) fail('session-unavailable');
      return observation.projections?.values ?? {};
    } finally {
      observation[Symbol.dispose]?.();
    }
  }
  if (!registry?.restore || !ctx.sessionController.inspect) return {};
  const { meta, events, inheritedEventCount } = await ctx.sessionController.inspect(id);
  if (meta?.id !== id) fail('session-unavailable');
  return registry.restore({}, events, 0, meta, inheritedEventCount).snapshot.values;
}

// Desktop separates model discovery and permission choices from session state.
async function modelCatalog(ctx) {
  const models = service(ctx, 'modelController');
  return models?.catalog ? models.catalog() : ctx.sessionController.modelCatalog?.();
}

async function attachments(ctx, agent, files, signal) {
  if (!Array.isArray(files) || files.length > 8) fail('invalid-attachments');
  const parts = [];
  for (const file of files) {
    if (typeof file?.name !== 'string' || !file.name || file.name.length > 255 || /[\\/\0]/.test(file.name) ||
        typeof file.data !== 'string' || !file.data || Buffer.from(file.data, 'base64').toString('base64') !== file.data)
      fail('invalid-attachment');
    const { name, data, mediaType } = file;
    if (['image/png', 'image/jpeg', 'image/webp', 'image/gif'].includes(mediaType)) {
      parts.push({ type: 'image', name, data, mediaType });
    } else {
      const uploads = service(ctx, 'fileUploads');
      if (!uploads?.upload) fail('file-upload-unavailable');
      const { receiptId } = await uploads.upload(agent, { name, data }, signal);
      if (!receiptId) fail('file-upload-failed');
      parts.push({ type: 'file', receiptId });
    }
  }
  return parts;
}

async function skills(ctx, sessionId, signal) {
  try { return (await service(ctx, 'sessionSkillCatalog')?.list({ sessionId }, signal))?.skills ?? []; }
  catch { return []; }
}

export async function composerRequest(ctx, body, push, signal) {
  const { sessionId, action } = body;
  if (action === 'ungrouped') {
    // Use the desktop's visible summaries. Some stores have no local v4 file.
    const registry = service(ctx, 'workspaceRegistry');
    if (!registry?.list || !ctx.sessionController.list) fail('session-list-unavailable');
    const { items } = await ctx.sessionController.list({}, signal);
    const owned = new Set();
    for (const workspace of await registry.list()) {
      if (!Array.isArray(workspace.sessionIds)) fail('workspace-membership-unavailable');
      for (const id of workspace.sessionIds) owned.add(id);
    }
    const sessions = [];
    for (const item of items) {
      if (!item.sessionId || item.origin === 'subagent' || owned.has(item.sessionId)) continue;
      const title = item.projections?.values?.title;
      sessions.push({ id: item.sessionId, title: typeof title === 'string' ? title : '', cwd: item.cwd });
    }
    return { sessions };
  }
  if (typeof sessionId !== 'string' || !sessionId.trim() || sessionId.length > 512) fail('invalid-session');
  const controller = ctx.sessionController;
  if (action === 'state') {
    const values = await snapshot(ctx, sessionId);
    const catalog = await modelCatalog(ctx);
    let permissions = values.permissions;
    if (!permissions?.options?.length) {
      const presets = await service(ctx, 'permissionPresets')?.catalog?.();
      if (presets?.options?.length) permissions = { currentValue: permissions?.currentValue, options: presets.options };
    }
    const current = values.modelSelection?.next ?? catalog?.default;
    const pressure = values.contextPressure;
    return { permissions, current, groups: catalog?.groups ?? [], breakdown: values.contextBreakdown,
      used: pressure?.projectedTokens ?? pressure?.pressureTokens, capacity: pressure?.contextWindow };
  }
  if (action === 'model') {
    const { provider, model, reasoningEffort } = body;
    const catalog = await modelCatalog(ctx);
    const route = catalog?.groups?.find(g => g.id === provider)?.models.find(m => m.id === model);
    if (!route || (reasoningEffort != null && !route.reasoning?.efforts.some(e => e.id === reasoningEffort)))
      fail('model-unavailable');
    signal.throwIfAborted();
    return controller.selectModel({ sessionId, provider, model, ...(reasoningEffort == null ? {} : { reasoningEffort }) });
  }
  if (!['commands', 'submit'].includes(action)) fail('unknown-action');
  const commands = service(ctx, 'commands');
  if (action === 'commands') {
    const list = commands?.list(await receiver(ctx, sessionId)) ?? [];
    const available = (await skills(ctx, sessionId, signal)).filter(s => !list.some(c => c.name === s.name));
    return { commands: [...list, ...available].map(({ name, description, input }) =>
      ({ name, description, hint: input?.hint })) };
  }
  const text = typeof body.text === 'string' ? body.text.trim() : '';
  const files = body.files ?? [];
  if ((!text && !files.length) || text.length > 262144) fail('invalid-message');
  const agent = await receiver(ctx, sessionId);
  let command = /^\/[\w-]+(?:\s|$)/.test(text);
  if (command) {
    const name = text.slice(1).split(/\s/, 1)[0];
    const descriptor = commands?.list(agent).find(c => c.name === name);
    if (!descriptor) {
      if (!(await skills(ctx, sessionId, signal)).some(s => s.name === name)) fail('unknown-command');
      command = false;
    }
    if (command && files.length && !descriptor.input?.attachments) fail('command-disallows-attachments');
    if (name === 'permission' && text.slice(11).trim() && body.confirmPermission !== true) fail('permission-confirmation-required');
  }
  const parts = await attachments(ctx, agent, files, signal);
  signal.throwIfAborted();
  if (command) {
    const execution = await commands.execute(agent, text, parts, signal);
    if (execution?.result?.kind !== 'success') fail(execution?.result?.text || 'command-failed');
    return { result: execution.result.text ?? '' };
  }
  const mode = body.mode === 'steer' ? 'steer' : 'queue';
  const content = text ? [{ type: 'text', text }, ...parts] : parts;
  await controller.prompt({ sessionId, mode, content, requestId: 'toolbox-' + randomUUID() }, signal);
  push({ type: 'user-sent', sessionId, text, mode });
  return {};
}
