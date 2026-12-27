## v1.5.4-beta4

### 中文

- 会话编辑的归档状态、标题、ID 和日期筛选现在立即生效，计数同步更新。
- 悬浮窗切换会话不再列出已删除的工作区；会话编辑只显示工作区索引里的会话，不再出现点了就报「会话不属于源工作区」的孤儿会话。
- 悬浮窗设置新增「发消息默认用『插话』(steer)」和「跟随 DSH 的当前会话」开关；手动选过会话后开启跟随仍会继续跟随。
- 点击任务完成通知时，不再把全屏或最大化的 DSH 窗口还原成窗口模式。
- 工具箱与桥接插件统一为 1.5.4-beta4；三位版本保持 1.5.4。
- Windows x64 单文件版已内置 1.5.4-beta4 桥接插件。需要实时功能时，从顶部桥接菜单更新，保存会话后重启 DSH。独立 TGZ 供手动安装。

### English

- The session editor's archive-status, title, ID and date filters now apply immediately and update the counts.
- The HUD session picker no longer lists deleted workspaces, and the session editor hides orphan sessions outside the workspace index so they no longer fail with "session does not belong to the source workspace".
- Two new HUD settings: send with steer (插话) by default, and follow DSH's active session; following keeps working after a manual pick.
- Clicking a task-completion notification no longer restores a maximized or fullscreen DSH window to windowed mode.
- Toolbox and bridge are aligned at 1.5.4-beta4; the three-part version remains 1.5.4.
- The Windows x64 single-file build bundles the 1.5.4-beta4 bridge. Update it from the bridge menu at the top, then save your session and restart DSH. A standalone TGZ is available for manual installation.

## 构建 / Build

- .NET SDK 8.0.404，`dotnet publish -c Release -r win-x64 --self-contained true -p:Platform=x64 -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None`
- 产物为未签名单文件；Windows SmartScreen 可能提示。可执行文件未签名。
- Executable is unsigned.

## SHA-256

```
303199B03709CA6C904FFF9CE159CE27AC55669B0372F316E633BC9C0FF02E6A  dsh-toolbox-1.5.4-beta4.exe
8FB79BED1F46A73A60D9C9A5756220D5A094FB44A041A03932C8E3E6D044D7A2  dsh-toolbox-bridge-1.5.4-beta4.tgz
```
