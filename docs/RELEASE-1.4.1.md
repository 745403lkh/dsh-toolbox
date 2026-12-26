# DSH 工具箱 1.4.1 · 本地测试版

本版曾作为未独立发布的开发版本；相关功能已纳入 [1.5.2 正式版](RELEASE-1.5.2.md)。本页保留开发记录。首页截图使用模拟数据。可独立运行 Windows x64 单文件程序。需要在线设置时，退出 DSH，再从本版源码运行 `bridge/install.ps1 -Profile <目标配置目录>`，重启 DSH 后打开「设置 → DSH 在线设置」。旧桥接仍可用于其支持的功能。

## 开发清单与使用边界

| 编号 | 入口 | 功能和限制 |
| --- | --- | --- |
| 01–06 | 会话编辑 → 工作区 | 改名、失效路径提示、重新关联、迁移、容量统计、搜索、收藏与最近使用。重新关联适用于已移动的目录，迁移会移动文件。多目录环境支持备份，整区复制与重新关联仅支持单目录。跨盘迁移校验后保留原项目归档。 |
| 07–11 | 会话编辑 | 按标题、ID、时间筛选，预览文本及工具事件。跨栏拖动移动，按 Ctrl 拖动复制。导出 Markdown、HTML 或完整 JSON。回收站支持恢复和永久删除，完整 JSON 可能包含隐私。 |
| 12–19 | 设置、启动配置 | 在线读取来源、逐字段重置和修改模型、权限预设、既有 MCP 服务。只开放允许列表中的字段。代理和端点单独写入 .env，连通性检查仅测试 TCP。离线 package.json 支持高亮预览、校验、比较和备份。 |
| 20–24 | 插件控制、安全模式 | 依赖、兼容性、冲突过滤、批量开关和兼容更新。二分排查需要逐轮重启并反馈，受保护组件不能随意禁用。 |
| 25–29 | 一键诊断、日志分析 | 按严重性归类、定位工具、预览启动项去重并复检。其他问题提供人工处理入口。日志按级别、文本过滤，双击定位可见尾部中的样本。分享前仍请检查脱敏结果。 |
| 30–35 | 备份恢复 | 写入前备份、按日浏览、校验变更预览、计划和清理。计划仅在工具箱运行或驻留托盘且 DSH 已退出时执行，仅清理计划创建的配置快照。 |
| 36–39 | 悬浮窗 | 紧凑布局、活动会话、输入历史、快捷回复、完成通知静默。授权请求仍需人工决定。 |
| 40–49 | 首页、设置 | 状态、异常、常用和本次运行最近使用的工具。五套主题、跟随 Windows、主窗口缩放。恢复窗口位置时限制在主屏工作区内。 |
| 50–56 | 主窗口与操作对话框 | Ctrl+K、键盘选择、长任务进度和部分操作取消、影响预览、单次写入确认。历史基于工作区备份记录，直接撤销限索引未再改变的重命名。删除通过回收站恢复。 |
| 57–64 | 存储与性能 | 工作区 v2/v3、会话 v4。遇到未知版本、待恢复变更或归属冲突时停止写入。批量操作一次替换索引，异常时回滚。断电后仍可能需要从备份恢复。日志预览限制为末尾 2 MiB 内的 2000 行。 |
| 65–68 | 桥接、历史、测试与语言 | 设置协议 1 校验实例及修订号。中英文主要界面和本地测试。部分底层错误保留中文原文。 |

对照 [DSH 工作区结构](https://github.com/deepseek-ai/DeepSeek-Harness/blob/dsh-v0.4.0-alpha.1/packages/workspace/workspace/src/spec.ts) 与 [设置子系统](https://github.com/deepseek-ai/DeepSeek-Harness/blob/dsh-v0.4.0-alpha.1/docs/subsystems/settings.md)。版本核对和模拟服务测试不能代替真实宿主联调。

## 本地复验

在 Windows、.NET 8 SDK、Node.js 和 PowerShell 7 环境运行下列命令。测试使用独立配置。可选的跨盘测试需将 `DSH_TEST_SECOND_VOLUME` 指向与仓库不同盘符的系统临时目录。

```powershell
dotnet run --project tests/Review.csproj
node bridge/test/harness.mjs
pwsh -NoProfile -File tests/cli.ps1
dotnet publish WpfFunctional.csproj -c Release -r win-x64
```

## English

This page documents the historical development build. Its features are included in the [1.5.2 stable release](RELEASE-1.5.2.md). Close DSH before editing files or installing the matching bridge. From this source tree, run `bridge/install.ps1 -Profile <profile-directory>`, restart DSH and open Settings → DSH live settings. Live changes apply to the connected host, one field at a time. Network overrides and startup profile edits are offline operations.

Use Ctrl+K to find tools. Relink an already moved project or migrate it from the workspace editor. Cross-volume moves retain an archive. Restore deleted conversations from the recycle bin. Direct undo is limited to renames with an unchanged index. Scheduled configuration snapshots require a running toolbox and a stopped DSH. Review exported events before sharing. The tests above use isolated data and mocked host services.
