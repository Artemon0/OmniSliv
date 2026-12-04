[CmdletBinding()]
param([switch]$PublishOnly)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'backend-source/OmniDesk.Backend.csproj'
$version = (Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'desktop-source/package.json') | ConvertFrom-Json).version
$portableBackend = Join-Path $PSScriptRoot "artifacts/desktop/$version/OmniSliv-win32-x64/resources/backend/OmniDesk.Backend.exe"
$output = Join-Path $PSScriptRoot 'artifacts/backend-win-x64'
if (!$PublishOnly -and !(Test-Path -LiteralPath $portableBackend -PathType Leaf)) {
    throw 'Готовая сборка OmniSliv отсутствует. Для отдельной сборки передайте -PublishOnly.'
}

dotnet publish $project -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=None -p:DebugSymbols=false -o $output -nologo
if ($LASTEXITCODE -ne 0) { throw "Сборка бэкенда не удалась. Код $LASTEXITCODE." }
$built = Join-Path $output 'OmniDesk.Backend.exe'
if (!(Test-Path -LiteralPath $built -PathType Leaf)) { throw "Нет результата сборки: $built" }
if ($PublishOnly) { return }

$expectedHash = (Get-FileHash -LiteralPath $built).Hash
if ((Get-FileHash -LiteralPath $portableBackend).Hash -eq $expectedHash) {
    Write-Output 'В сборке уже находится эта сборка бэкенда.'
    return
}

$id = [Guid]::NewGuid().ToString('N')
$staged = "$portableBackend.$id.tmp"
$previous = Join-Path $PSScriptRoot "artifacts/OmniDesk.Backend.$id.previous.exe"
try {
    [IO.File]::Copy($built, $staged)
    [IO.File]::Replace($staged, $portableBackend, $previous)
    if ((Get-FileHash -LiteralPath $portableBackend).Hash -ne $expectedHash) {
        [IO.File]::Replace($previous, $portableBackend, $null)
        throw 'Проверка контрольной суммы не прошла. Предыдущий бэкенд восстановлен.'
    }
    Write-Output "Бэкенд установлен: $portableBackend"
}
finally {
    if (Test-Path -LiteralPath $staged) { Remove-Item -LiteralPath $staged }
}
