# DSH Toolbox

[简体中文](README.md) · [Download for Windows x64](https://github.com/745403lkh/dsh-toolbox/releases/download/v1.5.2/dsh-toolbox-1.5.2.exe) · [1.5.2 release notes](docs/RELEASE-1.5.2.md) · [Changelog](CHANGELOG.md)

DSH Toolbox is a standalone diagnostic and recovery utility for DeepSeek Harness. Even when DSH cannot start, you can inspect logs, disable plugins, enter safe mode and restore configuration backups. Core recovery features work without the bridge plugin.

> **Stable release 1.5.2** · [Interface guide](docs/UI-1.5.0.md) · The toolbox and bridge share the same version. The Windows executable is self-contained; install the bundled bridge offline via the top status menu for live sessions, notifications and live settings.

## Quick start

1. Download and run `dsh-toolbox-1.5.2.exe`. The dashboard shows the DSH process count, configuration backup count and safe mode status. Install the bundled bridge via the top status menu for the HUD, notifications or live settings.
2. Open **Quick Diagnosis** to review errors, warnings and suggested fixes.
3. If DSH fails to start, try **Safe Mode**. If that works, re-enable plugins one at a time in **Plugin Control**.
4. Use **Backup & Restore** to choose a backup scope, estimate its size and create a snapshot. Close DSH before restoring backups or repairing sessions.

> The executable is unsigned. Verify the download source and compare its SHA-256 digest with the release page before running it. Diagnostics run locally.

## Preview

Switch themes in **Settings → Appearance → Toolbox theme**.

![DeepSeek Whale](docs/preview-en.png)

![Diagnostics (sample data)](docs/ui-whale-diagnose-small.png)

<details>
<summary>Blue Archive</summary>

![Blue Archive](docs/preview-ba-en.png)

</details>

<details>
<summary>Minecraft</summary>

![Minecraft](docs/preview-mc-en.png)

</details>

<details>
<summary>Classic</summary>

![Classic](docs/preview-classic-en.png)

</details>

<details>
<summary>Dark</summary>

![Dark](docs/preview-dark-en.png)

</details>

## Floating HUD and notifications

The always-on-top HUD shows the active conversation, tool calls and results. Switch sessions from the header or press Enter in the input box to send a prompt. The default shortcut is `Ctrl+Alt+H`. Adjust opacity, text size, colors and shortcuts under **Floating HUD**.

Windows notifications cover all sessions while the toolbox is running, including in the system tray. Use **Settings** to control notifications. Check the workspace, session and full command before approving an action. If the command is missing, review it in DSH.

### Install the bridge

Recommended: click the bridge status at the top of the toolbox to install, update or repair the bundled plugin offline. Save sessions and restart DSH. The [standalone 1.5.2 bridge package](https://github.com/745403lkh/dsh-toolbox/releases/download/v1.5.2/dsh-toolbox-bridge-1.5.2.tgz) remains available for manual installation. Existing independent plugin directories are preserved; manage them in DSH first. For source installation, close DSH and run the following from the matching source tree.

```powershell
powershell -ExecutionPolicy Bypass -File .\bridge\install.ps1
```

The script backs up the profile, creates a directory junction under `node_modules` and updates `package.json`. Restart DSH and open **Floating HUD** or run `dsh-toolbox-1.5.2.exe --hud`. Use `bridge\uninstall.ps1` to remove a script-based installation.

## Why it exists

Plugins can enhance DSH, but they can also prevent DSH from starting. When DSH cannot open, its Settings, plugin pages, and plugin manager are unavailable.

The toolbox reads and writes profile files directly and does not need the DSH runtime:

```text
<profile>/package.json          → dsh.profile.bundles / dependencies
<profile>/cordis.patch.yml      → user patch layer
<profile>/.dsh-external-tools/  → backups, safe-mode records, operation logs
```

What it can do:

| Scenario | Action in the tool |
| --- | --- |
| A plugin seems to prevent DSH from starting | **Repair → Safe mode**: keep only `dsh-base` / `dsh-web-app`, temporarily remove other bundles; restore at any time |
| A specific plugin is known to be broken | Select it on **Plugins** and disable it; back up before writing and verify after writing |
| `cordis.patch.yml` was corrupted | **Repair → Reset cordis.patch.yml**: back up first, then write `[]` |
| Dependencies are missing or `node_modules` is broken | **Repair → Open terminal to repair dependencies**: run `pnpm install --prefer-offline` in the profile |
| A stuck process remains | **Home / Repair → Stop DSH process** |
| You want to return to previous working data | **Backup and restore**: use Config/Standard/Full/Hamster/Custom tiers and restore from history; configuration gets a safety copy before restore |
| You do not know what broke | **Diagnosis**: check JSON, bundle list, dependencies, patch, logs, and processes; **Logs** provides smart analysis |
| You need someone else to investigate | **Diagnosis → Export report** saves text in WPF. The legacy WinForms ZIP includes configuration and logs. Review sensitive information before sharing. |

## EXE interface

Choose Blue Archive, Classic, Minecraft, DeepSeek Whale, Dark or Follow Windows in **Settings → Appearance → Toolbox theme**. The app remembers your choice locally. Right-click the home page to set or remove a wallpaper.

- **Plugin control**: all bundles, filterable, double-click to toggle; shows display names (package id in the tooltip), with **Details / Update plugin / Open folder** at the bottom. Updates use the npm registry and back up `package.json` first; local links and official built-in bundles do not use npm updates.
- **Safe mode**: keep only the core bundles to determine whether a plugin prevents DSH from starting; also contains patch reset and process actions.
- **Backup and restore**: five tiers (Config/Standard/Full/Hamster/Custom) for configuration, sessions, attachments, plugin data, workspaces, and `link:` sources; default folder `%LOCALAPPDATA%\dsh-external-tools\full-backups`; preserves the existing `package.json` backup/restore list.
- **Quick diagnosis**: profile/JSON, bundle list, dependencies, patch, logs, and processes; every item has a level and suggestion, and the report can be copied or exported as text.
- **Log analysis**: list `hub.log`, `~/.dsh/logs/*.log`, and others; inspect the last 500 lines; **Smart analysis** covers common errors.
- **Web DSH**: start an isolated `web` profile through the DSH CLI's absolute path (`DeepSeek Harness.exe + lib/bin.js web --port 0`), without relying on PATH or `DSH_*` environment variables. The web profile keeps its plugins, settings, and sessions separate from desktop.
- **Repair tools**: pnpm dependency repair, config/log/tool folders, and profile switching.
- **Reinstall DSH**: only opens the official installer; no automatic uninstall or silent install. Prefers `%LOCALAPPDATA%\@deepseek-aidsh-desktop-updater\installer.exe` and falls back to a file picker.
- **About**: portable notes, version, paths, protected-plugin list, and license.

### Language

Choose the system default, Simplified Chinese or English in **Settings → Language**. Changes apply immediately. Both languages are embedded in the executable.

### Icon

- Based on the DeepSeek whale, recolored to light/deep blue with a small gear badge in the lower-right corner.
- Avoids dark red, dark green, and pure black; ships 16/24/32/48/64/128/256 ICO sizes.
- `src-exe/make-icon.ps1` regenerates the icon from `whale-base.png`; the build script invokes it automatically when `app.ico` is missing.

### DSH version validation

- On startup, reads the file version of `DeepSeek Harness.exe` and compares it with the verified series `0.4.0`; a newer series runs as "newer, unverified".
- Version mismatch: show a startup dialog and **disable the reinstall entry**; the web launcher may still be attempted.
- DSH not found: show a startup dialog; **reinstall remains available** (useful for installing DSH); the web launcher is unavailable.
- DSH paths are resolved from `DSH_NODE_EXECUTABLE`, the uninstall registry `InstallLocation`, and common install directories. Launching the standalone EXE from Explorer does not depend on the current shell environment.
- The version is also shown in the EXE footer and on the About page.

### Modular extension

Home cards are generated from `ToolModule` implementations under `src-exe/Modules`. To add a tool:

1. Create `XxxModule : ToolModule` and implement `Title` / `Description` / `Category` / `IconId` / `Accent` / `CreateView`.
2. Add `modules.Add(new XxxModule());` in the `MainForm` constructor.
3. The home card, module view, refresh, and `--ui-preview` pick it up automatically; no layout changes are needed.

`Ui.cs` provides shared buttons, cards, lists, and read-only text; `ModuleIcon.cs` provides line icons; `ModuleCard.cs` is the home card/status control.

### Smart log analysis

Offline rule matching, not a model call. Common patterns and suggestions:

| Log signal | Meaning | Suggestion |
| --- | --- | --- |
| `Cannot find module` / `ERR_MODULE_NOT_FOUND` | Missing dependency or plugin file | `pnpm install`; use safe mode if it still fails |
| `ERR_PACKAGE_PATH_NOT_EXPORTED` / `ERR_REQUIRE_ESM` | Incompatible plugin module format | Update/roll back the plugin; confirm with safe mode |
| `SyntaxError` / `Unexpected token` | Plugin syntax error | Safe mode; re-enable recently added plugins one by one |
| `EADDRINUSE` / `address already in use` | Port already in use | Stop the stuck DSH process |
| `EACCES` / `EPERM` | Permission or file access denied | Close duplicate instances/processes and check folder permissions |
| `ENOENT` | File or directory missing | Repair dependencies; disable/restore a missing plugin |
| `YAMLException` / `bad indentation` | Broken `cordis.patch.yml` | Reset the patch layer after a backup |
| `EJSONPARSE` / `is not valid JSON` | Broken JSON configuration | Restore a `package.json` backup |
| `JavaScript heap out of memory` | Out of memory | Reduce sessions/plugins and restart |
| `ECONNREFUSED` / `ENOTFOUND` / `ETIMEDOUT` | Network or model endpoint unreachable | Check network/proxy/API address |
| `401` / `invalid api key` | Authentication failed | Sign in again or update the key |
| `429` / `rate limit` | Rate limited | Retry later or reduce concurrency |
| `GPU process` / `GLES` / `Vulkan` | Graphics initialization failed | Update drivers; disable hardware acceleration |
| `Segmentation fault` / `FATAL ERROR` | Process crash | Update/reinstall DSH; try safe mode |
| `ERR_DLOPEN_FAILED` / `NODE_MODULE_VERSION` | Native module ABI mismatch | `pnpm rebuild` / reinstall the plugin |
| `UnhandledPromiseRejection` / `TypeError` | Async or runtime plugin error | Safe mode; update the plugin |

Rules live in `src-exe/LogAnalyzer.cs` and can be extended. Analysis shows hit count, file, time, and a sample; fixes are never applied automatically.

## CLI fallback

The EXE is the main entry; the CLI is useful for scripts or when the EXE cannot start.

```text
dshx.cmd status  [--profile <name|dir>] [--json]
dshx.cmd list    [--profile <name|dir>] [--json]
dshx.cmd disable [plugin] [--profile <…>] [--force] [--json]
dshx.cmd enable  [plugin] [--profile <…>] [--json]
dshx.cmd backups [--profile <…>] [--json]
dshx.cmd where   [--profile <…>]
```

- Default plugin: `dsh-external-tools`.
- Default profile: `%DSH_PROFILE_DIR%`; otherwise `%DSH_HOME%\profiles\desktop`; then `%USERPROFILE%\.dsh\profiles\desktop`.
- Writing is refused while DSH is running (exit code 2) to avoid clobbering the live instance; `--force` skips the check.
- Backups go to `<profile>\.dsh-external-tools\backups\`; the file is re-read and verified after writing.
- Protected plugins are refused (exit code 3).
- If `package.json` is missing or damaged, use `dshx.cmd backups --profile <directory> --json` to list profile backups. Close DSH, preserve the current file and check the source before recovery.
- If the profile changes during a write, refresh and review it again. Compare any retained `.previous` file with the current version. If the tool or backup directory is a link, check its destination before continuing.

## Security design

1. **Only target fields are changed**: `dsh.profile.bundles`, or the `cordis.patch.yml` reset. Dependencies, other configuration, and plugin folders are untouched.
2. **Backup before write, verify after write**: keep the latest 10 backups; re-parse and confirm the target state after writing.
3. **Protected plugins**: `@deepseek-ai/dsh-base`, `dsh-web-app`, `dsh-sdk-app`, `dsh-sdk-minimal`, `dsh-headless`, `dsh-acp-app`, and `dsh-plugin-manager` cannot be disabled.
4. **Refuse writes while DSH is running**: both the EXE and CLI check for a `DeepSeek Harness` process; force mode requires an explicit UI confirmation.
5. **Local-only page API**: custom request header, loopback Host, same-origin Origin, no CORS, and a 64 KiB request-body limit.
6. **No Agent tools**: enabling/disabling plugins and safe mode are user actions, so a model cannot gain the ability to turn off arbitrary plugins.
7. Log analysis runs locally. The HUD uses loopback HTTP. Plugin updates and dependency installation may contact the configured registry.

## Build the EXE

Use the .NET 8 SDK on Windows x64. Restore NuGet dependencies on first build. Distribute `publish/DshExternalTools-WPF.exe`.

```powershell
dotnet publish WpfFunctional.csproj -c Release -r win-x64 --self-contained true -o publish
```

The following legacy WinForms build omits WPF, HUD, full backups and session repair. `src-exe/build.ps1` uses the .NET Framework compiler bundled with Windows; no .NET SDK, Node, or DSH is required:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\src-exe\build.ps1
```

- Sources: `Program.cs` (profile/backup/safe mode/self-test/diagnosis), `MainForm.cs` (module shell), `Ui.cs` (visual foundation/fonts), `ModuleIcon.cs` (line icons), `ModuleCard.cs` (cards/status), `DshEnvironment.cs` (version/web/installer), `L.cs` + `L.en.cs` (bilingual resources), `Modules/*.cs` (tool modules), `LogAnalyzer.cs` (log rules).
- Output: `dsh-external-tools.exe` in the repository root.
- Icon: `src-exe/app.ico`; when missing, `make-icon.ps1` generates multiple sizes from `whale-base.png`.
- Self-test:

  ```powershell
  .\dsh-external-tools.exe --self-test "C:\Users\<user>\.dsh\profiles\desktop" --out .\self-test.json
  ```

- Headless diagnosis:

  ```powershell
  .\dsh-external-tools.exe --diagnose "C:\Users\<user>\.dsh\profiles\desktop" --out .\diagnose.json
  ```

- UI preview (development; renders a Win11-style window):

  ```powershell
  .\dsh-external-tools.exe --ui-preview .\ui.png 0
  ```

## Known limitations

- The **Windows x64** WPF executable includes the .NET 8 runtime. Only the legacy WinForms build requires .NET Framework 4.x. The fallback CLI uses PowerShell.
- **Configuration changes need a DSH restart**: plugins are not hot-unloaded.
- **Session database/cache corruption**: currently only reported, not deleted automatically; back up the profile before manual repair.
- **Log analysis is heuristic**: it matches common patterns, not every stack trace; use full logs and reproduction for final judgment.
- **Safe mode keeps only base/web-app**: it temporarily disables all optional official bundles and third-party plugins; they are restored on exit.
- **Unsigned EXE**: SmartScreen or antivirus may warn on first launch.
- **UI acceptance**: 1060×720 was checked page by page with `--ui-preview`; still verify on your DPI and Windows theme.

## Repository layout

```text
dsh-toolbox/
├─ WpfFunctional.csproj   # Windows desktop project
├─ package.json
├─ cordis.patch.yml
├─ index.js                 # DSH host: same-origin API

├─ lib/
│  ├─ profile.js            # profile read/write/backup/verification
│  ├─ routes.js             # same-origin HTTP routes
│  └─ open.js               # open EXE/folder/README
├─ src-exe/
│  ├─ Program.cs            # profile/backup/safe mode/self-test/diagnosis
│  ├─ MainForm.cs           # module shell: home cards + module views
│  ├─ DshEnvironment.cs     # DSH version/web/installer discovery
│  ├─ L.cs                  # bilingual resources/system language
│  ├─ L.en.cs               # embedded English dictionary
│  ├─ whale-base.png        # DeepSeek whale base artwork
│  ├─ make-icon.ps1         # multi-size whale + gear icon generator
│  ├─ ToolModule.cs         # tool module base class
│  ├─ Ui.cs                 # minimal visual foundation (buttons/cards/lists)
│  ├─ ModuleIcon.cs         # line icons
│  ├─ ModuleCard.cs         # home card/status control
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
│  ├─ LogAnalyzer.cs        # common log rules
│  ├─ build.ps1             # SDK-free build script
│  ├─ app.manifest
│  └─ app.ico
├─ bin/
│  ├─ dshx.cmd / dshx.ps1   # CLI fallback
│  ├─ disable-self.cmd
│  └─ enable-self.cmd
├─ locale/{zh,en}.json
├─ icon.svg
├─ README.md
└─ README.en.md
```

## Repository

- GitHub: https://github.com/745403lkh/dsh-toolbox
- Changelog: [CHANGELOG.md](CHANGELOG.md)
- Release notes: [docs/RELEASE-1.5.2.md](docs/RELEASE-1.5.2.md)
- Releasing: [docs/RELEASING.md](docs/RELEASING.md)

## License

MIT. See [LICENSE](LICENSE).
