## v1.4.0-beta3 — 会话编辑 UI 改版 + 工作区卡片编辑 + 完整复制工作区

### 中文

**会话编辑 UI**
- 删掉顶部说明卡片
- 左右两栏等宽等高、固定高度列表（带滚动条），不再分「源工作区 / 目标工作区」
- 两边都是工作区下拉 + 会话列表；哪边选中了，就对该侧选中的会话操作（「复制到另一侧」「移动到另一侧」「删除选中」）
- 左右互斥选择：选中一边会自动清掉另一边的选择
- 保留页签、两个工作区、已选会话状态

**工作区编辑 UI**
- 改成卡片式：工作区显示成大卡片（名称 / 会话数 / 路径）
- 点卡片 = 设源；把一个卡片拖到另一个上 = 设源 + 目标；右键菜单：设为源/目标、复制工作区、删除
- 底部按钮：合并（源→目标）、复制会话（源→目标）、删除源工作区、复制工作区…
- 新增「复制工作区…」：把原目录整个复制到新目录（默认 `<原目录> 副本`，可改），新建 `environment` 指向新目录 + 新工作区记录（新 id、新标题），全部会话按新 id 复制且 `cwd` 改为新目录；失败会清理半截目录/记录

**说明**
- 版本 `1.4.0-beta3`；桥接插件仅同步版本号

### English

**Session editor UI**
- Removed the top info card
- Two equal-height panes with fixed-height scrolling lists; no more source / target wording
- Each side is a workspace dropdown + session list; select on a side and act on it (Copy to other side / Move to other side / Delete selected)
- Selection is exclusive: selecting on one side clears the other side

**Workspace editor UI**
- Workspaces are now cards (name / session count / path)
- Click a card = set source; drag a card onto another = set source + target; right-click menu: set source/target, copy workspace, delete
- Bottom buttons: Merge (source→target), Copy sessions (source→target), Delete source workspace, Copy workspace…
- Copy workspace… fully copies the source directory to a new folder (default `<source> 副本`), creates a new environment + workspace record pointing there, and copies all sessions with new ids and cwd = new folder; failures clean up

**Notes**
- `1.4.0-beta3`; bridge only gets the version bump

### 运行要求 / Requirements

- Windows 10（1809+）/ 11，DSH 0.4.0-alpha.1（0.4.0 系列）

### 许可 / License

MIT。包含 CommunityToolkit.WinUI.Notifications（MIT）。
