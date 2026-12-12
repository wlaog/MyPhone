using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace MyPhone
{
    public class Device
    {
        public string Serial, State, Model, Manufacturer;
        public bool Duplicate;
        public bool Ready => State == "device";
        public bool Wireless => Serial.Contains(":") || Serial.Contains("_adb-tls-connect");
        public string Link => Wireless ? "Wi-Fi" : "USB";
        public string Status => Ready ? "已连接" : State == "unauthorized" ? "等待授权" : State == "offline" ? "已离线" : State;
        public override string ToString() => $"{Model}  ·  {(Ready ? Link : Status)}" + (Duplicate ? "  ·  " + Serial.Substring(Math.Max(0,Serial.Length-6)) : "");

        public static List<Device> Parse(string listing)
        {
            var devices = new List<Device>();
            foreach (var line in listing.Split('\n'))
            {
                var m = Regex.Match(line, @"^(\S+)\s+(device|offline|unauthorized|recovery|sideload|bootloader|authorizing)\b");
                if (!m.Success) continue;
                string serial = m.Groups[1].Value;
                string model = Regex.Match(line, @"\bmodel:(\S+)").Groups[1].Value;
                devices.Add(new Device { Serial = serial, State = m.Groups[2].Value,
                    Model = model.Length == 0 ? serial : model.Replace('_','-') });
            }
            foreach (var group in devices.GroupBy(d=>new {d.Model,d.Link}).Where(g=>g.Count()>1))
                foreach (var device in group) device.Duplicate=true;
            return devices.OrderByDescending(d => d.Ready).ToList();
        }
    }

    public class Profile
    {
        public string Size = "1280", Fps = "60", Rate = "8", Codec = "h265", Decoder = "auto";
        public string Keyboard = "uhid", Mouse = "uhid", Gamepad = "disabled";
        public string AudioCodec = "opus", AudioSource = "auto", Extra = "", Encoder = "", Buffer = "0", Rotation = "0";
        public bool Awake, ScreenOff, Full, Top, Borderless, Touch, NoControl, BorderFree, PrintFps, PowerOff, NoClipboard;
        public bool Audio = true;

        public static Profile Preset(int index)
        {
            var p = new Profile { Awake = index < 2, ScreenOff = index == 1 };
            if (index == 2) { p.Full = true; p.Rate = "16"; p.Audio = false; }
            if (index == 3) { p.Size = "0"; p.Rate = "24"; }
            return p;
        }

        public List<string> Args(bool window = true)
        {
            var a = new List<string>();
            if (Size != "0") a.Add("--max-size=" + Size);
            if (Fps != "0") a.Add("--max-fps=" + Fps);
            a.Add("--video-codec=" + Codec);
            a.Add("--video-bit-rate=" + Rate + "M");
            if (Encoder.Length > 0) a.Add("--video-encoder=" + Encoder);
            if (window)
            {
                if (Decoder != "auto") a.Add("--hwdec=" + Decoder);
                if (Buffer != "0") a.Add("--video-buffer=" + Buffer);
                if (Rotation != "0") a.Add("--display-orientation=" + Rotation);
                if (Full) a.Add("--fullscreen");
                if (Top) a.Add("--always-on-top");
                if (Borderless) a.Add("--window-borderless");
                if (BorderFree) a.Add("--no-window-aspect-ratio-lock");
                if (PrintFps) a.Add("--print-fps");
            }
            if (!Audio) a.Add("--no-audio");
            else
            {
                if (AudioCodec != "opus") a.Add("--audio-codec=" + AudioCodec);
                if (AudioSource == "dup") a.Add("--audio-dup");
                else if (AudioSource != "auto") a.Add("--audio-source=" + AudioSource);
            }
            if (NoControl || !window) a.Add("--no-control");
            else
            {
                a.Add("--keyboard=" + Keyboard);
                a.Add("--mouse=" + Mouse);
                if (Gamepad != "disabled") a.Add("--gamepad=" + Gamepad);
                if (Awake) a.Add("--stay-awake");
                if (ScreenOff) a.Add("--turn-screen-off");
                if (Touch) a.Add("--show-touches");
                if (PowerOff) a.Add("--power-off-on-close");
                if (NoClipboard) a.Add("--no-clipboard-autosync");
            }
            return a;
        }
    }

    public class Settings
    {
        public SoundSettings Sound = new SoundSettings();
        public Profile[] Presets = Enumerable.Range(0, 4).Select(Profile.Preset).ToArray();
        public int Selected;
        public string Folder = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
        public string Address = "", Package = "com.android.settings", VirtualSize = "", CameraId = "1", CameraSize = "1280x720";
        public bool Flex = true;
        public Profile Active => Presets[Selected];
    }

    public static class Engine
    {
        public static readonly string Root = AppDomain.CurrentDomain.BaseDirectory;
        public static string Quote(string arg)
        {
            if (arg.Length > 0 && arg.IndexOfAny(new[]{' ', '\t', '"', '\n'}) < 0) return arg;
            return "\"" + Regex.Replace(arg, "(\\\\*)\"|(?:\\\\+)$", m =>
                m.Value.EndsWith("\"") ? new string('\\', m.Length * 2 - 1) + "\"" : m.Value + m.Value) + "\"";
        }
        public static string Join(IEnumerable<string> args) => string.Join(" ", args.Select(Quote));

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CommandLineToArgvW(string cmd, out int count);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);

        public static void ApplyExtra(List<string> args, string extra)
        {
            if (string.IsNullOrWhiteSpace(extra)) return;
            var argv = CommandLineToArgvW("scrcpy " + extra, out int n);
            if (argv == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
            try
            {
                for (int i = 1; i < n; i++)
                {
                    var arg = Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv, i * IntPtr.Size));
                    var key = arg.Split('=')[0];
                    if (!Regex.IsMatch(key, "^--[a-z][a-z0-9-]*$"))
                        throw new ArgumentException("附加参数请用 --选项 或 --选项=值，含空格的值请加双引号。");
                    if (new[]{"--serial","--select-usb","--select-tcpip","--tcpip","--record","--pause-on-exit"}.Contains(key))
                        throw new ArgumentException(key + " 由启动器管理，请在对应页面设置。");
                    args.RemoveAll(x => x.Split('=')[0] == key);
                    args.Add(arg);
                }
            }
            finally { LocalFree(argv); }
        }

        public static Process Start(string file, IEnumerable<string> args, Action<string> output)
        {
            string exe = Path.Combine(Root, file);
            if (!File.Exists(exe)) throw new FileNotFoundException("启动器目录缺少 " + file);
            var info = new ProcessStartInfo(exe, Join(args)) {
                WorkingDirectory = Root, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            info.EnvironmentVariables["ADB"] = Path.Combine(Root, "adb.exe");
            var p = new Process { StartInfo = info };
            DataReceivedEventHandler read = (s,e) => { if (e.Data != null) output(e.Data); };
            p.OutputDataReceived += read;
            p.ErrorDataReceived += read;
            p.Start();
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            return p;
        }

        public static async Task<string> Query(string file, params string[] args)
        {
            var buffer = new StringBuilder();
            using (var process = Start(file, args, line => { lock(buffer) buffer.AppendLine(line); }))
            {
                await Task.Run(() => {
                    if (!process.WaitForExit(20000)) {
                        process.Kill();
                        throw new TimeoutException(file + " 查询超时，请检查设备连接。");
                    }
                    process.WaitForExit();
                });
                string result = buffer.ToString().Trim();
                if (process.ExitCode != 0) throw new InvalidOperationException(result.Length > 0 ? result : file + " 查询失败");
                return result;
            }
        }

        [DllImport("kernel32.dll", SetLastError=true)] static extern bool AttachConsole(int pid);
        [DllImport("kernel32.dll")] static extern bool FreeConsole();
        [DllImport("kernel32.dll")] static extern bool SetConsoleCtrlHandler(IntPtr handler, bool ignore);
        [DllImport("kernel32.dll")] static extern bool GenerateConsoleCtrlEvent(uint signal, uint group);

        // scrcpy 在 Ctrl+C 时写入 MP4 尾部。每个会话都有独立的隐藏控制台。
        public static bool Stop(Process process)
        {
            if (process.HasExited || process.CloseMainWindow()) return true;
            if (!AttachConsole(process.Id)) return process.HasExited;
            try { return SetConsoleCtrlHandler(IntPtr.Zero, true) && GenerateConsoleCtrlEvent(0, 0); }
            finally { FreeConsole(); }
        }
    }
}
