# 发布步骤 / Releasing

## 目录约定

只在 **`releases/<当前版本号>/`** 保留最新一套构建产物。示例目录如下。

```
releases/
  1.3.2/          dsh-toolbox-1.3.2.exe
```

`releases/` 已写进 `.gitignore`，不进入 git 历史；git 只跟踪源码和文档。
旧的 `publish*/`、`bin/x64`、`obj/` 是构建中间产物，打包后即可删除；不要再把同一份 EXE 复制到工作区根目录。

## 步骤

1. 仅在用户明确要求正式发布 Release 时修改版本号。日常编译、测试及准备发布包沿用当前版本。正式发布时同步以下文件。
   - `src-exe/Program.cs`：`Version`、`DisplayVersion`、程序集版本
   - `WpfFunctional.csproj`：`AssemblyVersion`、`FileVersion`（稳定版和 RC 同步 `Version`；技术预览版省略 `Version`，版本由程序集属性和包清单的 `previewN` 提供）
   - `package.json`、`bridge/package.json`、`bridge/lib/index.js`、`BridgeClient.cs`：工具箱、桥接包、运行时与版本检查保持一致
   - `bridge/README.md`
   - `Strings.zh.xaml` / `Strings.en.xaml`：标题、页脚、关于页版本
   - `README.md`、`CHANGELOG.md`、`docs/RELEASE-<version>.md`

2. 构建 WPF 单文件（先输出到临时目录，校验通过后替换）：

   ```powershell
   $version = (Get-Content -Raw package.json | ConvertFrom-Json).version
   dotnet publish WpfFunctional.csproj -c Release -r win-x64 --self-contained true `
     -p:Platform=x64 -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
     -p:DebugType=None -o "_local\publish-$version"
   ```

3. 整理 `releases\<version>\`：
   - 主程序改名为 `dsh-toolbox-<version>.exe`
   - 放 `启动-<version>.cmd`、`README.md`、`LICENSE-MIT.txt`、`dotnet-LICENSE.txt`、`dotnet-ThirdPartyNotices.txt`、`markdig-LICENSE.txt`
   - 删除 `publish*/`、`bin/x64`、`obj/`，避免重复占空间
   - 核对新产物版本、SHA-256 和配套文件后，更新发布说明与校验清单，删除旧构建、过期版本目录和临时产物。构建失败则保留上次可用产物。

4. 运行检查（从资源管理器启动）：
   - 首页、插件、安全模式、备份恢复、修复工具、诊断、日志、关于能打开
   - 修复工具 →「会话打不开 / 顺序错乱」：能列出工作区和会话，检查后能修复并生成 `.bak-时间`
   - 备份页能估算大小并生成一份配置快照
   - 中英文切换正常
   - 退出 DSH 后修复一次真实会话，确认 DSH 能重新打开

5. 发布物：
   - 在仓库根目录用 Node 20（最低版本）和 24（工作流版本）运行 `node bridge/test/harness.mjs`，再用 .NET 8 运行 `dotnet run --project tests/Loopback`。两项均使用回环 HTTP 和临时数据，可在 Linux 运行。
   - Linux 可用 `dotnet build tests/Review.csproj -c Release -p:EnableWindowsTargeting=true` 交叉编译。Windows x64 上保存会话并正常退出 DSH 后运行 `dotnet run --project tests/Review.csproj` 和 `pwsh -NoProfile -File tests/cli.ps1`。遇到写入保护应停止并记录，禁止强制结束 DSH 或跳过保护。`--bridge-only` 仅覆盖离线安装、修复和卸载。
   - 用测试 profile 从顶部菜单离线安装，启动 DSH 后核对状态、HUD 中文输入、在线设置与授权通知。等待授权时关闭通知，确认请求立即交回 DSH，旧通知不再生效。重启宿主后检查重连，完成后退出 DSH 再卸载。
   - 在 bridge 目录执行 `npm pack --pack-destination ../releases/<version>`，核对包内 manifest 及运行时版本和 EXE 一致。
   - GitHub Release 上传单文件 `dsh-toolbox-<version>.exe` 和配套 `dsh-toolbox-bridge-<version>.tgz`
   - 同时保留 `LICENSE-MIT.txt`、`dotnet-LICENSE.txt`、`dotnet-ThirdPartyNotices.txt`、`markdig-LICENSE.txt`
   - 预发布包默认只做本地测试。用户明确要求发布技术预览时，从 preview 分支指定提交创建 GitHub Pre-release，使用独立标签，不设为 Latest，不发布到 npm。

6. GitHub Release（稳定版或已授权的预发布版）：
   - 稳定版使用 `v<version>`（SemVer）。技术预览版统一不带三位数版本号：标签使用 `preview1`，附件后缀与包清单版本使用 `previewN`，界面使用 `Preview N`。预览之间按序号比较，与稳定版/RC 互切时按替换处理。
   - 说明使用 `docs/RELEASE-<version>.md`，保留中文 / English 两段

7. 不提交：
   - `bin/`、`obj/`、`publish*/`、`releases/`、`_local/`、临时截图、npm 缓存
   - 本机 profile 路径或 token

## 数据恢复回归

在仓库根目录运行以下命令。使用临时 profile，不需要真实 DSH。运行 PowerShell 测试前请确认 DSH 已退出，保留进程保护。

```powershell
dotnet run --project tests/Storage
node --test tests/profile-host.mjs
pwsh -NoProfile -File tests/cli.ps1
pwsh -NoProfile -File tests/cli-recovery.ps1
```

- `Storage` 直接编译备份、定时任务、会话编辑和迁移服务，使用临时数据、真实 zstd 日志及测试用的版本、状态目录和 DSH 进程计数。覆盖自定义范围、最后一个文件取消、写入权限不足、工作区 v2/v3、目标冲突、索引变动和链接拒绝。子进程模拟两个实例同时执行计划，以及删除会话移入回收站后、写索引前进程退出。Linux 符号链接和权限测试不能替代 NTFS 联接和 ACL 验收。
- `profile-host.mjs` 从根包的 `apply` 注册 HTTP 接口，验证启用、重复提交和重定向到其他目录的备份路径。它与 `bridge/test/harness.mjs` 覆盖不同入口。
- CLI 测试检查临时配置、备份、退出码和 JSON。新版 PowerShell 可使用 `System.Text.Json.Nodes` 保留未编辑字段。Windows PowerShell 5.1 仍使用旧的 JSON 转换路径，需另做兼容性检查。

### 中断与并发处理

- 定时清理按实际创建时间排序。时间不可识别的快照和手工快照不参加淘汰。新快照有警告、缺少配置、还原预览失败或内容已变化时，保留旧副本。检查快照和原配置后再重试。计划设置有冲突时重新打开设置，核对最新内容再保存。
- 桌面配置写入、桥接安装与卸载、CLI 修改和还原共用 profile 下的 `.dsh-external-tools/profile.lock`。会话编辑与相关还原使用 DSH 主目录下的 `.dsh-external-tools/workspace.lock`。回收站和计划另有 `trash.lock` 与 `schedule.lock`。独占文件句柄在进程退出后释放，空文件会保留，不要手工删锁。旧工具、外部编辑器和 DSH 不受这些锁约束，仍须退出 DSH 并避免并行修改。
- 删除会话中断时，先保留 `storages/workspace.json`、`sessions` 和工具箱的 `session-edits` 目录。在「会话回收站」选择恢复。若索引还保留原 ID，只有原索引一致、会话目录缺失且日志校验通过才会补回数据，不重复添加 ID。若目标已存在或索引冲突，先核对副本，切勿永久删除。此路径仅处理删除中断，不能自动恢复断电时的任意跨盘迁移。
- 同盘迁移在会话重写和最后一次 DSH 检查后才移动项目。`Storage` 让临时子进程在这次检查时直接退出，验证旧索引和源项目仍可用，重试不会覆盖遗留的 `.tmp-*` 会话目录。项目改名与索引替换仍是两次文件系统操作。若中断后原路径缺失，先关闭 DSH 并保留源、目标、临时目录、索引和 `session-edits` 中的备份。核对索引指向和实际目录后再恢复，不要靠目录后缀判断是否能删除。

### Windows x64 手工验收

1. 退出 DSH 后运行完整 `dotnet run --project tests/Review.csproj`。确认 `ProfileRecovery` 的目录联接测试、配置备份说明、安全模式恢复和插件二分排查通过。若进程保护阻止运行，记录未完成项。
2. 以临时 profile 打开 EXE 的「备份恢复」。自定义选择插件数据，取消工作区索引，检查估算和实际快照范围。恢复多个文件时，核对文件进度、取消、恢复前安全副本和重试。操作期间刷新、删除和重复恢复应不可用。
3. 用测试目录检查 NTFS 联接、只读文件和文件占用。清单变动、缺少文件或不支持安全清理的旧快照应保留下来。确认手工快照不受定时清理影响。
4. 分别从 `bin\dshx.cmd` 和 Windows PowerShell 5.1 调用 CLI。核对受保护插件退出码 3、DSH 运行时拒绝写入的退出码 2，以及损坏或缺失配置时仍能读取历史备份。
5. 在独立测试目录删掉最后一个工作区，从空页面的回收站恢复。检查固定、归档状态、附件与日志。用两个工具箱窗口同时编辑同一配置和计划，检查冲突提示、重新加载和重试。验证定时任务在 DSH 运行时延后，退出后到期只生成一份。
6. 如有第二个盘符，将 `DSH_TEST_SECOND_VOLUME` 设为另一盘已有、可写的绝对目录后运行 `tests/Review.csproj`。确认迁移目标、原目录归档及索引一致。另用临时工作区在复制和会话重写期间取消，检查源目录及会话保留、目标未发布，随后重试。重启 DSH 核对实际可打开的会话和项目路径。
7. 在 NTFS 临时项目中占用会话日志，检查同盘迁移失败后原项目和索引仍可用。解除占用后重试。另测会话重写期间出现同名目标目录、提交时索引被占用、目录已改名但索引尚未替换时进程退出。分别记录源、目标、暂存目录和索引内容。跨盘还要核对 `.staging-*` 与 `.before-move-*`，仅在可丢弃的隔离环境中做故障测试。

## GitHub Actions 与 npm

根目录包为私有包。[publish-npm.yml](../.github/workflows/publish-npm.yml) 只会尝试发布 `bridge/` 下的 `dsh-toolbox-bridge`。

- 推送到 `main` 并命中工作流的路径过滤器，或手动运行时留空 `release_tag`，只会校验版本、运行 Node 测试和预览包内容。分支上的回归测试需单独运行。
- **发布稳定 GitHub Release 会触发 npm 发布**。从 `main` 手动指定已发布的稳定标签也会进入发布流程。通过验证后工作流使用已验证的提交和 npm OIDC，将包发布到 `latest`。预发布不会执行发布任务。
- 发布前请包维护者确认授权、npm 端的可信发布配置和目标版本可用性。工作流文件存在不能证明发布已成功。仅检查包内容时，在 `bridge/` 下执行 `npm pack --dry-run --ignore-scripts`。

## 备注

- 最终 EXE 使用 `highestAvailable` manifest：管理员账号启动会走 UAC。
- 没有安装器、服务或后台进程；删除 EXE 即卸载。
- 会话修复会改写用户日志：必须保留 `.bak-时间` 备份，且修复后复验失败要拒绝覆盖。
