param(
    [string]$Profile = (Join-Path $env:USERPROFILE ".dsh\profiles\desktop"),
    [switch]$NoBundles
)
$ErrorActionPreference = 'Stop'
$name = 'dsh-toolbox-bridge'
$pkgPath = Join-Path $Profile 'package.json'
$stamp = (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [guid]::NewGuid().ToString('N')
Copy-Item $pkgPath "$pkgPath.bak-toolbox-$stamp" -Force

$original = [IO.File]::ReadAllText($pkgPath)
$json = $original | ConvertFrom-Json
if ($json.dsh.profile.bundles -isnot [array]) { throw "Invalid profile: $pkgPath" }
$src = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not (Test-Path (Join-Path $Profile 'package.json'))) { throw "profile not found: $Profile" }

# Keep the installed copy outside the profile so a later pnpm install can link to it.
$store = Join-Path $env:LOCALAPPDATA "dsh-toolbox\bridge"
New-Item -ItemType Directory -Force -Path $store | Out-Null
foreach ($file in 'package.json', 'cordis.patch.yml', 'README.md', 'icon.png') {
    if (Test-Path (Join-Path $src $file)) { Copy-Item (Join-Path $src $file) $store -Force }
}
$lib = Join-Path $store 'lib'
New-Item -ItemType Directory -Force -Path $lib | Out-Null
Copy-Item -LiteralPath (Join-Path $src 'lib\settings.js') -Destination $lib -Force
Copy-Item -LiteralPath (Join-Path $src 'lib\composer.js') -Destination $lib -Force
Copy-Item -LiteralPath (Join-Path $src 'lib\client.js') -Destination $lib -Force
Copy-Item -LiteralPath (Join-Path $src 'lib\index.js') -Destination $lib -Force

$link = Join-Path $Profile "node_modules\$name"
if (Test-Path $link) {
    $item = Get-Item $link -Force
    if (-not ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Existing non-link preserved: $link"
    }
}
New-Item -ItemType Directory -Force -Path (Split-Path $link) | Out-Null

if ($null -eq $json.dependencies) { $json | Add-Member -NotePropertyName dependencies -NotePropertyValue ([pscustomobject]@{}) }
$spec = 'link:' + ($store -replace '\\', '/')
$json.dependencies | Add-Member -NotePropertyName $name -NotePropertyValue $spec -Force
if (-not $NoBundles) {
    $bundles = @($json.dsh.profile.bundles)
    if ($bundles -notcontains $name) { $json.dsh.profile.bundles = @($bundles + $name) }
}
$temp = "$pkgPath.$stamp.tmp"
try {
    $output = ConvertTo-Json -InputObject $json -Depth 100 -WarningAction Stop
    [IO.File]::WriteAllText($temp, $output, (New-Object System.Text.UTF8Encoding($false)))
    $parsed = [IO.File]::ReadAllText($temp) | ConvertFrom-Json
    if ($parsed.dsh.profile.bundles -isnot [array]) { throw 'Invalid bundles array' }
    if ([IO.File]::ReadAllText($pkgPath) -cne $original) { throw 'Profile changed during operation' }
    $previous = "$link.$stamp"
    $moved = $false
    $created = $false
    if (Test-Path -LiteralPath $link) {
        if (-not ((Get-Item -LiteralPath $link -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Existing non-link preserved: $link"
        }
        [IO.Directory]::Move($link, $previous)
        $moved = $true
    }
    try {
        New-Item -ItemType Junction -Path $link -Target $store | Out-Null
        $created = $true
        if ([IO.File]::ReadAllText($pkgPath) -cne $original) { throw 'Profile changed during operation' }
        [IO.File]::Replace($temp, $pkgPath, "$temp.previous")
    } catch {
        if ($created) { [IO.Directory]::Delete($link, $false) }
        if ($moved) { [IO.Directory]::Move($previous, $link) }
        throw
    }
    if ($moved) { [IO.Directory]::Delete($previous, $false) }
    [IO.File]::Delete("$temp.previous")
} finally {
    [IO.File]::Delete($temp)
}
Write-Host "installed $name"
Write-Host "  store : $store"
Write-Host "  link  : $link"
Write-Host "profile : $pkgPath (backup: $pkgPath.bak-toolbox-$stamp)"
Write-Host "Restart DSH, then open DSH Toolbox HUD (--hud); the header shows the connected version."
