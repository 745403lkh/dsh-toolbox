## v1.5.4 · 自定义常用工具 / Customize quick access

### 中文

- 会话编辑新增全部 / 未归档 / 已归档筛选，支持与标题、ID 和日期组合，并标记已归档会话。
- 工作区编辑避免进入后重排和拖动闪烁；卡片悬停、焦点和拖放目标使用主题高亮，桥接状态改用清晰的矢量下拉图标。
- 悬浮窗按 Enter 排队发送，点击「引导」或按 Ctrl+Enter 向当前任务补充指令。
- 插件详情支持 Markdown 排版和复制 README 摘要，横向和纵向滚动条改为细滑块。
- 常用工具改用横向卡片，左侧拖动手柄、右侧加减按钮跟随主题配色，工作区和会话拖动时预览目标。点击主页卡片右侧或悬浮窗右上角的齿轮可打开悬浮窗设置。页面切换、详情和弹窗动效跟随设置。
- 点 **总览 → 常用工具 → 自定义** 就地展开十个工具。拖动时卡片自动让位，松手按预览顺序落位。跨区拖动或点击加减按钮增删工具。点 **✓ 完成** 保存，按 Esc 取消。
- 主页压缩状态区，卡片说明改为悬停显示。精简模块页、设置和悬浮窗页面的重复文字，保留风险和状态提示。
- Windows x64 单文件版已内置 1.5.4 桥接插件。需要实时功能时，从顶部桥接菜单更新，保存会话后重启 DSH。独立 TGZ 供手动安装。

### English

- Filter sessions by archive status alongside title, ID and dates, with archived badges.
- Keep workspace cards steady when opening or dragging; use theme-aware hover, focus and drop-target highlights and a clear vector bridge chevron.
- Press Enter to queue a HUD message or use **Steer** (Ctrl+Enter) to guide the running task.
- Render Markdown in plugin details, copy the original README excerpt and use slimmer scrollbars.
- Use horizontal tool cards with drag handles and inline add and remove controls, preview workspace and session drops, and access settings from the home HUD card or HUD header. Page, detail and dialog transitions respect the animation setting.
- Open **Overview → Quick access → Customize** to expand all ten tools in place. Tiles slide aside to preview the final order. Drag between groups or click +/− to add or remove tools. Select **✓ Done** to save or press Esc to cancel.
- The overview uses a smaller status area and hover descriptions. Module pages, Settings and HUD settings retain warnings and status messages with fewer repeated instructions.
- The self-contained Windows x64 executable includes bridge 1.5.4. For live features, update the bridge from the status menu, save sessions and restart DSH. The TGZ is available for manual installation.

### 验证与限制 / Verification and limitations

- Windows Review 148 项、Storage 64 项（含真实跨盘 fixture 与 6 项归档筛选测试）、Node 24 桥接与宿主测试、CLI 和恢复测试通过。本轮未验证 Node 20、最终候选的完整桌面交互和真实 DSH 模型交互。
- Windows Review (148), Storage (64, including real cross-volume fixtures and 6 archive filter checks), Node 24 bridge and host, CLI and recovery tests passed. Node 20, the complete final-candidate desktop walkthrough and real DSH model interactions were not verified in this run.
- 安全软件删除独立测试项目的临时 Loopback.dll，测试未完成。该告警尚未定性。已核对 EXE 和 TGZ 文件清单，两者均未包含此 DLL。EXE 未签名。
- Antivirus removed the standalone test project's intermediate Loopback.dll. The test did not complete and the detection remains unresolved. Neither package manifest contains this DLL. The executable is unsigned.

## SHA-256

```
72A34557D30CD06E933CE889B8142FCFBD4416949D6FC19E92E39BFDB16DE086  dsh-toolbox-1.5.4.exe
478E78C1C3A0F64D9BEC4E034A3A6F4FCCD57B167ABCB6071CA043F5631B0810  dsh-toolbox-bridge-1.5.4.tgz
```
