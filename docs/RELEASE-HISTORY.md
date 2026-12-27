# 发行物存档 / Release ledger

工作区里只保留最新一套通过校验的产物，见 `releases/<版本>/`（已被 `.gitignore` 忽略）。
README 与 RELEASING 里不再提的旧包，按下面的清单清理；需要找回时用对应 tag 重新构建，或核对这些 SHA-256。

Only the latest verified build is kept on disk in `releases/<version>/` (git-ignored).
Old packages removed from the workspace are listed below with their hashes, so a rebuild from the matching tag can be verified.

| 版本 / Version | 文件 / File | 大小 / Size | SHA-256 | 状态 / Status |
| --- | --- | --- | --- | --- |
| 1.0.1 | `DSH工具箱-1.0.1.exe` | 146,865,165 | `83C453C0F68BB683B11A555017FA335D853042C7830A087BA3658C719DE62695` | 已发布（tag `v1.0.1`），本地副本已清理 |
| 1.1.0-beta1 | `DSH工具箱-1.1.0-beta1.exe` | 146,897,492 | `003D81AAD0BBB31F66A46DF844043E08AF460DAEBDFD3FCAB03F75D046E43959` | 本地测试包，已被 1.1.0 取代 |
| 1.1.0-beta2 | `DSH工具箱-1.1.0-beta2.exe` | 146,897,492 | `499CB740CF23318FA9A11A1321C31BB4E121AE4A91BE7AAFF7FDC355D806BB6F` | 本地测试包，已被 1.1.0 取代 |
| 1.1.0 | `dsh-external-tools-1.1.0.exe` | 146,897,492 | `2533BC3D479ECCD600C6131DA1DB60DE5CEA3733B6D21C476D68E97DF556F4A5` | 本地副本已清理 |
| 1.2.0-beta3 | `DSH工具箱-1.2.0-beta3.exe` | 147,328,616 | `43A338897462328F77C93847EB7FC8877D2FDCCC780A7ACC0B26D7EC6AE12D6F` | 测试版，会话修复会写坏日志，已清理 |
| 1.2.0-beta4 | `DSH工具箱-1.2.0-beta4.exe` | 147,340,904 | `9FD1A21FBC3344763DA037A3A830F7F27D9E21A37701F9FCE49398EE61FAFAC4` | 测试版，已由 1.2.0 取代并清理 |
| 1.2.0-beta5 | `DSH工具箱-1.2.0-beta5.exe` | 147,340,904 | `69F8D260140DC6180D4D96625FA8B915FD73D8D66C455767B54F7CC0741969C3` | 测试版，已由 1.2.0 取代并清理 |
| 1.2.0 | `dsh-external-tools-1.2.0.exe` | 147,340,892 | `BD6A4C2D3A0023B1D4B0DB60C828FBD5FA956B4AB9A74A0D047330C8500DE901` | 本地副本已清理，已发布到 GitHub（`v1.2.0`） |
| 1.3.0 | `dsh-toolbox-1.3.0.exe` | 147,410,524 | `C396D11504E6BD75D8177DB0A2F230041401FBE861499A5D2D636219D138AAD9` | 本地副本已清理（正式版，含 `dsh-toolbox-bridge-1.3.0.tgz`） |
| 1.3.1 | `dsh-toolbox-1.3.1.exe` | 172,802,855 | `A94E7A49C9787F3E07BA978EE884744820E461D12A359255BFE0345168D56572` | 本地副本已清理（正式版，含 `dsh-toolbox-bridge-1.3.1.tgz`） |
| 1.3.2 | `dsh-toolbox-1.3.2.exe` | 75,297,055 | `A100313DD5643E409EF66C329CFF2D85D44DD7BD4FDCA50D23A2E6E1363F1DF6` | 本地副本已清理（正式版，含 `dsh-toolbox-bridge-1.3.2.tgz`） |
| 1.3.3 | `dsh-toolbox-1.3.3.exe` | 75,270,263 | `C8484567CE92A8C0D92D165966E659016931412FB2DB6CECC81A71A865C27844` | 本地副本已清理（正式版，含 `dsh-toolbox-bridge-1.3.3.tgz`） |
| 1.4.0 | `dsh-toolbox-1.4.0.exe` | 75,322,487 | `3258BC733F45D2A0F9581BC1F232AAD6E5976E354AEA1658FA802F774394705E` | 本地副本已清理（正式版，含 `dsh-toolbox-bridge-1.4.0.tgz`） |
| 1.4.1 | `dsh-toolbox-1.4.1.exe` | 75,548,959 | `485E186A15BA0AA86B1B57AB985204F1C9E24D138306BBBA8404851F2CF84C5D` | 本地副本已清理 |
| 1.4.1 | `dsh-toolbox-bridge-1.4.1.tgz` | 47,362 | `D08698A4959E63559D5EA79059021CE91E48751795E2344E4BC977D1B3116A00` | 本地副本已清理 |
| 1.5.0 | `dsh-toolbox-1.5.0.exe` | 75,595,551 | `148684CCE98610298C1A116BF01BCFEE283F3A82F76CBF148200DE5B07940C10` | 本地副本已清理 |
| 1.5.1 | `dsh-toolbox-1.5.1.exe` | 75,609,887 | `6B667747F5CD28E98DC843CB5DCFFD18B8AAA07DF51D7B715664C3EC0833BEE9` | 本地副本已清理 |
| 1.5.1-frame | `dsh-toolbox-1.5.1.exe` | 75,611,935 | `EAB2AA2CCDB57CE5528E83EA0640B13797B6BD237072AA7942F2E29933C6F1E3` | 本地副本已清理 |
| 1.5.1-frameless | `dsh-toolbox-1.5.1.exe` | 75,611,423 | `380B197BDE0608BB6C0738B6D35D327A5465BAC256E6869ADFAB92DE5A0C6A49` | 本地副本已清理 |
| 1.5.1-icons | `dsh-toolbox-1.5.1.exe` | 75,615,007 | `FDBA8EDF178EEBC5CE095811881CE7B584B6F8D75AD6525F9CDC9F8176BD61BC` | 本地副本已清理 |
| 1.5.1-icons | `dsh-toolbox-bridge-1.4.1.tgz` | 82,657 | `E4DE92D0695ECD01F2BC543503AC62585CE87073C873116048895BBCFB1D0B22` | 本地副本已清理 |
| 1.5.2 | `dsh-toolbox-1.5.2.exe` | 75,719,967 | `71312ED8C208AF3FAFB3BE51FF28426F26B6FBF61AEDCCC154BBBA0C9523E6A4` | 本地副本已清理，配套 `dsh-toolbox-bridge-1.5.2.tgz`（SHA-256: `4886A9614FA7AE2D7F6B3AFF5C659876DA06767C77D8705846FCA23F822AFB8C`） |
| 1.5.3 | `dsh-toolbox-1.5.3.exe` | 75,632,415 | `35514D002F569E09A441BDB0195F3654A3AC091A2C9EF695F1B5476D371A5529` | 本地副本已清理，配套 `dsh-toolbox-bridge-1.5.3.tgz`（SHA-256: `FEB0CD8B49A54E10156E2E9D8714D5C88DECC671671147F10316A8BB1437D39B`） |

约定 / Rules：

- 新版编译且校验通过后，替换同版本旧产物，删除过期版本目录。
- 不再需要的历史版本，把它的版本号、文件名、大小和 SHA-256 加进上表后再删除。
- `releases/` 不进 git；`docs/RELEASE-<版本>.md` 与 `CHANGELOG.md` 才是仓库里的发布记录。
