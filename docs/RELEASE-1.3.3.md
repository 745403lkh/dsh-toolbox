## v1.3.3 — 悬浮窗任务树、插件更新检查与备份管理

### 中文

**悬浮窗：任务树、进度条与外观**
- 顶部进度条 + 当前任务树（来自 DSH 时间线插件）：按权重计算进度、父子缩进，带状态与优先级
- 进度条 / 任务树可分别开关；任务树可折叠为只显示正在做的那一步
- 新快捷键：折叠 / 展开任务树（默认 Ctrl+Alt+K）、聚焦悬浮窗输入框（默认 Ctrl+Alt+I，直接打字 + Enter 发送）
- 悬浮窗标题栏新增「设置」按钮，点击打开悬浮窗设置页
- 颜色：实时预览框 + 11 个部件分别设置（预设 / #RRGGBB / 自动）
- 打开悬浮窗、切换会话不再卡顿（会话标题后台加载、只读前 20 个并缓存）

**插件控制**
- 新增「检查更新」「一键检查更新」「一键更新」；「更新」列显示可更新 / 已是最新 / 可更新（更新后不匹配）
- 兼容判断与 DSH 自己的规则一致（engines.dsh，否则 @deepseek-ai/dsh* 的 peerDependencies，含预发布版）
- 一键更新只更新「可更新且与当前 DSH 匹配」的插件
- 更新改用 pnpm（npm 遇到 link: 本地插件会报 EUNSUPPORTEDPROTOCOL）
- 插件控制页进度条；「启用 / 禁用 / 详情 / 打开目录」移到底部操作条

**备份**
- 旧的 package.json 备份和全量备份都加了「删除」按钮
- 删除前递归清掉 ReadOnly，修复 Access denied
- 旧 package.json 备份记录并显示来源原因（更新插件前 / 启用禁用插件 / 进出安全模式 / 恢复旧备份前…）

**修复**
- 插件列表名字显示成 1.3.2 → 「DSH 工具箱桥接」
- 悬浮窗一直显示「连接中…」→ 补一次状态刷新

**说明**
- 版本 `1.3.3`；桥接插件同号

### English

**HUD: task tree, progress bar and appearance**
- Progress bar + task tree from the DSH Timeline plugin; weighted progress, indentation, status, priority
- Progress bar / task tree switches; the tree folds to the active step
- New hotkeys: fold task tree (Ctrl+Alt+K), focus HUD input (Ctrl+Alt+I, type and press Enter)
- 设置 button in the HUD header → HUD settings page
- Live colour preview + 11 individually colourable parts
- Opening the HUD and switching sessions no longer freezes (background title loading, only top 20, cached)

**Plugin control**
- Check update / Check all updates / Update all; Update column (up to date / update available / incompatible after update)
- Compatibility follows DSH's own engines.dsh / @deepseek-ai/dsh* peerDependencies rule (prereleases included)
- Update all only updates updatable, compatible plugins
- Updates use pnpm (npm failed with EUNSUPPORTEDPROTOCOL on link: local plugins)
- Plugin page progress bar; selection actions moved to a bottom bar

**Backup**
- Delete buttons for legacy package.json backups and full backups
- ReadOnly attributes cleared before delete (fixes Access denied)
- Legacy package.json backups record and show their reason (before plugin update / enable-disable plugin / safe mode / before restore …)

**Fixes**
- Plugin list name showed 1.3.2 → DSH 工具箱桥接
- HUD stuck on 连接中… → status refresh on construction

**Notes**
- Version `1.3.3`; bridge plugin same version

### 运行要求 / Requirements

- Windows 10（1809+）/ 11，DSH 0.3.0-rc.4（0.3.0 系列）

### 许可 / License

MIT。包含 CommunityToolkit.WinUI.Notifications（MIT）。
