[CmdletBinding()]
param([string]$GameBoosterSource)

$ErrorActionPreference = 'Stop'
$desktop = Join-Path $PSScriptRoot 'desktop-source'
$version = (Get-Content -Raw -LiteralPath (Join-Path $desktop 'package.json') | ConvertFrom-Json).version

& (Join-Path $PSScriptRoot 'Publish-Backend.ps1') -PublishOnly
if ($LASTEXITCODE -ne 0) { throw "Сборка бэкенда завершилась кодом $LASTEXITCODE." }
$previousCore = $env:OMNISLIV_BOOSTER_CORE
if ($GameBoosterSource) {
    $env:OMNISLIV_BOOSTER_CORE = (Resolve-Path -LiteralPath $GameBoosterSource).Path
}
$components = [bool]$env:OMNISLIV_BOOSTER_CORE
Push-Location -LiteralPath $desktop
try {
    npm ci --no-audit --no-fund
    if ($LASTEXITCODE -ne 0) { throw "Установка зависимостей завершилась кодом $LASTEXITCODE." }
    npm run package:win
    if ($LASTEXITCODE -ne 0) { throw "Упаковка завершилась кодом $LASTEXITCODE." }
}
finally {
    Pop-Location
    $env:OMNISLIV_BOOSTER_CORE = $previousCore
}

$layout = if ($components) { "artifacts/desktop/$version/camera-booster" } else { "artifacts/desktop/$version" }
$bundle = Join-Path $PSScriptRoot "$layout/OmniSliv-win32-x64"
$suffix = if ($components) { "-camera-booster" } else { "" }
$output = Join-Path $PSScriptRoot 'artifacts/releases'
New-Item -ItemType Directory -Force -Path $output | Out-Null
$archive = Join-Path $output "OmniSliv-$version-windows-x64$suffix.zip"
$temporary = "$archive.$([guid]::NewGuid().ToString('N')).tmp"
try {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($bundle, $temporary, [IO.Compression.CompressionLevel]::Fastest, $true)
    [IO.File]::Move($temporary, $archive, $true)
    $hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $([IO.Path]::GetFileName($archive))" | Set-Content -Encoding ascii -LiteralPath "$archive.sha256"
    Write-Output $archive
}
finally {
    if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary }
}
