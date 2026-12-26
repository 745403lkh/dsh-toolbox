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
