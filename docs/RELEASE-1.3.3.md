## v1.3.3 — 任务树、插件更新与备份管理/Task tree, plugin updates, and backup management

### 中文

- 悬浮窗顶部新增进度条和任务树（来自 DSH 时间线插件）：按任务权重计算进度、父子缩进，带状态与优先级；进度条与任务树可分别开关，任务树可折叠为只显示正在做的那一步。
- 新增快捷键「折叠 / 展开任务树」（Ctrl+Alt+K）和「聚焦悬浮窗输入框」（Ctrl+Alt+I，直接打字 + Enter 发送）；标题栏新增「设置」按钮。
- 悬浮窗设置新增实时颜色预览，并按 11 个部件单独设置颜色（预设 / #RRGGBB / 自动）；打开悬浮窗与切换会话不再卡顿（会话标题后台加载、只读前 20 个并缓存）。
- 插件控制新增「检查更新」「一键检查更新」「一键更新」：「更新」列显示可更新 / 已是最新 / 可更新（更新后不匹配）；一键更新只更新与当前 DSH 匹配的插件；更新改用 pnpm，兼容判断与 DSH 规则一致；插件页新增进度条，启用/禁用/详情/打开目录移到底部。
- 旧的 package.json 备份和全量备份都支持删除；创建旧备份时记录来源原因并显示；修复删除只读备份文件报 Access denied。
- 修复插件列表名称显示成版本号、悬浮窗一直显示「连接中…」。

下载 `dsh-toolbox-1.3.3.exe`。使用 HUD 时请同步更新桥接插件，配套包为 `dsh-toolbox-bridge-1.3.3.tgz`。本次仅发布到 GitHub。修复会话或恢复备份前请退出 DSH。

### English

- HUD: progress bar and task tree (from the DSH Timeline plugin) at the top — weighted progress, indentation, status and priority; the progress bar and tree can be switched on/off separately, and the tree folds to the active step.
- New hotkeys: fold / unfold the task tree (Ctrl+Alt+K) and focus the HUD input (Ctrl+Alt+I, type and press Enter); a 设置 button was added to the HUD header.
- HUD settings: live colour preview and 11 individually colourable parts (preset / #RRGGBB / auto); opening the HUD and switching sessions no longer freeze (session titles load in the background, top 20 only, cached).
- Plugin control: Check update / Check all updates / Update all; the Update column shows update available / up to date / incompatible after update; Update all only updates plugins compatible with this DSH; updates use pnpm and the DSH compatibility rule; new progress bar; enable/disable/details/open folder moved to a bottom bar.
- Legacy package.json backups and full backups can be deleted; legacy backups record and show why they were made; fixed Access denied on deleting read-only backup files.
- Fixed the plugin list name showing a version number and the HUD stuck on "连接中…".

Use the matching 1.3.3 bridge archive for HUD features. Close DSH before restoring backups or repairing sessions.

## SHA-256
- dsh-toolbox-1.3.3.exe  C8484567CE92A8C0D92D165966E659016931412FB2DB6CECC81A71A865C27844
- dsh-toolbox-bridge-1.3.3.tgz  F89D6E2354FB197FA2FC7D2EE8D4346F5B56D0D9106B388B1F3754205EC1E2B0
