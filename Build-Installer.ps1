[CmdletBinding()]
param(
    [string]$Compiler = 'ISCC.exe',
    [switch]$Offline,
    [ValidatePattern('^[a-f0-9]{40}$')][string]$PayloadCommit,
    [string]$PortablePath = (Join-Path $PSScriptRoot 'portable'),
    [string]$OutputDirectory = (Join-Path $PSScriptRoot 'artifacts/installer')
)

$ErrorActionPreference = 'Stop'

function Invoke-RepositoryGit {
    $result = & git -C $PSScriptRoot @args
    if ($LASTEXITCODE -ne 0) { throw "Git завершился кодом $LASTEXITCODE." }
    $result
}

$output = (New-Item -ItemType Directory -Force -Path $OutputDirectory).FullName
$package = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'desktop-source/package.json') | ConvertFrom-Json
$mode = if ($Offline) { 'Offline' } else { 'Online' }
$include = Join-Path $output "portable-files-$mode.isi"
if ($Offline) {
    $portable = (Resolve-Path -LiteralPath $PortablePath).Path
    if (!(Test-Path -LiteralPath (Join-Path $portable 'OmniSliv.exe') -PathType Leaf)) {
        throw "В $portable не найден OmniSliv.exe."
    }
    'Source: "{0}\*"; DestDir: "{{app}}\OmniSliv-win32-x64"; Flags: ignoreversion recursesubdirs createallsubdirs' -f $portable |
        Set-Content -Encoding utf8 -LiteralPath $include
}
else {
    if (!$PayloadCommit) {
        Invoke-RepositoryGit fetch origin 'refs/heads/portable' | Out-Null
        $PayloadCommit = Invoke-RepositoryGit rev-parse FETCH_HEAD
    }
    $files = Invoke-RepositoryGit ls-tree -r --name-only $payloadCommit -- portable/
    $requiredFiles = @(
        'portable/OmniSliv.exe'
        'portable/resources/app.asar'
        'portable/resources/backend/OmniDesk.Backend.exe'
        'portable/resources/app.asar.unpacked/node_modules/koffi/build/koffi/win32_x64/koffi.node'
    )
    foreach ($requiredFile in $requiredFiles) {
        if ($files -cnotcontains $requiredFile) { throw "В опубликованной сборке отсутствует $requiredFile." }
    }

    $baseUrl = "https://media.githubusercontent.com/media/Artemon0/OmniSliv/$PayloadCommit"
    $entries = foreach ($path in $files) {
        $pointer = (Invoke-RepositoryGit show "${payloadCommit}:$path") -join "`n"
        if ($pointer -cnotmatch '\Aversion https://git-lfs.github.com/spec/v1\noid sha256:([a-f0-9]{64})\nsize ([0-9]+)\z') {
            throw "Файл $path должен храниться в Git LFS."
        }
        $hash = $Matches[1]
        $size = $Matches[2]

        $relativePath = $path.Substring('portable/'.Length)
        $name = [IO.Path]::GetFileName($relativePath)
        $folder = [IO.Path]::GetDirectoryName($relativePath)
        $dest = Join-Path '{app}\OmniSliv-win32-x64' $folder
        $encodedPath = ($path.Split('/') | ForEach-Object { [Uri]::EscapeDataString($_) }) -join '/'
        'Source: "{0}/{1}"; DestDir: "{2}"; DestName: "{3}"; ExternalSize: {4}; Hash: "{5}"; Flags: external download ignoreversion' -f `
            $baseUrl, $encodedPath, $dest, $name, $size, $hash
    }

    $entries | Set-Content -Encoding utf8 -LiteralPath $include
}
$script = Join-Path $PSScriptRoot 'installer/OmniSliv.iss'
& $Compiler "/O$output" "/DPortableFiles=$include" "/DAppVersion=$($package.version)" "/DSetupMode=$mode" $script
if ($LASTEXITCODE -ne 0) { throw "Inno Setup завершился кодом $LASTEXITCODE." }
