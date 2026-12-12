param([string]$Sdk=$env:ANDROID_HOME,[string]$Jdk=$env:JAVA_HOME)
$ErrorActionPreference='Stop'
. "$PSScriptRoot\toolchain.ps1"
$env:JAVA_HOME=$Jdk
$build=Join-Path $PSScriptRoot '..\obj\android'
$apk=Join-Path $PSScriptRoot '..\..\scrcpy-win64-v5.0.1\MyPhone-Desk.apk'
$key=Join-Path $env:USERPROFILE '.android\debug.keystore'
function Invoke-BuildTool($executable) {
    & $executable @args
    if($LASTEXITCODE -ne 0){throw "$executable failed: $LASTEXITCODE"}
}
New-Item -Path "$build\classes","$build\dex" -ItemType Directory -Force | Out-Null
if(!(Test-Path -LiteralPath $key)){
    New-Item -Path (Split-Path $key) -ItemType Directory -Force | Out-Null
    Invoke-BuildTool "$Jdk\bin\keytool.exe" -genkeypair -keystore $key -storepass android -alias androiddebugkey -keypass android -keyalg RSA -validity 10000 -dname "CN=Android Debug,O=Android,C=US"
}
Invoke-BuildTool "$Jdk\bin\javac.exe" -encoding UTF-8 -source 8 -target 8 '-Xlint:-options' -bootclasspath "$android;$tools\core-lambda-stubs.jar" -d "$build\classes" "$PSScriptRoot\Desk.java"
Invoke-BuildTool "$Jdk\bin\jar.exe" cf "$build\desk.jar" -C "$build\classes" .
Invoke-BuildTool "$Jdk\bin\java.exe" -cp "$tools\lib\d8.jar" com.android.tools.r8.D8 --lib $android --min-api 26 --output "$build\dex" "$build\desk.jar"
Invoke-BuildTool "$tools\aapt2.exe" link -I $android --manifest "$PSScriptRoot\AndroidManifest.xml" -o "$build\base.apk"
Invoke-BuildTool "$Jdk\bin\jar.exe" uf "$build\base.apk" -C "$build\dex" classes.dex
Invoke-BuildTool "$tools\zipalign.exe" -f 4 "$build\base.apk" "$build\aligned.apk"
Invoke-BuildTool "$Jdk\bin\java.exe" -jar "$tools\lib\apksigner.jar" sign --v4-signing-enabled false --ks $key --ks-pass pass:android --key-pass pass:android --ks-key-alias androiddebugkey --out $apk "$build\aligned.apk"
Invoke-BuildTool "$Jdk\bin\java.exe" -jar "$tools\lib\apksigner.jar" verify $apk
