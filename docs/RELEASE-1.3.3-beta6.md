## v1.3.3-beta6 — 备份来源改为「为什么产生的备份」

### 中文

**备份来源**
- 创建旧 package.json 备份时记录原因（`backups/reasons.json`）：更新插件前：<插件名> / 一键更新插件前 / 启用插件：<名> / 禁用插件：<名> / 进入安全模式前 / 退出安全模式前 / 恢复旧备份前
- 列表里每条显示「来源：<原因>」；之前创建的旧备份没有记录，显示「未记录（旧版本创建的备份）」
- 目录路径改标为「目录：」，不再当来源显示

**清理**
- 上次被占用的 `releases/1.4.0-beta4/` 已改名为 `releases/1.3.3-beta4/`

**说明**
- 版本 `1.3.3-beta6`；桥接插件仅同步版本号

### English

**Backup source**
- Legacy package.json backups now record their reason in `backups/reasons.json` (before plugin update: <name>, before update-all, enable/disable plugin: <name>, before entering/leaving safe mode, before restoring an old backup)
- Each row shows 来源：<reason>; backups from older builds show "not recorded (backup made by an older version)"
- The directory label is now 目录： and is no longer shown as the source

**Cleanup**
- The previously locked `releases/1.4.0-beta4/` is now `releases/1.3.3-beta4/`

**Notes**
- `1.3.3-beta6`; bridge only gets the version bump

### 运行要求 / Requirements

- Windows 10（1809+）/ 11，DSH 0.3.0-rc.4（0.3.0 系列）

### 许可 / License

MIT。包含 CommunityToolkit.WinUI.Notifications（MIT）。
