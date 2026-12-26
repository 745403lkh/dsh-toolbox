# Exercise the same script used by dshx.cmd, with a disposable profile.
$ErrorActionPreference = 'Stop'
$cli = Join-Path $PSScriptRoot '../bin/dshx.ps1'
$root = [IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot ("../_local/recovery-" + [guid]::NewGuid().ToString('N')))).FullName
$manifest = Join-Path $root 'package.json'
$version = (Get-Content -Raw (Join-Path $PSScriptRoot '../package.json') | ConvertFrom-Json).version
$failures = 0
function Check-Result([bool]$Ok, [string]$Label) {
    if ($Ok) { Write-Output "PASS $Label" }
    else { $script:failures++; Write-Output "FAIL $Label" }
}
$good = '{"dsh":{"profile":{"bundles":[]}},"dependencies":{"extra":"1"},"stamp":"2024-06-01T12:00:00+03:00"}'
[IO.File]::WriteAllText($manifest, $good)
$status = & pwsh -NoProfile -File $cli status --profile $root --json | ConvertFrom-Json
Check-Result ($status.toolVersion -ceq $version) 'CLI version follows package'
$tools = [IO.Directory]::CreateDirectory((Join-Path $root '.dsh-external-tools')).FullName
$lease = [IO.File]::Open((Join-Path $tools 'profile.lock'), 'OpenOrCreate', 'ReadWrite', 'None')
try {
    $output = & pwsh -NoProfile -File $cli enable extra --profile $root --json
    Check-Result ($LASTEXITCODE -ne 0 -and ($output | ConvertFrom-Json).ok -eq $false -and
        [IO.File]::ReadAllText($manifest) -ceq $good -and !(Test-Path (Join-Path $tools 'backups'))) 'CLI defers to another profile writer before taking a backup'
} finally { $lease.Dispose() }
$result = & pwsh -NoProfile -File $cli enable extra --profile $root --json | ConvertFrom-Json
Check-Result ($result.changed -and [IO.File]::ReadAllText($result.backupPath) -ceq $good) 'backup contains original data'
$raw = [IO.File]::ReadAllText($manifest)
Check-Result ($raw.Replace('\u002B','+').Replace('\u002b','+').Contains('2024-06-01T12:00:00+03:00')) 'unrelated timestamp stays a string with its original offset'
$output = & pwsh -NoProfile -File $cli disable '@deepseek-ai/dsh-base' --profile $root --json
Check-Result ($LASTEXITCODE -eq 3 -and ($output | ConvertFrom-Json).ok -eq $false) 'protected component returns JSON and exit code 3'
$invalid = $good.Replace('[]','"broken"')
[IO.File]::WriteAllText($manifest, $invalid)
$output = & pwsh -NoProfile -File $cli disable extra --profile $root --json
Check-Result ($LASTEXITCODE -ne 0 -and ($output | ConvertFrom-Json).ok -eq $false -and [IO.File]::ReadAllText($manifest) -ceq $invalid) 'invalid bundle list is not a successful no-op'
[IO.File]::WriteAllText($manifest, '{')
$output = & pwsh -NoProfile -File $cli backups --profile $root --json
Check-Result ($LASTEXITCODE -eq 0 -and ($output | ConvertFrom-Json).backups.Count -eq 1) 'list backups despite broken profile'
[IO.File]::Delete($manifest)
$output = & pwsh -NoProfile -File $cli backups --profile $root --json
Check-Result ($LASTEXITCODE -eq 0 -and ($output | ConvertFrom-Json).backups.Count -eq 1) 'list backups despite missing profile'

$linked = [IO.Directory]::CreateDirectory((Join-Path $root 'linked')).FullName
$external = [IO.Directory]::CreateDirectory((Join-Path $root 'external')).FullName
$tools = Join-Path $linked '.dsh-external-tools'
$file = Join-Path $linked 'package.json'
[IO.File]::WriteAllText($file, $good)
$linkType = if ($IsWindows) { 'Junction' } else { 'SymbolicLink' }
New-Item -ItemType $linkType -Path $tools -Target $external | Out-Null
try {
    & pwsh -NoProfile -File $cli enable extra --profile $linked --json | Out-Null
    Check-Result ($LASTEXITCODE -ne 0 -and [IO.File]::ReadAllText($file) -ceq $good -and
        [IO.Directory]::GetFileSystemEntries($external).Length -eq 0) 'refuse redirected backup and log writes'
} finally { [IO.Directory]::Delete($tools, $false) }
if ($failures) { throw "$failures failed checks" }
