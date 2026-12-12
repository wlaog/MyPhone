$localConfig = Join-Path $PSScriptRoot 'local.psd1'
if (!$Sdk) { $Sdk = $env:ANDROID_SDK_ROOT }
if ((!$Sdk -or !$Jdk) -and (Test-Path -LiteralPath $localConfig)) {
    $localPaths = Import-PowerShellDataFile -LiteralPath $localConfig
    if (!$Sdk) { $Sdk = $localPaths.Sdk }
    if (!$Jdk) { $Jdk = $localPaths.Jdk }
}
if (!$Sdk -or !$Jdk) { throw 'Set ANDROID_HOME and JAVA_HOME or supply -Sdk and -Jdk.' }
$tools = Join-Path $Sdk 'build-tools\35.0.0'
$android = Join-Path $Sdk 'platforms\android-35\android.jar'
foreach ($file in $android, "$tools\lib\d8.jar", "$Jdk\bin\javac.exe") {
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) { throw "Missing build tool: $file" }
}
