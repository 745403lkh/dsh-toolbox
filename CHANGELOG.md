# 更新日志 / Changelog

## [Preview 1 fix 1 beta 2] - 2026-12-31

- 修复“自动审查每次都要求授权”：新增 **修复工具 → 自动审查每次都要求授权**。它扫描会话日志中内容为空的 `system/message`（DSH 0.4.1 自动审查解析压缩块时对空系统消息返回 null 并抛错），给这些事件补一个空白文本块后按原格式重写日志；写前保留 `.bak-时间` 备份，写后复验事件数不变、校验帧完整。
- 版本标识为 `preview1fix1beta2`（界面显示 Preview 1 fix 1 beta 2）；桥接版本比较支持 `previewNfixMbetaK`，排序为 preview1 < preview1fix1 < preview1fix1beta2 < preview2。
- Repair tools: add "Auto review asks for approval every time". It scans session logs for empty `system/message` events (DSH 0.4.1 auto-review derives no message from them while resolving compaction blocks and throws), gives them a blank text block and rewrites the log in the original format with a `.bak-时间` backup and post-write checks.
- Version identifier `preview1fix1beta2` (UI shows Preview 1 fix 1 beta 2); bridge version comparison accepts `previewNfixMbetaK` (preview1 < preview1fix1 < preview1fix1beta2 < preview2).

## [Preview 1]

- 新增桥接管理中心、离线 HUD 预览和备份差异预览，支持 DSH 0.4.1 预发布接口。
- 更新关于、诊断、日志和备份页面。轻提示移至右下角，切换模块清除。
- 加强会话、工作区、配置与备份恢复时的冲突检查和中断恢复。

## [1.5.5] - 2026-12-28

- 悬浮窗支持单次审批、通知跳转、提示音和任务栏闪烁。悬浮窗与会话编辑共用输入框，支持附件、命令、权限、模型和思考强度选择。
- 修复长会话标题、会话移动和工作区复制问题，新增未分组检查与恢复、索引差异明细、启动配置 BOM 检测与修复。
- HUD approvals, notification navigation, sounds and taskbar flashing. Shared composer with attachments, commands, permissions and model controls.
- Fix long-session titles, session moves and workspace copies. Review ungrouped sessions, inspect mismatched counts and repair UTF-8 BOMs in the active profile.

## [1.5.4-beta6] - 2026-12-27

- 重做 HUD 设置的实时预览：按当前悬浮窗还原圆角、内边距、标题/状态/操作按钮、会话名、进度条、任务树、输入框与「发送」按钮、底部提示。
- 预览显示「我发送的内容 / 思考 / 工具调用 / 结果 / AI 输出」示例行并随逐部件颜色实时着色，同时同步隔行区分、折叠工具、详细度、进度条与任务树开关、字体和透明度。
- HUD 设置的颜色下拉预设全部补上颜色名，并用对应底色色块显示，选中更直观。
- 版本号改为 1.5.4-beta6（三位版本保持 1.5.4）。
- Rework the live preview in HUD settings to match the current HUD: rounded corners, padding, title/status/action buttons, session label, progress bar, task tree, input with the 发送 button and the hint line.
- The preview shows sample rows for my messages, thinking, tool calls, results and AI output, coloured by the per-part overrides and reflecting zebra stripes, collapsed tools, detail level, progress/tree switches, font size and opacity.
- Name every preset colour in the HUD settings and show each as a coloured chip over its own colour.
- Version 1.5.4-beta6 (the three-part version stays 1.5.4).
- [发布说明 / Release notes](docs/RELEASE-1.5.4-beta6.md)

## [1.5.4-beta5] - 2026-12-27

- 悬浮窗对话按「我发送的内容 / 思考 / 工具调用 / AI 输出」四类分别配色，可在 HUD 设置里逐项自定义或恢复自动；工具结果沿用工具调用色。
- 对话列表新增「隔行区分」开关（默认开），隔行显示淡底色。
- HUD 设置新增「折叠工具参数和结果」开关，并与右键菜单同步持久化。
- 删除悬浮窗的右键切换点击穿透（与右键调整冲突）；仍可通过「穿透」按钮、快捷键和托盘切换。
- 「引导」按钮、底部提示、发送标签和失败提示统一改为「发送」。
- 版本号改为 1.5.4-beta5（三位版本保持 1.5.4）。
- Colour HUD conversation rows by kind — my messages, thinking, tool calls and AI output — with per-part overrides in HUD settings; tool results follow the tool colour.
- Add an alternating-row shading toggle (on by default).
- Add a "collapse tool arguments and results" switch in HUD settings, kept in sync with the context menu.
- Remove right-click click-through toggling on the HUD because it conflicted with right-click adjustment; the 穿透 button, hotkey and tray entry remain.
- Rename the 引导 button, hints, sent label and failure text to 发送.
- Version 1.5.4-beta5 (the three-part version stays 1.5.4).
- [发布说明 / Release notes](docs/RELEASE-1.5.4-beta5.md)

## [1.5.4-beta4] - 2026-12-27

- 修复会话编辑的归档状态、标题、ID 和日期筛选不立即生效；筛选改用视图刷新并同步计数。
- 悬浮窗切换会话不再列出已删除的工作区；会话编辑隐藏不在工作区索引里的孤儿会话，避免操作时提示「会话不属于源工作区」。
- 悬浮窗新增「发消息默认用插话发送」和「跟随 DSH 的当前会话」两个开关；手动选过会话后仍可继续跟随。
- 修复点击任务完成通知时把全屏或最大化的 DSH 还原成窗口。
- 版本号改为 1.5.4-beta4（三位版本保持 1.5.4）。
- Fix archive-status, title, ID and date filters in the session editor taking effect immediately; refresh the view and update the counts.
- Stop listing deleted workspaces in the HUD session picker and hide orphan sessions that are not in the workspace index, avoiding the "session does not belong to the source workspace" error.
- Add two HUD options: send with steer (插话) by default, and follow DSH's active session even after a manual pick.
- Keep a maximized or fullscreen DSH window from being restored to a window when a task-completion notification is clicked.
- Version 1.5.4-beta4 (the three-part version stays 1.5.4).
- [发布说明 / Release notes](docs/RELEASE-1.5.4-beta4.md)

## [1.5.4] - 2026-12-27

- 会话编辑新增全部 / 未归档 / 已归档筛选，支持与标题、ID 和日期组合并标记已归档会话；筛选现在立即生效。
- 修复已删除工作区在悬浮窗切换会话里残留、孤儿会话在会话编辑里显示并报「会话不属于源工作区」的问题。
- 工作区编辑避免进入后重排和拖动闪烁；卡片悬停、焦点和拖放目标使用主题高亮，桥接状态改用清晰的矢量下拉图标。
- 悬浮窗支持 Enter 排队、Ctrl+Enter 或「发送」按钮向当前任务插话发送；可设置默认插话发送、跟随 DSH 当前会话、隔行区分和折叠工具参数与结果。
- 悬浮窗对话按「我发送的内容 / 思考 / 工具调用 / AI 输出」分类配色，可在 HUD 设置逐项自定义；移除与右键调整冲突的右键切换穿透。
- 修复点击任务完成通知时把全屏或最大化的 DSH 还原成窗口。
- HUD 设置实时预览按新悬浮窗重做，颜色预设全部带名称和对应色块。
- 插件详情支持 Markdown 排版和复制 README 摘要，横向和纵向滚动条改为细滑块。
- 常用工具改用横向卡片，支持拖动排序、跨区增删、加减按钮和恢复默认；精简主页卡片、模块页标题和重复文字。
- Filter sessions by archive status alongside title, ID and dates, with archived badges; filters now apply immediately.
- Stop listing deleted workspaces in the HUD session picker and hide orphan sessions that are not in the workspace index.
- Keep workspace cards steady when opening or dragging; use theme-aware hover, focus and drop-target highlights and a clear vector bridge chevron.
- HUD: press Enter to queue or Ctrl+Enter (or the 发送 button) to steer the running task; options to steer by default, follow DSH's active session, alternate row shading and collapse tool arguments and results.
- Colour HUD conversation rows by kind — my messages, thinking, tool calls and AI output — with per-part overrides; remove right-click click-through that conflicted with right-click adjustment.
- Clicking a task-completion notification no longer restores a maximized or fullscreen DSH window to windowed mode.
- Rework the HUD settings live preview for the new HUD and show every colour preset with a name and coloured chip.
- Render Markdown in plugin details, copy the original README excerpt and use slimmer scrollbars.
- Use horizontal tool cards with drag handles and inline add and remove controls, preview workspace and session drops, access settings from the home HUD card or HUD header, and expand quick access in place with reordering, cross-group moves, +/− and reset.
- [发布说明 / Release notes](docs/RELEASE-1.5.4.md)

## [1.5.3] - 2026-12-27

- 修复桥接授权交接、过期授权、关闭通知、异常请求及本地连接身份校验；加固配置原子写入、备份恢复、会话迁移、回收站和多实例并发保护。
- Harden bridge approval handoff, expiry, notification cancellation, malformed requests and peer identity; improve atomic writes, backup recovery, session migration, recycle bin and concurrency.
- 工具箱与内置桥接统一为 1.5.3。Windows 全量 Review、Storage 及真实 DSH 桥接联调通过；个别实机交互及独立 Loopback 测试尚未完成。
- Toolbox and bundled bridge are aligned at 1.5.3. Windows Review/Storage and live DSH bridge integration passed; selected live interaction tests and standalone Loopback remain outstanding.
- [发布说明 / Release notes](docs/RELEASE-1.5.3.md)

## [1.5.2] - 2026-12-26

- 单文件 EXE 内置同版本 1.5.2 桥接插件。点击顶部桥接状态可离线安装、更新、修复或卸载。
- The single-file EXE bundles the matching 1.5.2 bridge. Open the bridge status menu to install, update, repair or uninstall it offline.

- [发布说明 / Release notes](docs/RELEASE-1.5.2.md)
- 此正式版包含自 1.4.0 以来的 1.4.1、1.5.0、1.5.1 开发功能。 / Includes the intermediate 1.4.1, 1.5.0 and 1.5.1 development changes since 1.4.0.

## 1.5.1 · 开发记录 / Development history

- 主窗口隐藏系统标题，保留系统拖动和缩放操作。顶部可置顶、最小化、最大化或隐藏到托盘。
- 一键诊断使用状态图标与可点击的分类筛选。快速搜索、滚动条、菜单、提示与选择控件跟随主题。
- 设置 → 外观与布局 → 界面动效，可关闭页面过渡和按钮反馈。系统关闭动画时也会停用。
- The main window now uses a themed caption with a pin button. Filter diagnosis by severity, and adjust motion in Appearance. Bridge 1.4.1 remains compatible.

## 1.5.0 · 开发记录 / Development history

- [界面精修与入口说明 / UI guide](docs/UI-1.5.0.md)
- 新增折叠导航、主题预览、插件详情侧栏、会话阅读模式、备份分区、诊断卡片、日志着色和 Web 进程管理。沿用 1.4.1 桥接协议。
- Compact navigation, theme previews, plugin inspector, session reader, backup tabs, diagnostic cards, log highlighting and local Web controls. Uses bridge 1.4.1.

## 1.4.1 · 开发记录 / Development history

- 工作区迁移与回收站、启动配置及在线设置、诊断修复和定时备份。新增深色主题、缩放、快捷搜索及悬浮窗交互优化。
- Workspace migration and recovery, offline and live settings, diagnostics, scheduled snapshots, dark mode, scaling, quick search and HUD improvements.
- [使用范围与验收 / Scope and verification](docs/RELEASE-1.4.1.md)

## [1.4.0] - 2026-12-26

### 中文

**新工具：会话编辑**
- 左侧栏和首页「工具」都有「会话编辑」入口；顶部两个页签：「会话编辑」｜「工作区编辑」
- 会话编辑：左右两栏等宽等高（固定高度、带滚动条），各自选工作区；会话可多选 / 全选，左右互斥选择；「复制到另一侧」「移动到另一侧」「删除选中」批量执行
- 复制：生成新 session id，改写会话头 `id` / `cwd` 以及 delivery-accepted 的 `sessionId` 等所有指向旧会话 id 的引用（修 DSH 的 SessionFormatError），写后校验，失败删副本回滚
- 移动：保留原 id，只改 `cwd` 并更新两边的 sessionIds
- 删除：会话目录移入 `%LOCALAPPDATA%\dsh-toolbox\session-edits\…`（可找回），并从 sessionIds / archivedSessionIds / pinnedSessionIds 移除
- 工作区编辑：卡片式（名称 / 会话数 / 路径）；点卡片选源，拖到另一个上设源+目标，右键菜单；支持合并（源→目标）、复制会话（源→目标）、删除源工作区
- 「复制工作区…」完整复制：把原目录整个复制到新目录（默认 `<原目录> 副本`，可改），新建 environment + workspace 记录指向新路径，所有会话按新 id 复制且 cwd 改为新目录
- 每次修改前自动备份 workspace.json；DSH 运行中走 AllowWrite；操作后保留页签 / 工作区 / 选择
- 选择会话时的「工作区」下拉显示「工作区名 · 目录」

**DSH 0.4.0 适配**
- 验证版本 0.4.0-alpha.1（0.4.0 系列）
- workspace.json v3：路径从 `tables.environments[defaultEnvironmentId].resources` 读取（旧 `path` 回退兼容）；会话日志仍为 v4

### English

**New tool: Session Editor**
- New 会话编辑 entry in the sidebar and the home 工具 grid; top tabs 会话编辑 | 工作区编辑
- Session editor: two equal-height panes with fixed-height scrolling lists, each with its own workspace; multi-select / select-all, exclusive selection across panes; batch Copy to other side, Move to other side, Delete selected
- Copy creates a new session id and rewrites the header `id` / `cwd` plus every reference to the old id (delivery-accepted `sessionId` etc.) — fixes DSH's SessionFormatError; validated after writing, rolled back on failure
- Move keeps the id, changes `cwd` and updates both sessionIds lists
- Delete moves the session folder to `%LOCALAPPDATA%\dsh-toolbox\session-edits\…` (recoverable) and removes it from sessionIds / archivedSessionIds / pinnedSessionIds
- Workspace editor: cards (name / session count / path); click a card to pick the source, drag it onto another to pick source + target, right-click menu; Merge (source→target), Copy sessions (source→target), Delete source workspace
- Copy workspace…: fully copies the source directory to a new folder (default `<source> 副本`, editable), creates a new environment + workspace pointing there, and copies all sessions with new ids and cwd = new folder
- workspace.json is backed up before every change; AllowWrite is respected while DSH runs; tab / workspaces / selection are kept after an operation
- The workspace dropdown in the session picker shows 工作区名 · 目录

**DSH 0.4.0 support**
- Verified version 0.4.0-alpha.1 (0.4.0 series)
- workspace.json v3: paths are read from `tables.environments[defaultEnvironmentId].resources` (fallback to the old `path`); session logs stay at v4

## [1.3.3] - 2026-12-21

### 中文

**悬浮窗：任务树、进度条与外观**
- 顶部新增进度条，下面显示当前任务树（来自 DSH 时间线插件）：按任务权重计算进度、按父子关系缩进，带状态与优先级
- 进度条和任务树可在悬浮窗设置里分别开关；任务树可折叠为只显示正在做的那一步
- 新增快捷键：折叠 / 展开任务树（默认 `Ctrl+Alt+K`）、聚焦悬浮窗输入框（默认 `Ctrl+Alt+I`，直接打字 + Enter 发送）
- 悬浮窗标题栏新增「设置」按钮，点击打开悬浮窗设置页
- 颜色：新增实时预览框，并拆成 11 个部件单独设置（标题文字 / 状态文字 / 会话名 / 底部提示 / 按钮文字 / 输入框背景 / 输入框文字 / 输入框边框 / 进度条 / 任务树文字 / 窗口边框）；可选预设、输入 `#RRGGBB`，点「自动」恢复默认
- 打开悬浮窗、切换会话不再卡顿：会话标题后台加载、只读前 20 个的标题并缓存，切换对话框后台加载，最近消息读取也放后台

**插件控制**
- 新增「检查更新」（选中插件）、「一键检查更新」、「一键更新」
- 「更新」列显示可更新 / 已是最新 / 可更新（更新后不匹配）
- 兼容判断与 DSH 自己的规则一致：有 `engines.dsh` 只看它，否则 `@deepseek-ai/dsh*` 的 peerDependencies 都要匹配当前 DSH（含预发布版比较）
- 一键更新只更新「可更新且与当前 DSH 匹配」的插件；不匹配的跳过并提示
- 更新改用 DSH 插件管理器同款 pnpm（之前用 npm 遇到 profile 里的 `link:` 本地插件会报 EUNSUPPORTEDPROTOCOL，全部失败）
- 插件控制页加进度条；「启用选中 / 禁用选中 / 详情 / 打开目录」移到底部操作条

**备份**
- 旧的 package.json 备份和全量备份都加了「删除」按钮（先确认；全量备份删整个目录）
- 删除前递归清掉 ReadOnly 属性，修复删除全量备份报 Access denied
- 创建旧 package.json 备份时记录来源原因（更新插件前 / 启用禁用插件 / 进出安全模式 / 恢复旧备份前…），列表显示「来源：<原因>」；更早的备份没有记录，显示未记录

**修复**
- 桥接 README 首行带版本号导致插件列表显示名成了「1.3.2」→ 改为「DSH 工具箱桥接」
- 悬浮窗打开后一直显示「连接中…」→ 构造时补一次状态刷新

**说明**
- 工具箱与桥接插件版本 `1.3.3`

### English

**HUD: task tree, progress bar and appearance**
- Progress bar at the top and the task tree below it (from the DSH Timeline plugin): weighted progress, parent/child indentation, status and priority
- Progress bar and task tree can be switched on/off separately; the tree folds to the active step
- New hotkeys: fold/unfold the task tree (`Ctrl+Alt+K`) and focus the HUD input (`Ctrl+Alt+I`, type and press Enter)
- New 设置 button in the HUD header opens the HUD settings page
- Colours: live preview plus 11 individually colourable parts (title / status / session name / hint / button text / input background / input text / input border / progress bar / task tree text / window border), presets or `#RRGGBB`, 自动 resets to the derived default
- Opening the HUD and switching sessions no longer freezes: session titles load in the background (only the 20 shown, cached), the session picker loads in the background, recent messages are read in the background

**Plugin control**
- New "Check update" (selected), "Check all updates" and "Update all"
- The Update column shows up to date / update available / update available (incompatible after update)
- Compatibility follows DSH's own rule: `engines.dsh` decides alone, otherwise every `@deepseek-ai/dsh*` peerDependency must match the runtime (prereleases included)
- Update all only updates plugins that are updatable and compatible with this DSH; incompatible ones are skipped
- Updates now use the pnpm DSH's plugin manager uses (npm failed with EUNSUPPORTEDPROTOCOL on the profile's `link:` local plugins)
- Progress bar on the plugin page; 启用选中 / 禁用选中 / 详情 / 打开目录 moved to a bottom bar

**Backup**
- Delete buttons for legacy package.json backups and full backups (confirm first; a full backup removes its whole folder)
- ReadOnly attributes are cleared recursively before deleting — fixes Access denied when deleting a full backup
- Legacy package.json backups record why they were made (before plugin update / enable-disable plugin / enter-leave safe mode / before restore …) and show 来源：<reason>; older backups show "not recorded"

**Fixes**
- Bridge README heading made the plugin list show "1.3.2" as the name → now "DSH 工具箱桥接"
- The HUD stuck on "连接中…" after opening → status is refreshed once in its constructor

**Notes**
- Toolbox and bridge plugin version `1.3.3`

## [1.3.2] - 2026-12-19

## 中文

- 设置中可切换蔚蓝档案、原版、方块像素和蓝鲸娘四套主题，选择保存在本机。Windows x64 仍为自包含单文件。
- 加强备份完整性检查与恢复回滚，修复自定义备份中独立工作区索引的恢复问题。
- 改进会话修复、配置写入和桥接授权检查。桥接安装或卸载提交配置失败时尝试恢复原目录联接。

下载 `dsh-toolbox-1.3.2.exe`。使用 HUD 时请同步更新桥接插件，配套包为 `dsh-toolbox-bridge-1.3.2.tgz`。本次仅发布到 GitHub。修复会话或恢复备份前请退出 DSH。

## English

- Choose between Blue Archive, Classic, MC and DeepSeek Whale in Settings. The Windows x64 executable remains self-contained.
- Improved backup integrity checks and rollback, including restoration of standalone workspace indexes.
- Hardened session repair, profile writes and bridge approvals. Bridge installation and removal now attempt to restore the previous junction on profile commit failure.

Use the matching 1.3.2 bridge archive for HUD features. Close DSH before restoring backups or repairing sessions.

## [1.3.1] - 2026-12-18

### 中文

**界面**
- 左侧导航新增「悬浮窗 HUD」；总览的「悬浮窗 HUD」卡片拆成两块：左区点击直接打开悬浮窗，右区齿轮进悬浮窗设置
- 悬浮窗设置集中到该页面：内容详细度、字体颜色、背景颜色、文字深浅、透明背景、透明度、字号、点击穿透、8 个快捷键
- 左侧「设置」窗口集中：通知开关、语言（跟随系统 / 中文 / English）、关于（版本号 + 打开关于页）；左侧不再单列「语言」「关于」
- 左侧「设置」下方新增「退出」按钮

**通知（Windows 原生 Toast）**
- 任务完成和授权请求改用 Windows 原生 Toast（WinRT），左侧图标用工具箱图标
- 授权 Toast 带「允许 / 拒绝」按钮，显示会话名、工具名、原因和倒计时；点击直接回传 DSH，不再走 DSH 桌面弹窗
- 通知带上会话名：完成 `任务完成 · <会话名>`，授权 `需要授权 · <会话名>`
- 桥接连接提升为应用级：只要工具箱进程还在（窗口或托盘后台），关掉悬浮窗也照常弹通知、处理授权
- 任意对话（包括多个对话同时进行）的授权和完成都会提醒，不再只限当前显示的会话
- 通知开关为关时不弹 Toast、不接管授权

**托盘与退出**
- 右上角 × 改为最小化到托盘，后台继续接收通知；托盘菜单：打开主窗口 / 显示·隐藏悬浮窗 / 切换点击穿透 / 退出，双击托盘恢复
- 左侧「退出」按钮才是真正退出程序

**壁纸**
- 总览页任意位置（包括空白处）右键 → 选择壁纸图片… / 移除壁纸

**修复**
- 授权 Toast 文本行数超限导致不显示
- Toast 按钮点击参数按分号分隔未识别，点「允许 / 拒绝」无效

**兼容性**
- 已在 DSH 0.3.0-rc.4 上实测授权（允许 / 拒绝）与通知；「已验证版本」显示更新为 0.3.0-rc.4

**说明**
- 工具箱与桥接插件版本保持 `1.3.1`
- 授权提示为 Windows 原生 Toast，不再使用自绘确认条或自制 Toast 窗口

### English

Interface, notifications and tray changes since 1.3.0.

**Interface**
- New "悬浮窗 HUD" entry in the left navigation; the overview HUD card is split: left area opens the HUD, right gear opens HUD settings
- HUD settings (detail level, text/background colour, text depth, transparent background, opacity, font size, click-through, 8 hotkeys) live on that page
- The sidebar "设置" window now holds notifications, language (system / 中文 / English) and about (version + About page)
- New "退出" button below Settings in the sidebar

**Notifications (native Windows Toast)**
- Task completion and approval requests use native Windows Toasts (WinRT) with the toolbox icon
- Approval Toasts have 允许 / 拒绝 buttons and show the conversation name, tool name, reason and countdown; clicks go straight back to DSH instead of its desktop dialog
- Toasts include the conversation title: `任务完成 · <title>` and `需要授权 · <title>`
- The bridge connection is app-level: notifications and approvals keep working when the HUD is closed, as long as the toolbox process runs (window or tray)
- Approvals and completions from any conversation (including concurrent ones) notify, not only the one shown in the HUD
- When the notifications switch is off, no toasts are shown and approvals are not claimed

**Tray & exit**
- The × button minimizes to the tray and keeps receiving notifications; the tray menu has open main window / show-hide HUD / toggle click-through / exit; double-click restores
- The new 退出 button really exits

**Wallpaper**
- Right-click anywhere on the overview page (including empty space) → choose wallpaper / remove wallpaper

**Fixes**
- Approval toast not showing (too many text lines)
- Toast button arguments are `;`-separated; 允许 / 拒绝 clicks now work

**Compatibility**
- Verified on DSH 0.3.0-rc.4 (approvals allow/deny and notifications tested); the verified-version label now reads 0.3.0-rc.4

**Notes**
- Toolbox and bridge plugin stay at `1.3.1`
- Approvals are native Windows Toasts; the custom popup and custom toast window are gone


## [1.3.0] - 2026-12-15

### 中文

**更名**
- 原 DSH 外部工具 更名为 **DSH 工具箱 / DSH Toolbox**（标题、关于页、窗口图标等同步）

**新增：悬浮窗 HUD**
- 半透明置顶小窗：实时显示当前会话的 assistant 文本流、💭 思考过程、🔧 操作（工具名 + 参数）和 ↳ 结果
- 顶部显示当前会话，可点「切换会话」复用修复工具的 WorkspaceSessionPicker 选择
- 底部一行输入框，Enter 经桥接插件发到当前会话
- 等待授权时弹出置顶确认条：`允许 / 拒绝 / 打开 DSH`；约 12 秒无人处理自动交回 DSH 桌面弹窗
- 任务完成时弹自制 Toast 通知（圆角、应用图标、点击回到 DSH），可在设置里关掉
- 可拖四边/四角调大小、全屏/还原；位置和大小会记住；支持点击穿透
- 托盘图标 + 菜单；8 个可调整的全局快捷键（默认 `Ctrl+Alt+H` 显示/隐藏，`Ctrl+Alt+F` 全屏，`Ctrl+Alt+T` 穿透，`Ctrl+Alt+S` 切换会话，`Ctrl+Alt+=`/`-` 字号，`Ctrl+Alt+]`/`[` 透明度）

**新增：桥接插件 `dsh-toolbox-bridge`（1.3.0）**
- 可在 DSH 的「插件 → 安装」里输入 `dsh-toolbox-bridge` 安装（npm 包；也可用离线 `bridge\install.ps1` / `uninstall.ps1`）
- 只监听 `127.0.0.1` 的随机端口，用随机 token 鉴权；状态写到 `%LOCALAPPDATA%\dsh-toolbox\bridge.json`
- 接口：`/health`、`/events`、`/send`、`/approval`、`/config`；事件来自 `agent/assistant-stream`（文本 / reasoning delta）、`session/event`（`tool/call`、`tool/result`、带 reason 的 `turn/end`）和 `approval/request`
- 插件图标与中英双语说明

**新增：工具箱「设置」**
- 通知开关、悬浮窗内容详细度（简洁 / 标准 / 详细）、透明度、字号、点击穿透
- 字体颜色、背景颜色（预设带名字，也可填 `#RRGGBB`）、文字深浅、透明背景
- 悬浮窗快捷键（8 个，修饰键 + 按键）
- 悬浮窗固定文字会随背景明暗自适应（深底浅字 / 浅底深字）

**新增：桥接状态提示**
- 主窗口右上角状态胶囊：**运行中（绿）/ 未运行（红）/ 未安装（灰）**
- 未安装时下方提示：在插件安装输入 dsh-toolbox-bridge 即可安装桥接插件
- 未安装或未运行时点「悬浮窗 HUD」会提示：请安装或开启桥接插件

**改进**
- 主窗口左侧导航可滚动，窗口变矮时底部信息不再被裁掉

**说明**
- 工具箱与桥接插件版本号一致：`1.3.0`
- 授权提示为置顶确认条 + Toast，不是 Windows 系统通知按钮
- 发布 npm 前需 `npm login`，在 `bridge/` 目录执行 `npm publish`

### English

**Renamed**
- Formerly DSH External Tools, renamed to **DSH Toolbox**

**New: floating HUD**
- Translucent always-on-top window showing the current session's assistant stream, 💭 reasoning, 🔧 tool calls (name + arguments) and ↳ results
- "切换会话" reuses the repair window's WorkspaceSessionPicker; one-line input sends to the current session through the bridge
- Approval card: 允许 / 拒绝 / 打开 DSH (falls back to DSH's own dialog after ~12 s)
- Custom completion Toast (rounded, app icon, click returns to DSH), can be turned off in settings
- Drag edges/corners to resize, fullscreen/restore, remembers position/size, click-through
- Tray icon and menu; 8 adjustable global hotkeys (defaults: Ctrl+Alt+H toggle, Ctrl+Alt+F fullscreen, Ctrl+Alt+T click-through, Ctrl+Alt+S sessions, Ctrl+Alt+= / - font size, Ctrl+Alt+] / [ opacity)

**New: bridge plugin `dsh-toolbox-bridge` (1.3.0)**
- Install in DSH via Plugins → Install by entering `dsh-toolbox-bridge` (npm; offline `bridge\install.ps1` / `uninstall.ps1` also available)
- Loopback only on a random 127.0.0.1 port, random token auth; state in `%LOCALAPPDATA%\dsh-toolbox\bridge.json`
- API: `/health`, `/events`, `/send`, `/approval`, `/config`; events from `agent/assistant-stream`, `session/event` (`tool/call`, `tool/result`, `turn/end` with reason) and `approval/request`
- Plugin icon and bilingual description

**New: Toolbox "设置"**
- Notifications, HUD detail level (concise / standard / detailed), opacity, font size, click-through
- Text colour, background colour (named presets or `#RRGGBB`), text depth, transparent background
- 8 configurable HUD hotkeys
- Fixed HUD chrome auto-contrasts against the background

**New: bridge status**
- Capsule at the top-right of the main window: running (green) / not running (red) / not installed (grey)
- When missing: "在插件安装输入 dsh-toolbox-bridge 即可安装桥接插件"
- Clicking the HUD without a running bridge says "请安装或开启桥接插件"

**Improved**
- The left navigation scrolls on short windows

**Notes**
- Toolbox and bridge plugin share version `1.3.0`
- Approval prompts are a topmost card plus a Toast, not native Windows toast buttons

## [1.2.0] - 2026-12-14

对比上一正式版 1.1.0：修复工具新增「会话打不开 / 对话消失 / 顺序错乱」的检查、修复与从备份恢复；适配 DSH 0.3.0-rc.1 的目录、版本校验与诊断口径。

### 中文

**新增**
- 修复工具新增会话日志检查与修复：识别 seq 断号、重复、整体偏移，投递记录错误，引用序号越界，以及 `developer/message` 的 turn/step 非法
- 会话列表显示标题、修改时间、大小和短 ID，支持按标题、工作区或会话 ID 搜索，滚动与中文标题正常
- 修复前自动备份 `.bak-时间`，修复后按 DSH 的 V4 规则复验；失败不会覆盖原日志
- 同一页可从任意 `.bak-时间` 备份一键恢复；恢复前把当前日志另存为新的备份，恢复本身也可以撤回
- 备份新增 DSH 0.3.0 的 `settings.json`、桌面设置 `desktop\settings.json`、插件操作日志 `plugin-operations\operations.jsonl`，以及 `ai-analyze`、`dsh-ai-cut` 插件数据
- 诊断新增 DSH 版本比对、桌面设置是否存在、认证 Cookie 库大小、插件操作失败统计与最近失败时间

**改进**
- 版本校验系列改为 `0.3.0`；更新的系列显示「版本较新（未验证）」并放行，不再误报「版本不匹配」禁用重装
- Web 端 CLI 定位兼容 asar 与解包布局；注册表没有记录时，从运行中的 `DeepSeek Harness.exe` 反查安装路径
- zstd 帧改为按帧结构遍历，不再在压缩数据里搜索魔数；重写时带校验和，与 DSH 自身写法一致
- seq 重编号改为从 0 连续编号、会话头不写 seq，并同步重映射 `throughSeq`、`messageSeqs`、`headerSeq` 和压缩区间

**修复**
- 修复测试版修复工具把日志写坏（seq 整体 +2、`throughSeq` 写成总条数）导致会话从列表消失的问题

**说明**
- 修复会重写 `seq` 与投递记录，属破坏性操作；建议先退出 DSH，并保留自动备份
- 日志末尾有中断的 zstd 帧时会拒绝修复：先让 DSH 打开一次该会话完成尾部恢复
- 仍不处理磁盘损坏、凭据、插件依赖或 DSH 进程问题

### English

Compared to the previous stable 1.1.0: Repair Tools gains conversation-log inspection, repair, and restore-from-backup for "conversation won't open / disappeared / out of order", plus DSH 0.3.0-rc.1 directories, version gate, and diagnostics.

**Added**
- Conversation-log repair detects seq gaps, duplicates and offsets, delivery-marker errors, out-of-range seq references, and invalid `developer/message` turn/step
- Conversation list shows title, modified time, size and short id, with search by title, workspace or id, working scrolling and Chinese titles
- A `.bak-<time>` copy is written before repair and the result is re-validated with DSH's V4 rules; a failed repair never overwrites the log
- Restore from any `.bak-<time>` copy on the same page; the current log is saved as another backup first, so a restore can be undone
- Backups now include DSH 0.3.0 `settings.json`, desktop `settings.json`, the plugin operation journal, and `ai-analyze` / `dsh-ai-cut` plugin data
- Diagnostics report the DSH version, desktop settings presence, auth-cookie store size, and plugin-operation failures with the latest failure time

**Changed**
- The verified series is `0.3.0`; a newer series runs as "newer, unverified" instead of blocking reinstall
- The Web CLI is located in both asar and unpacked layouts; without a registry entry the install path comes from a running `DeepSeek Harness.exe`
- zstd frames are walked structurally instead of searching for magic bytes; rewritten frames carry a checksum like DSH's own writer
- Seq is renumbered densely from 0 with no seq on the header, and `throughSeq`, `messageSeqs`, `headerSeq` and compaction ranges are remapped

**Fixed**
- The test-build repair wrote invalid logs (seq shifted by two, `throughSeq` set to the event count), which made DSH reject the conversation and drop it from the list

**Notes**
- Repair rewrites `seq` and delivery markers, so it is destructive: quit DSH first and keep the automatic backup
- A torn zstd frame at the end refuses repair; let DSH open the conversation once to recover the tail
- Disk damage, credentials, plugin dependencies, and DSH process problems remain out of scope


## [1.1.0] - 2026-12-06

对比上一正式版 1.0.1：在 WPF 原生界面上加入全量备份与恢复，支持配置/标准/完整/仓鼠/自定义五档，并修复备份历史按钮裁切。

### 中文

**新增**
- 全量备份五档：配置快照、标准全量、完整全量、仓鼠模式、自定义
- 配置快照包含 profile 配置与 DSH 全局设置；标准全量再加入会话、附件、插件数据和工作区索引
- 完整全量支持 `link:` 插件源码和已登记工作区；仓鼠模式可包含 `node_modules`、浏览器 engine、runtime、缓存和日志
- 自定义模式支持逐项勾选、选择工作区和排除 glob
- 备份历史显示时间、档位、体积和文件数，支持打开目录与从清单恢复
- 恢复前自动为配置/设置生成安全副本
- 保留原有 `package.json` 备份列表与恢复入口

**改进**
- 默认备份目录改为 `%LOCALAPPDATA%\dsh-external-tools\full-backups`
- 备份前提供体积、文件数和剩余空间估算；备份/恢复后台执行并可取消
- 备份清单记录档位、来源、排除规则、文件数和警告

**修复**
- 修复备份历史行「打开」按钮左半边被固定列宽裁切

**说明**
- 不备份 `.credentials.yaml`；恢复按原始路径写回，暂不支持工作区重映射

### English

Compared to the previous stable 1.0.1: adds full backup and restore on the native WPF UI with Config, Standard, Full, Hamster, and Custom tiers, and fixes the clipped button in backup history.

**Added**
- Five backup tiers: Config snapshot, Standard, Full, Hamster, Custom
- Config snapshot includes profile configuration and DSH global settings; Standard adds sessions, attachments, plugin data, and workspace index
- Full includes `link:` plugin sources and registered workspaces; Hamster can include `node_modules`, browser engine, runtime, caches, and logs
- Custom mode supports per-block selection, workspace selection, and exclude globs
- Backup history shows time, tier, size, and file count, with open-folder and restore-from-manifest actions
- Automatic safety copy of configuration/settings before restore
- Preserves the existing `package.json` backup list and restore entry

**Changed**
- Default backup root is now `%LOCALAPPDATA%\dsh-external-tools\full-backups`
- Size, file-count, and free-space estimates before backup; backup/restore run in the background and can be cancelled
- Manifests record tier, sources, exclude rules, file counts, and warnings

**Fixed**
- The left half of the "Open" button in backup history was clipped by a fixed-width column

**Notes**
- `.credentials.yaml` is not backed up; restore writes to original paths and does not remap workspaces yet

## [1.0.1] - 2026-11-29

对比上一正式版 1.0.0：界面层改为 WPF 原生，内核和文件操作不变；模块入口补齐，并修复插件识别与窄窗口裁切。

### 中文

**新增**
- 主界面和全部模块页改为 WPF，不再用 `WindowsFormsHost` 承载模块
- 插件页使用四列 DataGrid：状态 / 插件 / 版本 / 备注；支持多选批量启停、详情与 README、打开插件目录、npm 更新、筛选
- 恢复“DSH 运行时强制写入”和 profile / DSH 状态
- 安全模式显示当前状态，进入/退出按钮与文案联动
- 备份页增加刷新、打开备份目录和保留数量提示
- Web 端增加版本状态、端口说明和运行中确认
- 诊断增加 DSH 路径、版本、验证状态和 ERROR/WARN 建议
- 日志增加复制日志和可双击查看的分析结果
- 重装增加版本保护、安装包校验、运行中确认、重新检测和打开安装目录
- 关于保留原内容，补充项目、作者、MIT、WPF/.NET 与第三方声明

**改进**
- 模块标题、描述、按钮和页面状态跟随中文 / English / 跟随系统切换
- 插件、日志、诊断工具栏改为可换行；表格列增加最小宽度、横向滚动和完整文本 tooltip
- 空状态、筛选计数和操作提示补齐

**修复**
- 修复 bundle 数组兼容问题，插件启用状态不再全部误判为禁用
- 修复插件页窄窗口下工具栏被裁、版本/备注截断
- 修复日志/诊断页工具栏按钮不可见
- 删除已失效的“本工具插件”自身启用区块

### English

Compared to the previous stable 1.0.0: the UI layer is now native WPF with the same kernel and file operations; module actions are restored, and plugin detection plus narrow-window clipping are fixed.

**Added**
- The shell and every module page are now WPF; modules are no longer hosted through `WindowsFormsHost`
- Plugin page with a four-column DataGrid (status / plugin / version / notes), multi-select batch enable/disable, details and README, open package folder, npm update and filtering
- Restored "force write while DSH runs" and profile / DSH status
- Safe mode shows its current state with matching enter/exit labels
- Backup page adds refresh, open backup folder and retention hint
- Web adds version state, port note and running confirmation
- Diagnosis adds DSH path, version, verification state and ERROR/WARN advice
- Logs add copy and double-clickable analysis findings
- Reinstall adds version guard, installer validation, running confirmation, re-check and open install folder
- About keeps the original content and adds project, author, MIT, WPF/.NET and third-party notices

**Changed**
- Module titles, descriptions, buttons and states follow Chinese / English / Follow system
- Plugin, log and diagnosis toolbars wrap; table columns get minimum widths, horizontal scrolling and full-text tooltips
- Empty states, filter counts and action hints are restored

**Fixed**
- Bundle-array compatibility: plugin enabled states are no longer all reported as disabled
- Clipped plugin toolbar and truncated version/notes at narrow widths
- Hidden log/diagnosis toolbar actions
- Removed the obsolete self-plugin enable/disable block
## [1.0.0] - 2026-11-24

首个正式版。这里只写它能做什么，不写迭代过程。

### 中文

**独立便携**
- 单个 Windows EXE，双击运行；不需要安装器、服务、后台进程，不加载 DSH / Node / Electron。
- EXE 可以单独复制、压缩、发给别人；不依赖 DSH 插件，也不注册 DSH 设置页。
- 使用 `highestAvailable` manifest：管理员账号启动会走 UAC，标准账号仍可运行。
- 需要 Windows 10 / 11 和 .NET Framework 4.x；不需要 .NET SDK、Node、pnpm 或 DSH 运行时。

**启动与定位**
- 优先读取 `DSH_NODE_EXECUTABLE`，其次读取 HKCU 卸载项和常见安装路径，定位当前 DSH。
- 读取 DSH EXE 的文件版本，按 `0.2.2` 系列校验；版本不匹配时禁用重装入口，避免把不兼容的安装包覆盖上去。
- 自动定位 profile、`package.json`、`cordis.patch.yml`、CLI `lib/bin.js` 和 Web profile；也允许手动选择 profile。

**一键诊断**
- 检查 `package.json` 是否可解析、`dsh.profile.bundles` 是否完整、依赖目录是否存在。
- 检查 `cordis.patch.yml`、bundle 版本、DSH 进程、端口占用、配置备份和最近日志。
- 输出可复制的中文 / English 诊断报告，给出 `[OK]`、`[INFO]`、`[WARN]`、`[ERROR]` 分级结果。
- 支持导出诊断 ZIP：包含配置、patch、日志、bundle 列表、进程列表和诊断报告，便于发给别人排查。

**安全模式**
- 只保留 `dsh-base` / `dsh-web-app`，把其它 bundle 临时移出启动列表，用来判断 DSH 是否被某个插件拖垮。
- 写入前自动备份 `package.json`；退出安全模式时恢复原来的 bundle 列表。
- 安全模式记录写在 profile 下，DSH 重启后仍可识别和退出。

**备份恢复**
- 每次修改配置前自动备份 `package.json`，滚动保留最近备份。
- 列表显示备份时间、文件大小；恢复前再次备份当前配置，避免“恢复一次把当前状态也弄丢”。
- 也可以直接从“备份恢复”模块打开备份目录。

**日志分析**
- 离线规则匹配 DSH 日志，识别端口占用、依赖缺失、模块解析失败、插件加载异常、进程崩溃等常见问题。
- 汇总问题级别、出现次数、相关日志文件和可执行建议。
- 纯本地分析，不上传日志、配置或任何诊断数据。

**进程处理**
- 查看当前 DSH 进程数量和 PID。
- 结束卡死或残留的 DSH 进程；也可以直接启动 DSH。
- 进程操作前提示影响范围，避免误杀其它程序。

**依赖与配置修复**
- 在 profile 目录执行 `pnpm install --prefer-offline`，修复 `node_modules` 缺失或依赖损坏。
- 备份后重置损坏的 `cordis.patch.yml` 为 `[]`，不删除任何 bundle。
- 一键打开配置目录、工具目录、日志目录和 README，方便手工排查。

**插件控制**
- 列出 profile 中的全部 bundle，显示插件名称、包名、版本、启用状态和安装来源。
- 名称优先读取 `displayName` / `title` / README，未知时回退包名；悬停可看包名和说明。
- 支持启用 / 禁用插件；受保护的核心插件不能禁用；写入前备份、写入后校验。
- 支持查看插件详情：名称、包名、版本、状态、类型、安装路径、依赖声明、作者、许可、仓库、描述和 README 摘要。
- 支持通过 npm registry 更新第三方插件，命令为 `npm install <包名>@latest --save --no-audit --no-fund --package-lock=false`；更新前备份 `package.json`，更新后提示重启 DSH。
- 本地 `link:` / `file:` 插件和官方内置 bundle 会明确提示不走 npm 更新，避免误操作。

**Web 端 DSH**
- 使用 DSH 自带 CLI 的绝对路径启动独立的 web profile，不依赖 `dsh` PATH 或 `DSH_*` 环境变量。
- 显示 profile、CLI 路径和启动 URL；Web profile 与 desktop 的插件、设置、会话隔离。
- 启动过程写到临时 `.cmd`，在可见终端里运行，方便看到 CLI 输出和端口。

**重装入口**
- 自动搜索官方安装包并显示路径；也允许手动选择安装包。
- 按当前 DSH 版本校验，版本不匹配时禁用安装入口。
- 只打开官方安装包做覆盖安装，不自动卸载、不删除 profile。

**语言与界面**
- 简体中文 / English 双语；默认跟随系统，非中文 / 英文系统回退中文。
- 切换语言原地重建界面，不重启 EXE；保留当前模块和“运行时强制写入”勾选。
- Windows 11 设置 / Office 风格：浅灰底、白色卡片、细边框、线性图标，只保留一个蓝色强调色。
- 首页 3 列 / 2 列响应式布局；1060×720 和 920×620 都检查过，不横向裁切。
- 卡片描述和提示按字号计算行距，标题按字号保留最小高度；长文本换行 + tooltip，避免截断。
- 图标为 DeepSeek 鲸鱼 + 右下角齿轮；提供 16 / 24 / 32 / 48 / 64 / 128 / 256 多尺寸 ICO。

**安全设计**
- 配置写入统一走“备份 → 写入 → 回读校验”，失败时保留备份路径。
- 受保护插件列表固定，禁止误禁用 `dsh-base` / `dsh-web-app` 等核心 bundle。
- 不注册 Agent 工具，避免模型获得“关掉任意插件”的能力。
- 日志分析离线；Web 启动只调用本机 DSH CLI；不下载安装包。

**测试**
- 自检覆盖：配置往返读取、写入 / 禁用 / 启用、安全模式进入 / 退出、patch 重置。
- 发布验证：profile 复制后执行自检，`roundTrip`、`writeTest`、`safeModeTest`、`patchTest` 全部为 `true`。
- 界面验证：首页、插件控制、关于、安全模式、备份恢复、诊断、日志、Web、重装、修复工具逐页检查；中文 / English 均验证。
- 构建验证：使用 Windows 自带 `csc.exe`，不依赖 .NET SDK、Node 或 pnpm。

### English

**Standalone**
- One Windows EXE, double-click to run; no installer, service, or background process, and no DSH / Node / Electron runtime.
- The EXE can be copied, zipped, or shared on its own; it does not depend on a DSH plugin and registers no DSH settings page.
- Uses a `highestAvailable` manifest: administrators get a UAC prompt, standard users can still run it.
- Requires Windows 10 / 11 and .NET Framework 4.x; no .NET SDK, Node, pnpm, or DSH runtime is required.

**Discovery**
- Finds the current DSH through `DSH_NODE_EXECUTABLE`, the HKCU uninstall entry, and common install paths.
- Reads the DSH EXE file version and validates the `0.2.2` series; a mismatch disables reinstall to avoid overwriting with an incompatible build.
- Resolves the profile, `package.json`, `cordis.patch.yml`, CLI `lib/bin.js`, and web profile; manual profile selection is also supported.

**One-click diagnosis**
- Checks whether `package.json` parses, whether `dsh.profile.bundles` is complete, and whether dependency folders exist.
- Checks `cordis.patch.yml`, bundle versions, DSH processes, port conflicts, config backups, and recent logs.
- Produces a copyable Chinese / English report with `[OK]`, `[INFO]`, `[WARN]`, and `[ERROR]` levels.
- Exports a diagnostic ZIP with config, patch, logs, bundle list, process list, and report for sharing.

**Safe mode**
- Keeps only `dsh-base` / `dsh-web-app` and temporarily removes other bundles to isolate a plugin-caused startup failure.
- Backs up `package.json` before writing; exiting safe mode restores the previous bundle list.
- The safe-mode record lives under the profile and survives DSH restarts.

**Backup and restore**
- Automatically backs up `package.json` before every config write and keeps recent rotations.
- Shows backup time and size; backs up the current config again before restoring, so a restore cannot lose the current state.
- Opens the backup folder directly from the Backup and restore module.

**Log analysis**
- Offline rule matching for port conflicts, missing dependencies, module resolution failures, plugin load errors, and crashes.
- Summarizes severity, count, source log file, and a practical suggestion.
- Purely local: no logs, config, or diagnostic data are uploaded.

**Process control**
- Shows the current DSH process count and PIDs.
- Kills a hung or leftover DSH process; can also start DSH.
- Explains the impact before acting to avoid killing unrelated programs.

**Dependency and config repair**
- Runs `pnpm install --prefer-offline` in the profile to repair missing `node_modules` or broken dependencies.
- Backs up and resets a broken `cordis.patch.yml` to `[]` without deleting any bundle.
- Opens the config, tool, log, and README locations for manual repair.

**Plugin control**
- Lists every bundle in the profile with display name, package id, version, enabled state, and install source.
- Resolves display names from `displayName` / `title` / README and falls back to the package id; hover shows the package id and description.
- Enables or disables plugins; protected core plugins cannot be disabled; writes are backed up and verified.
- Shows plugin details: name, package, version, status, type, install path, dependency spec, author, license, repository, description, and README excerpt.
- Updates third-party plugins through the npm registry with `npm install <package>@latest --save --no-audit --no-fund --package-lock=false`; backs up `package.json` first and asks for a DSH restart afterward.
- Explains that local `link:` / `file:` plugins and official built-in bundles do not use the npm update path.

**Web DSH**
- Starts an isolated web profile through the DSH CLI's absolute path, without relying on a `dsh` PATH entry or `DSH_*` environment variables.
- Shows the profile, CLI path, and startup URL; the web profile keeps its plugins, settings, and sessions separate from desktop.
- Writes a temporary `.cmd` and runs it in a visible terminal so CLI output and port selection remain visible.

**Reinstall entry**
- Finds the official installer and shows its path; manual selection is also supported.
- Validates the current DSH version and disables installation on a mismatch.
- Only opens the official installer for an in-place install; it never auto-uninstalls or deletes the profile.

**Language and UI**
- Simplified Chinese / English UI; follows the system language by default and falls back to Chinese for other locales.
- Rebuilds the UI in place when switching languages; keeps the current module and the force-write checkbox.
- Windows 11 Settings / Office-inspired visual: light gray surface, white cards, thin borders, line icons, and a single blue accent.
- Responsive 3-column / 2-column home layout; checked at 1060×720 and 920×620 without horizontal clipping.
- Line spacing follows font size; titles keep a minimum height; long text wraps and exposes a tooltip instead of being cut off.
- Icon: DeepSeek whale plus a lower-right gear, with 16 / 24 / 32 / 48 / 64 / 128 / 256 ICO sizes.

**Safety**
- Every config write follows backup → write → read-back verification; a failure preserves the backup path.
- Protected core plugins cannot be disabled by mistake.
- No Agent tools are registered, so a model cannot disable arbitrary plugins.
- Log analysis is offline; web startup only invokes the local DSH CLI; no installer is downloaded.

**Testing**
- Self-test covers config round-trip, write / disable / enable, safe-mode enter / exit, and patch reset.
- Release check runs against a copied profile; `roundTrip`, `writeTest`, `safeModeTest`, and `patchTest` all return `true`.
- UI pass covers home, plugin control, About, safe mode, backup restore, diagnosis, logs, web, reinstall, and repair tools in Chinese and English.
- Build pass uses the Windows-bundled `csc.exe`; no .NET SDK, Node, or pnpm is required.
