param([string]$Sdk=$env:ANDROID_HOME,[string]$Jdk=$env:JAVA_HOME,
      [string]$Target=(Join-Path $PSScriptRoot '..\..\scrcpy-win64-v5.0.1\MyPhone-Speaker.jar'))
$ErrorActionPreference='Stop'
. "$PSScriptRoot\toolchain.ps1"
$build=Join-Path $PSScriptRoot '..\obj\speaker'
New-Item -ItemType Directory -Force -Path $build | Out-Null
& "$Jdk\bin\javac.exe" -encoding UTF-8 -source 8 -target 8 '-Xlint:-options' -bootclasspath $android -d $build "$PSScriptRoot\Speaker.java"
if($LASTEXITCODE){ throw 'Speaker javac failed' }
& "$Jdk\bin\java.exe" -cp "$tools\lib\d8.jar" com.android.tools.r8.D8 --lib $android --min-api 26 --output $target "$build\io\myphone\sound\Speaker.class"
if($LASTEXITCODE){ throw 'Speaker d8 failed' }
