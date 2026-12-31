# DSH 工具箱架构与迁移指南

本文记录当前工作树的开发入口。发布版本和打包要求见 [发布流程](RELEASING.md)，协作规则见 [AGENTS.md](../AGENTS.md)。

## 当前结构

`preview` 分支当前显示 Preview 1，`main` 主线保留 1.5.5。DSH 兼容目标与工具箱发布版本独立。

### DSH 0.4.1 兼容验收

以 [0.4.1-alpha.1 升级指南](https://github.com/deepseek-ai/deepseek-harness/tree/dsh-v0.4.1-alpha.1/docs/upgrade-guide/v0.4.1-alpha.1) 为基准，保留 0.4.0 系列。高于已核对的预发布版本需显示未验证。工具箱不重写历史预设 ID、权限或沙箱设置。

- 工作区复制、迁移和重新关联以最终目标和 Windows 桌面可执行文件所在目录比较，位于其内时在写锁前再次确认。不要把内嵌 CLI 的包目录当成桌面安装根目录。
- Auto 审查失败时的整组询问保留给宿主，工具箱只接收有明确会话和命令的单项审批。卸载开始后，桥接不得继续发布发现文件或接收旧请求。
- 本地回归用隔离目录和模拟宿主。实际菜单、在线审批和宿主升级保留为独立验收，不能由版本号推断通过。

Windows x64 主程序由 `WpfFunctional.csproj` 编译，入口为 `App.xaml.cs`。下列目录仍属于同一个程序集。主窗体负责导航和窗口生命周期，HUD 可以单独启动。

| 任务 | 从这里开始 | 相关约束 |
| --- | --- | --- |
| 查找页面 | `MainWindow.xaml.cs` → `PageFactory.cs` → `src/Desktop/Features/*Page.cs` | 路由 ID 同时用于导航、命令面板和图标 |
| 调整公用界面 | `src/Desktop/PageControls.cs`、`SharedSurfaces.xaml`、`Theme*.xaml` | 复用资源键，检查浅色、深色、中英文和窄窗口 |
| 配置状态 | `src/Application/ProfileContext.cs` → `src-exe/Program.cs` 中的 `ManifestStore` | Store 表示定位到的配置，Snapshot 只表示成功读取的结果 |
| 桌面交互 | `src/Desktop/DesktopController.cs` | 处理窗口确认、目录选择和进程操作。新业务规则放到可独立测试的服务 |
| 诊断 | `DiagnosePage.cs`、`FindingCards.cs`、`DiagnosisSummary.cs`、`src-exe/ProfileBom.cs` | 检查与修复分开，报告导出考虑脱敏 |
| 会话与工作区 | `SessionEditPage.cs`、`WorkspaceBrowser.cs`、`GroupReview.cs` | 读写逻辑见 `SessionEditorService.cs`、`SessionRepairService.cs` 和 `WorkspaceMigration.cs` |
| 备份 | `BackupPage.cs`、`BackupService.cs`、`BackupSchedule.cs` | 全量快照与 ManifestStore 的单个配置备份是两条路径 |
| 在线功能 | `HudPage.cs`、`HudWindow.cs`、`BridgeClient.cs`、`bridge/lib` | 插件资源嵌入 EXE，新增文件需同步检查项目资源清单和安装逻辑 |

旧版 `src-exe/build.ps1` 仍使用 WinForms。WPF 构建排除旧主窗体、模块和绘制代码，保留共享的配置读写与诊断实现。旧版只报告 UTF-8 BOM，字节校验与修复由 .NET 8 实现。托盘等功能仍使用 Windows Forms API，因此保留 `UseWindowsForms`。

## 配置提交边界

实现见 [ManifestCommit.cs](../src-exe/ManifestCommit.cs)。`ManifestStore` 的另一部分仍在 [Program.cs](../src-exe/Program.cs)。这两个文件同时由 WPF 项目与旧版编译器编译。

单次修改以一个 profile 为单位。页面先准备变更、展示摘要、取得确认，提交时再获取 `ToolboxWriteLock.Profile`，避免用户思考时占用锁。锁内按以下顺序操作。

1. 核对 DSH 进程、目标路径、预览版本和关联的安全模式记录。冲突时停止，不能以强制写入绕过版本检查。
2. 从核对过的原始字节生成备份。写入前再次比较磁盘内容，避免把并发写入者的新内容当作本次备份。
3. 在原目录暂存并替换，复读校验。进入安全模式要先保存恢复记录，退出和二分排查要在配置校验后提交记录变更。
4. 写后校验或记录提交失败时，仅在目标仍是本次写入内容时回滚原始字节。出现第三方修改时保留现场和备份，不盲目覆盖。

| 入口 | 关联记录与检查 |
| --- | --- |
| `ProfileChange.Apply`、`SetEnabled` | 普通编辑要求没有待恢复的安全模式记录，强制选项仅放宽 DSH 进程检查 |
| `ProfileRestorePlan.Apply` | 核对原配置和备份内容。恢复旧配置时保留已有安全模式记录 |
| `EnterSafeMode`、`ExitSafeMode`、`PluginBisect.Advance` | 分别新建、归档或替换恢复记录，二分操作与退出都要核对旧记录 |
| `BackupManifest`、`DeleteBackup`、`ResetPatchLayer` | 各自持有同一把 profile 锁。删除需提供确认前读取的文件字节，重置 patch 使用自己的备份目录条目 |

锁只能协调遵守同一约定的写入者。预览比较解码后的文本，提交时的备份和回滚保留原始字节。跨文件步骤不能保证断电原子性。BOM 修复、工作区、会话、外部包管理器和完整快照各自保留原有恢复流程。

## 修改示例

**增加页面**时先确定稳定的 ID。在 Features 下实现页面入口，在 PageFactory 注册标题和创建方法。检查主导航、命令面板、首页快捷方式和主题图标是否需要入口。页面刷新可能重建视图，异步回调不能把旧数据写回新页面。新增长期状态时明确归属窗口、会话或配置，避免静态控件引用。

**修改配置写入**时先在临时目录构造有效、缺失和损坏的配置。预览与提交必须针对同一份输入，确认后如果配置或备份改变，停止并要求重新预览。复用现有写锁和备份路径检查。对涉及多个文件的操作覆盖取消、中断、回滚和重试。保留未知字段，不能把读取失败当作空数据覆盖。

## 本地验证

在仓库根目录使用 Windows PowerShell、.NET 8 SDK 和 Node.js。首次还原需要可用的 NuGet 源或本地缓存。以下命令将输出隔离在已排除的 `_local` 目录中，运行结束后按协作约定核对并清理本次临时目录。

```powershell
$out = Join-Path $PWD ("_local\verify-" + [guid]::NewGuid().ToString("N"))
dotnet build tests/Review.csproj -p:ArtifactsPath=$out
if ($LASTEXITCODE) { throw "Review build failed" }
& "$out\bin\Review\debug_win-x64\Review.exe"
if ($LASTEXITCODE) { throw "Review failed" }
foreach ($suite in "Storage", "Loopback") {
    dotnet build "tests/$suite/$suite.csproj" -p:ArtifactsPath=$out
    if ($LASTEXITCODE) { throw "$suite build failed" }
    dotnet "$out\bin\$suite\debug\$suite.dll"
    if ($LASTEXITCODE) { throw "$suite failed" }
}
node bridge/test/harness.mjs
```

在交互式 Windows 桌面继续运行以下检查。请在同一专用 PowerShell 会话中依次执行上面的构建命令与以下命令，结束后关闭该会话以释放临时环境变量。

```powershell
$review = Join-Path $out 'bin/Review/debug_win-x64/Review.exe'
$proof = New-Item -ItemType Directory -Path (Join-Path $out 'evidence')
$env:DSH_HOME = Join-Path $out 'dsh'
$env:DSH_PROFILE_DIR = Join-Path $env:DSH_HOME 'profiles/desktop'
$env:DSH_TOOLBOX_STATE_DIR = Join-Path $out 'state'
$env:DSH_TEST_RENDER = '1'
Push-Location $proof.FullName
try {
    foreach ($mode in '--ui-check','--window-check') {
        & $review $mode 2>&1 | Tee-Object -FilePath "$mode.log"
        if ($LASTEXITCODE) { throw "$mode failed" }
    }
} finally {
    Pop-Location
}
```

`tests/VisibleWorkflows.cs` 核对窄屏作者链接、公开版本名、实际会话提示、损坏配置刷新、动效偏好重载和真实快照的只读预览。异步检查等待界面状态，超时报告未满足的条件。关闭截图后也应独立通过。复现旧错误请使用独立源码副本和新的构建目录，检查日志中的失败原因，避免把旧的 XAML 缓存或编译失败误判为成功拦截。

- Review 引用主项目，覆盖桌面共享逻辑和集成行为。Storage 直接链接存储源码，Loopback 直接链接桥接相关源码。后两者单独通过无法证明 WPF 编译成功。
- 改动页面后手动检查首页与功能页往返、语言切换、缺失配置、桥接离线、确认框取消和 HUD 独立启动。使用隔离测试环境，避免影响正在运行的 DSH。
- 改动 CLI 时另查 `tests/cli.ps1`、`tests/cli-recovery.ps1` 和 `tests/profile-host.mjs`。跨卷测试需要可用的独立测试卷。

## 历史记录

- [重构阶段记录](ARCHITECTURE-MIGRATION.md)
- [Windows 验收与预览版记录](ARCHITECTURE-VERIFICATION.md)

合并工作区时，新版 DSH 的目标环境保留现有主目录，并追加源工作区的目录资源。目录按绝对路径去重。目录列表与会话归属由同一索引事务提交。旧版仅有 path 字段的目标工作区继续沿用单目录格式。
