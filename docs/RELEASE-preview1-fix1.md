## preview1-fix1 · 自动审查修复 / Auto-review repair

### 中文

**升级提示**　下载 Windows x64 单文件 EXE；这是技术预览版 Pre-release，不替换稳定版，也不发布 npm。修复前请先退出 DSH。

- **自动审查修复**　修复工具新增「自动审查每次都要求授权」：扫描会话日志里内容为空的 `system/message`（DSH 0.4.1 的自动审查解析压缩块时对空系统消息取不到消息并抛错），给这些空系统消息补一个空白文本块，再按原格式重写会话日志。
- **安全措施**　写前保存 `.bak-时间` 备份，写后复验事件数不变、zstd 校验帧完整；只补空白文本块，不删除对话、不改其他消息。
- **版本**　工具箱与桥接统一为 `preview1-fix1`，界面显示 **Preview 1 fix 1**；桥接版本比较支持 `previewN-fixM` / `previewN-fixM-betaK`（preview1 < preview1-fix1 < preview2）。Windows x64 单文件版内置同版本桥接；单独 TGZ 供手动安装，下载后可对照 SHA256SUMS.txt 校验。

### English

**Upgrading**　Download the self-contained Windows x64 EXE. This is a technical preview (Pre-release); it does not replace the stable release or publish to npm. Exit DSH before repairing.

- **Auto-review repair**　Repair tools now include "Auto review asks for approval every time". It scans session logs for empty `system/message` events (DSH 0.4.1 auto-review derives no message from them while resolving compaction blocks and throws), adds a blank text block to those empty system messages and rewrites the session log in its original format.
- **Safety**　A `.bak-时间` backup is kept before writing; the rewrite verifies the event count and checksummed zstd frames. Only a blank text block is added; no conversation is deleted and no other message is changed.
- **Version**　Toolbox and bridge are aligned at `preview1-fix1`; the UI shows **Preview 1 fix 1**. Bridge version comparison accepts `previewN-fixM` / `previewN-fixM-betaK` (preview1 < preview1-fix1 < preview2). The Windows x64 single-file build bundles the matching bridge. A standalone TGZ is available for manual installation; verify downloads against SHA256SUMS.txt.

### 验证与限制 / Verification and limitations

- 本次 Windows 构建通过：WPF Release 编译 0 错误（仅原有 WFAC010 提示）、Models、Storage（含新增 6 条 auto-review 测试）、桥接 harness 全部通过；`npm pack --dry-run` 预检通过。另用真实受影响会话的副本验证：扫描到 1 个会话、4 条空系统消息（seq 5794、12227、12228、12229），修复后事件数不变（24408）、备份生成、复扫为 0。
- 本轮未做修复窗口的实窗交互验收，也未在真实 DSH 上重启验证自动审查恢复；真实会话未修改，需在工具箱中确认修复。项目内联验证的其余未覆盖项见架构验证记录。
- Windows build: WPF Release compiled with 0 errors (only the existing WFAC010 warning); Models, Storage (including 6 new auto-review checks) and the bridge harness passed; `npm pack --dry-run` passed. Also validated on a copy of the real affected session: 1 session with 4 empty system messages (seq 5794, 12227, 12228, 12229); after repair the event count was unchanged (24408), a backup was created and the rescan found 0.
- The repair window was not checked interactively in a live desktop window, and auto-review recovery was not verified after restarting the real DSH. The real session was not modified; run the repair from the toolbox to apply it.

## SHA-256

```
29116949B5F41446651AB3DED90BC607B4CB0896820E480C044B1EFE6D1F695D  dsh-toolbox-preview1-fix1.exe
F143904D2715069BF52E27CDEA16169D467D3F8DA57AFCB6DE55C02F6F7EDD14  dsh-toolbox-bridge-preview1-fix1.tgz
```
