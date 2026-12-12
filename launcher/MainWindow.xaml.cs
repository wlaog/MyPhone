using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Xml.Serialization;

namespace MyPhone
{
    public partial class Banner : UserControl
    {
        public Banner()
        {
            InitializeComponent();
            Artwork.SizeChanged += (s,e) => Artwork.Clip = new RectangleGeometry(new Rect(e.NewSize),21,21);
        }

        public void UpdateTime()
        {
            var now = DateTime.Now;
            Clock.Text = now.ToString("HH:mm");
            Today.Text = now.ToString("M月d日  dddd", System.Globalization.CultureInfo.GetCultureInfo("zh-CN"));
        }
    }

    public partial class MainWindow : Window
    {
        static readonly string Config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MyPhone","settings.xml");
        readonly XmlSerializer serializer = new XmlSerializer(typeof(Settings));
        Settings settings = new Settings();
        Profile Current => settings.Active;
        readonly DispatcherTimer poll = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        readonly DispatcherTimer save = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        readonly List<Button> nav = new List<Button>();
        readonly string[] titles = { "屏幕投射","视频录制","安卓虚拟屏","手机相机","无线连接","设备信息","运行日志","快捷键与帮助","更多设置","科研与 AI","IMU 实验室","Windows 副屏","手机音箱","设备主页","全部工具" };
        const int Overview = 13, Tools = 14;
        readonly int[] order={Overview,0,1,3,12,11,10,9,Tools,8};
        readonly string[] glyphs = { "\uE7F4","\uE714","\uE8A7","\uE722","\uE701","\uE946","\uE9D9","\uE897","\uE713","\uE9D2","\uE9D9","\uE8B9","\uE767","\uE80F","\uE80A" };
        readonly string[] modes = { "日常投屏", "息屏投屏", "全屏游戏", "原生画质" };
        readonly Banner banner = new Banner();
        Device Selected => Devices.SelectedItem as Device;
        int page;
        bool scanning, updating, dirty, closing;
        string lastList, details, scanError;
        readonly List<Button> needDevice = new List<Button>();

        public MainWindow()
        {
            InitializeComponent();
            Width = Math.Min(Width, SystemParameters.WorkArea.Width);
            Height = Math.Min(Height, SystemParameters.WorkArea.Height);
            if (File.Exists(Config))
            {
                try { using (var f = File.OpenRead(Config)) settings = (Settings)serializer.Deserialize(f); }
                catch (InvalidOperationException) { Notify("配置文件损坏，已加载默认设置。", true); }
            }
            settings.Sound.Normalize();
            save.Tick += (s,e) => Save();
            poll.Tick += async (s,e) => {
                if (page == Overview) banner.UpdateTime();
                await Scan(false);
            };
            Loaded += async (s,e) => { poll.Start(); await Scan(true); };
            Closing += WindowClosing;
            PreviewKeyDown += async (s,e) => {
                if (e.Key == Key.F5) { e.Handled = true; await Scan(true); }
                if (e.Key == Key.Escape && page == 8) Go(0);
            };
            foreach(int i in order)
            {
                int index = i;
                if (i == 0 || i == 12)
                    Navigation.Children.Add(Text(i == 0 ? "投屏与录制" : "工作站",12,"#687691",false,new Thickness(14,17,0,6)));
                var label = new StackPanel { Orientation = Orientation.Horizontal };
                label.Children.Add(Glyph(glyphs[i],18));
                label.Children.Add(new TextBlock { Text = i == 8 ? "投屏偏好" : titles[i], Margin = new Thickness(14,0,0,0), FontSize=14 });
                var b = Btn("",()=>Go(index));
                b.Content = label;
                b.HorizontalContentAlignment = HorizontalAlignment.Left;
                b.Padding = new Thickness(14,10,0,10);
                b.BorderThickness = new Thickness(0);
                b.Margin = new Thickness(0,2,0,2);
                b.MouseEnter += (s,e) => { if (nav.IndexOf(b) != NavIndex) b.Background = Brush("#F2F5FC"); };
                b.MouseLeave += (s,e) => PaintNav();
                nav.Add(b);
                (i == Tools || i == 8 ? Utilities : Navigation).Children.Add(b);
            }
            banner.Play.Click += (s,e) => Mirror(false);
            banner.Preset.ItemsSource = modes;
            banner.Preset.SelectionChanged += (s,e) => {
                if (banner.Preset.SelectedIndex < 0 || settings.Selected == banner.Preset.SelectedIndex) return;
                settings.Selected = banner.Preset.SelectedIndex;
                Changed();
            };
            InitDesk();
            Go(Overview);
        }

        void ResizeShell(object sender, SizeChangedEventArgs e)
        {
            var size = e.NewSize;
            bool small = size.Height < 620;
            WifiLabel.Visibility = size.Width < 910 ? Visibility.Collapsed : Visibility.Visible;
            Brand.Height = TopBar.Height = small ? 62 : 82;
            foreach (var button in nav)
                button.Padding = new Thickness(14,small ? 5 : 10,0,small ? 5 : 10);
            banner.Height = Math.Max(196, Math.Min(320, size.Height * .54 - 80));
        }

        void Changed() { dirty = true; save.Stop(); save.Start(); }
        void Save()
        {
            save.Stop();
            if (!dirty) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Config));
                using (var f = File.Create(Config + ".tmp")) serializer.Serialize(f,settings);
                if (File.Exists(Config)) File.Replace(Config + ".tmp",Config,null);
                else File.Move(Config + ".tmp",Config);
                dirty = false;
            }
            catch (Exception e) { Notify("保存设置失败 · " + e.Message,true); }
        }

        int NavIndex => Array.IndexOf(order, page == 2 || (page >= 4 && page <= 7) ? Tools : page);
        void PaintNav()
        {
            for (int i=0;i<nav.Count;i++) {
                nav[i].Background = i==NavIndex ? Brush("#EAF0FF") : Brushes.Transparent;
                nav[i].Foreground = i==NavIndex ? Brush("#355EEA") : Brush("#53627C");
                nav[i].FontWeight = i==NavIndex ? FontWeights.SemiBold : FontWeights.Normal;
            }
        }
        void Go(int index, bool keepScroll = false)
        {
            refreshDeskPage=null;
            updateSound=null;
            page = index;
            PaintNav();
            PageTitle.Text = index == Overview ? "我的设备" : titles[index];
            Page.Margin = new Thickness(32,0,32,index == Overview ? 0 : 20);
            Page.Children.Clear();
            needDevice.Clear();
            if (!keepScroll) Scroller.ScrollToHome();
            switch(index)
            {
                case Overview: DeviceHome(); break;
                case Tools: ToolPage(); break;
                case 0: MirrorPage(); break;
                case 1: Record(); break;
                case 2: Virtual(); break;
                case 3: Camera(); break;
                case 4: Wireless(); break;
                case 5: Info(); break;
                case 6: Logs(); break;
                case 7: Help(); break;
                case 8: Advanced(); break;
                case 9: PanelPage();break;
                case 10: LabPage();break;
                case 11: DisplayPage();break;
                case 12: SoundPage();break;
            }
            DeviceState();
        }

        void InfoClick(object s,RoutedEventArgs e) => Go(5);
        void WifiClick(object s,RoutedEventArgs e) => Go(4);
        async void RefreshClick(object s,RoutedEventArgs e) => await Scan(true);
        DateTime detailsDue;
        async Task Scan(bool force)
        {
            if (scanning) return;
            scanning = true;
            Refresh.IsEnabled = false;
            try
            {
                string result = await Engine.Query("adb.exe","devices","-l");
                if (result == lastList && !force && scanError == null)
                {
                    if (page == Overview && Selected?.Ready == true && DateTime.UtcNow >= detailsDue)
                        await ReadDetails(Selected);
                    return;
                }
                lastList = result;
                scanError = null;
                var all = Device.Parse(result);
                string old = Selected?.Serial;
                updating = true;
                Devices.Items.Clear();
                foreach (var d in all)
                    Devices.Items.Add(d);
                if (all.Count == 0) Devices.Items.Add("未检测到设备");
                var match = all.Find(d => d.Serial == old && d.Ready);
                Devices.SelectedIndex = match == null ? 0 : all.IndexOf(match);
                updating = false;
                await DeviceChanged();
            }
            catch (Exception e)
            {
                if (scanError != e.Message) Notify(e.Message,true);
                scanError = e.Message;
                updating = true;
                Devices.Items.Clear(); Devices.Items.Add("ADB 不可用"); Devices.SelectedIndex = 0;
                updating = false;
                DeviceState();
            }
            finally { scanning = false; Refresh.IsEnabled = true; }
        }

        async void SelectDevice(object s, SelectionChangedEventArgs e)
        {
            if (!updating) await DeviceChanged();
        }
        async Task DeviceChanged()
        {
            var d = Selected;
            details = "";
            Devices.ToolTip = d?.Serial ?? "选择目标设备";
            DeviceState();
            if (page == 5 || page == 4) Go(page,true);
            if (d?.Ready == true) await ReadDetails(d);
        }

        async Task ReadDetails(Device d)
        {
            detailsDue = DateTime.UtcNow.AddMinutes(1);
            try
            {
                string raw = await Engine.Query("adb.exe","-s",d.Serial,"shell",
                    "getprop ro.product.manufacturer; getprop ro.build.version.release; dumpsys battery | grep level");
                if (d != Selected || closing) return;
                var lines = raw.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
                if (lines.Length < 2) return;
                string battery = Regex.Match(raw,@"level:\s*(\d+)").Groups[1].Value;
                d.Manufacturer=lines[0].Trim();
                details = d.Manufacturer + "   ·   Android " + lines[1].Trim() + (battery == "" ? "" : "   ·   电量 " + battery + "%");
                DeviceState();
            }
            catch(Exception e) { Log(e.Message); }
        }

        void DeviceState()
        {
            var d = Selected;
            bool ready = d?.Ready == true;
            foreach (var b in needDevice) b.IsEnabled = ready;
            UpdateDeskButtons();
            updateSound?.Invoke();
            banner.Play.IsEnabled = ready;
            banner.State.Foreground = banner.Dot.Fill = Brush(ready ? "#137959" : "#996217");
            banner.State.Text = d == null ? "设备未连接" : d.Link + "  " + d.Status;
            banner.Model.Text = d?.Model ?? (scanError == null ? "连接你的手机" : "检查 ADB");
            banner.Model.ToolTip = banner.Model.Text;
            banner.Model.FontSize = d == null ? 33 : d.Model.Length > 12 ? 30 : 44;
            banner.Detail.Text = ready ? (string.IsNullOrEmpty(details) ? d.Serial : details) :
                d?.State=="unauthorized" ? "解锁手机，允许这台电脑进行 USB 调试" :
                d!=null ? "请重新连接设备，检查调试授权" : "用数据线连接手机，并开启 USB 调试";
            banner.Detail.ToolTip = banner.Detail.Text;
        }

        static SolidColorBrush Brush(string hex) => (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
        static TextBlock Text(string value,int size=14,string color="#25314C",bool bold=false,Thickness margin=default)
            => new TextBlock { Text=value,FontSize=size,Foreground=Brush(color),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,Margin=margin,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center };
        static TextBlock Glyph(string glyph,int size) => new TextBlock { Text=glyph,FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=size,VerticalAlignment=VerticalAlignment.Center };
        static Button Btn(string title,Action click,bool primary=false)
        {
            var b = new Button { Content=title };
            if (primary) { b.Background=Brush("#355EEA"); b.Foreground=Brush("#FFFFFF"); b.BorderThickness=new Thickness(0); b.Padding=new Thickness(22,11,22,11); }
            b.Click += (s,e) => { click(); };
            return b;
        }
        Button RunButton(string title,Action action)
        {
            var b = Btn(title,action,true);
            needDevice.Add(b);
            return b;
        }
        static Button Link(string title, Action click)
        {
            var b = Btn(title,click);
            b.BorderThickness=new Thickness(0); b.Background=Brush("#00000000"); b.Padding=new Thickness(6,3,0,3);
            b.Foreground=Brush("#355EEA");
            return b;
        }
        static DockPanel Heading(string title,FrameworkElement right=null, int top=0)
        {
            var p = new DockPanel { Margin=new Thickness(0,top,0,14) };
            if(right!=null){ DockPanel.SetDock(right,Dock.Right); p.Children.Add(right); }
            p.Children.Add(Text(title,17,"#18223B",true));
            return p;
        }
        StackPanel Card(string title,FrameworkElement right=null)
        {
            var p = new StackPanel();
            Page.Children.Add(new Border { Child=p,CornerRadius=new CornerRadius(17),BorderBrush=Brush("#E2E7F2"),BorderThickness=new Thickness(1),Padding=new Thickness(22,18,22,20),Background=Brush("#FFFFFF"),Margin=new Thickness(0,0,0,16) });
            p.Children.Add(Heading(title,right));
            return p;
        }
        static UniformGrid Row(params FrameworkElement[] fields)
        {
            var row = new UniformGrid { Rows=1,Margin=new Thickness(-8,0,-8,0) };
            foreach (var f in fields) { f.Margin=new Thickness(8,0,8,0); row.Children.Add(f); }
            return row;
        }
        static StackPanel Actions(params FrameworkElement[] buttons)
        {
            var row = new StackPanel { Orientation=Orientation.Horizontal };
            foreach (var b in buttons){ b.Margin=new Thickness(0,0,10,0); row.Children.Add(b); }
            return row;
        }
        static TextBlock Hint(string value) => Text(value,13,"#606E88",false,new Thickness(0,0,0,15));
        static StackPanel Field(string label,FrameworkElement input)
        {
            var p = new StackPanel();
            p.Children.Add(Text(label,13,"#53627C",false,new Thickness(0,0,0,7)));
            p.Children.Add(input);
            return p;
        }
        static TextBox Input(string value,Action<string> change=null)
        {
            var t = new TextBox {Text=value};
            if (change!=null) t.TextChanged += (s,e)=>change(t.Text.Trim());
            return t;
        }
        static ComboBox Choice(string value,string items,Action<string> change)
        {
            var box = new ComboBox();
            var entries = items.Split('|').Select(x=>x.Split('~')).ToList();
            foreach (var pair in entries) box.Items.Add(pair.Last());
            box.SelectedIndex=entries.FindIndex(x=>x[0]==value);
            box.SelectionChanged += (s,e)=>{ if (box.SelectedIndex>=0) change(entries[box.SelectedIndex][0]); };
            return box;
        }
        StackPanel Option(string label,string value,string items,Action<string> action)
            => Field(label,Choice(value,items,v=>{action(v);Changed();}));
        CheckBox Switch(string label,bool value,Action<bool> action)
        {
            var box = new CheckBox { Content=label,IsChecked=value,VerticalContentAlignment=VerticalAlignment.Center };
            box.Click += (s,e)=>{action(box.IsChecked==true);Changed();};
            return box;
        }
        static Border Gap(int n=16) => new Border { Height=n };
        static void Add(Panel p,params UIElement[] elements) { foreach (var el in elements) p.Children.Add(el); }
        void Notify(string msg, bool error=false)
        {
            Message.Text = msg;
            Message.ToolTip = msg;
            Notice.Visibility = Visibility.Visible;
            Notice.Background = Brush(error ? "#FBE7E6" : "#DEF2EC");
            Message.Foreground = Brush(error ? "#9C302C" : "#146650");
            Log(msg);
        }
        void LogClick(object s,RoutedEventArgs e) => Go(6);
        void Dismiss(object s,RoutedEventArgs e) => Notice.Visibility = Visibility.Collapsed;
    }
}
