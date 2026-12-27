## v1.5.4 · 悬浮窗配色与常用工具自定义 / HUD colours and quick-access customization

### 中文

- 会话编辑新增全部 / 未归档 / 已归档筛选，支持与标题、ID 和日期组合并标记已归档会话；筛选现在立即生效。
- 修复已删除工作区在悬浮窗「切换会话」里残留、孤儿会话在会话编辑里显示并报「会话不属于源工作区」的问题。
- 工作区编辑避免进入后重排和拖动闪烁；卡片悬停、焦点和拖放目标使用主题高亮，桥接状态改用清晰的矢量下拉图标。
- 悬浮窗支持 Enter 排队发送、Ctrl+Enter 或「发送」按钮向当前任务插话发送；新增「默认插话发送」「跟随 DSH 当前会话」「隔行区分」「折叠工具参数和结果」开关。
- 悬浮窗对话按「我发送的内容 / 思考 / 工具调用 / AI 输出」分类配色，可在 HUD 设置里逐项自定义或恢复自动；工具结果沿用工具调用色。
- 移除与右键调整冲突的悬浮窗右键切换穿透；仍可通过「穿透」按钮、快捷键和托盘切换。
- 修复点击任务完成通知时把全屏或最大化的 DSH 还原成窗口。
- 重做 HUD 设置的实时预览：按新悬浮窗还原头部按钮、会话名、进度条、任务树、分类示例行、输入框与发送按钮，并跟随各项显示开关；颜色预设全部带名称和对应色块。
- 插件详情支持 Markdown 排版和复制 README 摘要，横向和纵向滚动条改为细滑块。
- 常用工具改用横向卡片，左侧拖动手柄、右侧加减按钮跟随主题配色，工作区和会话拖动时预览目标；从主页卡片右侧或悬浮窗右上角齿轮可打开悬浮窗设置。
- 点 **总览 → 常用工具 → 自定义** 就地展开十个工具，支持拖动排序、松手落位、跨区增删、点击加减按钮和恢复默认；点 **✓ 完成** 保存，按 Esc 取消。
- 主页压缩状态区，卡片说明改为悬停显示。精简模块页、设置和悬浮窗页面的重复文字，保留风险和状态提示；页面切换、详情和弹窗动效跟随设置。
- Windows x64 单文件版已内置 1.5.4 桥接插件。需要实时功能时，从顶部桥接菜单更新，保存会话后重启 DSH。独立 TGZ 供手动安装。

### English

- Filter sessions by archive status alongside title, ID and dates, with archived badges; filters now apply immediately.
- Stop listing deleted workspaces in the HUD session picker and hide orphan sessions outside the workspace index that failed with "session does not belong to the source workspace".
- Keep workspace cards steady when opening or dragging; use theme-aware hover, focus and drop-target highlights and a clear vector bridge chevron.
- HUD: press Enter to queue, or Ctrl+Enter / the **发送** button to steer the running task; add options to steer by default, follow DSH's active session, shade alternate rows and collapse tool arguments and results.
- Colour HUD conversation rows by kind — my messages, thinking, tool calls and AI output — with per-part overrides or auto; tool results follow the tool-call colour.
- Remove HUD right-click click-through that conflicted with right-click adjustment; the 穿透 button, hotkey and tray entry remain.
- Clicking a task-completion notification no longer restores a maximized or fullscreen DSH window to windowed mode.
- Rework the HUD settings live preview to match the new HUD: header actions, session label, progress bar, task tree, coloured sample rows, input with the send button, and all display switches; every colour preset shows a name and a coloured chip.
- Render Markdown in plugin details, copy the original README excerpt and use slimmer scrollbars.
- Use horizontal tool cards with drag handles and inline add and remove controls, preview workspace and session drops, and access settings from the home HUD card or HUD header.
- Open **Overview → Quick access → Customize** to expand all ten tools in place. Tiles slide aside to preview the final order. Drag between groups or click +/− to add or remove tools. Select **✓ Done** to save or press Esc to cancel.
- The overview uses a smaller status area and hover descriptions. Module pages, Settings and HUD settings retain warnings and status messages with fewer repeated instructions. Page, detail and dialog transitions respect the animation setting.
- The self-contained Windows x64 executable includes bridge 1.5.4. For live features, update the bridge from the status menu, save sessions and restart DSH. The TGZ is available for manual installation.

### 验证与限制 / Verification and limitations

- 本次自动回归：Node 24.21.0 下 `bridge/test/harness.mjs` 全部通过、`tests/profile-host.mjs` 3 项通过；Storage 退出码 0（未设置 `DSH_TEST_SECOND_VOLUME`，跨盘检查跳过）；Loopback 12 项全部通过。版本、文件清单与 SHA-256 已核对，EXE 未签名。
- Automated checks in this run: `bridge/test/harness.mjs` all passed on Node 24.21.0; `tests/profile-host.mjs` 3 passed; Storage exited 0 (cross-volume checks skipped because `DSH_TEST_SECOND_VOLUME` was not set); all 12 Loopback checks passed. Version, file list and SHA-256 were verified; the executable is unsigned.
- 未完成：Node 20、独立 `tests/Review.csproj`（发布流程要求在 DSH 退出后运行，本次 DSH 与 beta6 工具箱仍在运行）、完整桌面手工验收（首页 / 插件 / 安全模式 / 备份恢复 / 修复 / 诊断 / 日志 / 关于、真实 DSH 会话修复与桥接安装卸载）。未实机截图验收 HUD 新预览与色块。
- Not completed: Node 20, standalone `tests/Review.csproj` (the release flow requires DSH to be exited; DSH and the beta6 toolbox were still running), the full desktop walkthrough (home, plugins, safe mode, backups, repair, diagnostics, logs, about, a real DSH session repair and bridge install/uninstall), and a visual check of the new HUD preview and colour chips.

## SHA-256

```
755419FB393646AC206319959FBCA1F79FD7B95311049FEC44C11060E3685A27  dsh-toolbox-1.5.4.exe
48A51CE12EBDE6019C616A52D6244DE5FCF469F7A3F76C7C730F147792A72EA4  dsh-toolbox-bridge-1.5.4.tgz
```
