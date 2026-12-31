# DSH 工具箱 Preview 1 fix 1

## 中文

- 修复「自动审查每次都要求授权」：工具箱的 **修复工具 → 自动审查每次都要求授权** 会扫描会话日志里内容为空的 `system/message`（DSH 0.4.1 的自动审查解析压缩块时，对这类空系统消息取不到消息并抛错），给它们补一个空白文本块后按原格式重写会话日志。
- 修复前保存 `.bak-时间` 备份；修复后复验事件数不变、zstd 校验帧完整；请先退出 DSH 再修复。
- 版本标识为 `preview1-fix1`，界面显示 **Preview 1 fix 1**；桥接版本比较支持 `previewN-fixM`。
- 这是技术预览版（Pre-release），不替换稳定版，也不发布 npm。

## English

- Fix "auto review asks for approval every time": **Repair tools → Auto review asks for approval every time** scans session logs for empty `system/message` events (DSH 0.4.1 auto-review derives no message from them while resolving compaction blocks and throws), adds a blank text block and rewrites the session log in its original format.
- A `.bak-时间` backup is kept before writing; the rewrite verifies the event count and checksummed zstd frames. Exit DSH before repairing.
- Version identifier `preview1-fix1`; UI shows **Preview 1 fix 1**. Bridge version comparison accepts `previewN-fixM`.
- This is a technical preview (Pre-release); it does not replace the stable release or publish to npm.
