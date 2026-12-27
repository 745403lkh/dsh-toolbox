## v1.5.4-beta6

### 中文

- 重做 HUD 设置的实时预览：按当前悬浮窗还原圆角与内边距、标题 / 状态 / 操作按钮、会话名、进度条、任务树、输入框与「发送」按钮、底部提示。
- 预览显示「我发送的内容 / 思考 / 工具调用 / 结果 / AI 输出」示例行并随逐部件颜色实时着色，同时同步隔行区分、折叠工具、详细度、进度条与任务树开关、字体和透明度。
- HUD 设置的颜色下拉预设全部补上颜色名，并以对应底色色块显示。
- 工具箱与桥接插件统一为 1.5.4-beta6；三位版本保持 1.5.4。
- Windows x64 单文件版已内置 1.5.4-beta6 桥接插件。需要实时功能时，从顶部桥接菜单更新，保存会话后重启 DSH。独立 TGZ 供手动安装。

### English

- Rework the live preview under HUD settings to match the current HUD: rounded corners and padding, title / status / action buttons, session label, progress bar, task tree, input with the 发送 button and the hint line.
- The preview shows sample rows for my messages, thinking, tool calls, results and AI output, coloured by the per-part overrides and reflecting zebra stripes, collapsed tools, detail level, progress/tree switches, font size and opacity.
- Name every preset colour in the HUD settings and show each as a coloured chip over its own colour.
- Toolbox and bridge are aligned at 1.5.4-beta6; the three-part version remains 1.5.4.
- The Windows x64 single-file build bundles the 1.5.4-beta6 bridge. Update it from the bridge menu at the top, then save your session and restart DSH. A standalone TGZ is available for manual installation.

## 构建 / Build

- .NET SDK 8.0.404，`dotnet publish -c Release -r win-x64 --self-contained true -p:Platform=x64 -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None`
- 产物为未签名单文件；Windows SmartScreen 可能提示。可执行文件未签名。
- Executable is unsigned.

## SHA-256

```
51F1FEF0D280337E187AC0255AF5FEC6086B340C57B4DDE3B65FC8E7AFA8428C  dsh-toolbox-1.5.4-beta6.exe
8903245A7FEE801A22DD890FB0591C1917FBEEDCAAEECE8E591390B4BEE9490E  dsh-toolbox-bridge-1.5.4-beta6.tgz
```
