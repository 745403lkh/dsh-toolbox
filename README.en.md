# DSH Toolbox

[简体中文](README.md) · [Download stable for Windows x64](https://github.com/Akivelli/dsh-toolbox/releases/latest) · [1.6.0-preview.1 release notes](docs/RELEASE-1.6.0-preview.1.md) · [Changelog](CHANGELOG.md)

DSH Toolbox is a standalone diagnostic and recovery utility for DeepSeek Harness. Even when DSH cannot start, you can inspect logs, disable plugins, enter safe mode and restore configuration backups. Core recovery features work without the bridge plugin.

> **1.6.0-preview.1** · [Interface guide](docs/UI-1.5.0.md) · The toolbox and bridge share the same version. The Windows executable is self-contained; install the bundled bridge offline via the top status menu for live sessions, notifications and live settings.

## Development build

- Click the bridge status in the title bar to inspect connection capabilities and local installation separately. Preview the HUD offline. Exit DSH before changing the plugin.
- Choose **Compare** in the backup timeline or profile history. Filters only change the visible rows. Restore still applies to the entire selected snapshot. Matching files need no restore.
- About links to [Akivelli](https://github.com/Akivelli), [Youreger](https://github.com/Youreger) and the project. Copy versions omits local paths.
- A single notice appears in the lower right. Hover to pause, click to dismiss or switch modules to clear it.

## Quick start

1. Download and run the Windows x64 EXE from the latest release. The dashboard shows the DSH process count, configuration backup count and safe mode status. Install the bundled bridge via the top status menu for the HUD, notifications or live settings.
2. Open **Quick Diagnosis** to review errors, warnings and suggested fixes.
3. If DSH fails to start, try **Safe Mode**. If that works, re-enable plugins one at a time in **Plugin Control**.
4. Use **Backup & Restore** to choose a backup scope, estimate its size and create a snapshot. Close DSH before restoring backups or repairing sessions.

> The executable is unsigned. Verify the download source and compare its SHA-256 digest with the release page before running it. Diagnostics run locally.

Choose Ungrouped in the session picker or search by title, path or ID in Session Editor → Ungrouped. Missing folders and conflicting assignments are read-only in the review. Exit DSH and select the sessions to restore. Entries marked for workspace recreation use the original folder. The toolbox backs up the index and preserves logs and archive status.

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

The always-on-top HUD shows the active conversation, tool calls and results. Switch sessions from the header or press Enter to queue a prompt. Press Ctrl+Enter to guide the running task. Failed steering requests are never automatically queued. The default shortcut is `Ctrl+Alt+H`. Adjust opacity, text size, colors and shortcuts under **Floating HUD**.

The HUD and Session Editor share a composer. Select one session, type `/` to find commands and skills, or use **+**, paste or drag to add up to eight files and images (12 MiB total). Shift+Enter inserts a line break. Choose permissions, model and reasoning effort, or click the context meter for details. DSH also saves the selected model as its default. For an older bridge, use **Repair with bundled version** and restart DSH.

Windows notifications cover all sessions while the toolbox is running, including in the system tray. Use **Settings** to control notifications. In the HUD, review the workspace, session and full command, then choose **Allow once** or **Reject**. If the workspace or command is unavailable, review the request in DSH. Completion and approval alerts use distinct Windows sounds and flash the background DSH taskbar icon three times. Click the notification body to return to DSH.

### Install the bridge

Recommended: click the bridge status at the top of the toolbox to install, update or repair the bundled plugin offline. Save sessions and restart DSH. The [standalone bridge package](https://github.com/Akivelli/dsh-toolbox/releases/latest) remains available for manual installation. Existing independent plugin directories are preserved; manage them in DSH first. For source installation, close DSH and run the following from the matching source tree.

```powershell
powershell -ExecutionPolicy Bypass -File .\bridge\install.ps1
```

The script backs up the profile, creates a directory junction under `node_modules` and updates `package.json`. Restart DSH and open **Floating HUD** or run `dsh-toolbox-1.6.0-preview.1.exe --hud`. Use `bridge\uninstall.ps1` to remove a script-based installation.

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

**Plugin Control** renders Markdown in the sidebar and details window. Select text or copy the original README excerpt (up to 7,000 characters). Images show their captions without fetching remote content. External web links prompt for confirmation.

**Recent sessions** shows the three most recently modified unarchived sessions. Select a card to read it. Untitled sessions show their ID. Use the eye button to hide the cards. The toolbox remembers your choice.

**Read and Organize**. In Read, select a conversation to switch the preview, select text or copy its session ID. Narrow windows use a workspace picker in place of the first column. In Organize, select one or more sessions on either side and check the count and direction before copying or moving. Switching back to Read clears batch selections. Handle unsent drafts before switching views.

**Find session** on the home page or press Ctrl+K and choose Sessions. Search local indexed conversations by title, workspace or session ID. An empty query shows the most recently modified sessions, up to 60. Press Enter or double-click to select a match in the editor. Search works offline. With the updated bridge and a running toolbox, choose **View in DSH Toolbox** from a DSH session row or header menu. See [menu support](bridge/README.md#session-link).

**Session editor** filters all, unarchived or archived sessions alongside title/ID and modified dates. Both lists and reading mode use the filter. Archived sessions have a badge; filtering reads the DSH index without changing archive status.

Open HUD settings with the gear on the right of the home card or in the HUD header. Workspace cards stay in place, with theme-aware highlighting on hover, keyboard focus and valid drag targets. Dropping selects the source and target only. Merge and copy remain separate actions.

**Customize quick access** — Select **Overview → Quick access → Customize** to expand all tools in place. Tiles slide aside to preview the drop position. Drag across sections to add or remove tools. Release outside the editor or press Esc while dragging to cancel that move. Live preview still works with animations off. You can also click **+** or **−** on the right of each tile, or focus a pinned tile and press Ctrl + arrow keys to move it. Select **✓ Done** to save, or **Cancel** or Esc to discard changes. **Reset to defaults** restores the original six cards when you select Done.

Hover over a card for details. Recent tools appear separately and never change the saved order. The layout is stored in `%LOCALAPPDATA%\dsh-toolbox\home-tools.json` or under `DSH_TOOLBOX_STATE_DIR` when set.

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

### Motion and isolated testing

Under Settings, turn motion off or choose Light, Standard, or Enhanced. When Windows animations are off or high contrast is enabled, the toolbox shows the final state immediately. In automatic mode, Remote Desktop and software-only rendering use Light motion.

When testing, set both `DSH_HOME` (test data root) and `DSH_TOOLBOX_STATE_DIR` (toolbox test state). The latter keeps the last selected profile separate from everyday use. Changing `DSH_HOME` alone is not full isolation. See the [architecture and verification guide](docs/ARCHITECTURE.md).

### Recovering an interrupted edit

If a profile change, session edit, workspace migration or full-backup restore was interrupted, the toolbox blocks the affected writes and prompts you to close DSH, then check the previous edit on the Safe mode, Session editor, or Backup page.

Recovery verifies the original index, current files, backup and transaction fingerprints. It rolls back or confirms an already-committed operation only when the state is unambiguous. Conflicting files and recovery records are preserved; do not remove a recovery marker merely to proceed. Keep the source backup and any partially copied staging contents when automatic recovery cannot establish a safe result.

### Language

Choose the system default, Simplified Chinese or English in **Settings → Language**. Changes apply immediately. Both languages are embedded in the executable.

### Icon

- Based on the DeepSeek whale, recolored to light/deep blue with a small gear badge in the lower-right corner.
- Avoids dark red, dark green, and pure black; ships 16/24/32/48/64/128/256 ICO sizes.
- `src-exe/make-icon.ps1` regenerates the icon from `whale-base.png`; the build script invokes it automatically when `app.ico` is missing.

### DSH version validation

- The refactored WPF application is the main development line. It reads the file version of `DeepSeek Harness.exe`, retains 0.4.0 support and targets the [0.4.1-alpha.1 interfaces](https://github.com/deepseek-ai/deepseek-harness/releases/tag/dsh-v0.4.1-alpha.1). Later prereleases, stable builds and ambiguous 0.4.1.0 versions remain available with an unverified warning.
- Copying, moving or relinking a workspace inside the detected desktop installation requires a second confirmation. Choose a separate project folder to avoid losing files during DSH updates.
- Log analysis distinguishes review denial, other calls stopped in the same response, user rejection, reviewer failure and an unavailable Auto preset. Handle response-wide approvals in DSH.
- Version mismatch: show a startup dialog and **disable the reinstall entry**; the web launcher may still be attempted.
- DSH not found: show a startup dialog; **reinstall remains available** (useful for installing DSH); the web launcher is unavailable.
- DSH paths are resolved from `DSH_NODE_EXECUTABLE`, the uninstall registry `InstallLocation`, and common install directories. Launching the standalone EXE from Explorer does not depend on the current shell environment.
- The version is also shown in the EXE footer and on the About page.

### Modular extension

The WPF home page defines available tools and their default order in `HomeTools.cs`. Register new pages in `PageFactory.cs`, add navigation and card icons, and supply titles and tooltips in both `Strings.zh.xaml` and `Strings.en.xaml`. Lowercase tool names must match page IDs.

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

- GitHub: https://github.com/Akivelli/dsh-toolbox
- Changelog: [CHANGELOG.md](CHANGELOG.md)
- Release notes: [docs/RELEASE-1.6.0-preview.1.md](docs/RELEASE-1.6.0-preview.1.md)
- Releasing: [docs/RELEASING.md](docs/RELEASING.md)

## License

Markdown parsing uses [Markdig](https://github.com/xoofx/markdig) under the [BSD-2-Clause license](markdig-LICENSE.txt).

MIT. See [LICENSE](LICENSE).
