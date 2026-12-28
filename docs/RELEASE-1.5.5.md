## v1.5.5 · 悬浮窗审批与会话修复 / HUD approvals and session recovery

### 中文

**升级提示**　下载 Windows x64 单文件 EXE。使用悬浮窗或在线功能的用户，请保存会话、完全退出 DSH，从工具箱顶部桥接菜单安装或更新内置桥接，再启动 DSH。手动安装可使用配套 TGZ。

- **悬浮窗**　查看工作区、会话、命令和倒计时，选择仅允许本次或拒绝。点击通知切回 DSH，审批和完成通知使用不同提示音，DSH 在后台时任务栏图标闪烁。
- **会话输入**　悬浮窗和会话编辑支持斜杠命令、技能、粘贴和拖放附件，最多 8 个文件、合计 12 MiB。可切换权限、模型和思考强度，查看上下文用量。DSH 会将所选模型保存为默认模型。
- **会话查找**　修复长会话和较早会话的标题遗漏。工作区分别显示可列出数和索引登记数，可查看差异。通过「检查未分组」对照 DSH 列表，退出 DSH 后可选择恢复归属或重建工作区索引。
- **复制与移动**　修复移动会话时 delivery 标记校验失败。复制工作区前列出缺失或损坏的记录，确认后才跳过，原始记录保留。
- **配置与桥接**　「一键诊断」检查当前 profile 的 package.json 原始字节。退出 DSH 后可备份并仅移除 UTF-8 BOM。工作区右键菜单也可检查项目 JSON。离线安装会校验桥接文件和目录联接，失败时回滚。
- **界面**　修复深色主题下的会话选择器和设置弹窗，去除重复标题栏，统一小圆角和阴影。窗口效果取决于 Windows 设置。

### English

**Upgrading**　Download the self-contained Windows x64 EXE. For live features, save your sessions, fully exit DSH, install or update the bundled bridge from the top status menu, then start DSH. The TGZ is for manual installation.

- **HUD**　Review the workspace, session, command and countdown before allowing once or denying. Notifications return you to DSH, use distinct sounds and flash the taskbar icon when DSH is in the background.
- **Composer**　Use slash commands, skills and attachments in the HUD and Session Editor. Paste or drop up to 8 files totaling 12 MiB. Choose permissions, model and reasoning effort and check context usage. DSH saves the selected model as its default.
- **Session discovery**　Read titles from long and older conversations. Compare available and indexed counts, inspect differences and check ungrouped sessions against DSH. Exit DSH to restore confirmed assignments or recreate workspace records.
- **Copy and move**　Fix delivery marker validation during moves. Review missing or damaged sessions before copying a workspace. Skipping requires confirmation and preserves source records.
- **Configuration**　Quick Diagnosis inspects the active profile package.json bytes. After DSH exits, back up and remove only the UTF-8 BOM. Check project JSON from the workspace menu. Offline bridge installation verifies files and junctions and rolls back failures.
- **Appearance**　Dark session and settings dialogs now follow the theme. Duplicate captions are removed. Small corners and shadows depend on Windows settings.

## SHA-256

```
4DB0E520B28F138EE057C8EF07A2D7100CE3D3D1A556A8D7F53BEA93B9E3D0DA  dsh-toolbox-1.5.5.exe
7D900FC75FD08B1D80858293BADF71BB312482ECD374B47ADCBB5403A94C23D9  dsh-toolbox-bridge-1.5.5.tgz
```
