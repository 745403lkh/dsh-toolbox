# 发行物存档 / Release ledger

工作区里只保留最近的安装包（当前稳定版，必要时再加一份回滚版），见 `releases/<版本>/`（已被 `.gitignore` 忽略）。
README 与 RELEASING 里不再提的旧包，按下面的清单清理；需要找回时用对应 tag 重新构建，或核对这些 SHA-256。

Only the latest stable (and a rollback version when needed) is kept on disk in `releases/<version>/` (git-ignored).
Old packages removed from the workspace are listed below with their hashes, so a rebuild from the matching tag can be verified.

| 版本 / Version | 文件 / File | 大小 / Size | SHA-256 | 状态 / Status |
| --- | --- | --- | --- | --- |
| 1.0.1 | `DSH工具箱-1.0.1.exe` | 146,865,165 | `83C453C0F68BB683B11A555017FA335D853042C7830A087BA3658C719DE62695` | 已发布（tag `v1.0.1`），本地副本已清理 |
| 1.1.0-beta1 | `DSH工具箱-1.1.0-beta1.exe` | 146,897,492 | `003D81AAD0BBB31F66A46DF844043E08AF460DAEBDFD3FCAB03F75D046E43959` | 本地测试包，已被 1.1.0 取代 |
| 1.1.0-beta2 | `DSH工具箱-1.1.0-beta2.exe` | 146,897,492 | `499CB740CF23318FA9A11A1321C31BB4E121AE4A91BE7AAFF7FDC355D806BB6F` | 本地测试包，已被 1.1.0 取代 |
| 1.1.0 | `dsh-external-tools-1.1.0.exe` | 146,897,492 | `2533BC3D479ECCD600C6131DA1DB60DE5CEA3733B6D21C476D68E97DF556F4A5` | 保留在 `releases/1.1.0/`（回滚用） |
| 1.2.0-beta3 | `DSH工具箱-1.2.0-beta3.exe` | 147,328,616 | `43A338897462328F77C93847EB7FC8877D2FDCCC780A7ACC0B26D7EC6AE12D6F` | 测试版，会话修复会写坏日志，已清理 |
| 1.2.0-beta4 | `DSH工具箱-1.2.0-beta4.exe` | 147,340,904 | `9FD1A21FBC3344763DA037A3A830F7F27D9E21A37701F9FCE49398EE61FAFAC4` | 测试版，已由 1.2.0 取代并清理 |
| 1.2.0-beta5 | `DSH工具箱-1.2.0-beta5.exe` | 147,340,904 | `69F8D260140DC6180D4D96625FA8B915FD73D8D66C455767B54F7CC0741969C3` | 测试版，已由 1.2.0 取代并清理 |
| 1.2.0 | `dsh-external-tools-1.2.0.exe` | 147,340,892 | `BD6A4C2D3A0023B1D4B0DB60C828FBD5FA956B4AB9A74A0D047330C8500DE901` | 保留在 `releases/1.2.0/`，已发布到 GitHub（`v1.2.0`） |
| 1.3.0 | `dsh-toolbox-1.3.0.exe` | 147,410,524 | `C396D11504E6BD75D8177DB0A2F230041401FBE861499A5D2D636219D138AAD9` | 保留在 `releases/1.3.0/`（正式版，含 `dsh-toolbox-bridge-1.3.0.tgz`） |
| 1.3.1 | `dsh-toolbox-1.3.1.exe` | 172,802,855 | `A94E7A49C9787F3E07BA978EE884744820E461D12A359255BFE0345168D56572` | 保留在 `releases/1.3.1/`（正式版，含 `dsh-toolbox-bridge-1.3.1.tgz`） |
| 1.3.2 | `dsh-toolbox-1.3.2.exe` | 75,297,055 | `A100313DD5643E409EF66C329CFF2D85D44DD7BD4FDCA50D23A2E6E1363F1DF6` | 保留在 `releases/1.3.2/`（正式版，含 `dsh-toolbox-bridge-1.3.2.tgz`） |
| 1.3.3 | `dsh-toolbox-1.3.3.exe` | 75,270,263 | `C8484567CE92A8C0D92D165966E659016931412FB2DB6CECC81A71A865C27844` | 保留在 `releases/1.3.3/`（正式版，含 `dsh-toolbox-bridge-1.3.3.tgz`） |
| 1.4.0-beta1 | `dsh-toolbox-1.4.0-beta1.exe` | 75,292,803 | `6E8A10A3B0D1523A4F58DDCD0864369CBD697E63EBB5F27648D952FC15063A05` | 保留在 `releases/1.4.0-beta1/`（在测，会话编辑：复制/移动/删除会话 + 复制整个工作区，工作区名显示） |
| 1.4.0-beta2 | `dsh-toolbox-1.4.0-beta2.exe` | 75,311,235 | `5071C0FBB18FF30C6AB0A9347DBB15B099EDAED6340E4C70A5E245935C17EAAF` | 保留在 `releases/1.4.0-beta2/`（在测，修复制 delivery 标记；dock 页签双栏 / 多选；工作区编辑；DSH 0.4.0 workspace v3 适配） |
| 1.4.0-beta3 | `dsh-toolbox-1.4.0-beta3.exe` | 75,322,499 | `64714B680189DC1617A9E9921B139B68396618102CA3ACE916D5D51E3EFAF47D` | 保留在 `releases/1.4.0-beta3/`（在测，会话编辑 UI 改版 + 工作区卡片/拖拽/右键 + 完整复制工作区） |

约定 / Rules：

- 新版本发布后，把上一版留在 `releases/<上一个版本>/` 作为回滚点，再删掉更早的目录。
- 不再需要的历史版本，把它的版本号、文件名、大小和 SHA-256 加进上表后再删除。
- `releases/` 不进 git；`docs/RELEASE-<版本>.md` 与 `CHANGELOG.md` 才是仓库里的发布记录。
