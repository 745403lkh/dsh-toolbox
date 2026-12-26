## v1.4.0 — 会话编辑、工作区编辑与 DSH 0.4.0 适配/Session editor, workspace editor, and DSH 0.4.0 support

### 中文

- 新增「会话编辑」，左侧栏和首页「工具」都有入口；顶部两个页签：「会话编辑」｜「工作区编辑」。
- 会话编辑：左右两栏等宽等高（固定高度、带滚动条），各自选工作区；会话可多选 / 全选，左右互斥选择；「复制到另一侧」「移动到另一侧」「删除选中」批量执行。复制会生成新 session id，并改写会话头 id / cwd 及所有指向旧会话 id 的引用（修复 DSH 的 SessionFormatError）；移动保留原 id 只改 cwd；删除移入备份目录可从那里找回。
- 工作区编辑：卡片式（名称 / 会话数 / 路径）；点卡片选源，拖到另一个卡片上设源+目标，右键菜单；支持合并、复制会话到目标、删除工作区。
- 「复制工作区…」完整复制：把原目录整个复制到新目录（默认 `<原目录> 副本`，可改），新建 environment + workspace 记录指向新路径，所有会话按新 id 复制且 cwd 改为新目录。
- DSH 0.4.0 适配：验证版本 0.4.0-alpha.1；workspace.json v3 路径从 tables.environments 读取（旧 path 回退兼容）；会话日志仍为 v4。选择会话时的工作区下拉现在显示「工作区名 · 目录」。

下载 `dsh-toolbox-1.4.0.exe`。使用 HUD 时请同步更新桥接插件，配套包为 `dsh-toolbox-bridge-1.4.0.tgz`。本次仅发布到 GitHub。修复会话或恢复备份前请退出 DSH。

### English

- New Session Editor, reachable from the sidebar and the home 工具 grid; two tabs: 会话编辑 | 工作区编辑.
- Session editor: two equal-height panes with fixed-height scrolling lists, each with its own workspace; multi-select / select-all, exclusive selection across panes; batch Copy to other side, Move to other side, Delete selected. Copy creates a new session id and rewrites the header id / cwd and every reference to the old session id (fixes DSH's SessionFormatError); Move keeps the id and only changes cwd; Delete moves the session folder to the backup folder.
- Workspace editor: cards (name / session count / path); click a card to pick the source, drag it onto another to pick source + target, right-click menu; merge, copy sessions to target, delete workspace.
- Copy workspace…: fully copies the source directory to a new folder (default `<source> 副本`, editable), creates a new environment + workspace pointing there, and copies all sessions with new ids and cwd = new folder.
- DSH 0.4.0 support: verified on 0.4.0-alpha.1; workspace.json v3 paths come from tables.environments (old path fallback); session logs stay at v4. The workspace dropdown now shows 工作区名 · 目录.

Use the matching 1.4.0 bridge archive for HUD features. Close DSH before restoring backups or repairing sessions.

## SHA-256
- dsh-toolbox-1.4.0.exe  3258BC733F45D2A0F9581BC1F232AAD6E5976E354AEA1658FA802F774394705E
- dsh-toolbox-bridge-1.4.0.tgz  B4D89C17DD3129F34927470D6F2C93084F0358B366CE05505FA8A0CC7C46F603
