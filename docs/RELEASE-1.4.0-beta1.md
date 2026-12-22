## v1.4.0-beta1 — 会话编辑：复制 / 移动 / 删除会话，复制整个工作区

### 中文

**新工具：会话编辑**
- 左侧栏新增「会话编辑」：选源工作区 / 会话，再下拉选目标工作区，可「复制会话」「移动会话」「删除会话」
- 「复制整个工作区」：把源工作区的全部会话复制到目标工作区（每个会话新 id，原会话保留）
- 复制 / 移动会改写会话头部：复制生成新 session id 并改写 id 与 cwd；移动保留 id、只改 cwd；同时更新 workspace.json 的 sessionIds
- 删除：会话目录移入 `%LOCALAPPDATA%\dsh-toolbox\session-edits\…`（可找回），并从 sessionIds / archivedSessionIds / pinnedSessionIds 移除
- 每次操作前自动备份 workspace.json；DSH 运行中走现有的 AllowWrite 检查

**工作区名字显示**
- 选择会话时的「工作区」下拉显示「工作区名 · 目录」，不再只有目录（读 workspace.json 的 title）

**说明**
- 版本 `1.4.0-beta1`；桥接插件仅同步版本号

### English

**New tool: Session Editor**
- New 会话编辑 page in the sidebar: pick a source workspace / session, pick a target workspace from the dropdown, then Copy session / Move session / Delete session
- Copy whole workspace: copies every session of the source workspace into the target workspace (new id for each; the originals stay)
- Copy / move rewrite the session header: a copy gets a new session id and a new cwd; a move keeps the id and only changes cwd; workspace.json sessionIds are updated too
- Delete: the session folder is moved to `%LOCALAPPDATA%\dsh-toolbox\session-edits\…` (recoverable) and removed from sessionIds / archivedSessionIds / pinnedSessionIds
- workspace.json is backed up before every change; uses the existing AllowWrite check while DSH is running

**Workspace names**
- The workspace dropdown in the session picker now shows 工作区名 · 目录 instead of just the directory (reads title from workspace.json)

**Notes**
- `1.4.0-beta1`; bridge only gets the version bump

### 运行要求 / Requirements

- Windows 10（1809+）/ 11，DSH 0.3.0-rc.4（0.3.0 系列）

### 许可 / License

MIT。包含 CommunityToolkit.WinUI.Notifications（MIT）。
