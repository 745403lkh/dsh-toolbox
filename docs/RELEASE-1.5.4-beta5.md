## v1.5.4-beta5

### 中文

- 悬浮窗对话按「我发送的内容 / 思考 / 工具调用 / AI 输出」四类分别配色；在 HUD 设置的「逐部件颜色」里可逐项自定义或点「自动」恢复默认。工具结果沿用工具调用色。
- 对话列表新增「隔行区分」开关（默认开），隔行显示淡底色。
- HUD 设置新增「折叠工具参数和结果」开关，与对话右键菜单同步并持久化。
- 删除悬浮窗的右键切换点击穿透，避免与右键调整冲突；仍可通过「穿透」按钮、快捷键和托盘菜单切换。
- 「引导」按钮、底部提示、发送标签和失败提示统一改为「发送」。
- 工具箱与桥接插件统一为 1.5.4-beta5；三位版本保持 1.5.4。
- Windows x64 单文件版已内置 1.5.4-beta5 桥接插件。需要实时功能时，从顶部桥接菜单更新，保存会话后重启 DSH。独立 TGZ 供手动安装。

### English

- Colour HUD conversation rows by kind — my messages, thinking, tool calls and AI output — with per-part overrides under HUD settings; choose "Auto" to restore the derived colour. Tool results follow the tool-call colour.
- Add an alternating-row shading toggle (on by default).
- Add a "collapse tool arguments and results" switch in HUD settings, persisted and kept in sync with the conversation context menu.
- Remove right-click click-through toggling on the HUD because it conflicted with right-click adjustment; the 穿透 button, hotkey and tray menu remain.
- Rename the 引导 button, hints, sent label and failure text to 发送.
- Toolbox and bridge are aligned at 1.5.4-beta5; the three-part version remains 1.5.4.
- The Windows x64 single-file build bundles the 1.5.4-beta5 bridge. Update it from the bridge menu at the top, then save your session and restart DSH. A standalone TGZ is available for manual installation.

## 构建 / Build

- .NET SDK 8.0.404，`dotnet publish -c Release -r win-x64 --self-contained true -p:Platform=x64 -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None`
- 产物为未签名单文件；Windows SmartScreen 可能提示。可执行文件未签名。
- Executable is unsigned.

## SHA-256

```
E4D74DC008DB25F021F5EA201C4382EF2A4001BC499A0CB6EBDA2664915161D0  dsh-toolbox-1.5.4-beta5.exe
24CCFF0254E762F5DBA68614694778ED74CBD7825BD76EC0D858007BF9323FB0  dsh-toolbox-bridge-1.5.4-beta5.tgz
```
