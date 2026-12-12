using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace MyPhone
{
    public partial class MainWindow
    {
        void MirrorPage()
        {
            Add(Page,Heading("投屏模式", Link("恢复当前预设",()=> {
                settings.Presets[settings.Selected]=Profile.Preset(settings.Selected);
                Changed(); Go(0,true);
            })));
            string[] captions = {"均衡流畅","关闭手机屏幕","全屏 · 低延迟","原始分辨率"};
            string[] icons = {"\uE7F4","\uE708","\uE7FC","\uE91B"};
            var cards = new FrameworkElement[4];
            for (int i=0;i<4;i++)
            {
                bool active=settings.Selected==i;
                int index=i;
                var b = Btn("",()=>{ settings.Selected=index; Changed(); Go(0,true); });
                b.Background=Brush(active?"#EAF0FF":"#FFFFFF");
                b.BorderBrush=Brush(active?"#6689F4":"#DCE4ED");
                b.BorderThickness=new Thickness(active?1.6:1);
                b.Padding=new Thickness(15,13,15,14);
                b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                var body=new StackPanel();
                var line=new Grid();
                var icon=Glyph(icons[i],21);
                icon.Foreground=Brush(active?"#355EEA":"#55728F");
                var tick=Glyph(active?"\uE73E":"\uEA3A",16);
                tick.HorizontalAlignment=HorizontalAlignment.Right;
                tick.Foreground=Brush(active?"#355EEA":"#C1CFDC");
                Add(line,icon,tick);
                Add(body,line,Text(modes[i],15,active?"#264AB9":"#213851",true,new Thickness(0,8,0,3)),Text(captions[i],13,"#647A90"));
                b.Content=body;
                cards[i]=b;
            }
            Add(Page,Row(cards),Gap(20));
            var p=Current;
            var box=Card("投屏设置",Link("更多设置  ›",()=>Go(8)));
            Add(box,VideoRow(p),Gap(20),
                Row(Switch("转发声音",p.Audio,v=>p.Audio=v),Switch("窗口置顶",p.Top,v=>p.Top=v),
                Switch("全屏启动",p.Full,v=>p.Full=v),ControlSwitch("保持唤醒",p.Awake,v=>p.Awake=v)));
            var footer = new DockPanel();
            var preview=Link("查看启动命令",()=>Preview(MirrorArgs(false)));
            DockPanel.SetDock(preview,Dock.Right);
            Add(footer,preview,Text(p.NoControl ? "仅查看已启用，无法操作手机" :
                p.Mouse=="uhid" ? "按左 Alt 释放鼠标    ·    Alt + F 切换全屏    ·    Alt + Q 退出" : "Alt + H 主页    ·    Alt + F 切换全屏    ·    Alt + Q 退出",13,"#60758B"));
            Add(Page,Actions(RunButton("开始投屏",()=>Mirror(false)), Btn("设备主页",()=>Go(Overview))), Gap(18), footer);
        }

        CheckBox ControlSwitch(string text,bool value,Action<bool> change)
        {
            var box=Switch(text,!Current.NoControl && value,change);
            box.IsEnabled=!Current.NoControl;
            return box;
        }
        FrameworkElement VideoRow(Profile p) =>
            Row(Option("最长边 [px]",p.Size,"0~原始尺寸|640|800|1024|1280|1600|1920|2048|2560|3840",v=>p.Size=v),
                Option("帧率上限 [fps]",p.Fps,"0~不限|15|24|30|45|60|90|120|144",v=>p.Fps=v),
                Option("视频码率 [Mbps]",p.Rate,"1|2|4|6|8|10|12|16|20|24|32|48|64",v=>p.Rate=v),
                Option("视频编码",p.Codec,"h265~H.265|h264~H.264|av1~AV1|vp8~VP8|vp9~VP9",v=>{
                    p.Codec=v;
                    p.Encoder="";
                    if(page==8)Go(8,true);
                }));

        void Advanced()
        {
            var p=Current;
            var video=Card(modes[settings.Selected]+"  ·  画面与窗口",Link("返回投屏  ›",()=>Go(0)));
            Add(video,VideoRow(p),Gap(),
                Row(Option("电脑解码",p.Decoder,"auto~自动|d3d11va~D3D11VA|disabled~软件解码",v=>p.Decoder=v),
                Option("画面缓冲 [ms]",p.Buffer,"0|20|50|100|150|200|500",v=>p.Buffer=v),
                Option("显示旋转",p.Rotation,"0~不旋转|90~90°|180~180°|270~270°|flip0~水平翻转",v=>p.Rotation=v)),
                Gap(),Row(Switch("无边框",p.Borderless,v=>p.Borderless=v),Switch("自由缩放",p.BorderFree,v=>p.BorderFree=v),Switch("输出帧率",p.PrintFps,v=>p.PrintFps=v)));
            var input=Card("控制与电源",Switch("仅查看",p.NoControl,v=>{p.NoControl=v;Go(8,true);}));
            var row=Row(Option("键盘",p.Keyboard,"uhid~UHID|sdk~SDK|disabled~禁用",v=>p.Keyboard=v),
                Option("鼠标",p.Mouse,"uhid~UHID|sdk~SDK|disabled~禁用",v=>p.Mouse=v),
                Option("手柄",p.Gamepad,"disabled~禁用|uhid~UHID",v=>p.Gamepad=v));
            row.IsEnabled=!p.NoControl;
            Add(input,row,Gap(),Row(ControlSwitch("启动时息屏",p.ScreenOff,v=>p.ScreenOff=v),
                ControlSwitch("显示触点",p.Touch,v=>p.Touch=v),ControlSwitch("退出时息屏",p.PowerOff,v=>p.PowerOff=v),
                ControlSwitch("禁用剪贴板",p.NoClipboard,v=>p.NoClipboard=v)));
            var audio=Card("音频转发",Switch("启用声音",p.Audio,v=>{p.Audio=v;Go(8,true);}));
            var arow=Row(Option("音频来源",p.AudioSource,"auto~手机输出|dup~手机与电脑同时播放（Android 13+）|mic~手机麦克风|playback~应用播放",v=>p.AudioSource=v),
                Option("音频编码",p.AudioCodec,"opus~Opus|aac~AAC|flac~FLAC|raw~PCM",v=>p.AudioCodec=v));
            arow.IsEnabled=p.Audio; Add(audio,arow);
            var extra=Card("自定义参数",Link("浏览全部选项  ›",()=>ShowHelp()));
            var encoder=Input(p.Encoder,v=>{p.Encoder=v;Changed();});
            var pick=Btn("选择编码器",()=>Pick("--list-encoders","选择 "+p.Codec+" 编码器",item=>encoder.Text=item.Value));
            var encoders=new DockPanel();
            DockPanel.SetDock(pick,Dock.Right); pick.Margin=new Thickness(10,0,0,0);
            Add(encoders,pick,encoder);
            Add(extra,Field("手机视频编码器名称（留空自动选择）",encoders),Gap(),
                Field("附加参数（按预设保存，同名参数覆盖界面值）",Input(p.Extra,v=>{p.Extra=v;Changed();})),Gap(9),
                Hint("例如  --window-title=\"我的手机\" --time-limit=300    ·    仅用于屏幕投射和 USB 转无线投屏"),
                Actions(RunButton("开始投屏",()=>Mirror(false)),Btn("查看启动命令",()=>Preview(MirrorArgs(false))),Btn("返回投屏",()=>Go(0))));
        }

        void Record()
        {
            var p=Current;
            var box=Card("录制手机屏幕",Link("打开保存目录",()=>OpenFolder(settings.Folder)));
            string dest="";
            string duration="0";
            bool show=false;
            var path=Input(settings.Folder);
            path.IsReadOnly=true;
            var line=new DockPanel();
            var browse=Btn("另存为…",()=>{
                var dlg=new SaveFileDialog { Title="选择录制文件",Filter="MP4 视频|*.mp4|Matroska 视频|*.mkv",
                    FileName="scrcpy-"+DateTime.Now.ToString("yyyyMMdd-HHmmss"),InitialDirectory=settings.Folder,OverwritePrompt=false };
                if(dlg.ShowDialog(this)==true)
                {
                    dest=dlg.FileName; settings.Folder=Path.GetDirectoryName(dest);
                    path.Text=dest; Changed();
                }
            });
            DockPanel.SetDock(browse,Dock.Right); browse.Margin=new Thickness(10,0,0,0); Add(line,browse,path);
            var auto=Link("改用自动命名",()=>{dest="";path.Text=settings.Folder;});
            var choice=Choice("0","0~手动停止|30~30 秒|60~1 分钟|300~5 分钟|600~10 分钟|1800~30 分钟|3600~1 小时",v=>duration=v);
            Add(box,Hint("默认在视频目录下生成带时间的 MP4。也可以指定文件名和 MKV 格式。"),Field("保存位置",line),Gap(6),auto,Gap(),
                Row(Field("录制时长",choice),Field("录制方式",Choice("0","0~后台录制，不开窗口|1~边投屏边录制",v=>show=v=="1"))));
            auto.HorizontalAlignment=HorizontalAlignment.Left;
            var quality=Card("录制参数  ·  "+modes[settings.Selected]);
            var audio=Switch("录制声音",p.Audio,v=>p.Audio=v);
            Add(quality,VideoRow(p),Gap(),audio,Gap(),Hint("画质和声音设置与所选投屏模式共用。点击底部的「停止」完成文件写入。"));
            Add(Page,Actions(RunButton("开始录制",()=>{
                string file=dest.Length>0?dest:Path.Combine(settings.Folder,"scrcpy-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".mp4");
                if(!Directory.Exists(Path.GetDirectoryName(file))){Notify("保存目录不存在，请重新选择。",true);return;}
                if(ActiveSessions().Any(x=>string.Equals(file,x.Record,StringComparison.OrdinalIgnoreCase))){Notify("正在写入此文件，请换一个文件名。",true);return;}
                if(File.Exists(file) && MessageBox.Show(this,"覆盖已有文件？\n"+file,"视频录制",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
                var args=p.Args(show);
                if (!show) args.AddRange(new[]{"--no-playback","--no-window"});
                if(duration!="0")args.Add("--time-limit="+duration);
                args.Add("--record="+file);
                Launch("视频录制",args,file);
                dest="";path.Text=settings.Folder;
            }),Btn("打开保存目录",()=>OpenFolder(settings.Folder))));
        }

        void Virtual()
        {
            var box=Card("在独立窗口中运行应用");
            var pkg=Input(settings.Package,v=>{settings.Package=v;Changed();});
            string[] names={"系统设置","华为图库","华为浏览器","华为视频"};
            string[] ids={"com.android.settings","com.huawei.photos","com.huawei.browser","com.huawei.himovie"};
            Add(box,Hint("手机主屏保持原样。选择常用应用，或在下方填写 Android 包名。"),
                Row(names.Select((name,i)=>Btn(name,()=>pkg.Text=ids[i])).ToArray()),Gap(),
                Field("启动应用包名",pkg),Gap(),
                Row(Field("尺寸与密度（例如 1920x1080/320，可留空）",Input(settings.VirtualSize,v=>{settings.VirtualSize=v;Changed();})),
                    Field("窗口调整",Choice(settings.Flex?"flex":"fixed","flex~随窗口改变分辨率|fixed~固定分辨率",v=>{settings.Flex=v=="flex";Changed();}))));
            var v=Profile.Preset(4);
            var video=Card("虚拟屏画质");
            Add(video,VideoRow(v),Gap(),Row(Switch("转发声音",true,x=>v.Audio=x),Switch("保持唤醒",false,x=>v.Awake=x),Switch("窗口置顶",false,x=>v.Top=x)));
            Add(Page,Actions(RunButton("启动虚拟屏",()=>{
                string size=settings.VirtualSize;
                if(size!=""&&!Regex.IsMatch(size,@"^(\d+x\d+(/\d+)?|/\d+)$")){Notify("尺寸格式应为 1920x1080 或 1920x1080/320。",true);return;}
                if(settings.Package!=""&&!Regex.IsMatch(settings.Package,@"^[A-Za-z0-9_.]+$")){Notify("请输入有效的应用包名。",true);return;}
                var args=v.Args();
                args.Add("--new-display"+(size==""?"":"="+size));
                if(settings.Flex)args.Add("--flex-display");
                if(settings.Package!="")args.Add("--start-app="+settings.Package);
                Launch("虚拟屏幕",args);
            }),RunButton("选择手机应用",()=>Pick("--list-apps","选择手机应用",item=>pkg.Text=item.Value))));
        }

        void Camera()
        {
            var box=Card("选择镜头",Link("查询镜头和分辨率  ›",()=>Inspect("--list-camera-sizes","镜头与分辨率")));
            var id=Input(settings.CameraId,v=>{settings.CameraId=v;Changed();});
            var size=Input(settings.CameraSize,v=>{settings.CameraSize=v;Changed();});
            void Set(string camera,string resolution){ id.Text=camera; size.Text=resolution; }
            Add(box,Hint("适用于 Android 12 及以上。镜头编号因设备而异，可先查询镜头和分辨率。"),
                Row(Btn("前置  ·  ID 1",()=>Set("1","1280x720")),Btn("后置  ·  ID 0",()=>Set("0","")),Btn("后置  ·  ID 4",()=>Set("4",""))),
                Gap(),Row(Field("镜头 ID",id),Field("分辨率（留空限制最长边为 1920）",size)));
            string fps="0",codec="h264",zoom="1";
            bool mic=false,top=false,torch=false;
            var opts=Card("相机预览");
            Add(opts,Row(Field("采集帧率 [fps]",Choice(fps,"0~自动|15|24|25|30|60|120",v=>fps=v)),
                Field("视频编码",Choice(codec,"h264~H.264|h265~H.265|av1~AV1",v=>codec=v)),
                Field("变焦倍数",Choice(zoom,"1|1.5|2|3|4|5|6|10",v=>zoom=v))),
                Gap(),Row(Switch("手机麦克风",false,v=>mic=v),Switch("窗口置顶",false,v=>top=v),Switch("开启补光灯",false,v=>torch=v)));
            Add(Page,Actions(RunButton("开始预览",()=>{
                if(settings.CameraId.Length==0|| (settings.CameraSize!=""&&!Regex.IsMatch(settings.CameraSize,@"^\d+x\d+$"))){Notify("请填写镜头 ID，分辨率格式为 1280x720。",true);return;}
                var args=new System.Collections.Generic.List<string>{"--video-source=camera","--camera-id="+settings.CameraId,"--video-codec="+codec,
                    settings.CameraSize==""?"--max-size=1920":"--camera-size="+settings.CameraSize};
                if(fps!="0")args.Add("--camera-fps="+fps);
                if(zoom!="1")args.Add("--camera-zoom="+zoom);
                if(!mic)args.Add("--no-audio");
                if(top)args.Add("--always-on-top");
                if(torch)args.Add("--camera-torch");
                Launch("手机相机",args);
            }),RunButton("选择镜头与分辨率",()=>Pick("--list-camera-sizes","选择镜头与分辨率",item=>Set(item.Value,item.Size)))));
        }

        void Wireless()
        {
            var box=Card("通过 USB 切换到无线投屏");
            var usb=Btn("切换并投屏",()=>Mirror(true),true);
            usb.IsEnabled=Selected?.Ready==true && !Selected.Wireless;
            Add(box,Hint("手机和电脑连接同一可信局域网。用 USB 连接并授权，投屏窗口出现后再拔线。"),
                Hint("此操作会开启手机的 ADB 网络调试端口。完成后可在开发者选项中关闭调试。"),Actions(usb));
            var network=Card("按地址连接");
            var host=Input(settings.Address,v=>{settings.Address=v;Changed();});
            Add(network,Hint("已开启无线调试时，填写手机显示的 IP 和连接端口。省略端口时使用 5555。"),
                Field("连接地址（例如 192.0.2.10:5555）",host),Gap(),
                Actions(Btn("连接设备",()=>AdbNetwork("connect",host.Text),true),Btn("断开此地址",()=>AdbNetwork("disconnect",host.Text))));
            var pair=Card("无线调试配对  ·  Android 11+");
            var target=Input("");
            var code=Input("");
            Add(pair,Hint("在手机的「无线调试」中选择「使用配对码配对设备」。配对成功后，回到上方填写连接端口。"),
                Row(Field("配对地址（IP 和配对端口）",target),Field("六位配对码",code)),Gap(),
                Actions(Btn("配对",()=>{AdbNetwork("pair",target.Text,code.Text);code.Clear();})));
        }

        async void AdbNetwork(string op,string value,string code=null)
        {
            string address=value.Trim();
            var m=Regex.Match(address,@"^(\d{1,3}(?:\.\d{1,3}){3})(?::(\d{1,5}))?$");
            if(!m.Success || !IPAddress.TryParse(m.Groups[1].Value,out _) ||
                (m.Groups[2].Success && (int.Parse(m.Groups[2].Value)<1 || int.Parse(m.Groups[2].Value)>65535)) ||
                (op=="pair" && (!m.Groups[2].Success || !Regex.IsMatch(code,@"^\d{6}$"))))
            {Notify("请检查 IPv4 地址、端口和配对码。",true);return;}
            if(!m.Groups[2].Success)address+=":5555";
            try
            {
                var response=await Engine.Query("adb.exe",op=="pair"?new[]{op,address,code}:new[]{op,address});
                bool failed=Regex.IsMatch(response,"failed|cannot|unable|error|refused",RegexOptions.IgnoreCase);
                Notify(response,failed);
                await Scan(true);
                if(!failed && op=="connect"){
                    var device=Devices.Items.OfType<Device>().FirstOrDefault(d=>d.Serial==address);
                    if(device!=null){Devices.SelectedItem=device;Go(0);}
                }
            }
            catch(Exception e){Notify(e.Message,true);}
        }
    }
}
