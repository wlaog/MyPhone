# scrcpy launcher (ASCII source, Chinese is produced via [char] codes to avoid
# any batch/console codepage corruption).
$ErrorActionPreference = 'Continue'

$Dir    = Split-Path -Parent $MyInvocation.MyCommand.Definition
Set-Location $Dir
$Scrcpy = Join-Path $Dir 'scrcpy.exe'
$Adb    = Join-Path $Dir 'adb.exe'

# Default preset: H.265 hardware encoder + UHID input
$Common = @(
    '--max-size=1280'
    '--max-fps=60'
    '--video-codec=h265'
    '--video-bit-rate=8M'
    '--keyboard=uhid'
    '--mouse=uhid'
    '--pause-on-exit=if-error'
)

function T([int[]]$codes) { -join ($codes | ForEach-Object { [char]$_ }) }

$S = '  ============================================================'
$T1 = T 0x542F,0x52A8,0x5668
$T2 = T 0x5DF2,0x8FDE,0x63A5
$T3 = T 0x672A,0x6388,0x6743
$T4 = T 0x672A,0x68C0,0x6D4B,0x5230,0x8BBE,0x5907
$T5 = T 0x8BF7,0x9009,0x62E9
$T6 = T 0x6309,0x56DE,0x8F66,0x8FD4,0x56DE,0x83DC,0x5355
$DevLabel = T 0x8BBE,0x5907,0x72B6,0x6001,0xFF1A

function Write-Header {
    Clear-Host
    Write-Host ''
    Write-Host "  $S" -ForegroundColor DarkCyan
    Write-Host "                    scrcpy 5.0.1  $T1" -ForegroundColor Cyan
    Write-Host "  $S" -ForegroundColor DarkCyan
    Write-Host ''
}

function Get-DeviceState {
    if (-not (Test-Path $Adb)) { return 'noadb' }
    $out = (& $Adb devices 2>$null | Out-String)
    if ($out -match 'unauthorized') { return 'unauthorized' }
    if ($out -match "`tdevice")     { return 'device' }
    return 'none'
}

function Show-Banner {
    $state = Get-DeviceState
    switch ($state) {
        'device' {
            $serial = (& $Adb devices 2>$null | Select-String "`tdevice" |
                       ForEach-Object { ($_ -split "`t")[0] } | Select-Object -First 1)
            $model = (& $Adb -s $serial shell getprop ro.product.model 2>$null | Out-String).Trim()
            $rel   = (& $Adb -s $serial shell getprop ro.build.version.release 2>$null | Out-String).Trim()
            Write-Host "  $DevLabel " -NoNewline
            Write-Host "$T2 OK" -ForegroundColor Green -NoNewline
            Write-Host "   $model  Android $rel"
        }
        'unauthorized' {
            Write-Host "  $DevLabel " -NoNewline
            Write-Host "$T3 UNAUTHORIZED" -ForegroundColor Yellow
            Write-Host '       -> unlock the phone, tick "always allow" and tap Allow' -ForegroundColor DarkYellow
        }
        'none' {
            Write-Host "  $DevLabel " -NoNewline
            Write-Host $T4 -ForegroundColor Red
            Write-Host '       -> check USB cable / "USB debugging" / USB mode "file transfer"' -ForegroundColor DarkYellow
        }
        'noadb' {
            Write-Host "  $DevLabel " -NoNewline
            Write-Host 'adb.exe not found' -ForegroundColor Red
        }
    }
    Write-Host ''
}

function Invoke-Scrcpy {
    param([string[]]$Args, [string]$Title)
    Write-Host ''
    Write-Host "  >> $Title" -ForegroundColor Cyan
    Write-Host "     scrcpy.exe $($Args -join ' ')" -ForegroundColor DarkGray
    Write-Host '  ------------------------------------------------------------' -ForegroundColor DarkGray
    try   { & $Scrcpy @Args }
    catch { Write-Host "  failed: $($_.Exception.Message)" -ForegroundColor Red }
    Write-Host '  ------------------------------------------------------------' -ForegroundColor DarkGray
    Write-Host ''
    Read-Host "  $T6" | Out-Null
}

$MenuItems = @(
    @{ Key='1'; Name='Daily mirror';      Desc='1280p / 60fps / H.265 hw / UHID input' }
    @{ Key='2'; Name='Screen off';        Desc='keep mirroring while device screen is off' }
    @{ Key='3'; Name='Fullscreen game';   Desc='fullscreen + 16M bitrate, audio off' }
    @{ Key='4'; Name='Max quality';       Desc='native resolution, 24M bitrate' }
    @{ Key='5'; Name='Record only';       Desc='no window, straight to MP4' }
    @{ Key='6'; Name='Virtual display';   Desc='separate display, main screen untouched' }
    @{ Key='7'; Name='Camera';            Desc='use the phone as a webcam / live camera' }
    @{ Key='8'; Name='Go wireless';       Desc='switch to TCP/IP, then unplug USB' }
    @{ Key='9'; Name='Device info';       Desc='adb state / hw encoders / cameras' }
)

while ($true) {
    Write-Header
    Show-Banner

    foreach ($item in $MenuItems) {
        Write-Host ("   [{0}] {1,-20} {2}" -f $item.Key, $item.Name, $item.Desc)
    }
    Write-Host ''
    Write-Host '   [0] Exit' -ForegroundColor DarkGray
    Write-Host ''

    $choice = Read-Host "  $T5"
    if ($null -eq $choice) { return }
    $choice = $choice.Trim()

    switch ($choice) {

        '1' { Invoke-Scrcpy -Title 'Daily mirror' -Args ($Common + @('--stay-awake')) }

        '2' { Invoke-Scrcpy -Title 'Screen off'  -Args ($Common + @('--turn-screen-off','--stay-awake')) }

        '3' { Invoke-Scrcpy -Title 'Fullscreen game' -Args ($Common + @('--fullscreen','--video-bit-rate=16M','--no-audio')) }

        '4' { Invoke-Scrcpy -Title 'Max quality' -Args @('--max-fps=60','--video-codec=h265','--video-bit-rate=24M',
                                                        '--keyboard=uhid','--mouse=uhid','--pause-on-exit=if-error') }

        '5' {
            $videos = [Environment]::GetFolderPath('MyVideos')
            if ([string]::IsNullOrWhiteSpace($videos)) { $videos = $Dir }
            $default = Join-Path $videos ("scrcpy-" + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.mp4')
            $path = Read-Host "  save to (Enter = $default)"
            if ([string]::IsNullOrWhiteSpace($path)) { $path = $default }
            $path = $path.Trim('"')
            Invoke-Scrcpy -Title 'Record only' -Args ($Common + @('--no-playback','--no-window',"--record=$path"))
            if (Test-Path $path) {
                $mb = [math]::Round((Get-Item $path).Length / 1MB, 2)
                Write-Host "  saved: $path  ($mb MB)" -ForegroundColor Green
                Read-Host "  $T6" | Out-Null
            }
        }

        '6' {
            Write-Host ''
            Write-Host '   [1] Settings   com.android.settings'
            Write-Host '   [2] Photos     com.huawei.photos'
            Write-Host '   [3] Browser    com.huawei.browser'
            Write-Host '   [4] Video      com.huawei.himovie'
            Write-Host '   [5] custom package name'
            Write-Host '   [0] back'
            $a = Read-Host '  choose'
            $pkg = switch (($a + '').Trim()) {
                '1' { 'com.android.settings' }
                '2' { 'com.huawei.photos' }
                '3' { 'com.huawei.browser' }
                '4' { 'com.huawei.himovie' }
                '5' { (Read-Host '  package name').Trim() }
                default { $null }
            }
            if ($pkg) {
                Invoke-Scrcpy -Title "Virtual display: $pkg" `
                    -Args ($Common + @('--new-display','--flex-display',"--start-app=$pkg"))
            }
        }

        '7' {
            Write-Host ''
            Write-Host '   [1] Camera id=1  1280x720'
            Write-Host '   [2] Camera id=0  max 1920'
            Write-Host '   [3] Camera id=4  max 1920'
            Write-Host '   [0] back'
            $c = Read-Host '  choose'
            $camArgs = switch (($c + '').Trim()) {
                '1' { @('--video-source=camera','--camera-id=1','--camera-size=1280x720') }
                '2' { @('--video-source=camera','--camera-id=0','-m1920') }
                '3' { @('--video-source=camera','--camera-id=4','-m1920') }
                default { $null }
            }
            if ($camArgs) { Invoke-Scrcpy -Title 'Camera' -Args ($camArgs + @('--pause-on-exit=if-error')) }
        }

        '8' {
            Write-Host ''
            Write-Host '  Switching to TCP/IP (phone and PC must share the same Wi-Fi)...' -ForegroundColor Cyan
            Invoke-Scrcpy -Title 'Wireless' -Args @('--tcpip','--pause-on-exit=if-error')
        }

        '9' {
            Write-Header
            Write-Host '  ---- adb devices -l ----' -ForegroundColor Cyan
            & $Adb devices -l 2>&1 | Out-String | Write-Host
            Write-Host '  ---- hardware video encoders ----' -ForegroundColor Cyan
            & $Scrcpy --list-encoders 2>&1 | Select-String '\(hw\)' | ForEach-Object { Write-Host "   $_" }
            Write-Host ''
            Write-Host '  ---- cameras ----' -ForegroundColor Cyan
            & $Scrcpy --list-cameras 2>&1 | Select-String 'camera-id' | ForEach-Object { Write-Host "   $_" }
            Write-Host ''
            Read-Host "  $T6" | Out-Null
        }

        '0' { return }

        default {
            Write-Host '   invalid choice (0-9)' -ForegroundColor Yellow
            Start-Sleep -Milliseconds 700
        }
    }
}
