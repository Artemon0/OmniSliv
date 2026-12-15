param([string]$SdkRoot = $env:ANDROID_HOME)
$ErrorActionPreference = "Stop"
$PSNativeCommandUseErrorActionPreference = $true
$jar = Join-Path $SdkRoot "platforms/android-35/android.jar"
$out = (New-Item -ItemType Directory -Force -Path "$PSScriptRoot/../obj/gateway-test").FullName
$src = "$PSScriptRoot/../src/app/omnisliv/companion"
$key = Join-Path $out "fixture.p12"
if (!(Test-Path -LiteralPath $key)) {
    keytool -genkeypair -alias fixture -keyalg RSA -keystore $key -storepass fixture -dname "CN=fixture" -ext "bc=ca:true" -ext "san=ip:127.0.0.1" -validity 3650
}
javac --release 17 -encoding UTF-8 -cp $jar -d $out "$src/Gateway.java" "$src/PhoneLink.java" "$PSScriptRoot/GatewayTest.java"
java -cp "$out;$jar" app.omnisliv.companion.GatewayTest $key
