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

### 历史验证记录（第一、二阶段）

在 Windows x64 和 .NET SDK 8.0.408 上，主项目编译通过，保留既有高 DPI 警告 WFAC010。配置迁移后 Review 通过 164 项，Storage 通过 77 项。新增用例覆盖写锁争用、并发备份、备份删除时内容变化、记录冲突和归档失败后的字节级回滚。桥接脚本在第一阶段返回 ALL PASS，本轮未改动桥接。旧版使用 .NET Framework 编译器验证了源码可编译。以上结果未覆盖桌面交互。

第一阶段独立 Loopback 项目在 Debug 和 Release 下均出现 MSB3030。复制阶段找不到 `obj/Loopback/<配置>/Loopback.dll`，测试未执行。复查时先单独构建该项目，确认编译输出与复制源路径一致。Review 中的桥接用例不能替代这组测试。

## 迁移顺序与验收

本轮先做显示与动效，再检查数据和在线交互。以下是验收目标，完成后按实际结果记录。

- 五套主题共用动效参数，系统停用动画、高对比度或用户选择关闭时显示最终状态。连续导航、切换语言、缩放与折叠侧栏不应遗留错误选中态。
- 页面切换与刷新分开处理，过期任务不能替换当前结果。会话和工作区变更在隔离样本上检查并发冲突、取消和恢复。
- 桥接保持旧版兼容，断线和重连不得重放审批或发送请求。HUD 的授权信息不能被过渡动画遮挡。
- 构建、自动化行为测试与真实桌面感受分别记录，未测帧率不作承诺。

1. **已完成第一阶段**　WPF 启动和语言切换不再创建旧窗体。页面按功能分离，配置状态可独立读取。配置缺失时首页显示不可用，用户可进入修复工具选择目录。页面内部仍有事件处理、静态状态和文件操作。
2. **配置写入已迁移**　插件启停、手动编辑、配置恢复和安全模式已共用提交逻辑。下一步检查工作区与会话的索引、日志和跨卷移动，先记录各自的恢复规则，再提取共用步骤。不能直接套用针对单个配置文件的提交方法。
3. **当时规划，现已部分落地（见下节）**　逐页提取视图模型，优先处理会话编辑和插件更新。验证切换页面或配置后，选中项、取消令牌与进度只影响原任务。
4. **独立评估**　拆分程序集、升级运行时、全面替换桥接协议和新增 CLI 命令均未完成；兼容协议协商、断线恢复与审批保护已改进。迁移时保留旧格式样本与离线入口，逐项验证后再移除兼容代码。

### 1.5.5 接续验收：页面生命周期与性能

- 已落地：窗口导航用版本标记拒绝旧页面回调；诊断、日志和备份预览在页面卸载时取消读取，已经发出的数据写入独立收尾。按配置分别保存会话和插件界面状态。
- 此轮收尾：批量检查 npm 插件应有并行上限，导航或关闭后不再启动后续检查。插件的已授权外部写入不强制终止；对过期页面不再弹窗，不向新页面写入旧结果。测试使用受控假任务，不访问真实 npm 或个人配置。
- 原线程日志：Review 182 项、Storage 83 项、指定真实第二卷后 Storage 96 项通过。它们是之前的结果；本轮的回归数字在完成后另行记录。

### 2026-12-28：1.5.5 笔记本阶段联合验证（Windows x64，云端续做前）

这次接续收尾的是现有 1.5.5 工作树：复用现有 WPF 页面与旧 WinForms 入口，采用向后兼容的协议扩展而非替换协议，未发布新版或改动用户数据。会话/工作区、写入恢复、动效及 HUD 相关代码已有专项覆盖；以下是本次亲自执行的结果，而非沿用上次数字。

| 检查 | 结果 | 验证了什么 |
| --- | --- | --- |
| Review（隔离环境） | 193 PASS | 配置提交及恢复、切换配置、页面状态，以及插件检查的并发上限、取消与顺序 |
| Storage，D: 与 C: 测试目录 | 104 PASS | 隔离会话/工作区、跨卷移动与失败恢复 |
| WPF：`Review.exe --ui-check` | 53 PASS | 建立 Windows 原生窗口句柄，触发 10 个侧栏入口及关于页，返回首页，缺失配置回退；并检查五主题、中英文、动效及通知状态 |
| `Review.exe --loopback`；独立 Loopback Debug | 集成 31 PASS；独立前次 26 PASS | 独立最新重建再次出现 MSB3030、未执行；保持杀毒防护正常，不绕过或添加排除 |
| JavaScript bridge：`node bridge/test/harness.mjs` | 70 PASS | 插件协议及事件处理的本地测试 |
| CLI；CLI 恢复；Node profile-host | 4 / 9 / 3 PASS | 使用复制的脚本、隔离目录及测试配置，不更改真实配置 |
| WPF 构建；旧 WinForms 源码编译 | 通过 | .NET 8.0.408 / .NET Framework 编译器；WPF 延续已有高 DPI 提示 WFAC010 |

**维护入口。** `src/Application/PluginPackages.cs` 同时检查最多四个包、结果按输入顺序归还；离开页面取消未开始的读操作。已经授权的外部写入独立结束，旧页面不能再弹窗或覆盖新页面。桌面状态在 `src/Desktop/ViewModels`，跨主题动效和 HUD 定位在 `src/Desktop/Motion`。

**隔离边界。** WPF、旧版与独立桥接工具共享 `src-exe/ProfileLocations.cs`。定位按显式路径、有效的已保存配置、`DSH_PROFILE_DIR`、`DSH_HOME/profiles/<DSH_PROFILE>` 排序。配置记忆跟随 `DSH_TOOLBOX_STATE_DIR`；设置 `DSH_HOME` 后，默认日志发现不会混入实际用户的 Desktop 日志。隔离测试同时设置两个根；如显式设置其他路径也必须指向样本。正常使用不必设置这些变量。

**验证边界。** 原生窗口导航测试没有代替真人视觉、读屏、拖动或帧率体验；本轮不在实际用户配置上测试在线模型、系统通知投递、审批或 UAC。独立程序集、运行时升级、替换兼容协议和新 CLI 产品功能均未实现。详见下面的范围验收。

### 原重构路线的进度与安全边界

| 原计划 | 本轮实际落地 | 还需继续 |
| --- | --- | --- |
| 工程拆分与解耦 | WPF 不再创建旧 WinForms 主窗体，十个功能页拆分，应用层与桌面层入口独立 | 保留兼容用旧源码；未拆成独立程序集 |
| 配置及文件操作 | 配置事务共用预览、锁、版本核对、备份、写后校验、恢复；批量会话及工作区确认绑定到源、目标路径和名称，整组动作另核对成员列表 | 会话/工作区、全量恢复与 profile 双文件操作已有持久恢复记录；仍不是任意多文件断电原子事务 |
| 会话与工作区数据层 | `SessionStoragePaths` 统一索引、会话目录、隔离备份位置；只读目录与标题读取同一索引快照；当前工作区只读取已登记的会话、拒绝过期路径与非法目录键，支持取消。写操作保持既有回滚、跨卷校验并加入进程退出后的恢复记录 | 暂无完整通用会话 repository 与全部写入适配器，不在缺少格式样本时更换持久化结构 |
| MVVM 与主题显示 | Shell、检查页、插件页、会话编辑双栏具备独立可测试状态与取消；主题动效预设、导航滑动、弹窗及按钮卡片反馈，保留五套主题 | 继续逐页提取操作模型；真人高 DPI、各主题与拖动观感还要验证；DWM 材质、新三栏布局属于早期设计方向，未实施 |
| HUD 与桥接 | 旧版能力回退、协商、断连身份校验、请求不重试；审批绑定来源令牌、验证期限；新增整批事件排序校验与重复拒绝，首批历史/已消费审批无法以新序号重放；主窗体桥接探测单飞，关闭后取消回调 | 在线真实 DSH 审批、系统通知投递、跨显示器 HUD 行为；未以 TypeScript 重写全协议 |
| 性能与验收 | 插件检查最多四并行，会话双栏独立取消，屏蔽旧结果；实际 Windows 原生窗口路由、主题、真实跨卷、旧 CLI 和回环测试 | 真实帧率、屏幕阅读器、断电及真人桌面体验尚欠实测 |

P2 新功能（任务中心、完整操作撤销中心、新 CLI 产品）和选型建议（.NET 10、进一步拆独立程序集）没有强行加入本次 1.5.5。保留数据兼容与可运行版本，按风险逐模块继续重构。

### 会话跨文件恢复 journal（已实现）

覆盖批量复制、移动、删除会话、整工作区会话清理、回收站恢复、重链接、同卷/跨卷迁移、完整工作区复制。这些入口会发布多个文件夹并提交工作区索引。journal 随 DSH home 保存在 Toolbox 私有 sidecar 中，锁内先记录索引旧快照与备份位置，再写入每个发布/转存动作的路径及内容指纹，提交索引前先记录拟提交值的精确指纹。正常提交与中断恢复都不能覆盖来源不明的冲突。旧版无 journal 时沿用现有入口。

- 用户重启工具箱后，只有 journal 所属 DSH home、备份根、索引和路径全部核对一致时才允许恢复；其他写操作在未处理恢复记录时停止。
- 索引仍属于旧快照时逆序恢复目录；已成功提交索引时验证目标完好，不再撤销。发现其他索引版本、文件被改动、未知链接或部分跨盘副本时保留所有内容及 journal，供人工处理。
- 未完成且从未发布的暂存副本会保留在 Toolbox 私有暂存目录，不将其当作用户会话或有效交付。正常退出后清理已验证的自有副本。
- 暂不承诺全目录断电原子性。先使用隔离样本验证进程突然停止、重启读取、索引提交后断点、重复恢复、目标冲突和跨卷不完整分支，再扩大适用范围；不在真实用户数据上模拟崩溃。

### 完整备份恢复写前记录（已实现）

完整备份恢复已经预检当前路径、保留安全副本并逐文件校验，但多文件写途中进程退出仍可能留下混合版本。本轮沿用相同的写前记录原则：先保留原始文件及其精确哈希，再记录全部受确认目标、备份版本、旧值和新值，进入写入阶段；全部完成后记录提交。锁与恢复记录将阻止另一个 Toolbox 实例编辑相同 profile 或工作区，定时备份也不能在恢复期间清理必需的源快照。重启后的恢复必须重新核实原备份和当前允许路径，不根据 journal 中的路径盲目写入。所有目标需仍是原值或本次写入的新值；任一冲突会停止并保留安全副本。安全副本仍保留为本地可查记录，不自动丢弃。

### 安全模式配置与恢复记录的写前日志（已实现）

安全模式开启/退出及插件二分同时修改 profile manifest 和安全模式恢复列表。记录应先于任一文件写入，保留两份文件的原始字节及拟提交字节，使用独立完整性校验与同目录原子替换。未提交时仅在两文件均为旧值或本次新值时回滚；已提交时核实最终状态。保留既有旧配置格式和 WinForms 编译器兼容，真实恢复必须退出 DSH。

### 云端续做与完整复验（最终开发检查点，未发布）

笔记本关闭后从原基线 `2522c4d7c2f2a7524ce2cf17da63fffc0abd353b` 恢复了未提交的所有源码和文档。云端仍使用版本 1.5.5，未修改远端或发布产物。实际执行的测试如下：

| 检查 | 云端结果 | 说明 |
| --- | ---: | --- |
| Storage（真实两卷） | 168 PASS / 0 FAIL | Linux `/workspace` 与 `/dev/shm` 设备号不同。既有 13 项跨卷测试与新进程崩溃、恢复、重启、冲突、锁路径等用例全部通过。 |
| 独立 Loopback | 31 PASS / 0 FAIL | 不依赖 WPF，也不连接真实 DSH。 |
| Models（纯模型） | 62 PASS / 0 FAIL | 真实业务源码：PageState 23、Feature 6、Maintenance 10、SessionCommand 13、HUD 10；外部平台进程和日志读取用隔离桩。 |
| JavaScript bridge | 70 PASS / 0 FAIL | 本地桩协议、流式、授权及关闭。 |
| Node profile-host | 3 PASS / 0 FAIL | 只写自动生成的测试 profile。 |
| Windows WPF + Review | 交叉编译成功 | Linux 上 .NET SDK 8.0.408；延续已有 WFAC010 提示。未运行 Windows WPF。 |
| 旧 WinForms | C# 5 / .NET Framework 4.8 参考程序集交叉编译成功 | 0 警告 / 0 错误。未在 Windows 实际启动。 |

三个恢复入口的具体策略：

- **会话编辑。** 活动标记位于 DSH home 的 `.dsh-external-tools/pending-session-edit.json`。每一步移动、转存、发布都先落盘意图及内容指纹；索引提交前记录目标哈希。真实进程退出覆盖发布前后、源目录转存后、索引提交前后、同/跨卷项目归档和发布、完整复制、回收站恢复。发生复制未完成或外部修改等无法安全判断的场景保留原件、恢复记录和冲突数据，阻止其他写入。未封存的暂存内容可能留在工具箱私有目录，不当作用户会话暴露；不要手工删除活跃恢复记录。
- **全量备份恢复。** 先核对快照与允许目标，再可靠保存原始安全副本；profile 和 DSH home 持有互相对应的活动恢复标记。恢复只允许验证过的目标，全部核验为旧值或本次新值才开始回滚。原备份或现有文件冲突时保留证据，禁止定时删除必需的快照。
- **安全模式/配置。** `ProfilePairJournal` 以旧 .NET Framework 兼容的二进制格式和 SHA256 完整性校验记录 `package.json` 和安全模式记录的旧/新精确字节。确认完成后清除标记；中断时先验证两份文件，保存 BOM 和旧字节。WPF 安全模式与旧 WinForms 的安全模式入口都可以显式触发恢复。

保留 DSH 原存储格式、桥接约定和旧发布包。本轮提供崩溃后的**保守恢复能力**，不是对磁盘断电、任意第三方并发修改或其他软件写入的原子保证。旧版客户端不认识新恢复标记，不能在存在标记时回退使用旧版强行操作。

云端阶段仅完成交叉编译及非桌面测试。同步后的 Windows 实测结果见文末。

### 第四阶段：命令与页面状态迁移收尾

| 页面与入口 | 具体实现与验收 |
| --- | --- |
| 会话编辑、工作区、回收站 | 不可变 `SessionCommandPlan` 将选中 ID、源/目标快照、整组成员冻结后只执行一次；`WorkspaceChangePlan` 绑定改名/复制/重链接/迁移命令类型和路径。新页面与旧写入共用 profile 级令牌，不重复启动；写入可以独立完成，旧页面不再收到进度/弹窗。整组成员变化即使数量相同，也在服务内拒绝。13 项纯模型、真实 Storage 确认漂移测试覆盖。 |
| 插件、备份、诊断、日志 | 保留有界并行与可取消读取；npm 合适升级计划在最终确认前冻结版本，备份档位规则独立、确认后复核 profile，读写互斥。6 项 Feature + 23 个 PageState 涵盖相关规则。 |
| Repair、安全模式、Web、重装 | 生命周期门禁和命令身份独立可测：安全模式确认时记录原配置与恢复列表，进程终止确认绑定 PID/启动时间，停止 Web 只作用于已确认的同一托管实例，重装前重新核实已展示安装文件身份及元数据，防止后来启动的 DSH。10 项 Maintenance 回归。 |
| HUD | 会话版本与读取身份拒绝 A→B→A 后旧历史、实时输出不会被过期历史覆盖；任务树和目录刷新受版本约束，审批来源/有效时间/误触/请求替换均核对，关闭后的读取回调丢弃，已确认写入独立收尾。10 项 HUD 纯模型，现有 31 项回环仍通过。 |

各页面业务决定、可测试状态及写入边界已分离，WPF 事件绑定仍保留为视图交互层。未强行采用全新的 MVVM 框架或为追求行数重排稳定的表现代码。

### 未发布的 Windows 实机测试候选

从最终开发工作树按项目现有 Windows x64 自包含单文件发布参数进行本地交叉构建。生成 `dsh-toolbox-1.5.5-dev-candidate.exe`（75,342,083 字节；PE32+ x86-64 GUI；资源版本 1.5.5.0，产品版本 1.5.5），SHA256 `0f6a15f0c0f5655fc5b636d9c7cdbc764b30aaa2bb240f70af8c09e46c746403`。这是测试候选，不是正式 Release，未替换仓库 `releases/`，未推送远端。文件完整性及版本已核验，尚未在 Windows 运行。

原始架构愿景中的技术迁移（独立 Core/Infrastructure 程序集、.NET 10、TypeScript 全协议替换）、P2 新增任务中心和完整撤销中心等未纳入本次范围。本次已经完成已安排的核心数据路径、实际事务安全与页面命令状态迁移；仍保留旧 WinForms 兼容入口及必要的 WPF 视图事件。后续若需要进一步架构拆分，应以清晰业务边界及验证收益为依据，不重写稳定的数据路径。

### 1.5.5 同步后的 Windows x64 验收

同步前核验云端 ZIP 和清单中 100 个文件的 SHA-256。下列结果来自本地源码重建。测试同时隔离 `DSH_HOME` 和 `DSH_TOOLBOX_STATE_DIR`，界面测试额外指定临时 `DSH_PROFILE_DIR`。

| 入口 | 本机结果 | 范围 |
| --- | --- | --- |
| Review.exe | 232 PASS | 主套件含 NTFS 联接、配置恢复和 HUD |
| Storage | 163 PASS | 设置 `DSH_TEST_SECOND_VOLUME` 到另一盘的可写目录，实际使用 D: 和 C:，包含进程退出、重启恢复和冲突。非 Windows 专属链接断言不计入 |
| Review.exe --ui-check | 53 PASS | 五主题、中英文、动效偏好和导航。设置 `DSH_TEST_RENDER=1` 可在当前目录生成 10 张动效设置图 |
| Review.exe --window-check | 35 PASS | 在交互桌面显示主窗，处理调度队列，验证 11 个模块可见且布局尺寸为正，回首页并核对清单原文。使用独立 Application，关闭托盘、桥接轮询和定时备份，正常启动仍启用这些服务 |
| Models | 62 PASS | 纯模型 |
| Review.exe --loopback / 独立 Loopback | 各 31 PASS | 集成及独立回环 |
| JS bridge / Node profile-host | 70 / 3 PASS | 含重定向目录拒写 |

Review 的可选跨卷断言分开验证。沙箱内跨盘迁移、数据与归档核对通过，随后在第 172 项通过后因无法创建 NTFS 联接中止。沙箱外 Review 可创建联接，但对 C 盘测试目录写入被拒，故主套件未设置第二卷。两轮结果不能合计。独立 Storage 跨卷套件完整通过。

.NET 8 SDK 8.0.408 自包含单文件构建通过，保留 WFAC010 高 DPI 清单警告。已检查 x64 GUI PE 头、产品版本 1.5.5、大小 75,344,111 字节，SHA-256 为 `845d1577d5633e91b4ec45266b05df24954f163dcc9fd8d70f840500143d2569`。旧 WinForms 经本机 Framework 编译器编译通过。未启动这两个独立产物，实窗测试由 Review 加载 WPF 主项目。未替换正式发布包。

人工验收请在隔离数据上检查安全模式、会话和备份恢复确认框，拖动 HUD 跨不同 DPI 的显示器，检查吸附、动画帧率与减少动效。真实在线审批和原生 Toast 需另行授权测试 profile 后验证，检查单次响应与重连不重放。

### 1.5.5 桌面预览与动效复测

- 使用 `dotnet publish WpfFunctional.csproj -c Release -r win-x64 -p:IsolatedPreview=true` 生成专用预览。预览 EXE 放在 `app/` 下，启动时使用同级目录 `sandbox/dsh/profiles/desktop` 与 `sandbox/state`，缺清单或存在 profile.txt 时拒绝启动。预览标记只说明初始配置来源，不能隔离系统进程、安装器或用户主动选择的外部路径。正常构建不启用该选项。
- `MotionPreferences.Entry` 决定分批入场时间和距离，WPF 缓动函数放在 MotionEasing.cs。页面先切换再做透明度和位移动画。增强模式使用 360 ms 的基础时长，卡片错开 22 ms，系统关闭动画、高对比度和自动轻量模式仍优先。动效设置显示实际生效档位。
- HUD 可直接打开。离线时可浏览本地记录和调整窗口，发送与审批需要桥接。测试使用无桥接的独立 profile。
- 本轮 Models 64 项、Review --ui-check 53 项、--window-check 40 项通过。实窗覆盖 90% 缩放的标题对齐、隔离配置、离线 HUD 和增强模式切页变换启动。设置 `DSH_TEST_RENDER=1` 后实窗检查会在工作目录输出 overview.png。帧率、主观流畅度及真实在线重连仍待体验。

### 会话搜索与 DSH 菜单联动

CommandPalette.cs 的会话页签在首次打开时后台读取当前 profile 对应的本地索引和标题。SessionDirectory 使用 SessionStoragePaths、SessionEditorService 与 SessionCatalog 限定索引成员。搜索结果属于当前弹窗，关闭时取消读取。SessionLink 保存会话 ID、工作区 ID 和路径。重新定位时核对当前 profile 和索引，异步加载后再次验证工作区归属，使用单条选择并滚动到目标。缺失、重复、变更或存在未发送草稿时停止。筛选和跳转不会调用写入命令。

桥接的浏览器入口为 bridge/lib/client.js，随内嵌资源与两种安装入口交付。Host 通过可选 WebServer 注入注册 owner 操作。菜单由 [DSH 客户端模块](https://github.com/deepseek-ai/deepseek-harness/blob/dsh-v0.4.0-rc.1/docs/subsystems/client-modules.zh.md) 加载。[协议与操作说明](../bridge/README.md#session-link)包含版本及重连限制。BridgeClient 按桥接实例去重，首轮轮询和超出 8 秒的跳转不投递，BridgeService 在 UI 线程再次检查时效。HUD 忽略此事件。

实窗回归通过 SessionLinkChecks 建立两个工作区和四段合成会话，覆盖归档记录、搜索、跨工作区定位、草稿保护和原始索引不变。DSH_TEST_RENDER=1 时额外输出 sessions.png。真实 DSH 的菜单挂载、在线点击和托盘唤醒仍需获授权的宿主联调。

本轮 Windows 实测为 Models 69 项、Review 主套件 239 项、--ui-check 53 项、--window-check 48 项、--loopback 40 项、JS 桥接 79 项通过。独立 Loopback 在构建复制时出现 MSB3030，另一次复制完成后启动时 Loopback.dll 已缺失，原因未确定，独立测试未执行。没有更改安全软件设置。

### 首页与会话阅读、批量整理

- HomeSessions.cs 在首页可见且启用最近会话时异步读取。离开首页、隐藏卡片、配置刷新均清空结果并取消旧请求。HideRecentSessions 仅写入工具箱 window.json，旧配置默认显示。SessionEditorService 从同一索引快照解析工作区和归档状态。SessionDirectory.Recent 按修改时间选择最多三条归属唯一且未归档的日志，选中后才读显式标题。缺标题用 ID 代替，不使用正文回退。点击时沿用 SessionLink 的身份检查。
- SessionEditPage 的阅读模式只允许单选。SessionReader 用只读 FlowDocument 展示最多 30 条用户与助手文本，支持复制 ID，不执行消息内的标记。SessionPaneLayout 决定宽度不足时改用工作区下拉框。批量整理保留双侧多选、拖动和写入确认，摘要显示选择数量与传输方向。返回阅读时清理多选和目标侧选择。未处理草稿阻止视图切换。
- 通过 Models 验证最近记录过滤、模式选择与批量方向。Storage 覆盖归档快照和显式标题隐私。Review --window-check 使用隔离示例验证首页跳转、卡片隐藏、窄屏工作区切换、阅读与整理切换、草稿保护和原索引不变。DSH_TEST_RENDER=1 时输出 overview.png、reader.png、organize.png、sessions.png。

### 2026-12-29：DSH 0.4.1-alpha.1 兼容 + 本地主线收尾

本地 `main` 保留全部重构工作树。工具箱与桥接均为 1.5.5；尚未修改正式发布版本或向远端发布。0.4.1-alpha.1 官方预发行版为兼容目标，0.4.0 系列继续兼容。本轮未升级用户现有 DSH 或安装真实桥接。

| 验证 | Windows 本地结果 |
| --- | ---: |
| Review 主套件 | 255 PASS |
| Storage（D: 与 C: 真实第二卷） | 165 PASS |
| Models | 80 PASS |
| Review --ui-check / --window-check | 53 / 70 PASS |
| 集成 / 独立 Loopback | 各 40 PASS |
| JS bridge | 84 PASS |
| 实际 @deepseek-ai/cordis 4.3.1-alpha.1（DSH 服务用桩） | 3 PASS |
| Node profile-host | 3 PASS |
| 正常和隔离预览 WPF 单文件、旧 .NET Framework WinForms 编译 | 成功 |

原 Codex 运行中曾遇到 C 盘测试目录写入失败及 NTFS 联接权限限制；使用本次可写独立测试目录和正常权限后，最终主套件和真实跨卷套件分别完整通过。未关闭杀毒软件或放宽产品保护。接续时再次实际运行 Cordis、JS bridge 和 Node profile-host，三者均通过。Cordis 测试只加载真实框架并使用隔离的 DSH 服务桩，覆盖插件加载、热重启及卸载，不等同于完整 DSH 客户端联调。

兼容改动：版本支持下限与已核对预发行版分离；安装目录内的复制、迁移和重链接增加二次确认；Auto 审查的整组／不完整请求交回原生 DSH；Cordis 生命周期卸载开始时同步撤下发现信息并取消在途请求。日志分析新增 6 类相关诊断。后续真实 DSH 安装、菜单跳转、在线输入/审批/Toast 和实际 DPI 体验需要在用户授权的测试环境验证。

实际普通构建（Windows x64、PE GUI、版本 1.5.5）及桥接包已在本地单独留存，原正式包不变。SHA-256：普通 EXE `E9E0509E1662AC4E5EC989ED37D6C56FD8E7B22D7170FB313F8E45987D38B863`；桥接 TGZ `3781DD7ED78821D3F3EBAC23B96B0D5E02E015CE4C52BE61E639DDF98199E67F`。WPF 仍有既有 WFAC010 高 DPI 清单警告。

## 本地主线开发记录（2026-12-30）

- 标题栏通过 BridgeManagement 打开 BridgeCenterWindow。服务发现独立于当前安装目录，在线状态不证明宿主正在使用该配置。BridgeCenterRules 判断可执行操作，BridgeCenterOperations 在确认后和安装写锁内复核路径、配置与插件指纹。替换配置前再检查进程和安全模式。普通插件目录不能当作联接卸载。
- FullBackupService.PreviewRestore 只读生成差异，标明新增、覆盖、相同、插件启停和顺序、会话及工作区影响。预览绑定清单、配置、源和目标，提交时重新核对。ProfileRestorePlan 绑定旧配置和快照文本。RestoreReviewModel 负责筛选，RestoreReviewWindow 共用两种预览，筛选不改变恢复范围。沿用原恢复记录与回滚机制，磁盘格式不变。
- AboutPage 使用两位开发者公开 GitHub 头像的本地资源（Akivelli 与 Youreger），打开页面无需联网。Shell 的 Notices 同时只展示一条右下角提示，切换模块清除，保留独立的确认窗与恢复门禁。
- Windows 隔离验证通过 Models 95 项、Storage 176 项（含 C/D 跨卷）、Review 260 项、集成回环 40 项、界面检查 59 项、实窗 77 项。Node 20 和 24 桥接各 84 项，Cordis 桩与 profile-host 各 3 项。旧 WinForms 和 WPF 隔离单文件编译成功，保留 WFAC010 警告。
- 独立 Loopback 本轮两次构建均在复制 Loopback.dll 时出现 MSB3030，原因未确定，未执行独立套件。未更改安全软件。未联调真实在线 DSH、审批、系统通知或人工跨屏 DPI 和帧率。本轮未发布。

## Preview 1 发布验证

桥接安装和管理共用 BridgeReleaseVersion。同一主、次、修订版本内按 preview、rc、稳定版排序，序号按数字比较，无法识别时拒绝自动替换。预发布标签为 preview1，构建使用正常自包含 WPF 配置，禁用隔离演示入口。

本次 Windows 重建通过 Models 101 项、Review 260 项、界面 59 项、实窗 77 项、集成和独立 Loopback 各 40 项。此前独立构建的 MSB3030 本次未复现。Node 20 和 24 桥接各 84 项，Cordis 和 profile-host 各 3 项通过。实窗基于隔离数据，尚未覆盖真实 DSH 在线审批、原生通知和人工跨屏 DPI 验证。
