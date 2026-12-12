using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;

namespace MyPhone
{
    public partial class MainWindow
    {
        sealed class Session
        {
            public Process Process;
            public string Title,Record,Error;
            public string AudioSerial;
            public override string ToString()=>Title;
        }
        readonly Queue<string> lines=new Queue<string>();
        TextBox console;

        void Log(string value)
        {
            string line=DateTime.Now.ToString("HH:mm:ss")+"  "+value;
            lines.Enqueue(line);
            if(lines.Count>1500) lines.Dequeue();
            if(page==6 && console!=null) {
                if(console.LineCount>1800) console.Text=string.Join("\r\n",lines);
                else console.AppendText("\r\n"+line);
                console.ScrollToEnd();
            }
        }
        void Logs()
        {
            var box=Card("会话日志",Actions(Link("复制全部",()=>Copy(string.Join("\r\n",lines))),Link("清空",()=>{lines.Clear();console.Clear();})));
            console=Output(string.Join("\r\n",lines),Math.Max(280,ActualHeight-235));
            Add(box,console);
            console.ScrollToEnd();
        }
        static TextBox Output(string text,double height) => new TextBox {
            Text=text,IsReadOnly=true,Height=height,TextWrapping=TextWrapping.Wrap,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalContentAlignment=VerticalAlignment.Top,
            FontFamily=new FontFamily("Consolas, Microsoft YaHei UI"),FontSize=14,Padding=new Thickness(13),
            Background=Brush("#F6F9FC")
        };
        void Copy(string value)
        {
            try { Clipboard.SetText(value); }
            catch(System.Runtime.InteropServices.COMException e) { Notify(e.Message,true); }
        }
        void OpenFolder(string dir)
        {
            if(Directory.Exists(dir)) Process.Start(new ProcessStartInfo(dir){UseShellExecute=true});
            else Notify("找不到保存目录，请通过「另存为」选择目录。",true);
        }
        Window Subwindow(string heading)
        {
            var window=new Window { Title=heading,Owner=this,Width=Math.Min(760,ActualWidth-50),
                Height=Math.Min(560,ActualHeight-36),WindowStartupLocation=WindowStartupLocation.CenterOwner,
                FontFamily=FontFamily,FontSize=14,Background=Brush("#F6F8FD"),Resources=Resources };
            window.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape)window.Close();};
            return window;
        }
        void Dialog(string heading,string value)
        {
            var window=Subwindow(heading);
            var root=new DockPanel { Margin=new Thickness(22) };
            var hdr=Heading(heading,Actions(Btn("复制",()=>Copy(value)),Btn("关闭",()=>window.Close())));
            DockPanel.SetDock(hdr,Dock.Top);
            var output=Output(value,double.NaN);
            output.VerticalAlignment=VerticalAlignment.Stretch;
            Add(root,hdr,output); window.Content=root;
            window.ShowDialog();
        }
        void Info()
        {
            var d=Selected;
            var device=Card("ADB 设备",Link("刷新设备",async()=>await Scan(true)));
            Add(device,Hint(d==null?"等待设备连接":d.Model+"    ·    "+d.Status+"    ·    "+d.Serial),
                Output(lastList??scanError??"正在读取…",116));
            var tools=Card("查询手机能力");
            Add(tools,Hint("从当前选中的设备读取。编码器列表中，(hw) 表示硬件编码，(sw) 表示软件编码。"),
                Row(RunButton("音视频编码器",()=>Inspect("--list-encoders","音视频编码器")),
                    RunButton("显示屏",()=>Inspect("--list-displays","显示屏")),
                    RunButton("镜头",()=>Inspect("--list-cameras","镜头"))),Gap(),
                Row(RunButton("镜头分辨率",()=>Inspect("--list-camera-sizes","镜头分辨率")),
                    RunButton("已安装应用",()=>Inspect("--list-apps","已安装应用")),
                    RunButton("设备概览",()=>Inspect("--list-encoders","设备概览","--list-cameras","--list-displays"))));
            var only=Card("独立模式");
            Add(only,Hint("OTG 可直接用 USB 操作手机，无需开启调试。未授权时请只连接一部 USB 手机。"),
                Actions(RunButton("仅播放声音",()=>Launch("仅播放声音",new List<string>{"--no-window","--no-video","--no-control"})),
                    RunButton("仅键鼠控制",()=>Launch("仅键鼠控制",new List<string>{"--no-video","--no-audio","--keyboard=uhid","--mouse=uhid"})),
                    Btn("USB OTG 控制",()=>Launch("USB OTG",new List<string>{"--otg"}))));
            var app=Card("本地工具");
            Add(app,Actions(Btn("scrcpy 版本",()=>ShowHelp("--version")),Btn("全部命令行选项",()=>ShowHelp())));
        }
        async void Inspect(string what,string title,params string[] more)
        {
            var d=Selected;
            if(d?.Ready!=true){Notify("请先连接手机并授权。",true);return;}
            try {
                Log("查询"+title+" · "+d.Serial);
                string result=await Engine.Query("scrcpy.exe",new[]{"--serial="+d.Serial,what}.Concat(more).ToArray());
                if(!closing) Dialog(title+"  ·  "+d.Model,result);
            }
            catch(Exception e){Notify(e.Message,true);}
        }
        async void ShowHelp(string arg="--help")
        {
            try { var help=await Engine.Query("scrcpy.exe",arg); if(!closing) Dialog("scrcpy  "+arg,help); }
            catch(Exception e){Notify(e.Message,true);}
        }
        void Help()
        {
            var box=Card("首次连接");
            Add(box,Hint("1.  在手机开发者选项中开启 USB 调试，用支持数据传输的线连接电脑。"),
                Hint("2.  解锁手机，允许 USB 调试。在右上角选中要操作的设备。"),
                Text("3.  在「设备主页」选择模式并开始投屏。可同时启动多个窗口，在底部选择要停止的会话。"));
            var keys=Card("投屏窗口快捷键");
            string[,] pairs={{"左 Alt","捕获或释放 UHID 鼠标"},{"Alt + F","切换全屏"},{"Alt + H","主页"},{"Alt + B","返回"},{"Alt + S","最近任务"},{"Alt + ↑ / ↓","调节手机音量"},{"Alt + ← / →","旋转画面"},{"Alt + O","关闭手机屏幕"},{"Alt + Shift + O","点亮手机屏幕"},{"Alt + Q","结束投屏"}};
            for(int i=0;i<pairs.GetLength(0);i+=2){
                Add(keys,Row(Text(pairs[i,0],14,"#1F4E79",true),Text(pairs[i,1]),Text(pairs[i+1,0],14,"#1F4E79",true),Text(pairs[i+1,1])),Gap(12));
            }
            var help=Card("常见问题",Link("查看全部命令  ›",()=>ShowHelp()));
            Add(help,Hint("画面卡顿时先降低最长边或帧率。黑屏时将编码切换到 H.264，并在更多设置中选择软件解码。"),
                Text("设备不支持 UHID 时，将键盘和鼠标改为 SDK。把文件拖到投屏窗口可推送到手机，拖入 APK 会安装应用。"));
        }
        List<string> MirrorArgs(bool wireless)
        {
            var args=Current.Args();
            if(wireless)args.Add("--tcpip");
            return args;
        }
        void Preview(List<string> args)
        {
            try
            {
                Engine.ApplyExtra(args,Current.Extra);
                if(Selected?.Ready==true)args.Insert(0,"--serial="+Selected.Serial);
                Dialog("启动命令  ·  "+modes[settings.Selected],".\\scrcpy.exe "+Engine.Join(args));
            }
            catch(ArgumentException e){Notify(e.Message,true);}
        }
        void Mirror(bool wireless)
        {
            var args=MirrorArgs(wireless);
            try { Engine.ApplyExtra(args,Current.Extra); }
            catch(ArgumentException e){Notify(e.Message,true);return;}
            Launch(wireless?"无线投屏":modes[settings.Selected],args);
        }

        Session[] ActiveSessions()=>Sessions.Items.Cast<Session>().ToArray();
        void UpdateSessions()
        {
            if(Sessions.SelectedIndex<0 && Sessions.Items.Count>0)Sessions.SelectedIndex=0;
            SessionBar.Visibility=Sessions.Items.Count>0?Visibility.Visible:Visibility.Collapsed;
            SessionLabel.Text=Sessions.Items.Count+" 个会话";
        }
        async void Launch(string name,List<string> args,string file=null)
        {
            var d=Selected;
            bool otg=args.Contains("--otg");
            if(!otg && d?.Ready!=true){Notify("请选择已授权的设备。",true);return;}
            if(otg && d?.Wireless==true){Notify("OTG 需要 USB 连接，请切换设备。",true);return;}
            bool sendsAudio=!otg && !args.Contains("--no-audio");
            if(sendsAudio && speaker!=null && speaker.Serial==d.Serial){
                Notify("手机音箱正在使用该设备。请关闭投屏的声音转发，或先停止手机音箱，避免回声。",true);
                return;
            }
            if(d!=null)args.Insert(0,"--serial="+d.Serial);
            var session=new Session {Title=name+"   ·   "+(d?.ToString()??"USB")+"   ·   "+DateTime.Now.ToString("HH:mm:ss"),Record=file};
            if(sendsAudio)session.AudioSerial=d.Serial;
            Notice.Visibility=Visibility.Collapsed;
            Log(session.Title+"  scrcpy.exe "+Engine.Join(args));
            try
            {
                var proc=Engine.Start("scrcpy.exe",args,line=>Dispatcher.BeginInvoke(new Action(()=>{
                    if(line.Contains("ERROR:") || line.Contains("unknown option"))session.Error=line;
                    Log("["+name+"] "+line);
                })));
                session.Process=proc;
                Sessions.Items.Add(session);
                Sessions.SelectedItem=session;
                UpdateSessions();
                await Task.Run(()=>proc.WaitForExit());
                int exit=proc.ExitCode;
                if(exit!=0) Notify(name+"已退出（"+exit+"）  "+(session.Error??"请查看运行日志。"),true);
                else if(file!=null)
                {
                    var f=new FileInfo(file);
                    if(f.Exists && f.Length>0) Notify($"已保存  {file}  ·  {f.Length/1048576.0:F2} MB");
                    else Notify("未生成有效的视频文件，请查看运行日志。",true);
                }
                else Notify(name+"已结束");
            }
            catch(Exception e){Notify(e.Message,true);}
            finally
            {
                Sessions.Items.Remove(session);
                session.Process?.Dispose();
                UpdateSessions();
                if(closing && Sessions.Items.Count==0) Close();
            }
        }
        void Stop(Session session)
        {
            if(session==null)return;
            try {
                if(!Engine.Stop(session.Process)) { closing=false; Notify("停止信号发送失败，请重试。",true); }
                else Log("正在停止 "+session.Title);
            }
            catch(InvalidOperationException e){Log(e.Message);}
        }
        void StopClick(object s,RoutedEventArgs e)=>Stop(Sessions.SelectedItem as Session);
        void WindowClosing(object s,System.ComponentModel.CancelEventArgs e)
        {
            Save();
            if(link!=null){
                e.Cancel=true;
                if(MessageBox.Show(this,"断开手机工作站并继续退出？","MyPhone",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
                exitAfterDesk=true;link.Stop();return;
            }
            if(Sessions.Items.Count==0){
                if(speaker!=null){e.Cancel=true;exitAfterSound=true;speaker.Stop();return;}
                closing=true;poll.Stop();return;
            }
            e.Cancel=true;
            if(MessageBox.Show(this,"还有运行中的会话，停止全部并退出？","MyPhone",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
            closing=true;
            foreach(var session in ActiveSessions())Stop(session);
        }
    }
}
