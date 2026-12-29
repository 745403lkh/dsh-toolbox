// Browser entry loaded by DSH. Use the captured menu target, never the active chat.
window.__ModuleLoader__.load({
  id: 'dsh-toolbox-bridge',
  factory() {
    return {
      inject: ['contextMenus', 'locale'],
      apply(ctx) {
        const text = (zh, en) => ctx.locale.resolveText({ zh, en });
        for (const target of ['session', 'sessionHeader']) {
          ctx.effect(() => ctx.contextMenus.register({
            id: 'dsh-toolbox.openSession', target, order: 510,
            observe: () => [ctx.locale],
            resolve({ sessionId }) {
              if (typeof sessionId !== 'string' || !sessionId.trim()) return [];
              return [{
                id: 'view-in-toolbox',
                label: text('在 DSH 工具箱中查看', 'View in DSH Toolbox'),
                failureLabel: text('请先启动新版工具箱并连接本机桥接。', 'Start the updated toolbox and connect its local bridge first.'),
                async run() {
                  const response = await fetch('dsh-toolbox/open-session', {
                    method: 'POST', headers: { 'content-type': 'application/json' },
                    redirect: 'error', body: JSON.stringify({ sessionId }),
                  });
                  if (response.status !== 202) throw new Error('toolbox-unavailable');
                },
              }];
            },
          }), 'dsh-toolbox: ' + target);
        }
      },
    };
  },
});
