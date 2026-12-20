## v1.3.3-beta7 — 修复删除全量备份报 Access denied

### 中文

**修复：删除全量备份报 Access denied**
- 备份里的附件继承了源文件的 ReadOnly 属性，`Directory.Delete(…, true)` 删到只读文件时失败（并且会先删掉 manifest.json 等部分文件）
- 删除前递归清掉 ReadOnly（文件与目录）再删；旧 package.json 备份删除前也先清 ReadOnly
- 清理：beta5 删除失败留下的两个缺 manifest 的全量备份目录（20261206-115245、20261212-114224）已删除

**说明**
- 版本 `1.3.3-beta7`；桥接插件仅同步版本号

### English

**Fixed: deleting a full backup could fail with Access denied**
- Backup files kept the ReadOnly attribute from the source (attachments), so `Directory.Delete(…, true)` failed partway (after already removing manifest.json and some files)
- Now clears ReadOnly recursively before deleting; the legacy package.json backup delete does the same
- Cleanup: removed the two manifest-less full backup folders left by the failed beta5 delete (20261206-115245, 20261212-114224)

**Notes**
- `1.3.3-beta7`; bridge only gets the version bump

### 运行要求 / Requirements

- Windows 10（1809+）/ 11，DSH 0.3.0-rc.4（0.3.0 系列）

### 许可 / License

MIT。包含 CommunityToolkit.WinUI.Notifications（MIT）。
