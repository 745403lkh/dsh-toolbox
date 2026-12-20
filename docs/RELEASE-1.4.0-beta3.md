## v1.4.0-beta3 — HUD 设置入口、实时预览与逐部件颜色、插件页布局

### 中文

**悬浮窗设置入口**
- 悬浮窗标题栏新增「设置」按钮，点击打开主窗口的「悬浮窗 HUD」设置页
- 没有主窗口（`--hud` 单独启动）时会新开一个 `--hud-settings` 实例直接进设置页

**悬浮窗颜色：实时预览 + 逐部件自定义**
- 设置页顶部新增实时预览框（标题、状态、会话名、进度条/任务树、正文、输入框、提示）
- 颜色拆成逐部件（11 项）：标题文字 / 状态文字 / 会话名 / 底部提示 / 按钮文字 / 输入框背景 / 输入框文字 / 输入框边框 / 进度条 / 任务树文字 / 窗口边框；每项可选预设色、输入 `#RRGGBB`，点「自动」恢复默认推导色
- 原有正文文字颜色、背景色、透明度、文字深浅保留

**插件页布局**
- 「启用选中 / 禁用选中 / 详情 / 打开目录」移到底部「对选中的插件：」操作条
- 顶部工具栏只留搜索、刷新和更新相关按钮

**说明**
- 版本 `1.4.0-beta3`；桥接插件仅同步版本号

### English

**HUD settings entry**
- New 设置 button in the HUD header opens the main window's 悬浮窗 HUD settings page
- When there is no main window (standalone `--hud`), a `--hud-settings` instance is started directly on that page

**HUD colours: live preview + per-part customisation**
- New live preview at the top of the settings page (title, status, session name, progress bar/task tree, body text, input, hint)
- Colours split into 11 parts: title / status / session / hint / button / input background / input text / input border / progress bar / task tree text / window border; pick a preset or enter `#RRGGBB`, or press 自动 to return to the derived default
- The old body text colour, background colour, opacity and text depth remain

**Plugin page layout**
- 启用选中 / 禁用选中 / 详情 / 打开目录 moved to a bottom "对选中的插件：" bar
- The top toolbar keeps search, refresh and the update actions only

**Notes**
- `1.4.0-beta3`; bridge only gets the version bump

### 运行要求 / Requirements

- Windows 10（1809+）/ 11，DSH 0.3.0-rc.4（0.3.0 系列）

### 许可 / License

MIT。包含 CommunityToolkit.WinUI.Notifications（MIT）。
