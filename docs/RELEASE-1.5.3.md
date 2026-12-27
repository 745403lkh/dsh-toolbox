## v1.5.3 · 桥接、备份与会话可靠性 / Bridge, backup and session reliability

### 中文

- **桥接与授权**：修复过期授权、取消和通知关闭后的交接；避免重复接管；异常及超大请求返回明确错误。连接前核对插件身份、版本和进程 ID，禁止桥接通信通过代理或重定向。
- **配置与备份**：加强变更检查、原子替换、恢复回滚、目录联接保护、定时备份保留和多实例写入协调，避免误清理最后一个可用快照。
- **会话与工作区**：加强跨盘迁移校验、取消和占用错误回滚、会话回收站恢复以及中断重试，保留源目录归档；拒绝覆盖已有目标和不匹配的会话日志。
- **兼容与测试**：统一主程序、CLI 和桥接插件版本 1.5.3；修复 Windows 路径测试夹具和临时目录被误纳入 WPF 构建的问题。

下载 Windows x64 单文件 EXE；在顶部桥接菜单离线安装或更新到 1.5.3，保存会话并重启 DSH。也可单独下载桥接 TGZ。EXE 未签名，运行前核对 SHA-256 并使用安全软件检查。迁移或恢复真实数据前请退出 DSH 并备份。

### English

- **Bridge and approvals:** fix handoff after expiry, cancellation and disabled notifications, avoid double claims, return explicit errors for malformed or oversized bodies, and verify plugin identity, version and process ID before connecting. Bridge requests do not use proxies or redirects.
- **Configuration and backups:** add stale-edit checks, atomic replacements, restore rollback, junction guards, retention safeguards and multi-instance write coordination.
- **Sessions and workspaces:** strengthen cross-volume verification, cancellation and conflicts, recycle-bin recovery and interrupted retry; preserve the source archive and refuse existing destinations and mismatched session logs.
- **Compatibility and testing:** align the executable, CLI and bridge at 1.5.3, normalize Windows fixture paths, and exclude temporary projects from the WPF build.

Download the self-contained Windows x64 executable; install/update its matching bridge offline, then save sessions and restart DSH. The standalone TGZ is also available. The EXE is unsigned; verify SHA-256 and scan it before running. Exit DSH and back up important data before migration or restoration.

### 验证与已知限制 / Verification and known limitations

- Windows Review 137 项、Storage 58 项，包括真实 C/D 盘迁移夹具；Node 24 桥接、HTTP 宿主和 CLI 回归通过。Windows x64 构建与桥接打包成功。/ Windows Review (137) and Storage (58), including real cross-volume fixtures, Node 24 bridge/host and CLI regression tests passed; Windows x64 build and bridge packing succeeded.
- 使用真实 DSH 0.1.5-rc.2 的隔离 Web profile 验证了桥接安装卸载、令牌保护、设置、断线和重启重连；候选 WPF 启动及响应已在前一轮验证。/ Real isolated DSH host activation, token protection, settings, restart and reconnection, installation/uninstallation and candidate WPF startup were verified before the version bump.
- 真实会话迁移后重启打开、真实模型回复、HUD/授权及系统通知完整交互、断电恢复未完整验收。/ Reopening a real migrated session, model-backed HUD/approval/toast interaction and power-loss recovery remain unverified.
- 独立 Loopback 测试编译时 DLL 缺失；安全软件随后删除了一份临时测试 DLL 的捕获副本（启发式告警）。未恢复、放行或分发该 DLL；未获得厂商误报确认。该告警不是对本次发布 EXE 的检测结论。/ The standalone Loopback test could not complete on Windows. An antivirus heuristic subsequently removed a captured copy of its temporary DLL; it was not restored, allowlisted or included in this release. Vendor confirmation is pending, and this alert is not a scan verdict on the release executable.
- [详细验收 / Detailed verification](WINDOWS-VERIFICATION-1.5.2.md)。npm 发布由仓库 GitHub Actions 触发，成功状态以 Actions 与 npm 实际结果为准。

## SHA-256

- dsh-toolbox-1.5.3.exe  35514D002F569E09A441BDB0195F3654A3AC091A2C9EF695F1B5476D371A5529
- dsh-toolbox-bridge-1.5.3.tgz  FEB0CD8B49A54E10156E2E9D8714D5C88DECC671671147F10316A8BB1437D39B
