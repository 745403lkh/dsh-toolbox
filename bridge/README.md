# DSH 工具箱桥接

DSH 工具箱（DSH Toolbox）的宿主侧桥接插件。它和工具箱版本号保持一致。

- `lib/index.js`：Cordis 宿主插件，开一个只绑定 `127.0.0.1` 的 HTTP 服务
- 令牌写到 `%LOCALAPPDATA%\dsh-toolbox\bridge.json`（port / token / version / pid）
- 工具箱先通过无令牌的 `GET /health` 核对名称、版本和 PID。回环请求禁用代理和重定向。请勿分享含令牌的 `bridge.json`。
- 监听 `agent/assistant-stream` 的文本增量，以 `session/event` 中的 `turn/end` 判断一轮结束。
- `POST /send` 调用 `sessionController.prompt` 把文字送进指定会话
- `POST /composer` 提供会话权限、模型与思考强度、上下文用量、命令、技能和附件。文件以字节上传，由 DSH 签发当前会话的附件凭据。
- `approval/request` 仅在工具箱最近 15 秒内通过鉴权轮询 `GET /events`、通知已启用且有会话 ID、工具名和完整命令时接管；接管后有 12 秒租约，
  租约到期或关闭通知时通过 `next()` 交回 DSH。迟到或重复的答复返回 HTTP 404。宿主撤回请求时返回取消。选择“查看并确认”后需核对工作区、会话和完整命令，确认后只允许本次操作。
- POST 请求体须为 JSON 对象，格式错误返回 HTTP 400，普通接口超过 1 MiB、`/composer` 超过 18 MiB 返回 HTTP 413。
- 版本号与工具箱一致：`1.5.5`；在线设置支持协议 1。

## 安装

推荐直接运行 1.5.5 单文件工具箱，点击顶部桥接状态，选择「离线安装」或「更新到内置版本」。保存会话并重启 DSH。单独的 TGZ 可用于手动安装；普通独立插件目录不会被工具箱自动覆盖。源码安装请先退出 DSH。


```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1
```

脚本先备份 profile 的 `package.json`，将插件复制到 `%LOCALAPPDATA%\dsh-toolbox\bridge`，在 profile 的 `node_modules` 中创建目录联接，再登记依赖和 `dsh.profile.bundles`。
**然后重启 DSH**。卸载用 `uninstall.ps1`。

## 本地测试

不启动 DSH，用桩 ctx 跑：

```powershell
node test\harness.mjs
```

覆盖：令牌鉴权、发送、流式事件、授权事件、允许/拒绝、重复应答、
超时与关闭通知交回 `next()`、abort 取消、请求体校验及 dispose 清理。测试将租约缩短到 1.5 秒。
