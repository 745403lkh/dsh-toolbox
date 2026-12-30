# DSH 工具箱

[English](README.en.md) · [下载稳定版 Windows x64](https://github.com/Akivelli/dsh-toolbox/releases/latest) · [1.6.0-preview.1 发布说明](docs/RELEASE-1.6.0-preview.1.md) · [更新日志](CHANGELOG.md)

DSH 工具箱是 DeepSeek Harness 的独立诊断与修复工具。即使 DSH 无法启动，也可以检查日志、停用插件、进入安全模式或恢复配置。基础功能无需安装桥接插件。

> **1.6.0-preview.1** · [界面指南](docs/UI-1.5.0.md) · 工具箱与桥接插件版本统一。下载单文件 EXE 即可使用；实时会话、通知和在线设置可通过顶部桥接状态离线安装内置插件。

## 开发版体验

- 点击标题栏的桥接状态进入管理中心，分别查看在线能力和本地安装。离线时可打开 HUD，修改插件前请退出 DSH。
- 在「备份恢复」的时间线或配置历史中点击「查看差异」。可按类别和关键词筛选。筛选只影响显示，恢复仍作用于整个所选快照。文件一致时只提供关闭按钮。
- 关于页提供 [Akivelli](https://github.com/Akivelli) 和 [Youreger](https://github.com/Youreger) 的主页、项目链接和版本信息复制。复制内容不含本地路径。
- 轻提示在右下角显示，悬停暂停，点击关闭。切换模块会清除旧提示。

## 快速开始

1. 从最新正式版下载并运行 Windows x64 单文件 EXE。首页显示 DSH 进程数、配置备份数和安全模式状态。需要悬浮窗、通知或在线设置时，点击顶部桥接状态并离线安装。
2. 打开 **一键诊断**，先查看错误、警告和处理建议。
3. 如果 DSH 无法启动，尝试 **安全模式**。若能正常启动，回到 **插件控制** 逐个启用插件排查。
4. 在 **备份恢复** 中选择备份范围、估算大小并创建备份。恢复备份或修复会话前请退出 DSH。

> 程序未签名。运行前请确认下载来源，并核对发布页提供的 SHA-256。诊断在本机进行。

在「切换会话 → 未分组」中查找未归入现有工作区的普通会话。也可以在「会话编辑 → 检查未分组」按标题、路径或 ID 搜索。原目录缺失或归属不明确的记录仅供查看。退出 DSH 后勾选需要恢复的项目，标有「重建工作区」的会话会按原目录重新建组。工具箱先备份索引，保留日志和归档状态。

## 界面预览

在 **设置 → 外观与布局 → 工具箱主题** 中切换外观。

![蓝鲸娘](docs/preview-zh.png)

![一键诊断（演示数据）](docs/ui-whale-diagnose-small.png)

<details>
<summary>蔚蓝档案</summary>

![蔚蓝档案](docs/preview-ba-zh.png)

</details>

<details>
<summary>方块像素</summary>

![方块像素](docs/preview-mc-zh.png)

</details>

<details>
<summary>原版</summary>

![原版](docs/preview-classic-zh.png)

</details>

<details>
<summary>深色</summary>

![深色](docs/preview-dark-zh.png)

</details>

## 悬浮窗与通知

悬浮窗可以在使用其他应用时显示 DSH 会话进度。

- 实时显示当前会话的 assistant 文本流、思考过程、工具调用（名称 + 参数）和结果；「我发送的内容 / 思考 / 工具调用 / AI 输出」可分别配色，并可在 HUD 设置里开关隔行区分和折叠工具参数与结果
- 悬浮窗和「会话编辑」共用输入框。单选会话后可输入 `/` 搜索命令和技能，用「＋」、粘贴或拖放添加图片和文件（最多 8 个，共 12 MiB），也可切换权限、模型和思考强度，点击上下文百分比查看用量。模型选择会按 DSH 的行为同步保存为默认值。
- Enter 或 ↵ 按默认方式发送，Shift+Enter 换行，Ctrl+Enter 插话。草稿和附件在当前面板内按会话保留。若已安装旧版桥接，请从顶部桥接菜单选择「用内置版本修复」并重启 DSH。
- 等待授权时弹 Windows 系统通知（Toast），带「查看并确认 / 拒绝」按钮。允许前需核对工作区、会话和完整命令，缺少命令时由 DSH 处理。此功能需要当前源码配套的桥接插件；约 12 秒没人处理会自动交回 DSH 的桌面弹窗
- 悬浮窗内可核对工作区、会话和完整命令，然后直接选择「仅允许本次」或「拒绝」。无法核实工作区时请回到 DSH 确认
- 任务完成和授权通知使用不同的 Windows 提示音，DSH 在后台时任务栏图标闪烁三次。点击通知正文或授权通知的「打开 DSH」可回到 DSH 窗口
- **DSH 里任意对话**的授权请求与完成都会提醒，不限于悬浮窗当前显示的会话
- 桥接连接是应用级的：只要工具箱进程还在（窗口或托盘后台），关掉悬浮窗也照常弹通知、处理授权；通知开关在左侧「设置」里
- 悬浮窗可拖边调大小/全屏；快捷键在总览「悬浮窗 HUD」页里调整（默认 `Ctrl+Alt+H` 显示/隐藏）
- 首页「打开悬浮窗」卡片直接启动悬浮窗。点卡片右侧或悬浮窗右上角的齿轮可调整外观和快捷键，通知开关在「设置」中。
- 总览页（空白处或卡片上）右键 →「选择壁纸图片…」设置主页壁纸，右键可「移除壁纸」
- 右上角 × 最小化到托盘（后台继续接收通知）；左侧「设置」下面的「退出」才真正退出

### 安装桥接插件

推荐：运行工具箱，点击顶部「桥接插件」状态，选择离线安装、更新或修复；保存会话后重启 DSH。也提供 [独立桥接包](https://github.com/Akivelli/dsh-toolbox/releases/latest) 供手动安装。如果已有手动安装的普通目录，工具箱不会覆盖；可先通过 DSH 自身的插件管理器处理。需要从源码安装时，请先退出 DSH，再在对应版本仓库根目录运行：

```powershell
powershell -ExecutionPolicy Bypass -File .\bridge\install.ps1
```

脚本会备份配置，在当前配置的 `node_modules` 中创建目录联接，并更新 `package.json`。安装完成后重启 DSH。从首页打开 **悬浮窗 HUD**，或运行 `dsh-toolbox-1.6.0-preview.1.exe --hud`。使用脚本安装的插件可通过 `bridge\uninstall.ps1` 卸载。

## 为什么需要它

插件能增强 DSH，也能让 DSH 起不来。一旦 DSH 打不开，设置、插件页、插件管理器都用不上。

工具箱直接读写 profile 文件，不依赖 DSH 运行时：

```
<profile>/package.json          → dsh.profile.bundles / dependencies
<profile>/cordis.patch.yml      → 用户 patch 层
<profile>/.dsh-external-tools/  → 备份、安全模式记录、操作日志
```

它能做的事情：

| 场景 | 工具里的动作 |
| --- | --- |
| 怀疑插件导致 DSH 起不来 | **修复 → 安全模式**：只保留 `dsh-base` / `dsh-web-app`，其余 bundle 临时移出启动列表；随时可退出恢复 |
| 某个插件明确有问题 | **插件**页选中后禁用；写入前备份、写入后校验 |
| 改坏了 `cordis.patch.yml` | **修复 → 重置 cordis.patch.yml**：先备份，再写回 `[]` |
| 依赖丢失 / `node_modules` 损坏 | **修复 → 打开终端修依赖**：在 profile 目录执行 `pnpm install --prefer-offline` |
| 卡死进程残留 | **首页/修复 → 结束 DSH 进程** |
| 想回到之前能用的数据 | **备份恢复**：按配置/标准/完整/仓鼠/自定义备份，支持从历史清单恢复；恢复前为配置生成安全副本 |
| 不知道哪里坏了 | **诊断**：检查 JSON、bundle 列表、依赖、patch、日志、进程；**日志**页可做智能分析 |
| 会话打不开 / 对话消失 / 顺序错乱 | **修复工具 → 会话打不开 / 对话消失 / 顺序错乱**：按工作区、会话选择，先检查再修复；修正 seq 断号/错位、投递记录和无效的 turn/step，原日志自动留 `.bak-时间` 备份，修复后按 DSH 规则复验；同一页可从任意 `.bak-时间` 备份一键恢复 |
| 需要给别人排查 | **诊断 → 导出诊断报告**，WPF 版导出文本。旧 WinForms 版导出含配置和日志的 ZIP，分享前请检查敏感信息。 |

---

## 桌面界面

**插件控制** 支持在右侧预览和详情窗口阅读 Markdown。README 最多预览 7,000 个字符，可选中文字或复制摘要原文。图片默认只显示说明，打开外部网页前会显示地址并请求确认。

**最近会话** 首页按日志修改时间显示最多三条未归档会话。点击卡片直接进入阅读。没有显式标题时只显示 ID。使用旁边的眼睛按钮可隐藏卡片，工具箱会记住选择。

**阅读与批量整理** 阅读时单击切换会话，可以选取消息文本或复制会话 ID。宽窗口显示工作区、会话列表和消息三栏，窄窗口用下拉框切换工作区。批量整理时可以从任意一侧多选，核对下方的数量及来源 → 目标后再执行操作。回到阅读会清除多选。请先处理未发送的草稿再切换视图。

**查找会话** 在首页点击「查找会话」，或用 Ctrl+K → 会话。输入标题、工作区名或 Session ID 可跨工作区查找，空搜索显示最近修改的会话，最多 60 条。按 Enter 或双击定位到会话编辑页。此功能离线可用。使用支持菜单的新版桥接时，也可在 DSH 会话行或标题的菜单点「在 DSH 工具箱中查看」。工具箱需已启动，详见[菜单联动与兼容性](bridge/README.md#session-link)。

**会话编辑** 支持按全部会话、未归档或已归档筛选，与标题/ID、修改日期组合使用；两侧列表及阅读模式同步筛选，已归档会话显示标记。筛选只读取 DSH 索引，不改变归档状态。

工作区卡片悬停、键盘聚焦和拖动目标均使用当前主题的高亮颜色，卡片保持原位。松手仅选定源和目标，合并或复制需要单独操作。

**自定义常用工具**　点 **总览 → 常用工具 → 自定义**，主页会展开全部工具。拖动卡片时，其余卡片会滑动让位，空位就是松手后的落点。跨区拖动可增删工具，拖出编辑区松手或在拖动中按 Esc 可撤销本次拖动。关闭动画后仍会实时预览。也可以点 **＋** 添加、点 **−** 移除，卡片右侧的加减号跟随当前主题。选中常用工具后可用 Ctrl + 方向键调整位置。点 **✓ 完成** 保存，点 **取消** 或按 Esc 放弃修改。**恢复默认** 会重新选中最初的六项，点完成后生效。

卡片悬停时显示用途。最近使用单独显示，不改变常用工具的顺序。布局保存在本机的 `%LOCALAPPDATA%\dsh-toolbox\home-tools.json`，设置了 `DSH_TOOLBOX_STATE_DIR` 时使用该目录。

在 **设置 → 外观与布局 → 工具箱主题** 中选择蔚蓝档案（BA）、原版、方块像素（MC）、蓝鲸娘（DeepSeek）、深色或跟随系统。选择会在本机保存。MC 主题使用深木纹侧栏、浅石材卡片和低饱和像素图标，所有贴图都内嵌在单文件 EXE 中。首页是模块卡片网格，点卡片进入独立模块；每个模块顶部有 **← 返回**。

- **插件控制**：全部 bundle，可筛选、双击切换；显示插件名称（包名在 tooltip），底部可 **查看详情 / 更新插件 / 打开目录**；更新走 npm registry，先备份 package.json；本地 link 和官方内置插件不走 npm 更新。
- **安全模式**：只保留核心 bundle，判断是不是插件导致 DSH 起不来；也包含 patch 重置和进程操作。
- **备份恢复**：全量备份五档（配置/标准/完整/仓鼠/自定义），可备份会话、附件、插件数据、工作区和 `link:` 源码；默认目录 `%LOCALAPPDATA%\dsh-external-tools\full-backups`；保留原有 `package.json` 备份与恢复。
- **一键诊断**：profile/JSON、bundle 列表、依赖、patch、日志、进程；每条带级别和建议，可复制或导出文本报告。
- **日志分析**：列出 `hub.log`、`~/.dsh/logs/*.log` 等；查看尾部 500 行；**智能分析**常见报错。
- **Web 端 DSH**：启动独立的 `web` profile。使用 DSH 自带 CLI 的绝对路径（`DeepSeek Harness.exe + lib/bin.js web --port 0`）启动，不依赖 PATH 或 `DSH_*` 环境变量；web 与 desktop 的插件、设置、会话隔离。
- **修复工具**：会话日志检查与修复（工作区/会话选择、预览、备份、复验、从 `.bak-时间` 备份恢复）、pnpm 依赖修复、配置/日志/工具目录、切换 profile。
- **重装 DSH**：只打开官方安装包，不自动卸载/静默安装。优先使用 `%LOCALAPPDATA%\@deepseek-aidsh-desktop-updater\installer.exe`，找不到时弹出文件选择。
- **关于**：便携版说明、版本、路径、受保护列表、许可。

### 动效与隔离试用

在「设置」中可以关闭动效，或选轻量、标准、增强档。Windows 关闭动画或启用高对比度时，工具箱直接显示最终状态；自动模式在远程桌面或无硬件加速时只用轻量动效。

开发或试用时，可同时指定 `DSH_HOME`（测试数据根目录）与 `DSH_TOOLBOX_STATE_DIR`（工具箱测试状态目录）。后者让“上次选中的配置”与日常使用分开；仅修改 `DSH_HOME` 不等同于完整隔离。详见[架构和验证记录](docs/ARCHITECTURE.md)。

### 操作中断后的恢复

如果上次配置、会话编辑、工作区迁移或全量备份恢复未完成，工具箱会暂停有关写入操作，提示先退出 DSH 并在安全模式、会话编辑或备份恢复页面检查上次操作。

恢复会核对旧索引、当前文件、备份和本次写入指纹；状态明确时恢复原状或确认已经提交，检测到其他改动时保留文件和恢复记录，不盲目覆盖。不要为了继续操作而手动删除恢复标记。对于复制未完成的临时内容或其他无法自动判断的情况，先保留现场和原备份。

### 语言

在 **设置 → 语言** 中选择跟随系统、简体中文或英文。切换立即生效。两种语言的资源均已内嵌。

### 图标

- 以 DeepSeek 鲸鱼图标为底，重着色为浅蓝/深蓝，右下角加小齿轮徽章。
- 避开深红、深绿、纯黑；提供 16/24/32/48/64/128/256 多尺寸 ICO。
- `src-exe/make-icon.ps1` 可从 `whale-base.png` 重新生成图标；构建时若 `app.ico` 缺失会自动调用。

### DSH 版本校验

- 重构版为当前开发主线。启动时读取 `DeepSeek Harness.exe` 的文件版本，保留 0.4.0 系列兼容，新增 [0.4.1-alpha.1](https://github.com/deepseek-ai/deepseek-harness/releases/tag/dsh-v0.4.1-alpha.1) 接口适配。后续预发布、正式版和仅能识别为 0.4.1.0 的版本暂显示“版本较新（未验证）”，仍可使用。
- 工作区复制、迁移、重新关联的目标若位于检测到的 DSH 安装目录内，写入前会再次确认。更新 DSH 可能替换该目录，建议把项目放在其他位置。
- 「日志分析」区分自动审查拒绝、同组调用停止、用户拒绝、审查服务失败及 Auto 预设不可用。整组审批请在 DSH 内处理，详见[桥接说明](bridge/README.md)。
- 版本不匹配：启动弹窗提示，**重装入口禁用**；Web 端仍可尝试启动。
- 未找到 DSH：启动弹窗提示；**重装仍可用**（正好用来安装），Web 端不可用。
- DSH 路径依次从 `DSH_NODE_EXECUTABLE`、卸载注册表的 `InstallLocation`、常见安装目录查找；独立 EXE 从资源管理器启动也不依赖当前 shell 环境。
- 版本号同时显示在 EXE 底部和“关于”页。

### 模块化扩展

WPF 主页在 `HomeTools.cs` 中定义可选工具和默认顺序。新增入口时，在 `PageFactory.cs` 中注册页面，为侧栏和主页添加对应图标，并在 `Strings.zh.xaml` 和 `Strings.en.xaml` 中补充卡片标题和提示。工具名转为小写后应与页面 ID 一致。

### 智能日志分析

离线规则匹配，不是模型调用。常见模式与建议：

| 日志特征 | 判断 | 建议 |
| --- | --- | --- |
| `Cannot find module` / `ERR_MODULE_NOT_FOUND` | 依赖/插件文件缺失 | `pnpm install`；仍失败时安全模式 |
| `ERR_PACKAGE_PATH_NOT_EXPORTED` / `ERR_REQUIRE_ESM` | 插件模块格式不兼容 | 更新/回退插件，安全模式确认 |
| `SyntaxError` / `Unexpected token` | 插件代码语法错误 | 安全模式，逐个启用最近插件 |
| `EADDRINUSE` / `address already in use` | 端口被占用 | 结束卡死 DSH 进程 |
| `EACCES` / `EPERM` | 权限或文件被拒绝 | 关闭重复实例/占用程序，检查目录权限 |
| `ENOENT` | 文件/目录不存在 | 修依赖；插件目录丢失时禁用/恢复备份 |
| `YAMLException` / `bad indentation` | `cordis.patch.yml` 损坏 | 重置 patch 层（先备份） |
| `EJSONPARSE` / `is not valid JSON` | JSON 配置损坏 | 恢复 package.json 备份 |
| `JavaScript heap out of memory` | 内存不足 | 减少会话/插件，重启 |
| `ECONNREFUSED` / `ENOTFOUND` / `ETIMEDOUT` | 网络或模型接口不可达 | 检查网络/代理/API 地址 |
| `401` / `invalid api key` | 认证失效 | 重新登录/更新 Key |
| `429` / `rate limit` | 限流 | 稍后重试或降低并发 |
| `GPU process` / `GLES` / `Vulkan` | 图形初始化失败 | 更新驱动，禁用硬件加速 |
| `Segmentation fault` / `FATAL ERROR` | 进程崩溃 | 更新/重装 DSH，安全模式 |
| `ERR_DLOPEN_FAILED` / `NODE_MODULE_VERSION` | 原生模块 ABI 不匹配 | `pnpm rebuild` / 重装插件 |
| `UnhandledPromiseRejection` / `TypeError` | 插件异步/运行时异常 | 安全模式，更新插件 |

规则在 `src-exe/LogAnalyzer.cs`，可以继续加。分析会显示命中次数、文件、时间和一段样本；不会自动执行修复。

---

## 命令行后备

主入口是 EXE；命令行适合脚本，或者 EXE 无法启动时。

```text
dshx.cmd status  [--profile <名称|目录>] [--json]
dshx.cmd list    [--profile <名称|目录>] [--json]
dshx.cmd disable [插件名] [--profile <…>] [--force] [--json]
dshx.cmd enable  [插件名] [--profile <…>] [--json]
dshx.cmd backups [--profile <…>] [--json]
dshx.cmd where   [--profile <…>]
```

- 默认插件名：`dsh-external-tools`。
- 默认 profile：`%DSH_PROFILE_DIR%`；否则 `%DSH_HOME%\profiles\desktop`；再退回 `%USERPROFILE%\.dsh\profiles\desktop`。
- DSH 正在运行时默认拒绝写入（退出码 2），避免和运行中的实例互相覆盖；`--force` 可跳过。
- 写入前备份到 `<profile>\.dsh-external-tools\backups\`，写入后重新读取校验。
- 受保护插件拒绝禁用（退出码 3）。
- 即使 `package.json` 损坏或缺失，也可用 `dshx.cmd backups --profile <目录> --json` 查看配置备份。恢复前先退出 DSH，保留当前文件并核对备份来源。
- 配置写入若提示文件已变化，请重新读取后再操作。如提示保留了 `.previous` 文件，请先比较两份内容。工具目录或备份目录为链接时，先核对实际指向，避免误改其他目录。

---

## 安全设计

1. **只改目标字段**：`dsh.profile.bundles`，或重置 `cordis.patch.yml`。依赖、其他配置、插件目录不动。
2. **写前备份、写后校验**：备份保留最近 10 份；写入后重新解析并确认目标状态。
3. **受保护插件**：`@deepseek-ai/dsh-base`、`dsh-web-app`、`dsh-sdk-app`、`dsh-sdk-minimal`、`dsh-headless`、`dsh-acp-app`、`dsh-plugin-manager` 拒绝禁用。
4. **DSH 运行中默认拒绝写入**：EXE 和 CLI 都会先检查 `DeepSeek Harness` 进程；允许强制写入的操作需要逐次确认。
5. **页面接口只接受本机请求**：自定义请求头、回环 Host、同源 Origin；无 CORS；请求体上限 64 KiB。
6. **不注册 Agent 工具**：启停/安全模式是用户动作，避免模型获得“关掉任意插件”的能力。
7. 日志分析在本机完成。HUD 使用本机回环通信，主动更新插件或安装依赖会访问配置的包仓库。

---

## 构建 EXE

开发前请阅读[架构与迁移指南](docs/ARCHITECTURE.md)，了解主程序、旧版入口、数据操作边界和回归测试。

Windows x64 主程序使用 .NET 8 SDK。首次构建需还原 NuGet 依赖，发布后只需 `publish/DshExternalTools-WPF.exe`。

```powershell
dotnet publish WpfFunctional.csproj -c Release -r win-x64 --self-contained true -o publish
```

以下脚本仅构建旧版 WinForms，不包含 WPF、HUD、全量备份与会话修复。`src-exe/build.ps1` 使用 Windows 自带的 .NET Framework 编译器，不需要 .NET SDK、Node 或 DSH：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\src-exe\build.ps1
```

- 源文件：`Program.cs`（profile/备份/安全模式/自检）、`MainForm.cs`（模块壳）、`Ui.cs`（视觉基础/字体）、`ModuleIcon.cs`（线性图标）、`ModuleCard.cs`（卡片/状态控件）、`DshEnvironment.cs`（版本/Web/安装包）、`L.cs` + `L.en.cs`（中英资源）、`Modules/*.cs`（各工具模块）、`LogAnalyzer.cs`（日志规则）。
- 输出：根目录 `dsh-external-tools.exe`。
- 图标：`src-exe/app.ico`（缺失时由 `make-icon.ps1` 从 `whale-base.png` 生成多尺寸图标）。
- 自检：

  ```powershell
  .\dsh-external-tools.exe --self-test "C:\Users\<user>\.dsh\profiles\desktop" --out .\self-test.json
  ```

- 无界面诊断：

  ```powershell
  .\dsh-external-tools.exe --diagnose "C:\Users\<user>\.dsh\profiles\desktop" --out .\diagnose.json
  ```

- 界面预览（开发用，输出 Win11 风格窗口）：

  ```powershell
  .\dsh-external-tools.exe --ui-preview .\ui.png 0
  ```

---

## 已知限制

- **Windows x64** 的单文件主程序基于 WPF，已内置 .NET 8 运行时。旧版 WinForms 才需要 .NET Framework 4.x。命令行后备使用 PowerShell。
- **配置类修改需重启 DSH**：不热卸载插件。
- **会话数据库/缓存损坏**：目前只提示，不自动删除；请先备份 profile 再手动处理。
- **日志分析是启发式**：命中常见错误模式，不覆盖所有堆栈；最终以完整日志和复现为准。
- **安全模式只保留 base/web-app**：会临时停用所有可选官方 bundle 和第三方插件；退出时恢复。
- **EXE 未签名**：首次运行可能有 SmartScreen/杀毒提示。
- **界面验收**：已用 `--ui-preview` 逐页检查 1060×720 布局与按钮；不同 DPI/系统主题下仍建议实际打开确认。

---

## 目录结构

```
dsh-toolbox/
├─ WpfFunctional.csproj   # 桌面主程序项目
├─ package.json
├─ cordis.patch.yml
├─ index.js                 # DSH Host：同源接口

├─ lib/
│  ├─ profile.js            # profile 读写/备份/校验
│  ├─ routes.js             # 同源 HTTP 接口
│  └─ open.js               # 打开 EXE/目录/README
├─ WpfFunctional.csproj     # Windows 主程序
├─ PageFactory.cs           # WPF 页面路由
├─ src/
│  ├─ Application/          # 配置上下文与恢复计划
│  └─ Desktop/              # WPF 交互、通用控件和功能页
├─ src-exe/
│  ├─ Program.cs            # profile/备份/安全模式/自检/诊断
│  ├─ MainForm.cs           # 模块壳：首页卡片 + 模块视图
│  ├─ DshEnvironment.cs      # DSH 版本校验/Web 启动/安装包定位
│  ├─ L.cs                   # 中英资源/系统默认语言
│  ├─ L.en.cs                # 内嵌英文词典
│  ├─ whale-base.png         # DeepSeek 鲸鱼图标底图
│  ├─ make-icon.ps1          # 多尺寸鲸鱼+齿轮图标生成
│  ├─ ToolModule.cs         # 工具模块基类
│  ├─ Ui.cs                 # 极简视觉基础（按钮/卡片/列表）
│  ├─ ModuleIcon.cs         # 线性图标
│  ├─ ModuleCard.cs         # 首页卡片/状态控件
│  ├─ Modules/
│  │  ├─ PluginModule.cs
│  │  ├─ SafetyModule.cs
│  │  ├─ BackupModule.cs
│  │  ├─ DiagnoseModule.cs
│  │  ├─ LogModule.cs
│  │  ├─ WebModule.cs
│  │  ├─ RepairModule.cs
│  │  ├─ ReinstallModule.cs
│  │  └─ AboutModule.cs
│  ├─ LogAnalyzer.cs        # 常见日志规则
│  ├─ build.ps1             # 无 SDK 构建脚本
│  ├─ app.manifest
│  └─ app.ico
├─ bin/
│  ├─ dshx.cmd / dshx.ps1   # 命令行后备
│  ├─ disable-self.cmd
│  └─ enable-self.cmd
├─ locale/{zh,en}.json
├─ icon.svg
├─ README.md
└─ README.en.md
```

---

## 仓库

- GitHub：https://github.com/Akivelli/dsh-toolbox
- 更新日志：[CHANGELOG.md](CHANGELOG.md)
- 发布说明：[docs/RELEASE-1.6.0-preview.1.md](docs/RELEASE-1.6.0-preview.1.md)
- 发布步骤：[docs/RELEASING.md](docs/RELEASING.md)

## 许可

Markdown 解析使用 [Markdig](https://github.com/xoofx/markdig)，遵循 [BSD-2-Clause 许可](markdig-LICENSE.txt)。

MIT。见 [LICENSE](LICENSE)。
