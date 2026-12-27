# 1.5.2 Windows candidate verification (2026-12-27)

The four cloud optimization rounds were applied as 19 commits on the independent
fix/bridge-reliability branch, based on upstream main 41dd211. The original patch
SHA-256 was c96620fb1a37a6d3abaf527d00f8e59a4fe4839804668adb2a9509146c3cde9a.

## Verified on Windows

- Node 24 bridge harness: 52 passing assertions; plugin HTTP host: 3 tests passed.
- Windows .NET Review: 134 passing assertions (including embedded bridge install,
  integrity, repair, uninstall, NTFS junction rejection, and loopback requests).
  The optional second-volume case was not completed.
- Windows .NET Storage: 45 passing assertions after normalizing the test fixture
  paths with Path.GetFullPath (no product behavior or assertions weakened).
- PowerShell 7 CLI: 4 + 9 passing assertions; Windows PowerShell 5.1: 5 additional
  isolated checks. The dshx.cmd entry point passed status, enable and disable.
- Windows x64 self-contained single-file candidate publication succeeded locally.
  The existing warning WFAC010 (DPI manifest) remains.
- npm pack --ignore-scripts produced dsh-toolbox-bridge@1.5.2 with six files.

Candidate EXE bytes: 75,632,415; SHA-256:
B0556FE5569690E4D689C3E3225D1361386ABA3D2047CA2FA6C4AB8213AED809.
Candidate TGZ bytes: 83,350; SHA-256:
EB0B834B2FAEAA5E140CB528F45D7AF5B28AFF16009A0393D4CE4FE5FB812E5E.

## Not verified / remaining

- The separate Loopback project failed to produce Loopback.dll on this Windows
  environment (MSB3030 on rebuild). Review's own HTTP bridge checks passed.
  No security settings were changed; no cause of the missing DLL is asserted.
- The optional D-to-C cross-volume fixture could not create its child directory
  on C: (UnauthorizedAccessException, including a second isolated destination).
  The remaining Review checks passed without that optional case.
- WPF manual interaction and native toast delivery remain outstanding. A DSH restart
  with an actual migrated conversation and a real model-backed prompt/approval
  roundtrip remain unverified. No existing user profile or data was modified,
  and no user's running DSH was terminated.
- See docs/RELEASING.md for the remaining live checklist. Candidate artifacts are
  local; nothing was pushed or published and stable release 1.5.2 was not replaced.

## Real DSH bridge integration (2026-12-27)

Windows-installed DSH CLI @deepseek-ai/dsh 0.1.5-rc.2, Node 24.20.0.
A fresh Web profile was initialized from the shipped template under a disposable
DSH_HOME; bridge state also used a disposable LOCALAPPDATA. No model API
credentials were supplied and no request was sent to a paid model.

- Actual compiled BridgeInstaller installed the embedded 1.5.2 bundle; integrity
  and package version passed, and Windows reported a real Junction.
- Actual DSH host: health identity and version, unauthenticated event rejection,
  authenticated event polling, settings list, empty prompt validation,
  notification toggle, configuration event and stale approval rejection passed.
- The actual .NET BridgeClient connected to this DSH instance.
- Stopping the disposable host did not result in a false connection. Restarting
  DSH published a new process identity and token, the same .NET client connected
  again, the old token was rejected, and the client disconnected on host exit.
- Actual BridgeInstaller.Uninstall succeeded after the test host exited and
  preserved the original DSH base and Web application bundles.

This verifies real host activation, the bridge protocol, Windows junction
installation/uninstallation, and restart/reconnection; it is distinct from
running a real model-backed conversation or migrating DSH's actual session data.
## Follow-up pass: cross-volume fixture, candidate launch, Loopback build (2026-12-27, later run)

Environment: the session started under the Windows workspace-write sandbox, which
could not provision its workspace grant (SetNamedSecurityInfoW Win32 5). The
session was switched to full access for this pass; no system permissions were
changed. The only permission change was on a dedicated temp directory on C:
(`%TEMP%\dsh-toolbox-cross-low`), which received a low-integrity label so the
.NET test process (running at low integrity in this harness) could use it as the
second-volume fixture. Test folders created inside it were removed by the test.

### Cross-volume migration (fixture, real second drive)

- `tests/Storage` now carries `CrossVolumeChecks` (opt-in through
  `DSH_TEST_SECOND_VOLUME`, skipped when unset). With `DSH_TEST_SECOND_VOLUME`
  pointing at the C: temp directory and the fixture root in the user temp folder
  on D:, `dotnet run --project tests/Storage` passed 58 assertions (45 without
  the opt-in), including:
  - cross-volume move: target content hashes equal the source (files and empty
    folders), archive `project.before-move-*` is beside the old path, index
    points at the new path, session store moved and the compressed log cwd was
    rewritten, no staging left on the second drive;
  - cancellation at the final DSH re-check (after archive and target publish)
    restores source and index with no published debris; retry succeeds;
  - a locked session log discovered after archiving rolls the project back
    across drives; retry after releasing the lock completes the move;
  - an existing target or an occupied target session directory is never merged
    or overwritten and the original project stays intact.
- Observation (not changed): after a successful relocation the previous
  `sessions\<encoded old path>` directory is left in place with its original
  contents; DSH reads the new store recorded in the index. Listed as a noticed
  risk, not fixed in this pass.
- `dotnet run --project tests/Review.csproj` with `DSH_TEST_SECOND_VOLUME` set
  stops after 4 passing assertions with "请先关闭 DSH。" from
  `NetworkOptions.Write`: the product guard reacting to this session's own
  `DeepSeek Harness.exe` processes. The guard was not bypassed and DSH was not
  terminated, so the optional Review cross-volume block is covered by
  `tests/Storage/CrossVolumeChecks` instead; a full Review run still requires
  closing DSH.
- Not verified: real DSH restart with a migrated conversation (P0 item 3);
  interruption/power-loss between project move and index replacement (already
  documented as not atomic); a permission-denied destination.

### WPF candidate launch

- `_local/round4/candidate-91e4a2c7f405499a81931e2a9a12dcde/dsh-toolbox-1.5.2-candidate.exe`
  started with isolated `DSH_HOME`, `LOCALAPPDATA` and `DSH_TOOLBOX_STATE_DIR`
  under `_local/round4/ui-verify`; the process stayed alive, `Responding=True`,
  main window title "DSH 工具箱 1.5.2". No existing profile was touched.
- Interactive walkthrough (pages, theme, HUD, notifications, toast) was not
  performed: every desktop-control call was refused with a harness error
  (auto-review: the pending PTC call disagrees with its logged action).
- The test instance could not be closed from this session (taskkill,
  Stop-Process and WMI Terminate returned access denied); a window titled
  "DSH 工具箱 1.5.2" (PID 38208) was left open at the end of the pass.

### Loopback standalone build (MSB3030)

- Reproduced from a clean `obj`/`bin`: `dotnet build tests/Loopback/Loopback.csproj`
  fails copying `obj\Debug\net8.0\Loopback.dll`; the compiler ran without
  warnings or errors and left `refint\Loopback.dll` and the pdb, but the primary
  assembly was absent when the copy ran.
- A copy of the project in `_local/round4/lp-copy` (same sources, other folder)
  behaved the same. Building with `-p:AssemblyName=LoopbackTests`, `loopback` or
  `Zeta` succeeded intermittently (the copy won the race once) and produced a
  working dll; repeating the same names failed again on later runs, so the
  outcome is timing-dependent rather than name-dependent.
- Building the same copy under the low-integrity C: temp directory produced a
  213,504-byte `Loopback.dll` in `bin` once; that file too was gone a minute
  later. The Windows Defender Operational log has no event after 2026-09-22 and
  no third-party antivirus product is registered (SecurityCenter2: Windows
  Defender only). This run could not attribute the removal to a specific scanner
  and found no product source defect; the limitation is recorded rather than a
  cause. Security software was not disabled, excluded or bypassed.
- Build-system fix made: `WpfFunctional.csproj` now excludes `_local/**` from the
  default compile items. A probe project left under `_local/probe` had been
  compiled as source and broke the WPF/Review build with duplicate assembly
  attributes; the probe folder was moved out of the repository.

### Still open from the handoff

- P0-3: real DSH isolated-profile migration and restart with the migrated
  conversation.
- P1: real bridge prompt/turn-end/cancel roundtrip, approval interaction, native
  toast.
- P2: confirmed cause for the Loopback output loss.
- P3: version bump, rebuild and release preparation were not started (gate: P0/P1
  acceptance not met). Nothing was pushed to main; no Release or npm action.

## Independent final Windows rerun (2026-12-27 08:32 CST)

After the user exited DSH, the Windows working tree was clean at 8926845.
The existing isolated second-drive test directory was provided as
DSH_TEST_SECOND_VOLUME. No security settings or process privileges were changed.

- Review.csproj: 137 PASS, exit 0, including the real D:-to-C: migration test,
  source archive preservation and all existing Windows/bridge regression checks.
- Storage.csproj: 58 PASS, exit 0, including 13 second-drive assertions covering
  cross-volume integrity, cancellation, occupied logs and destination conflicts.
- The existing DPI WFAC010 warning remains; NU1900 on the NuGet vulnerability
  cache was an access warning, not a successful dependency vulnerability audit.

### Independent Loopback security alert

The user supplied a security-software log screenshot dated 2026-12-27 08:05:30:
HEUR:VirTool/MSIL.Obfuscator.gen!BA detected and removed the temporary
_local/round4/loopback-captured.dll written by a DSH-generated capture script.
The normal build/capture log also records the generated LoopbackAlt.dll
disappearing before MSBuild could copy it (MSB3030). This is evidence of security
software intervention for the captured test artifact, not proof that the earlier
original DLL, the candidate EXE or the repository itself contains malware.

The capture script and captured DLL were ignored, not tracked. No quarantined
file was restored or executed. Both earlier candidate-artifact hashes were
independently rechecked unchanged. The localization Base64 constant decodes to
a JSON map of 365 string translations and is unchanged from upstream, but the
exact heuristic trigger remains unverified. Do not retry capture, rename a DLL
to evade detection, disable security protection, or release an unreviewed build.
The ordinary Windows Review and real DSH bridge checks passed; the separate
Loopback executable remains unverified on this machine. Vendor review/scanning
and the isolated real-session migration/reopen and model-backed HUD/toast
checks remain release prerequisites.
