## v1.5.2 — 内置桥接、全新界面与工作区管理 / Bundled bridge, refreshed UI, and workspace management

### 中文

- **单文件内置桥接**：工具箱与桥接插件统一为 1.5.2。点击顶部桥接状态，执行离线安装、更新、损坏修复或卸载；修改前备份 profile 配置，失败时尝试回滚，不覆盖普通独立插件目录。HUD、授权通知及在线设置仍需要 DSH 内部运行桥接插件。
- **界面全面优化**：五套主题（蓝鲸娘、蔚蓝档案、方块像素、原版、深色）、跟随系统、缩放、紧凑导航、Ctrl+K 快捷搜索、主题化窗口和状态图标。可在外观设置中关闭动效。
- **会话和工作区管理**：会话预览、搜索、筛选、导出，按住 Ctrl 拖动复制、直接拖动移动；支持工作区重新关联和迁移、回收站、操作历史及受限撤销。跨盘迁移先校验再保留归档；修改前请退出 DSH。
- **设置与修复**：在线设置协议 1，支持允许列表中的模型、权限预设和既有 MCP 服务；支持离线网络设置、启动配置校验、插件批量管理、二分排查、诊断卡片和日志过滤。
- **备份与悬浮窗**：按日查看备份、恢复前预览变更、工具箱运行且 DSH 已退出时执行定时配置快照；HUD 增加活动会话、输入历史、快捷回复和完成通知静默选项。

下载 `dsh-toolbox-1.5.2.exe`，无需额外安装运行时。点击顶部桥接状态安装/更新内置插件，保存会话后重启 DSH；独立包 `dsh-toolbox-bridge-1.5.2.tgz` 仍提供。程序未签名，运行前请核对 SHA-256。恢复备份、修改工作区或修复会话前请退出 DSH 并备份。仅在 GitHub 发布。

### English

- **Bundled bridge:** both components use version 1.5.2. Open the top bridge status menu to install, update, repair or uninstall offline. Profile configuration is backed up, failed changes attempt rollback, and independent plugin directories are preserved. The bridge must still run inside DSH for the HUD, approval notifications and live settings.
- **Refreshed UI:** five themes (Whale, Blue Archive, Minecraft, Classic and Dark), system theme following, scaling, compact navigation, Ctrl+K command search, themed windows and status icons; motion can be disabled.
- **Sessions and workspaces:** preview, search, filter and export sessions, drag to move or Ctrl-drag to copy; relink and migrate workspaces, recycle bin, action history and limited undo. Cross-volume migration validates files and retains an archive. Close DSH before making changes.
- **Settings and recovery:** live settings protocol 1 for allowlisted models, permission presets and existing MCP services; offline network and startup settings, bulk plugin management, bisect troubleshooting, diagnostic cards and filtered logs.
- **Backups and HUD:** daily backup history, restore previews and scheduled configuration snapshots when the toolbox is running and DSH is closed; HUD active sessions, input history, quick replies and quiet completion alerts.

Download `dsh-toolbox-1.5.2.exe` (self-contained, Windows x64); use the top status menu to install/update the bundled bridge, save sessions and restart DSH. The standalone `dsh-toolbox-bridge-1.5.2.tgz` is also available. The executable is unsigned; verify SHA-256 before running it. Close DSH and back up before restoring or repairing data. Published on GitHub only.

### 验证 / Verification

- Windows x64 Release 构建、桥接离线安装/损坏修复/卸载、版本一致性、Node 桥接协议模拟测试和 CLI 测试均通过。 / Windows x64 Release build, offline bridge install/repair/uninstall, version consistency, mock Node bridge protocol and CLI tests passed.
- 本次全量回归因 DSH 仍在运行而被写入保护机制阻止；未强制关闭真实 DSH，也未完成真实宿主联调。 / The full regression was blocked by the write guard while DSH was running; no active DSH was closed and live-host integration was not verified.

## SHA-256

- dsh-toolbox-1.5.2.exe  71312ED8C208AF3FAFB3BE51FF28426F26B6FBF61AEDCCC154BBBA0C9523E6A4
- dsh-toolbox-bridge-1.5.2.tgz  4886A9614FA7AE2D7F6B3AFF5C659876DA06767C77D8705846FCA23F822AFB8C
