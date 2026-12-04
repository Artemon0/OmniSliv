[CmdletBinding()]
param([string]$Compiler = 'ISCC.exe')

$ErrorActionPreference = 'Stop'

function Invoke-RepositoryGit {
    $result = & git -C $PSScriptRoot @args
    if ($LASTEXITCODE -ne 0) { throw "Git завершился кодом $LASTEXITCODE." }
    $result
}

$payloadCommit = Invoke-RepositoryGit log -1 --format=%H HEAD -- portable/
if (!$payloadCommit) { throw 'В истории Git нет папки portable/.' }

$files = Invoke-RepositoryGit ls-tree -r --name-only $payloadCommit -- portable/
if ($files -cnotcontains 'portable/OmniSliv.exe') { throw 'В portable/ не найден OmniSliv.exe.' }

$baseUrl = "https://media.githubusercontent.com/media/Artemon0/OmniSliv/$payloadCommit"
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

$output = Join-Path $PSScriptRoot 'artifacts/installer'
New-Item -ItemType Directory -Force -Path $output | Out-Null
$include = Join-Path $output 'portable-files.isi'
$entries | Set-Content -Encoding utf8 -LiteralPath $include
$package = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'desktop-source/package.json') | ConvertFrom-Json
$script = Join-Path $PSScriptRoot 'installer/OmniSliv.iss'
& $Compiler "/DPortableFiles=$include" "/DAppVersion=$($package.version)" $script
if ($LASTEXITCODE -ne 0) { throw "Inno Setup завершился кодом $LASTEXITCODE." }
