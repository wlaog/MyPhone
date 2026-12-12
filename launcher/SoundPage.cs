using System;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MyPhone
{
    public partial class MainWindow
    {
        PhoneSpeaker speaker;
        bool exitAfterSound,checkingVolume;
        string outputId,volumeDevice,volumeDisplay;
        int audioBuffer=60,sendGain=75;
        Action updateSound;
        DateTime volumeDue;
        string SoundTarget=>speaker?.Serial??(Selected?.Ready==true?Selected.Serial:null);
        void SoundTick(){
            if(speaker!=null){
                SoundStatus.Text="手机音箱    ·    "+(speaker.Stopping?"正在停止":speaker.Status)+"    ·    "+speaker.Output.Name+"    →    "+speaker.Serial;
            }
            if(page!=12)return;
            if(SoundTarget!=null && !checkingVolume && (volumeDevice!=SoundTarget || DateTime.UtcNow>=volumeDue))ReadVolume();
            updateSound?.Invoke();
        }
        async void ReadVolume(string adjustment=null){
            string id=SoundTarget;
            if(id==null||checkingVolume)return;
            checkingVolume=true;
            volumeDevice=id;
            try{
                string command="cmd media_session volume --stream 3 ";
                if(adjustment!=null){
                    await Engine.Query("adb.exe","-s",id,"shell",command+"--adj "+adjustment);
                }
                string data=await Engine.Query("adb.exe","-s",id,"shell",command+"--get");
                var match=Regex.Match(data,@"volume is (\d+) in range \[\d+\.\.(\d+)\]");
                volumeDisplay=match.Success?match.Groups[1].Value+" / "+match.Groups[2].Value:"请用手机音量键";
            }catch(Exception e){volumeDisplay="读取失败";if(adjustment!=null)Notify(e.Message,true);}
            finally{checkingVolume=false;volumeDue=DateTime.UtcNow.AddSeconds(4);}
        }
        async void StartSound(AudioOutput source){
            var d=Selected;
            if(speaker!=null||source==null||d?.Ready!=true)return;
            if(ActiveSessions().Any(x=>x.AudioSerial==d.Serial)){
                Notify("该手机正在向电脑转发声音。请先结束带声音的投屏，再以关闭「转发声音」的模式投屏。",true);return;
            }
            var current=new PhoneSpeaker(d.Serial,source,audioBuffer){Gain=sendGain};
            speaker=current;
            Notice.Visibility=Visibility.Collapsed;
            SoundBar.Visibility=Visibility.Visible;
            SoundTick();
            Log("手机音箱 · "+source.Name+" → "+d.Model+" · PCM 48 kHz / 16 bit / 2 ch");
            try{await current.Run();}
            catch(Exception e){if(!current.Stopping)Notify("手机音箱 · "+e.Message,true);}
            finally{
                Log($"手机音箱已停止 · 手机播放 {current.Played/48000.0:F1} 秒，欠载 {current.Underruns} 次，丢弃 {current.Dropped} 帧");
                speaker=null;
                SoundBar.Visibility=Visibility.Collapsed;
                updateSound?.Invoke();
                if(exitAfterSound){exitAfterSound=false;Close();}
            }
        }
        void EndSound(object sender,RoutedEventArgs e)=>speaker?.Stop();
        void SoundPage(){
            var source=new ComboBox();
            var latency=Choice(audioBuffer.ToString(),"30~低延迟  ·  30 ms|60~均衡  ·  60 ms|120~稳定  ·  120 ms",v=>audioBuffer=int.Parse(v));
            var refresh=Link("刷新音源",()=>Go(12,true));
            var start=Btn("启动手机音箱",()=>StartSound(source.SelectedItem as AudioOutput),true);
            var tone=Btn("播放测试音",()=>speaker?.TestTone());
            var bannerBox=new StackPanel();
            var status=Text("电脑声音    →    手机扬声器",21,"#18223B",true);
            var hint=Text("",14,"#566485");
            var icon=Glyph("\uE767",32);icon.Foreground=Brush("#7550D3");icon.Margin=new Thickness(0,0,20,0);
            var strip=new DockPanel();
            Add(bannerBox,status,Gap(6),hint);Add(strip,icon,bannerBox);
            Add(Page,new Border{Child=strip,Background=Brush("#EAEAFF"),Padding=new Thickness(24,19,24,19),CornerRadius=new CornerRadius(17),Margin=new Thickness(0,0,0,16)});
            var output=Card("电脑播放设备",refresh);
            try{
                var outputs=Loopback.List();
                source.ItemsSource=outputs;
                source.SelectedItem=outputs.Find(o=>o.Id==(speaker?.Output.Id??outputId))??outputs.FirstOrDefault();
            }catch(Exception e){Notify("读取音频设备失败 · "+e.Message,true);}
            source.SelectionChanged+=(s,e)=>outputId=(source.SelectedItem as AudioOutput)?.Id;
            var options=new DockPanel();
            latency.Width=194;latency.Margin=new Thickness(12,0,0,0);
            DockPanel.SetDock(latency,Dock.Right);
            Add(options,latency,source);
            var settings=Link("打开 Windows 声音设置",()=>Process.Start(new ProcessStartInfo("ms-settings:sound"){UseShellExecute=true}));
            Add(output,Hint("选中音乐或视频正在使用的输出设备。即使显示器没有内置音箱，也可以采集它的音频。"),
                options,Gap(),Actions(start,tone,settings));
            var volume=Card("音量与信号");
            var gainText=Text("",14,"#355EEA",true);
            var gain=new Slider{Minimum=0,Maximum=100,Value=sendGain,IsSnapToTickEnabled=true,TickFrequency=1,VerticalAlignment=VerticalAlignment.Center};
            gain.ValueChanged+=(s,e)=>{sendGain=(int)gain.Value;if(speaker!=null)speaker.Gain=sendGain;};
            var down=Btn("−",()=>ReadVolume("lower"));var up=Btn("＋",()=>ReadVolume("raise"));
            var level=Text("读取中",16,"#355EEA",true);
            level.MinWidth=72;level.TextAlignment=TextAlignment.Center;
            var gainBox=new DockPanel{Height=39};DockPanel.SetDock(gainText,Dock.Right);
            gainText.Margin=new Thickness(12,0,0,0);Add(gainBox,gainText,gain);
            var meter=new ProgressBar{Minimum=0,Maximum=100,Height=8,Foreground=Brush("#1B8A6B"),Background=Brush("#E1E9F1"),BorderThickness=new Thickness(0)};
            var readout=Text("",13,"#526B81");
            var info=Text("",13,"#526B81");
            Add(volume,Row(Field("发送音量",gainBox),Field("手机媒体音量",Actions(down,level,up))),Gap(14),meter,Gap(9),readout,Gap(12),info);
            Add(Page,Hint("使用手机当前的媒体输出，连接蓝牙耳机时声音可能从耳机播放。与投屏同时使用时，请关闭投屏的「转发声音」。"));
            updateSound=()=>{
                var live=speaker;
                bool free=live==null,connected=live?.BufferFrames>0&&!live.Stopping;
                refresh.IsEnabled=source.IsEnabled=latency.IsEnabled=free;
                start.IsEnabled=free&&Selected?.Ready==true&&source.SelectedItem!=null;
                start.Content=free?"启动手机音箱":live.Stopping?"正在停止":"音箱已启动";
                tone.IsEnabled=connected;
                up.IsEnabled=down.IsEnabled=SoundTarget!=null;
                level.Text=SoundTarget==null?"未连接":volumeDevice==SoundTarget?volumeDisplay??"读取中":"读取中";
                gainText.Text=sendGain+"%";
                status.Text=free?"电脑声音    →    手机扬声器":live.Stopping?"正在停止手机音箱":connected?"正在播放    ·    "+live.Serial:"正在连接手机…";
                hint.Text=free?"通过 ADB 直连    ·    无需安装 APK    ·    不使用麦克风":"PCM 立体声    ·    48 kHz    ·    16 bit    ·    "+live.Output.Name;
                double db=20*Math.Log10(Math.Max(1,live?.Peak??0)/32768.0);
                meter.Value=Math.Max(0,(db+60)*100/60);
                readout.Text=free?"启动后可试听并查看实时电平。":$"发送电平  {(db< -60?"< −60":db.ToString("F1"))} dBFS     ·     手机已播放 {live.Played/48000.0:F1} 秒     ·     缓冲 {live.BufferFrames/48.0:F0} ms     ·     欠载 {live.Underruns} 次";
                bool silent=level.Text.StartsWith("0 /")||sendGain==0;
                info.Foreground=Brush(silent?"#B82E2E":"#526B81");
                info.Text=silent?"当前音量为零。请调高"+(sendGain==0?"发送音量。":"手机媒体音量，可点右侧 ＋。"):
                    source.SelectedItem==null?"未检测到可用播放设备，请在 Windows 声音设置中启用一个输出。":
                    "能听到测试音但电平不动时，请检查播放器是否在用上方选中的音源。";
            };
            SoundTick();
        }
    }
}
