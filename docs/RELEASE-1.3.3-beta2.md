## v1.3.3-beta2 — 插件更新改用 pnpm，兼容判断对齐 DSH，插件页进度条

### 中文

**修复：插件更新用 pnpm**
- 1.3.3-beta1 的「更新插件 / 一键更新」用 `npm install`，遇到 profile 里的 `link:` 本地插件就报 `EUNSUPPORTEDPROTOCOL`（5 个更新全部失败）
- 改用 DSH 插件管理器同款的 pnpm（`.dsh\dsh-runtimes\*\dependencies\pnpm\bin\pnpm.cjs`，回退到全局 pnpm）：`pnpm add <name>@<version> --save`

**插件更新：兼容判断对齐 DSH**
- 复刻 DSH 的规则：有 `engines.dsh` 时只看它；否则 `@deepseek-ai/dsh*` 的 peerDependencies 都要满足当前 DSH 版本（含预发布版比较）

**插件控制页进度条**
- 一键检查更新 / 一键更新时显示进度条和「x / N」文字；单插件检查、更新时显示进行中

**说明**
- 版本 `1.3.3-beta2`；桥接插件仅同步版本号（无接口改动）

### English

**Fix: plugin updates use pnpm**
- 1.3.3-beta1 updated through `npm install`, which fails with `EUNSUPPORTEDPROTOCOL` on the profile's `link:` local plugins (all 5 updates failed)
- Now uses the pnpm DSH's plugin manager uses (`.dsh\dsh-runtimes\*\dependencies\pnpm\bin\pnpm.cjs`, falling back to a global pnpm): `pnpm add <name>@<version> --save`

**Plugin compatibility matches DSH**
- Same rule as DSH: `engines.dsh` decides alone, otherwise every `@deepseek-ai/dsh*` peerDependency must match the runtime (prereleases included)

**Plugin page progress bar**
- Shows a progress bar with "x / N" during check-all / update-all; busy state for single plugin check/update

**Notes**
- `1.3.3-beta2`; bridge only gets the version bump

### 运行要求 / Requirements

- Windows 10（1809+）/ 11，DSH 0.3.0-rc.4（0.3.0 系列）

### 许可 / License

MIT。包含 CommunityToolkit.WinUI.Notifications（MIT）。
