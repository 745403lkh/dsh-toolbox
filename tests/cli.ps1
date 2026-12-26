$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot ("..\_local\cli-" + [guid]::NewGuid().ToString("N"))
$oldHome = $env:DSH_HOME
$oldProfile = $env:DSH_PROFILE_DIR
$cli = Join-Path $PSScriptRoot '..\bin\dshx.ps1'
try {
    $env:DSH_HOME = [IO.Directory]::CreateDirectory($root).FullName
    $env:DSH_PROFILE_DIR = [IO.Directory]::CreateDirectory((Join-Path $root 'selected')).FullName
    $desktop = [IO.Directory]::CreateDirectory((Join-Path $root 'profiles\desktop')).FullName
    $file = Join-Path $env:DSH_PROFILE_DIR 'package.json'
    $default = Join-Path $desktop 'package.json'
    $fixture = '{"dsh":{"profile":{"bundles":[]}},"dependencies":{"extra":"1.0.0"}}'
    [IO.File]::WriteAllText($default, $fixture)
    foreach ($initial in '[]','["demo"]','["demo","another"]') {
        [IO.File]::WriteAllText($file, $fixture.Replace('[]',$initial))
        foreach ($action in 'enable','enable','disable','disable') {
            $output = & pwsh -NoProfile -File $cli $action extra --json
            if ($LASTEXITCODE) { throw ($output -join ' ') }
            $actual = ([IO.File]::ReadAllText($file) | ConvertFrom-Json).dsh.profile.bundles
            $expected = @($initial | ConvertFrom-Json)
            if ($action -eq 'enable') { $expected += 'extra' }
            if ($actual -isnot [array] -or ($actual -join ',') -cne ($expected -join ',')) { throw "Array mismatch: $initial $action" }
            if ([IO.File]::ReadAllText($default) -cne $fixture) { throw 'Unexpected desktop write' }
        }
        Write-Output "PASS $initial"
    }
    $env:DSH_PROFILE_DIR = Join-Path $root missing
    & pwsh -NoProfile -File $cli enable extra --json 2>$null | Out-Null
    if (!$LASTEXITCODE -or [IO.File]::ReadAllText($default) -cne $fixture) { throw 'Invalid profile fallback' }
    & pwsh -NoProfile -File $cli enable extra --profile desktop --json | Out-Null
    if ($LASTEXITCODE -or [IO.File]::ReadAllText($default) -notmatch '"bundles":\s*\[\s*"extra"') { throw 'Explicit profile failed' }
    $env:DSH_PROFILE_DIR = $null
    & pwsh -NoProfile -File $cli disable extra --json | Out-Null
    if ($LASTEXITCODE -or [IO.File]::ReadAllText($default) -notmatch '"bundles":\s*\[\s*\]') { throw 'Default profile failed' }
    Write-Output 'PASS profile precedence'
} finally {
    $env:DSH_HOME = $oldHome
    $env:DSH_PROFILE_DIR = $oldProfile
}
