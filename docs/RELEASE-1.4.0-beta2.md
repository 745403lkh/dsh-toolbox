## v1.4.0-beta2 — 修复会话复制；会话/工作区编辑改版；DSH 0.4.0 适配

### 中文

**修复**
- 会话复制后 DSH 报 `SessionFormatError: current-generation delivery marker names the wrong Session`：复制时把 delivery-accepted 的 sessionId 以及其它引用旧会话 id 的字段一并改成新 id；写后校验，不通过则删掉副本并回滚
- 已修复此前复制损坏的两个副本（7f218dbb…、8d9bc73e…）的 delivery 标记
- 操作后不再重置：保留当前页签、源 / 目标工作区和已选会话

**会话编辑改版**
- 顶部 dock 页签：「会话编辑」｜「工作区编辑」
- 会话编辑：MT 管理器式左右双栏（左源右目标）；会话列表可多选 / 全选，批量复制、移动、删除
- 工作区编辑：合并到目标工作区、复制工作区、删除工作区
- 去掉会话区原来的「复制整个工作区」按钮
- 首页「工具」补上「会话编辑」卡片

**DSH 0.4.0 适配**
- 验证版本更新为 0.4.0-alpha.1（0.4.0 系列）
- workspace.json v3：工作区路径从 `tables.environments[defaultEnvironmentId].resources` 读取（旧的 path 回退兼容）

**说明**
- 版本 `1.4.0-beta2`；桥接插件仅同步版本号

### English

**Fixes**
- After copying, DSH failed with `SessionFormatError: current-generation delivery marker names the wrong Session`: a copy now rewrites the delivery-accepted sessionId and every other reference to the old session id, then validates; failure rolls back
- Repaired the two copies damaged earlier (7f218dbb…, 8d9bc73e…)
- No more reset after an edit: active tab, source / target workspace and selected sessions are kept

**Session editor redesign**
- Top dock tabs: 会话编辑 | 工作区编辑
- Session editor: MT Manager style dual panes; multi-select / select-all sessions; batch copy, move, delete
- Workspace editor: merge, copy workspace, delete workspace
- Removed the session-area "copy whole workspace" button
- Session Editor card added to the home 工具 grid

**DSH 0.4.0 support**
- Verified version updated to 0.4.0-alpha.1 (0.4.0 series)
- workspace.json v3: paths read from `tables.environments[defaultEnvironmentId].resources` (fallback to old path)

**Notes**
- `1.4.0-beta2`; bridge only gets the version bump

### 运行要求 / Requirements

- Windows 10（1809+）/ 11，DSH 0.4.0-alpha.1（0.4.0 系列）

### 许可 / License

MIT。包含 CommunityToolkit.WinUI.Notifications（MIT）。
