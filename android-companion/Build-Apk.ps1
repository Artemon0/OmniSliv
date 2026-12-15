[CmdletBinding()]
param(
    [string]$SdkRoot = $env:ANDROID_HOME,
    [string]$BuildTools,
    [string]$OutputDirectory = (Join-Path $PSScriptRoot '../artifacts/android')
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

if (!$SdkRoot) { throw 'Укажите -SdkRoot или ANDROID_HOME.' }
$androidJar = (Resolve-Path -LiteralPath (Join-Path $SdkRoot 'platforms/android-35/android.jar')).Path
if (!$BuildTools) { $BuildTools = Join-Path $SdkRoot 'build-tools/35.0.0' }
$BuildTools = (Resolve-Path -LiteralPath $BuildTools).Path
$java = if ($env:JAVA_HOME) { Join-Path $env:JAVA_HOME 'bin' } else { '' }
$javac = if ($java) { Join-Path $java 'javac.exe' } else { 'javac.exe' }
$keytool = if ($java) { Join-Path $java 'keytool.exe' } else { 'keytool.exe' }
$working = Join-Path $PSScriptRoot 'obj/apk'
$classes = Join-Path $working ('classes-' + [guid]::NewGuid().ToString('N'))
$dex = Join-Path $working 'dex'
New-Item -ItemType Directory -Force -Path $classes, $dex, $OutputDirectory | Out-Null
$OutputDirectory = (Resolve-Path -LiteralPath $OutputDirectory).Path
$manifest = Join-Path $PSScriptRoot 'AndroidManifest.xml'
$sources = Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Recurse -Filter '*.java' |
    ForEach-Object FullName

$zxing = Join-Path $working 'zxing-core-3.5.4.jar'
$zxingSha256 = '71DE5D89341B5FCF5DD89DA7F44E84D825D0E084CDF3EC77C9ABE26B0F0CEB13'
if (!(Test-Path -LiteralPath $zxing)) {
    Invoke-WebRequest -Uri 'https://repo.maven.apache.org/maven2/com/google/zxing/core/3.5.4/core-3.5.4.jar' -OutFile $zxing
}
if ((Get-FileHash -LiteralPath $zxing -Algorithm SHA256).Hash -ne $zxingSha256) {
    throw 'Неверная контрольная сумма ZXing.'
}
& $javac --release 17 -encoding UTF-8 -classpath "$androidJar;$zxing" -d $classes @sources
$classJar = Join-Path $working 'classes.jar'
$jar = if ($java) { Join-Path $java 'jar.exe' } else { 'jar.exe' }
& $jar --create --file $classJar -C $classes .
& (Join-Path $BuildTools 'd8.bat') --release --min-api 26 --lib $androidJar --output $dex $classJar $zxing
$unsigned = Join-Path $working 'unsigned.apk'
$aligned = Join-Path $working 'aligned.apk'
$aapt2 = Join-Path $BuildTools 'aapt2.exe'
$resources = Join-Path $working 'resources.zip'
& $aapt2 compile --dir (Join-Path $PSScriptRoot 'res') -o $resources
$assets = Join-Path $PSScriptRoot 'assets'
& $aapt2 link -A $assets -I $androidJar --manifest $manifest -o $unsigned $resources
Push-Location -LiteralPath $dex
try {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ZXING-LICENSE.txt') -Destination $dex -Force
    & (Join-Path $BuildTools 'aapt.exe') add $unsigned classes.dex ZXING-LICENSE.txt
}
finally { Pop-Location }
& (Join-Path $BuildTools 'zipalign.exe') -f -p 4 $unsigned $aligned

$keyDirectory = Join-Path $env:LOCALAPPDATA 'OmniSlivDev/signing'
$key = Join-Path $keyDirectory 'companion.p12'
$passwordFile = Join-Path $keyDirectory 'companion-password.txt'
New-Item -ItemType Directory -Force -Path $keyDirectory | Out-Null
if (!(Test-Path -LiteralPath $key)) {
    if (!(Test-Path -LiteralPath $passwordFile)) {
        $secret = [Convert]::ToHexString([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
        Set-Content -Encoding ascii -LiteralPath $passwordFile -Value $secret
    }
    & $keytool -genkeypair -alias omnisliv-dev -keystore $key -storetype PKCS12 -storepass:file $passwordFile -keypass:file $passwordFile -keyalg RSA -keysize 3072 -validity 3650 -dname 'CN=OmniSliv Development'
}
$apk = Join-Path $OutputDirectory 'OmniSliv-Android.apk'
& (Join-Path $BuildTools 'apksigner.bat') sign --v4-signing-enabled false --ks $key --ks-key-alias omnisliv-dev --ks-pass "file:$passwordFile" --out $apk $aligned
& (Join-Path $BuildTools 'apksigner.bat') verify --verbose --print-certs $apk
$hash = (Get-FileHash -LiteralPath $apk -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  OmniSliv-Android.apk" | Set-Content -Encoding ascii -LiteralPath "$apk.sha256"
Get-Item -LiteralPath $apk
