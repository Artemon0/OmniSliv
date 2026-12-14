$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:GITHUB_REF_TYPE -ne 'tag') {
    throw 'Only run this script in a tag workflow.'
}
$version = (Get-Content desktop-source/package.json -Raw | ConvertFrom-Json).version
$out = (Resolve-Path artifacts/releases).Path
$zip = "OmniSliv-$version-windows-x64.zip"
foreach ($file in $zip, "OmniSliv-$version-linux-x64.tar.gz") {
    $hash = (Get-FileHash "$out/$file").Hash
    if ((Get-Content "$out/$file.sha256" -Raw).Trim() -ne "$hash  $file") {
        throw "Checksum mismatch for $file"
    }
}

$setup = "$env:RUNNER_TEMP/inno.exe"
$tools = "$env:RUNNER_TEMP/InnoSetup"
Invoke-WebRequest 'https://github.com/jrsoftware/issrc/releases/download/is-7_1_1/innosetup-7.1.1-x64.exe' -OutFile $setup
if ((Get-FileHash $setup).Hash -ne '8a5a6711c3766a6e5fb74f280ba0e3551e719ce94538d901fdbd1f8f9920b3f0') {
    throw 'Unexpected Inno Setup installer hash'
}
$proc = Start-Process -FilePath $setup -ArgumentList "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CURRENTUSER /DIR=""$tools""" -WindowStyle Hidden -Wait -PassThru
if ($proc.ExitCode -ne 0) { throw "Inno Setup installation failed ($($proc.ExitCode))" }
$compiler = "$tools/ISCC.exe"
[IO.Compression.ZipFile]::ExtractToDirectory("$out/$zip", $env:RUNNER_TEMP)
Move-Item -LiteralPath "$env:RUNNER_TEMP/OmniSliv-win32-x64" -Destination portable
./Build-Installer.ps1 -Compiler $compiler -Offline -OutputDirectory $out

# Use a separate index to publish only the LFS payload and its attributes.
git fetch origin refs/heads/portable
$parent = git rev-parse FETCH_HEAD
git lfs install --local
git config user.name 'github-actions[bot]'
git config user.email '41898282+github-actions[bot]@users.noreply.github.com'
$env:GIT_INDEX_FILE = "$env:RUNNER_TEMP/portable.index"
try {
    git read-tree --empty
    git add -f -- .gitattributes portable
    $tree = git write-tree
    $commit = git commit-tree $tree -p $parent -m "Publish OmniSliv $env:GITHUB_REF_NAME portable payload"
} finally {
    Remove-Item Env:GIT_INDEX_FILE
}
git push origin "${commit}:refs/heads/portable"
./Build-Installer.ps1 -Compiler $compiler -PayloadCommit $commit -OutputDirectory $out
$source = (Resolve-Path portable).Path
foreach ($mode in 'Offline', 'Online') {
    $file = "OmniSliv-Setup-$version-$mode.exe"
    $target = "$env:RUNNER_TEMP/test-$mode"
    $log = "$env:RUNNER_TEMP/$mode.log"
    $options = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /NOICONS /DIR=""$target"" /LOG=""$log"""
    $test = Start-Process -FilePath "$out/$file" -ArgumentList $options -Wait -PassThru -WindowStyle Hidden
    if ($test.ExitCode -ne 0) {
        Get-Content $log -Tail 25
        throw "$mode setup failed ($($test.ExitCode))"
    }
    foreach ($item in Get-ChildItem $source -File -Recurse) {
        $path = [IO.Path]::GetRelativePath($source, $item.FullName)
        $installed = "$target/OmniSliv-win32-x64/$path"
        if ((Get-FileHash $item.FullName).Hash -ne (Get-FileHash $installed).Hash) {
            throw "$mode installed a different file at $path"
        }
    }
    Write-Host "$mode installation verified"
    $hash = (Get-FileHash "$out/$file").Hash.ToLowerInvariant()
    "$hash  $file" | Set-Content -Encoding ascii "$out/$file.sha256"
}
