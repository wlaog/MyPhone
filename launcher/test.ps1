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

Add-Type -TypeDefinition @'
using System;
public static class SpeakerChecks {
    public static byte[] Sine(int hz,int amplitude,int frames,bool anti=false) {
        byte[] raw=new byte[frames*4];
        for(int i=0;i<frames;i++){
            int a=(int)(amplitude*Math.Sin(2*Math.PI*i*hz/48000));
            int b=anti?-a:a;
            raw[i*4]=(byte)a;raw[i*4+1]=(byte)(a>>8);
            raw[i*4+2]=(byte)b;raw[i*4+3]=(byte)(b>>8);
        }
        return raw;
    }
    public static double Amplitude(byte[] raw,int measureHz) {
        double re=0,im=0;
        const int frames=4800;
        for(int i=0;i<frames;i++){
            int j=raw.Length-frames*4+4*i;
            int v=(short)(raw[j]|raw[j+1]<<8);
            double phase=2*Math.PI*i*measureHz/48000;
            re+=v*Math.Cos(phase);im+=v*Math.Sin(phase);
        }
        return 2*Math.Sqrt(re*re+im*im)/frames;
    }
}
'@
$processPcm=[MyPhone.SoundDsp].GetMethod('Process')
function Measure-SoundEffect($Profile,$Hz,$Amplitude,$MeasureHz,$Anti) {
    $processor=[MyPhone.SoundDsp]::new()
    $processor.Configure($Profile,$true,$true)
    $samples=[SpeakerChecks]::Sine($Hz,$Amplitude,96000,$Anti)
    $block=[byte[]]::new(1920)
    for($i=0;$i -lt $samples.Length;$i+=$block.Length){
        [Buffer]::BlockCopy($samples,$i,$block,0,$block.Length)
        [void]$processPcm.Invoke($processor,@($block,$block.Length,100,0))
        [Buffer]::BlockCopy($block,0,$samples,$i,$block.Length)
    }
    return [SpeakerChecks]::Amplitude($samples,$MeasureHz)
}
$dsp=[MyPhone.SoundDsp]::new()
$effect=[MyPhone.SoundProfile]::new()
$effect.Eq[5]=6
$raw=[SpeakerChecks]::Sine(1000,25000,4800,$true)
$original=[Convert]::ToBase64String($raw)
$dsp.Configure($effect,$false,$true)
[void]$processPcm.Invoke($dsp,@($raw,$raw.Length,100,0))
Assert-LauncherTest ([Convert]::ToBase64String($raw) -ceq $original) 'Bit-exact stereo bypass'
$eq=(Measure-SoundEffect $effect 1000 5000 1000 $false)
Assert-LauncherTest ($eq -gt 9700 -and $eq -lt 10200) '1 kHz EQ +6 dB'
$effect.Eq[5]=0
$effect.Voice=100
Assert-LauncherTest ((Measure-SoundEffect $effect 2400 5000 2400 $false) -gt 9700 -and (Measure-SoundEffect $effect 2400 5000 2400 $true) -lt 5100) 'Dialogue boosts center only'
$effect.Voice=0
$effect.Bass=100
Assert-LauncherTest ((Measure-SoundEffect $effect 100 12000 200 $false) -gt 1000) 'Virtual bass second harmonic'
$effect.Bass=0
$effect.Compression=100
Assert-LauncherTest ((Measure-SoundEffect $effect 1000 23000 1000 $false) -lt 13000) 'Dynamic range compression'
$effect.Compression=0
$effect.Level=100
Assert-LauncherTest ((Measure-SoundEffect $effect 1000 1200 1000 $false) -gt 1800 -and (Measure-SoundEffect $effect 1000 22000 1000 $false) -lt 14000) 'Automatic level gain and attenuation'
$effect.Ceiling=-6
$effect.Eq[5]=12
$dsp.Configure($effect,$true,$true)
$peak=$processPcm.Invoke($dsp,@($raw,$raw.Length,100,0))
Assert-LauncherTest ($peak -le 16424 -and $peak -gt 15500 -and $dsp.ReductionDb -gt 1) 'Linked -6 dBFS peak limit'
$peak=$processPcm.Invoke($dsp,@($raw,$raw.Length,0,0))
Assert-LauncherTest ($peak -eq 0) 'DSP mute including filter tails'
$dsp.Configure($effect,$false,$false)
$raw=[SpeakerChecks]::Sine(1000,6000,4800,$false)
$copy=$raw.Clone()
[void]$processPcm.Invoke($dsp,@($copy,$copy.Length,100,0))
Assert-LauncherTest ([Convert]::ToBase64String($raw,2400,16800) -ceq [Convert]::ToBase64String($copy,2400,16800)) 'Live bypass after crossfade'
$analysis=[MyPhone.SoundDsp].Assembly.GetType('MyPhone.SoundSpectrum')
$spectrum=[Activator]::CreateInstance($analysis)
$ring=[MyPhone.SpectrumBuffer]::new()
$raw=[SpeakerChecks]::Sine(375,16384,4096,$true)
$ring.GetType().GetMethod('Push',[Reflection.BindingFlags]'Instance,NonPublic').Invoke($ring,@($raw,$raw.Length))
$spectrum.Update($ring)
$power=$analysis.GetField('power',[Reflection.BindingFlags]'Instance,NonPublic').GetValue($spectrum)
Assert-LauncherTest ([Math]::Abs($power[32]-.25) -lt .001) '4096-point FFT preserves opposite-phase stereo'
$profiles.Sound.Custom=$effect
$profiles.Sound.Enabled=$true
$profiles.Sound.Preset=6
$stream=[IO.MemoryStream]::new()
$serializer.Serialize($stream,$profiles)
$stream.Position=0
$restored=$serializer.Deserialize($stream)
$stream.Dispose()
Assert-LauncherTest ($restored.Sound.Enabled -and $restored.Sound.Current.Eq[5] -eq 12 -and $restored.Sound.Current.Ceiling -eq -6) 'Custom sound settings round trip'
