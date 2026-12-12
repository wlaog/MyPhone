$ErrorActionPreference = 'Stop'
$runtime = Join-Path $PSScriptRoot '..\scrcpy-win64-v5.0.1'
[void][Reflection.Assembly]::LoadFrom((Join-Path $runtime 'MyPhone.exe'))

function Assert-LauncherTest([bool]$Condition, [string]$Name) {
    if (-not $Condition) { throw "Failed: $Name" }
    Write-Output "PASS $Name"
}

$devices = [MyPhone.Device]::Parse("List of devices attached\na unauthorized\nb device model:Test_A transport_id:1\n192.0.2.1:5555 device model:Test_A\nx offline".Replace('\n', [Environment]::NewLine))
Assert-LauncherTest ($devices.Count -eq 4 -and $devices[0].Serial -eq 'b' -and $devices[1].Wireless -and !$devices[2].Ready) 'Multiple devices and authorization'
$profiles = [MyPhone.Settings]::new()
Assert-LauncherTest ($profiles.Presets[0].Args() -contains '--stay-awake') 'Daily preset'
Assert-LauncherTest ($profiles.Presets[1].Args() -contains '--turn-screen-off') 'Screen off'
Assert-LauncherTest ($profiles.Presets[2].Args() -contains '--no-audio' -and $profiles.Presets[2].Args() -contains '--fullscreen') 'Fullscreen game'
Assert-LauncherTest (-not ($profiles.Presets[3].Args() -match '^--max-size') -and $profiles.Presets[3].Args() -contains '--video-bit-rate=24M') 'Native quality'
$options = $profiles.Active.Args()
[MyPhone.Engine]::ApplyExtra($options, '--max-fps=30 --window-title="USB test"')
Assert-LauncherTest ($options.Contains('--window-title=USB test') -and $options.Contains('--max-fps=30') -and !$options.Contains('--max-fps=60')) 'Quoted value and override'
$profiles.Active.Extra = '--window-title="USB test"'
$serializer = [Xml.Serialization.XmlSerializer]::new([MyPhone.Settings])
$stream = [IO.MemoryStream]::new()
$serializer.Serialize($stream, $profiles)
$stream.Position = 0
$loaded = $serializer.Deserialize($stream)
$stream.Dispose()
Assert-LauncherTest ($loaded.Presets.Count -eq 4 -and $loaded.Active.Extra -eq $profiles.Active.Extra) 'Settings round trip'
$apps = @([MyPhone.DeviceChoice]::Read('--list-apps', " * Settings       com.android.settings`n - Long app title`n                                  com.example.app", ''))
Assert-LauncherTest ($apps.Count -eq 2 -and $apps[1].Value -eq 'com.example.app') 'Application picker'
$cameras = @([MyPhone.DeviceChoice]::Read('--list-camera-sizes', "    --camera-id=4    (back, 3840x2592)`n        - 1920x1080", ''))
Assert-LauncherTest ($cameras.Count -eq 2 -and $cameras[1].Size -eq '1920x1080') 'Camera picker'
$encoders = @([MyPhone.DeviceChoice]::Read('--list-encoders', "   --video-codec=h265 --video-encoder=OMX.test    (hw)", 'h265'))
Assert-LauncherTest ($encoders[0].Value -eq 'OMX.test') 'Encoder picker'

# Use a deliberately absent serial so validation cannot start a real session.
$cases = [Collections.Generic.List[object]]::new()
foreach ($profile in $profiles.Presets) { $cases.Add($profile.Args().ToArray()) }
$cases.Add($profiles.Active.Args($false).ToArray() + @('--no-window','--no-playback','--record=test file.mp4'))
$cases.Add([MyPhone.Profile]::Preset(4).Args().ToArray() + @('--new-display','--flex-display','--start-app=com.android.settings'))
$cases.Add(@('--video-source=camera','--camera-id=1','--camera-size=1280x720','--no-audio'))
$cases.Add(@('--video-source=camera','--camera-id=4','--max-size=1920','--no-audio'))
$cases.Add(@('--tcpip'))
$cases.Add(@('--no-window','--no-video','--no-control'))
$cases.Add(@('--no-video','--no-audio','--keyboard=uhid','--mouse=uhid'))
foreach ($case in $cases) {
    $info = [Diagnostics.ProcessStartInfo]::new((Join-Path $runtime 'scrcpy.exe'), '--serial=__MY_PHONE_MISSING_TEST_DEVICE__ ' + [MyPhone.Engine]::Join([string[]]$case))
    $info.UseShellExecute = $false
    $info.WorkingDirectory = $runtime
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $p = [Diagnostics.Process]::Start($info)
    $output = $p.StandardOutput.ReadToEnd() + $p.StandardError.ReadToEnd()
    $p.WaitForExit()
    $p.Dispose()
    if ($output -notmatch 'Could not find|not found|No ADB device') { throw "$case`n$output" }
}
Write-Output "PASS $($cases.Count) scrcpy option sets"

$fixture = Join-Path $PSScriptRoot 'obj\workstation-test'
$env:CODEX_HOME = Join-Path $fixture 'codex'
$env:MYPHONE_TASKS = Join-Path $fixture 'jobs'
$sessions = Join-Path $env:CODEX_HOME 'sessions\2026\01\01'
New-Item -ItemType Directory -Path $sessions,$env:MYPHONE_TASKS -Force | Out-Null
@'
{"type":"turn_context","payload":{"model":"test-model"}}
{"type":"event_msg","payload":{"type":"task_started"}}
{"type":"event_msg","payload":{"type":"token_count","info":{"total_token_usage":{"total_tokens":1234}}}}
{"type":"event_msg","payload":{"type":"task_complete"}}
'@ | Set-Content -LiteralPath "$sessions\rollout-test-abc123.jsonl" -Encoding utf8
'{"experiment":"test-case","progress":0.75,"loss_history":[0.5,0.1]}' | Set-Content -LiteralPath "$env:MYPHONE_TASKS\run.json" -Encoding utf8
$board=[MyPhone.Dashboard]::new()
$board.MonitorCodex=$true
$state=$board.Read()
Assert-LauncherTest ($state.extra -match 'test-model' -and $state.extra -match '1234 tokens') 'Codex lifecycle metadata'
Assert-LauncherTest ($state.task -match 'test-case' -and $state.progress -eq 0.75 -and $state.Loss.Length -eq 2) 'Experiment and loss history'
$lab=[MyPhone.Inertial]::new()
$samples=[double[]]::new(256)
$csv=Join-Path $fixture 'imu.csv'
$rows=@([MyPhone.ImuSample]::Header)
for($i=0;$i -lt 256;$i++){
    $samples[$i]=[Math]::Sin(2*[Math]::PI*16*$i/256)
    $t=100000000000L+$i*10000000L
    $line="$t,$($samples[$i].ToString('R',[cultureinfo]::InvariantCulture)),0,9.81,$t,0,0,0,$t,0,0,0,1"
    $rows+=$line
    $lab.Accept('I '+$line.Replace(',',' '))
}
$rows | Set-Content -LiteralPath $csv -Encoding ascii
$data=[MyPhone.Inertial]::Load($csv)
Assert-LauncherTest ($lab.Count -eq 256 -and $data.Length -eq 256 -and [MyPhone.Inertial]::Rate($data) -eq 100) 'IMU timestamps / CSV replay'
$amp=[MyPhone.Inertial]::Spectrum($samples)
Assert-LauncherTest ([math]::Abs($amp[16]-1) -lt 0.001 -and $amp[16] -eq ($amp | Measure-Object -Maximum).Maximum) 'Hann FFT peak and amplitude'
[MyPhone.Inertial]::ExportMat($csv,"$fixture\imu.mat")
Assert-LauncherTest ((Get-Item -LiteralPath "$fixture\imu.mat").Length -gt (256*13*8)) 'MAT v4 export'

$tone=0
$pcm=[byte[]](0,128,254,127)
$peak=[MyPhone.PhoneSpeaker]::Scale($pcm,4,50,[ref]$tone)
Assert-LauncherTest ($peak -eq 16384 -and ($pcm -join ',') -eq '0,192,255,63') 'Stereo PCM16 signed gain'
$tone=24000
$pcm=[byte[]]::new(1920)
$peak=[MyPhone.PhoneSpeaker]::Scale($pcm,1920,100,[ref]$tone)
Assert-LauncherTest ($peak -gt 3000 -and $tone -eq 23520) 'Speaker chime'
$peak=[MyPhone.PhoneSpeaker]::Scale($pcm,1920,0,[ref]$tone)
Assert-LauncherTest ($peak -eq 0 -and ($pcm | Measure-Object -Sum).Sum -eq 0) 'Speaker mute'
Assert-LauncherTest (Test-Path -LiteralPath "$runtime\MyPhone-Speaker.jar") 'Android speaker payload'

# Include Ctrl-Z, CRLF and every byte value in a packet sent through the Windows adb text pipe.
$writePacket=[MyPhone.PhoneSpeaker].GetMethod('WritePacket',[Reflection.BindingFlags]'NonPublic,Static')
$pcm=[byte[]]::new(65536)
([byte[]](0..255)).CopyTo($pcm,0)
$pcm[512]=13
$pcm[513]=10
$encoded=[char[]]::new(87384)
foreach($size in 1920,1924,1928,65536){
    $writer=[IO.StringWriter]::new()
    $writer.NewLine=[char]10
    $writePacket.Invoke($null,@($writer,$pcm,$size,$encoded))
    $expected=[Convert]::ToBase64String($pcm,0,$size)+[char]10
    Assert-LauncherTest ($writer.ToString() -ceq $expected) "Speaker packet $size bytes without raw control characters"
    $writer.Dispose()
}
