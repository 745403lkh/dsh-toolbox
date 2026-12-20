## v1.3.3-beta4 — 任务树/输入框快捷键，打开与切换会话不再卡

### 中文

**新增快捷键**
- 「折叠 / 展开任务树」默认 `Ctrl+Alt+K`（等同点「任务树 ▾」，折叠后只显示正在做的那一步）
- 「聚焦悬浮窗输入框」默认 `Ctrl+Alt+I`：显示并激活悬浮窗，光标放进输入框，直接打字 + Enter 发送，不用鼠标
- 两个都能在悬浮窗设置里改键

**性能：打开悬浮窗 / 切换会话不再卡**
- 打开悬浮窗：`LoadSessions()` 改后台执行；只读前 20 个会话的标题（之前一次读 318 个）
- 切换会话对话框 `WorkspaceSessionPicker` 的工作区和会话加载放后台，加载时显示「正在加载会话…」
- 最近消息读取也放后台；过期结果丢弃
- 标题读取加缓存（按文件大小 + 修改时间）

**说明**
- 版本 `1.3.3-beta4`；桥接插件仅同步版本号

### English

**New hotkeys**
- Fold / unfold the task tree, default `Ctrl+Alt+K` (same as the 任务树 ▾ button)
- Focus the HUD input, default `Ctrl+Alt+I`: shows and activates the HUD and puts the caret in the input box — type and press Enter without the mouse
- Both are editable in the HUD settings

**Performance: no more freeze when opening the HUD / switching sessions**
- `LoadSessions()` now runs on a background thread and reads titles for only the 20 shown sessions (was all 318)
- The workspace/session picker loads workspaces and sessions in the background, showing "正在加载会话…"
- Recent-message reading is backgrounded; stale results are dropped
- Titles are cached by file length + mtime

**Notes**
- `1.3.3-beta4`; bridge only gets the version bump

### 运行要求 / Requirements

- Windows 10（1809+）/ 11，DSH 0.3.0-rc.4（0.3.0 系列）

### 许可 / License

MIT。包含 CommunityToolkit.WinUI.Notifications（MIT）。
