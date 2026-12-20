## v1.4.0-beta1 — 悬浮窗任务树与插件检查更新

### 中文

**悬浮窗：任务树与进度条**
- 顶部新增进度条，下面显示当前任务树（来自 DSH 时间线插件），按任务权重计算进度
- 进度条和任务树可分别开关（悬浮窗设置里两个复选框）
- 任务树可折叠：折叠后只显示正在做的那一步（最深的进行中任务）
- 桥接插件新增 `GET /timeline?sessionId=`，并在收到 `plugin:timeline/*` 会话事件时推送最新任务树快照

**插件控制：检查更新**
- 新增「检查更新」（选中插件）和「一键检查更新」（全部可从 npm 更新的插件）
- 检查后「更新」列显示「可更新 <版本>」/「已是最新」/「可更新 <版本>（更新后不匹配）」
- 新增「一键更新」：只更新「可更新且与当前 DSH 匹配」的插件，不匹配的跳过并提示
- 是否匹配按 npm 包声明的 `engines.dsh` 范围判断

**修复**
- 桥接 README 首行带版本号，插件列表显示名成了「1.3.2」→ 改为「DSH 工具箱桥接」
- 悬浮窗打开后一直显示「连接中…」→ 构造时补一次状态刷新

**说明**
- 版本 `1.4.0-beta1`；桥接插件有改动（timeline 投影），需更新 store 并重启 DSH

### English

**HUD: task tree and progress bar**
- Progress bar at the top and the task tree right below it (from the DSH Timeline plugin), weighted progress
- Progress bar and task tree can be switched on/off independently in the HUD settings
- The tree collapses to the active step (deepest active task)
- Bridge: `GET /timeline?sessionId=` plus a `timeline` event pushed on `plugin:timeline/*`

**Plugin control: update checks**
- "Check update" (selected plugin) and "Check all updates"
- The Update column shows "update <version>", "up to date" or "update <version> (incompatible after update)"
- "Update all" only updates plugins that are both updatable and compatible with the current DSH; incompatible ones are skipped
- Compatibility is judged from the npm package's `engines.dsh` range

**Fixes**
- Bridge README heading made the plugin list show "1.3.2" as the name; now "DSH 工具箱桥接"
- HUD stuck on "连接中…" right after opening; it now refreshes the status once in its constructor

**Notes**
- `1.4.0-beta1`; the bridge changed (timeline), update the store and restart DSH

### 运行要求 / Requirements

- Windows 10（1809+）/ 11，DSH 0.3.0-rc.4（0.3.0 系列）
- 任务树需要 DSH 时间线插件（`@deepseek-ai/dsh-timeline`）已启用；未启用时悬浮窗不显示进度条和任务树

### 许可 / License

MIT。包含 CommunityToolkit.WinUI.Notifications（MIT）。
