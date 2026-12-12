using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Microsoft.Win32;

namespace MyPhone
{
    public partial class MainWindow
    {
        readonly Dashboard dashboard=new Dashboard();
        readonly Inertial lab=new Inertial();
        readonly DispatcherTimer deskTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(140)};
        readonly Stopwatch playbackClock=new Stopwatch();
        ImuSample[] replay;
        int replayPosition,plotChannel,deskWidth=1280,deskFps=20;
        long playStart;
        DeskLink link;
        Action refreshDeskPage;
        bool installing,exitAfterDesk,refreshing;
        DateTime nextMetrics;
        string script;
        Process job;
        Button connectDesk,installDesk;
        TextBlock connectionHint;
        int deskIndex=>page-9;
        string[] deskModes={"panel","imu","display"};
        void InitDesk(){
            deskTimer.Tick+=(s,e)=>DeskTick();
            deskTimer.Start();
            Closed+=(s,e)=>{deskTimer.Stop();lab.Finish();job?.Dispose();};
        }
        async void DeskTick(){
            if((page==9||link?.Mode=="panel")&&!refreshing && DateTime.UtcNow>=nextMetrics){
                refreshing=true;
                try{await Task.Run(()=>dashboard.Read());}
                catch(Exception e){Log("看板 · "+e.Message);}
                finally{nextMetrics=DateTime.UtcNow.AddMilliseconds(1000);refreshing=false;}
            }
            if(link!=null){
                DeskStatus.Text=link.Status+"    ·    "+link.Serial+(link.Mode=="display"?"    ·    "+link.Frames+" 帧":link.Mode=="imu"&&lab.Recording?"    ●    正在写入 CSV":"");
            }
            if(replay!=null&&playbackClock.IsRunning){
                long t=playStart+(long)(playbackClock.Elapsed.TotalSeconds*1e9);
                while(replayPosition+1<replay.Length && replay[replayPosition+1].Time<=t)lab.Push(replay[++replayPosition]);
                if(replayPosition+1==replay.Length)playbackClock.Stop();
            }
            if(page>=9&&page<=11){UpdateDeskButtons();refreshDeskPage?.Invoke();}
            SoundTick();
        }
        void UpdateDeskButtons(){
            if(page<9 || page>11 || connectDesk==null)return;
            bool ready=Selected?.Ready==true;
            bool same=link!=null&&link.Mode==deskModes[deskIndex]&&link.Serial==Selected?.Serial;
            connectDesk.IsEnabled=ready&&!installing&&link==null;
            connectDesk.Content=same?"已启动":new[]{"在手机上打开","开始采集","启动独立副屏"}[deskIndex];
            installDesk.IsEnabled=ready&&!installing&&link==null;
            installDesk.Content=installing?"等待手机确认…":"安装 / 更新手机端";
            connectionHint.Text=link!=null&&!same?"已有工作站连接，请先在底部断开。":!ready?"连接手机并允许 USB 调试后，即可启动。":
                same?link.Status:"首次使用请安装「MyPhone 桌面」，在手机上确认安装。";
        }
        void ConnectCard(string title){
            var box=Card(title);
            connectionHint=Hint("");
            connectDesk=Btn("连接",BeginDesk,true);
            installDesk=Btn("安装手机端",InstallDesk);
            Add(box,connectionHint,Actions(connectDesk,installDesk));
            UpdateDeskButtons();
        }
        async void InstallDesk(){
            if(Selected?.Ready!=true||installing||link!=null)return;
            var d=Selected;
            installing=true;UpdateDeskButtons();
            try{await DeskLink.Install(d.Serial);Notify(d.Model+" 已安装手机端，点击启动即可连接。");}
            catch(Exception e){Notify(e.Message,true);}
            finally{installing=false;UpdateDeskButtons();}
        }
        async void BeginDesk(){
            if(link!=null||Selected?.Ready!=true||page<9)return;
            var mode=deskModes[deskIndex];
            var desk=new DeskLink(Selected.Serial,mode,deskWidth,deskFps);
            if(mode=="imu"){
                playbackClock.Stop();replay=null;lab.Clear();
                desk.Sample=lab.Accept;desk.State=()=>lab.Status();
            }else if(mode=="panel"){
                CardState sent=null;
                desk.State=()=>{
                    var current=dashboard.Latest??new CardState {mode="panel",task="正在读取…"};
                    if(ReferenceEquals(sent,current))current.buzz=false;
                    sent=current;
                    return current;
                };
            }
            desk.Action=i=>Dispatcher.BeginInvoke(new Action(()=>{
                if(link!=desk||desk.Stopping)return;
                if(mode=="panel"){
                    if(i==0)dashboard.Next=true;
                    else if(i==1 && dashboard.CanLaunch)RunScript();
                    else Dashboard.Media((byte)(i==1?177:i==2?179:176));
                }else if(mode=="imu"){
                    if(i==0)ToggleRecording();
                    if(i==1)Zero();
                    if(i==2)lab.Reference=Quaternion.Identity;
                    if(i==3)desk.Stop();
                }
            }));
            link=desk;
            DeskBar.Visibility=Visibility.Visible;
            Notice.Visibility=Visibility.Collapsed;
            UpdateDeskButtons();
            Log("工作站启动 · "+desk.Mode+" · "+desk.Serial);
            await desk.Run();
            if(lab.Recording)ToggleRecording();
            link=null;DeskBar.Visibility=Visibility.Collapsed;
            if(desk.Error!=null)Notify(desk.Error,true);else Log("工作站连接已结束");
            if(page>=9 && page<=11)Go(page,true);
            if(exitAfterDesk){exitAfterDesk=false;Close();}
        }
        void EndDesk(object sender,RoutedEventArgs e){link?.Stop();}
        void RunScript(){
            if(script==null||job!=null&&!job.HasExited)return;
            try{
                job?.Dispose();
                var info=new ProcessStartInfo("python.exe",Engine.Quote(script)){
                    WorkingDirectory=Path.GetDirectoryName(script),UseShellExecute=false};
                info.EnvironmentVariables["PYTHONPATH"]=Engine.Root+";"+Environment.GetEnvironmentVariable("PYTHONPATH");
                job=Process.Start(info);
                Log("已启动实验 · "+Path.GetFileName(script));
            }catch(Exception e){job=null;Notify(e.Message,true);}
        }
        void PanelPage(){
            ConnectCard("USB 桌面看板");
            var stats=Card("电脑性能",Link("打开任务管理器",()=>Process.Start("taskmgr.exe")));
            var labels=Enumerable.Range(0,4).Select(i=>Text("—",23,"#1F4E79",true)).ToArray();
            var meters=labels.Select(x=>new ProgressBar{Minimum=0,Maximum=100,Height=5,BorderThickness=new Thickness(0),Foreground=Brush("#1B8A6B"),Background=Brush("#DCE7EF")}).ToArray();
            var tiles=labels.Select((value,i)=>{
                var tile=Field(new[]{"CPU","GPU","内存","显存"}[i],value);
                Add(tile,Gap(9),meters[i]);
                return new Border{Background=Brush("#F1F6FB"),CornerRadius=new CornerRadius(8),Padding=new Thickness(14,10,14,13),Child=tile};
            }).ToArray();
            var summary=Text("",13,"#60758B");
            Add(stats,Row(tiles),Gap(12),summary);
            var tasks=Card("科研任务",Actions(Link("任务目录",()=>OpenFolder(Dashboard.Tasks)),Link("Python 接入",()=>Dialog("Python 任务上报",
                "把启动器目录下的 hub.py 复制到实验脚本旁，或直接在此绑定 Python 脚本。\n\nimport hub\n\nfor i in range(101):\n    hub.update('控制器实验', i / 100, iteration=i, loss=1/(i+1))\n\n"+
                "进度范围为 0 到 1。支持 epoch、loss、eta、message、status 字段。\n\n运行 hub.py 可体验 30 秒示例。\n\n任务目录\n"+Dashboard.Tasks))));
            var title=Text("",16,"#1F4E79",true);
            var detail=Text("",13,"#60758B");
            var bar=new ProgressBar{Minimum=0,Maximum=1,Height=6,Foreground=Brush("#1B8A6B"),Background=Brush("#E3EBF3"),BorderThickness=new Thickness(0)};
            var launch=Btn("运行实验",RunScript);
            var loss=new LossChart{Height=114,Visibility=Visibility.Collapsed};
            var selected=Text("",13,"#526B81");
            Add(tasks,title,Gap(6),detail,Gap(10),bar,loss,Gap(),Actions(Btn("切换任务",()=>dashboard.Next=true),Btn("全部任务",()=>Dialog("近期科研任务",dashboard.Jobs==""?"暂无上报数据":dashboard.Jobs)),
                Btn("绑定 Python 脚本",()=>{
                    var dlg=new OpenFileDialog{Filter="Python 文件|*.py",Title="允许手机在本次启动器会话内运行此脚本"};
                    if(dlg.ShowDialog(this)==true){script=dlg.FileName;dashboard.CanLaunch=true;}
                }),launch,Link("解绑",()=>{script=null;dashboard.CanLaunch=false;})),Gap(10),selected);
            var ai=Card("AI 会话",Switch("读取本机 Codex 状态",dashboard.MonitorCodex,v=>{dashboard.MonitorCodex=v;nextMetrics=DateTime.MinValue;}));
            var events=Text("");
            Add(ai,events,Gap(10),Text("只读取最近三份本地会话日志的状态、模型和用量。手机显示最新一份，不发送对话正文。",13,"#60758B"));
            refreshDeskPage=()=>{
                var data=dashboard.Latest;
                if(data==null)return;
                for(int i=0;i<4;i++){labels[i].Text=data.values[i];meters[i].Value=data.bars[i];}
                if(loss.Values!=data.Loss){
                    loss.Values=data.Loss;
                    loss.Visibility=data.Loss.Length<2?Visibility.Collapsed:Visibility.Visible;
                    loss.InvalidateVisual();
                }
                summary.Text=dashboard.Resources;
                title.Text=data.task;detail.Text=data.detail;bar.Value=Math.Max(0,data.progress);
                events.Text=dashboard.MonitorCodex && dashboard.AgentSummary!=""?dashboard.AgentSummary:data.agent;
                bool running=job!=null&&!job.HasExited;
                launch.IsEnabled=script!=null&&!running;
                selected.Text=(script==null?"绑定后，手机可在本次会话中启动指定脚本。":Path.GetFileName(script)+"    ·    "+(running?"运行中":job!=null?"退出码 "+job.ExitCode:"已允许手机启动"));
            };
            refreshDeskPage();
        }
        void DisplayPage(){
            ConnectCard("将手机作为 Windows 第二块屏幕");
            var options=Card("扩展桌面",Link("Windows 显示设置",()=>Process.Start(new ProcessStartInfo("ms-settings:display"){UseShellExecute=true})));
            var size=Choice(deskWidth.ToString(),"1280~1280 × 720|1920~1920 × 1080",v=>deskWidth=int.Parse(v));
            var fps=Choice(deskFps.ToString(),"10~10 fps|15~15 fps|20~20 fps|30~30 fps",v=>deskFps=int.Parse(v));
            var rate=Text("",15,"#1F4E79",true);
            var driver=Text(DesktopDisplay.Available?"已检测到 Parsec 虚拟显示驱动":"缺少 Parsec Virtual Display Adapter",14,"#1F4E79",true);
            Add(options,Row(Field("桌面分辨率",size),Field("帧率上限",fps)),Gap(),driver,Gap(8),rate);
            var help=Card("使用方法");
            Add(help,Hint("1.  启动后，独立桌面位于主屏右侧。把电脑窗口拖过去，或使用 Win + Shift + →。"),
                Hint("2.  手机支持点击、滚动、拖动和多点触控。黑边不响应触摸。"),
                Text("3.  点击底部「断开」或退出手机端，本次创建的副屏会自动撤下。调整分辨率前请先断开。"));
            var clock=Stopwatch.StartNew();int last=0;
            refreshDeskPage=()=>{
                bool live=link?.Mode=="display";
                size.IsEnabled=fps.IsEnabled=!live;
                if(!live)rate.Text="通过 ADB 传输画面和触控，无需局域网。";
                else if(clock.ElapsedMilliseconds>=1000){
                    rate.Text=$"手机已解码  {(link.Frames-last)/clock.Elapsed.TotalSeconds:F1} fps     ·     累计 {link.Frames} 帧    ·    触控事件 {link.TouchEvents} 次";
                    last=link.Frames;clock.Restart();
                }
            };
        }
        void ToggleRecording(){
            try{
                if(lab.Recording){lab.Finish();Notify("IMU 记录已保存 · "+lab.LastPath);}
                else if(link?.Mode=="imu"&&link.Connected){lab.Record();Log("开始记录 · "+lab.LastPath);}
            }catch(Exception e){Notify(e.Message,true);}
        }
        void Zero(){
            var sample=lab.Samples().LastOrDefault();
            if(sample!=null){var inverse=sample.Q;inverse.Invert();lab.Reference=inverse;}
        }
        void Replay(){
            var dlg=new OpenFileDialog{Filter="MyPhone IMU|*.csv",InitialDirectory=Inertial.Folder};
            if(dlg.ShowDialog(this)!=true)return;
            try{
                var loaded=Inertial.Load(dlg.FileName);
                replay=loaded;replayPosition=0;lab.Clear();lab.Push(replay[0]);
                playStart=replay[0].Time;playbackClock.Restart();Log("回放 · "+dlg.FileName);
            }catch(Exception e){Notify(e.Message,true);}
        }
        void ExportMat(){
            var dlg=new OpenFileDialog{Filter="MyPhone IMU|*.csv",InitialDirectory=Inertial.Folder};
            if(dlg.ShowDialog(this)!=true)return;
            var saveAs=new SaveFileDialog{Filter="MATLAB 4|*.mat",FileName=Path.GetFileNameWithoutExtension(dlg.FileName),InitialDirectory=Path.GetDirectoryName(dlg.FileName)};
            if(saveAs.ShowDialog(this)!=true)return;
            try{Inertial.ExportMat(dlg.FileName,saveAs.FileName);Notify("已导出 "+saveAs.FileName);}
            catch(Exception e){Notify(e.Message,true);}
        }
        void LabPage(){
            ConnectCard("惯性测量与姿态分析");
            var rate=Choice(lab.Hz.ToString(),"50~50 Hz|100~100 Hz|200~200 Hz",v=>lab.Hz=int.Parse(v));
            var channel=Choice(plotChannel.ToString(),"0~加速度|1~角速度|2~加速度频谱 FFT",v=>plotChannel=int.Parse(v));
            var box=Card("实时数据",Link("恢复参考系",()=>lab.Reference=Quaternion.Identity));
            var plot=new ImuPlot{Height=215};var pose=new ImuPlot{Height=215,Channel=3};
            var grid=new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(2.3,GridUnitType.Star)});
            grid.ColumnDefinitions.Add(new ColumnDefinition());Grid.SetColumn(pose,1);Add(grid,plot,pose);
            var count=Text("",14,"#1F4E79",true);
            var info=Text("",14,"#405B74");
            var record=Btn("开始记录",ToggleRecording,true);
            var replayButton=Btn("回放 CSV",Replay);
            var pause=Btn("暂停",()=>{
                if(playbackClock.IsRunning)playbackClock.Stop();
                else if(replay!=null){
                    if(replayPosition==replay.Length-1){replayPosition=0;lab.Clear();lab.Push(replay[0]);}
                    playStart=replay[replayPosition].Time;playbackClock.Restart();
                }
            });
            Add(box,Row(Field("请求采样率",rate),Field("曲线",channel),Field("姿态",Btn("当前姿态归零",Zero))),Gap(12),count,Gap(4),grid,info);
            var files=Card("采集与回放",Link("打开数据目录",()=>{Directory.CreateDirectory(Inertial.Folder);OpenFolder(Inertial.Folder);}));
            Add(files,Actions(record,replayButton,pause,Btn("导出 MAT",ExportMat)),Gap(12),
                Text("CSV 保留加速度、陀螺仪和旋转向量各自的纳秒时间戳。曲线以加速度为时基，频谱先等间隔重采样再加 Hann 窗。",13,"#60758B"));
            refreshDeskPage=()=>{
                bool live=link?.Mode=="imu";
                record.IsEnabled=live&&link.Connected;record.Content=lab.Recording?"停止记录":"开始记录";
                rate.IsEnabled=!live;replayButton.IsEnabled=!live;pause.IsEnabled=!live&&replay!=null;
                pause.Content=playbackClock.IsRunning?"暂停":"继续";
                var data=lab.Samples();
                var sample=data.LastOrDefault();
                var q=sample==null?Quaternion.Identity:lab.Reference*sample.Q;
                var r=Inertial.Angles(q);
                count.Text=(live?"采集":replay==null?"待机":"回放")+"    ·    "+$"{Inertial.Rate(data):F1} Hz    ·    {lab.Count} 帧    ·    长间隔 {lab.Gaps} 次";
                info.Text=$"横滚 {r.X:F1}°      俯仰 {r.Y:F1}°      偏航 {r.Z:F1}°";
                if(sample!=null)info.Text+=$"       |       a    {sample.A[0]:F2}    {sample.A[1]:F2}    {sample.A[2]:F2}  [m/s²]";
                plot.Data=data;plot.Channel=plotChannel;plot.InvalidateVisual();
                pose.Rotation=q;pose.InvalidateVisual();
            };
            refreshDeskPage();
        }
    }
}
