# DSH 工具箱桥接

DSH 工具箱（DSH Toolbox）的宿主侧桥接插件。它和工具箱版本号保持一致。

- `lib/index.js`：Cordis 宿主插件，开一个只绑定 `127.0.0.1` 的 HTTP 服务
- 令牌写到 `%LOCALAPPDATA%\dsh-toolbox\bridge.json`（port / token / version / pid）
- 监听 `agent/assistant-stream`（文本增量、`end` 帧）和 `approval/request`
- `POST /send` 调用 `sessionController.prompt` 把一行文字送进指定会话
- `approval/request` 仅在工具箱最近 15 秒内轮询、通知已启用且有会话 ID、工具名和完整命令时接管；接管后有 12 秒租约，
  到期无人处理时通过 `next()` 交回 DSH。宿主撤回请求时返回取消。选择“查看并确认”后需核对工作区、会话和完整命令，确认后只允许本次操作。
- 版本号与工具箱一致：`1.5.2`；在线设置支持协议 1。

## 安装

推荐直接运行 1.5.2 单文件工具箱，点击顶部桥接状态，选择「离线安装」或「更新到内置版本」。保存会话并重启 DSH。单独的 TGZ 可用于手动安装；普通独立插件目录不会被工具箱自动覆盖。源码安装请先退出 DSH。


```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1
```

脚本会把插件复制到 `~/.dsh/profiles/desktop/node_modules/dsh-toolbox-bridge`，
在 `package.json` 里登记依赖和 `dsh.profile.bundles`，并先备份 package.json。
**然后重启 DSH**。卸载用 `uninstall.ps1`。

## 本地测试

不启动 DSH，用桩 ctx 跑：

```powershell
node test\harness.mjs
```

覆盖：令牌鉴权、发送、流式事件、授权事件、允许/拒绝、重复应答、
12 秒租约交回 `next()`、abort 取消、dispose 清理 bridge.json。
