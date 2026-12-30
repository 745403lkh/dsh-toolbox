# DSH 工具箱桥接

DSH 工具箱（DSH Toolbox）的宿主与客户端桥接插件。它和工具箱版本号保持一致。

<a id="session-link"></a>
## 在 DSH 工具箱中查看

在 DSH 会话行或会话标题打开菜单，选择「在 DSH 工具箱中查看」。需要运行带此功能的工具箱并连接对应桥接，托盘状态也可以。旧的 1.5.5 桥接没有客户端文件，需要更新插件并重新加载 DSH。只想查找本地记录时，直接在工具箱按 Ctrl+K 切换到会话即可。

- 对照 [0.4.0-rc.1 的菜单接口](https://github.com/deepseek-ai/deepseek-harness/blob/dsh-v0.4.0-rc.1/packages/client/ui-context-menu/README.zh.md) 和[打开应用目录](https://github.com/deepseek-ai/deepseek-harness/blob/dsh-v0.4.0-rc.1/packages/host/open-in-app/README.zh.md)，客户端在 session 和 sessionHeader 注册独立操作，保留原生目录菜单。没有该服务的宿主不能提供此入口。
- 客户端只向同源 WebServer 提交捕获的 sessionId。POST /dsh-toolbox/open-session 要求已认证的 owner、JSON、最多 2048 字节。仅在过去 5 秒有工具箱通过带 x-toolbox-session-link: 1 的鉴权事件轮询时返回 202。此响应仅代表请求入队。没有主动启动外部程序，也不传递文件路径或桥接令牌给浏览器。
- 工具箱丢弃连接首批、过期、重复的跳转。仅在当前配置的本地索引中有唯一归属和日志时定位。出现草稿、编辑进行中、模态对话框等情况请先处理，再重新发起。不会自动发送消息或修改记录。

## 桥接协议

### DSH 0.4.1-alpha.1

新版 [审批接口](https://github.com/deepseek-ai/deepseek-harness/blob/dsh-v0.4.1-alpha.1/packages/interaction/user-approval/src/types.ts) 不保证携带完整命令。[自动审查](https://github.com/deepseek-ai/deepseek-harness/blob/dsh-v0.4.1-alpha.1/docs/upgrade-guide/v0.4.1-alpha.1/auto-review-response-review/guide.zh.md) 失败时，一个 callId 可能代表整组调用。这些请求交回 DSH 原生界面。HUD 不从工具流或提示文字推断命令。已安装旧桥接时，请退出 DSH 后用新版工具箱更新桥接并重启 DSH。

桥接订阅 Cordis 的 fiber.signal，卸载开始时中止发送、撤下本实例的连接文件并归还未决定的审批。旧宿主继续使用 effect 和 dispose 清理。

- `lib/index.js`：Cordis 宿主插件，开一个只绑定 `127.0.0.1` 的 HTTP 服务
- 令牌写到 `%LOCALAPPDATA%\dsh-toolbox\bridge.json`（port / token / version / pid）
- 工具箱先通过无令牌的 `GET /health` 核对名称、版本和 PID。回环请求禁用代理和重定向。请勿分享含令牌的 `bridge.json`。
- 监听 `agent/assistant-stream` 的文本增量，以 `session/event` 中的 `turn/end` 判断一轮结束。
- `POST /send` 调用 `sessionController.prompt` 把文字送进指定会话
- `POST /composer` 提供会话权限、模型与思考强度、上下文用量、命令、技能和附件。文件以字节上传，由 DSH 签发当前会话的附件凭据。
- `approval/request` 仅在工具箱最近 15 秒内通过鉴权轮询 `GET /events`、通知已启用且有会话 ID、工具名和完整命令时接管；接管后有 12 秒租约，
  租约到期或关闭通知时通过 `next()` 交回 DSH。迟到或重复的答复返回 HTTP 404。宿主撤回请求时返回取消。选择“查看并确认”后需核对工作区、会话和完整命令，确认后只允许本次操作。
- POST 请求体须为 JSON 对象，格式错误返回 HTTP 400，普通接口超过 1 MiB、`/composer` 超过 18 MiB 返回 HTTP 413。
- 版本号与工具箱一致：`1.6.0-preview.1`；在线设置支持协议 1。

## 协议与重连

`GET /health` 和 `bridge.json` 包含 `capabilities` 对象。协议 1 的 `protocol` 为 `1`，
`events`、`send`、`approval`、`timeline`、`notifications`、`composer`、`settings` 为布尔值。
工具箱以核对过名称、版本和 PID 的 `/health` 响应为准。缺少功能标记时该功能不可用，
缺少 `events` 或遇到未知协议版本时不建立连接。标记表示桥接提供对应接口，DSH 的可选服务仍可能不可用。
设置接口还要求 `settingsProtocol` 为 `1`。状态文件与健康响应的设置协议声明冲突时禁用设置。

旧桥接未声明 `capabilities` 时，工具箱沿用原有事件、发送、审批、任务树、通知与输入框接口。
设置仍须声明协议 1。旧桥接不提供输入框接口时，工具箱提示重装内置桥接。
客户端在状态文件变化或轮询失败后重新核对宿主身份。同一实例保留事件游标，新实例从零开始。
处理前验证整批事件顺序及范围，重复或乱序的新增事件不会推动游标。连接或重连后的首批事件不会显示审批；同一连接来源尚未过期的历史或已处理审批，即使以新的事件序号再出现，也不会重新授权。正常轮询收到的审批须包含完整会话、工具、命令、ID 和有效期限。
答复绑定收到请求时的实例与令牌，提交前再次检查状态与期限，每个请求最多发送一次。
网络超时后结果可能未知，请先在 DSH 核实。发送、审批、设置及输入框写入均不会自动重试。
租约由宿主控制，默认 12 秒。过期、关闭通知或宿主卸载会交回 DSH，宿主撤回时返回取消。

## 安装

推荐直接运行 1.6.0-preview.1 单文件工具箱，点击顶部桥接状态，进入桥接管理中心安装或更新。保存会话并重启 DSH。单独的 TGZ 可用于手动安装；普通独立插件目录不会被工具箱自动覆盖。源码安装请先退出 DSH。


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
