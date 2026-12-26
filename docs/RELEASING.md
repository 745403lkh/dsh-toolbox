# 发布步骤 / Releasing

## 目录约定

所有安装包统一放在 **`releases/<版本号>/`**，每个版本只保留一份：

```
releases/
  1.1.0/                dsh-external-tools-1.1.0.exe
  1.3.2/          dsh-toolbox-1.3.2.exe
```

`releases/` 已写进 `.gitignore`，不进入 git 历史；git 只跟踪源码和文档。
旧的 `publish*/`、`bin/x64`、`obj/` 是构建中间产物，打包后即可删除；不要再把同一份 EXE 复制到工作区根目录。

## 步骤

1. 修改版本号：
   - `src-exe/Program.cs`：`Version`、`DisplayVersion`、程序集版本
   - `WpfFunctional.csproj`：`Version`、`AssemblyVersion`、`FileVersion`
   - `package.json`、`bridge/package.json`、`bridge/lib/index.js`、`BridgeClient.cs`：工具箱、桥接包、运行时与版本检查保持一致
   - `bridge/README.md`
   - `Strings.zh.xaml` / `Strings.en.xaml`：标题、页脚、关于页版本
   - `README.md`、`CHANGELOG.md`、`docs/RELEASE-<version>.md`

2. 构建 WPF 单文件（示例版本 `1.3.2`）：

   ```powershell
   dotnet publish WpfFunctional.csproj -c Release -r win-x64 --self-contained true `
     -p:Platform=x64 -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
     -p:DebugType=None -p:Version=1.3.2 -p:FileVersion=1.3.2.0 -p:AssemblyVersion=1.3.2.0 `
     -o releases\1.3.2
   ```

3. 整理 `releases\<version>\`：
   - 主程序改名为 `DSH工具箱-<version>.exe`（稳定版用 `dsh-external-tools-<version>.exe`）
   - 放 `启动-<version>.cmd`、`README.md`、`LICENSE-MIT.txt`、`dotnet-LICENSE.txt`、`dotnet-ThirdPartyNotices.txt`
   - 删除 `publish*/`、`bin/x64`、`obj/`，避免重复占空间
   - 旧版本目录只留需要回滚的那一两个，其余删除

4. 运行检查（从资源管理器启动）：
   - 首页、插件、安全模式、备份恢复、修复工具、诊断、日志、关于能打开
   - 修复工具 →「会话打不开 / 顺序错乱」：能列出工作区和会话，检查后能修复并生成 `.bak-时间`
   - 备份页能估算大小并生成一份配置快照
   - 中英文切换正常
   - 退出 DSH 后修复一次真实会话，确认 DSH 能重新打开

5. 发布物：
   - 先运行 `dotnet run --project tests/Review.csproj`（退出 DSH）和 `node bridge/test/harness.mjs`；如 DSH 正在运行，使用 `dotnet run --project tests/Review.csproj -- --bridge-only` 验证桥接，说明未完成的全量复验。
   - 在 bridge 目录执行 `npm pack --pack-destination ../releases/<version>`，核对包内 manifest 及运行时版本和 EXE 一致。
   - GitHub Release 上传单文件 `dsh-toolbox-<version>.exe` 和配套 `dsh-toolbox-bridge-<version>.tgz`
   - 同时保留 `LICENSE-MIT.txt`、`dotnet-LICENSE.txt`、`dotnet-ThirdPartyNotices.txt`
   - 预发布包只做本地测试，不上传 GitHub / npm

6. GitHub Release（仅稳定版）：
   - tag：`v1.3.2`（与版本号一致）
   - 说明使用 `docs/RELEASE-1.3.2.md`，保留中文 / English 两段

7. 不提交：
   - `bin/`、`obj/`、`publish*/`、`releases/`、`_local/`、临时截图、npm 缓存
   - 本机 profile 路径或 token

## 备注

- 最终 EXE 使用 `highestAvailable` manifest：管理员账号启动会走 UAC。
- 没有安装器、服务或后台进程；删除 EXE 即卸载。
- `package.json` 当前为 `"private": true`，不发布 npm 包；GitHub Release 是唯一正式分发渠道。
- 会话修复会改写用户日志：必须保留 `.bak-时间` 备份，且修复后复验失败要拒绝覆盖。
