# DSH 工具箱 Windows 验收与预览版记录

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

桥接安装和管理共用 BridgeReleaseVersion。稳定版和 RC 仍使用 SemVer；技术预览版不带三位数版本号，使用 `previewN`（如 `preview1`，界面显示 `Preview 1`），预览之间按序号比较；因为下个版本号尚未确定，技术预览与 SemVer 版本互切时按替换处理。无法识别的版本拒绝自动替换。预发布标签为 `preview1`，构建使用正常自包含 WPF 配置，禁用隔离演示入口。

本次 Windows 重建通过 Models 101 项、Review 260 项、界面 59 项、实窗 77 项、集成和独立 Loopback 各 40 项。此前独立构建的 MSB3030 本次未复现。Node 20 和 24 桥接各 84 项，Cordis 和 profile-host 各 3 项通过。实窗基于隔离数据，尚未覆盖真实 DSH 在线审批、原生通知和人工跨屏 DPI 验证。
