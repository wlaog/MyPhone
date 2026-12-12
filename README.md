# MyPhone 云屿 2.3.0

MyPhone 是一个 Windows x64 手机工作站，使用 WPF 管理 [scrcpy 5.0.1](https://github.com/Genymobile/scrcpy/releases/tag/v5.0.1) 和 ADB。通过一根 USB 数据线，可以在电脑上控制 Android 手机，也可以用手机播放电脑声音、显示扩展桌面或采集惯性数据。

**2.3.0 新增音效中心。** 「手机音箱」支持播放中切换六套预设、调节十段均衡器、查看实时频谱。处理在电脑端完成，手机沿用 2.2.1 的音箱播放器。

[音效与试听](#手机音箱与音效) · [源码构建](#从源码构建) · [数据与隐私](#数据与隐私) · [完整使用说明](launcher/portable/使用说明.txt)

## 从哪里开始

已有完整便携包时，解压整个目录，双击 `MyPhone.exe`。在手机上开启 USB 调试并授权，回到「设备主页」选择设备和投屏模式，点击「开始投屏」。按 F5 刷新设备，按左 Alt 释放鼠标。

源码仓库不包含预编译程序。首次从源码运行请先完成下面的构建步骤。

| 功能 | 入口和使用条件 |
| --- | --- |
| 屏幕投射、录制、安卓虚拟屏 | 主页或「全部工具」。四组投屏预设分别保存。 |
| 手机相机 | 需要 Android 12 或更高版本。先查询可用镜头和分辨率。 |
| 手机音箱 | 从 Windows 播放设备采集声音，经 ADB 送到手机播放。需要配套的 `MyPhone-Speaker.jar`，无需安装 APK。 |
| 科研与 AI | 查看电脑负载、Python 实验进度和可选的 Codex 状态。 |
| IMU 实验室 | 采集加速度、角速度和姿态，支持波形、FFT、CSV 回放和 MAT 导出。 |
| Windows 副屏 | 电脑需已有可用的 Parsec Virtual Display Adapter，支持触控回传。 |

科研看板、IMU 和 Windows 副屏共用 `MyPhone-Desk.apk`，需要 Android 8 或更高版本。首次使用时在对应页面点「安装 / 更新手机端」，在手机上确认安装。更多操作、快捷键和 Python 示例见[使用说明](launcher/portable/使用说明.txt)。

## 手机音箱与音效

从 2.2.1 升级时，请退出旧版，使用完整的新运行目录。只替换 `MyPhone.exe` 会缺少新增的 `NWaves.dll`。原来的投屏配置保留，无需重装手机端 APK。

1. 在「手机音箱」选择播放器正在使用的 Windows 输出设备。先调低手机媒体音量，再点「启动手机音箱」和「播放测试音」。
2. 首次启动默认原声直通。打开「音效中心」试听「手机外放」，关闭开关即可对比原声，播放不中断。
3. 播放自己的音乐或视频。看电影可试「电影对白」，想减小响度起伏可试「深夜模式」。测试音能听到、节目却没有输入电平时，请核对 Windows 音量合成器里的应用输出设备。

- **音效调节**提供手机外放、电影对白、流行音乐、网课会议、深夜模式和游戏六组预设。可调整人声清晰度、虚拟低音、动态压缩、自动响度和采样峰值上限。
- **10 段均衡器**支持各段独立调节 ±12 dB。手动修改会把当前参数保存到一个「自定义」槽位，切换预设后可随时选回。
- **实时频谱**显示发送前的双声道合并功率谱，使用 4096 点 Hann 窗。输入、输出和限幅读数在三个页签下均可见。

人声增强会突出左右声道共有的语音频段，同频乐器也可能被增强。虚拟低音通过生成谐波改善小扬声器的低频听感。限幅器约束发送信号的采样峰值，手机媒体音量仍由手机控制。

音频在电脑端以 48 kHz 浮点处理，再转回双声道 PCM16。滤波与 FFT 使用 [NWaves 0.9.6](https://github.com/ar1st0crat/NWaves)，便携包需保留 `NWaves.dll` 和 [MIT 许可](launcher/portable/NWaves-LICENSE.txt)。

## 从源码构建

在 Windows x64 上准备 .NET SDK（已用 9.0 构建）和 .NET Framework 4.7.2 目标包。以下命令使用 Windows PowerShell 5.1，在仓库根目录执行。

### 1. 准备 scrcpy

下载官方 [scrcpy-win64-v5.0.1.zip](https://github.com/Genymobile/scrcpy/releases/download/v5.0.1/scrcpy-win64-v5.0.1.zip)，放在仓库根目录。下列命令按[上游发布说明](https://github.com/Genymobile/scrcpy/blob/v5.0.1/doc/windows.md)中的 SHA-256 校验后解压。

```powershell
$zip = '.\scrcpy-win64-v5.0.1.zip'
$sha256 = 'b12a2c4ee8be317422451fc7dcf8ee20a71b5ea7ef9ad73ddd825a25316227a5'
if ((Get-FileHash $zip -Algorithm SHA256).Hash -ne $sha256) { throw 'Unexpected scrcpy archive' }
Expand-Archive -LiteralPath $zip -DestinationPath .
```

确认 `scrcpy-win64-v5.0.1\` 中有 `adb.exe`、`scrcpy.exe` 和 `scrcpy-server`。无需克隆上游源码。

### 2. 构建 Windows 启动器

```powershell
dotnet build .\launcher\MyPhone.csproj -c Release
```

首次构建会从 NuGet 还原 NWaves。默认将启动器、音效库及许可、`hub.py`、便携脚本和说明复制到上述运行目录。更新前请退出正在运行的 MyPhone。只编译时加 `-p:SkipDeploy=true`。

### 3. 构建手机组件

仅投屏可以跳过这一步。完整构建需要 JDK（可用 Android Studio 自带的 JBR）、Android SDK Platform 35 和 Build-Tools 35.0.0。设置 `ANDROID_HOME` 和 `JAVA_HOME`，或分别给两个脚本传入 `-Sdk` 和 `-Jdk`。也可在本机的 `launcher/android/local.psd1` 里用 PowerShell 数据文件保存 `Sdk` 和 `Jdk` 两个路径，该文件已忽略。

```powershell
.\launcher\android\build-speaker.ps1
.\launcher\android\build.ps1
```

两个脚本分别生成音箱 JAR 和桌面 APK，输出到同一运行目录。APK 使用本机的 Android 调试签名。启动器和音箱 JAR 需要配套更新。

### 4. 测试与启动

```powershell
powershell.exe -NoProfile -File .\launcher\test.ps1
.\scrcpy-win64-v5.0.1\MyPhone.exe
```

回归测试使用虚构设备序列号，不启动真实投屏。除设备解析、预设、scrcpy 参数、任务看板、IMU 和音频分包外，还使用合成信号检查原声直通、EQ 增益、人声增强、低频谐波、压缩、响度、限幅、反相立体声频谱与自定义参数保存。请在完整构建后使用 Windows PowerShell 5.1 运行。

## 数据与隐私

- 配置保存在 `%LOCALAPPDATA%\MyPhone\settings.xml`，可能包含无线地址、保存目录和自定义参数。任务数据默认写入同目录下的 `tasks\`，可通过 `MYPHONE_TASKS` 改位置。
- IMU 文件默认保存在系统文档目录的 `MyPhone\IMU\`，录屏默认保存在系统视频目录。运行日志可能包含设备序列号和文件路径，分享前请脱敏。
- 读取 Codex 状态默认关闭。开启后会读取本机近期会话日志尾部，提取状态、模型和用量。绑定 Python 脚本后，手机可以触发该脚本运行。
- 手机音箱会传输选中播放设备的混合音频，包括通知声。与投屏同时使用时，请关闭投屏的「转发声音」以免产生回声。
- 音效参数和自定义预设写入本机配置。音效中心在内存中分析音频，不将音频样本或频谱写入配置文件。

## 源码布局

| 路径 | 内容 |
| --- | --- |
| `launcher/` | WPF 界面、scrcpy 会话、音频、传感器、看板、Python 接口和测试 |
| [SoundDsp.cs](launcher/SoundDsp.cs) · [SoundSpectrum.cs](launcher/SoundSpectrum.cs) | 音效预设、逐帧处理与频谱分析 |
| `launcher/android/` | Android 桌面端、音箱播放器和构建脚本 |
| `launcher/portable/` | 便携包的快捷脚本、命令行菜单和使用说明 |

Git 忽略独立的上游源码目录、运行目录、构建产物、签名文件、本地设置、截图、录制和实验数据。提交前可用 `git diff --cached` 检查待提交内容。
