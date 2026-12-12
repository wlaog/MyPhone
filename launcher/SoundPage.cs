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
            current.SetEffects(settings.Sound);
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
        int soundTab;
        Slider SoundSlider(string label,int min,int max,int value,Action<int> changed,bool vertical=false){
            var slider=new Slider{Minimum=min,Maximum=max,Value=value,TickFrequency=1,LargeChange=1,
                Style=(Style)FindResource("SoundSlider"),ToolTip=label,
                Orientation=vertical?Orientation.Vertical:Orientation.Horizontal};
            System.Windows.Automation.AutomationProperties.SetName(slider,label);
            slider.ValueChanged+=(s,e)=>changed((int)e.NewValue);
            return slider;
        }
        void SoundPage(){
            var source=new ComboBox{ToolTip="选择音乐或视频正在使用的 Windows 播放设备"};
            var latency=Choice(audioBuffer.ToString(),"30~低延迟  ·  30 ms|60~均衡  ·  60 ms|120~稳定  ·  120 ms",v=>audioBuffer=int.Parse(v));
            var refresh=Link("刷新音源",()=>Go(12,true));
            var start=Btn("启动手机音箱",()=>StartSound(source.SelectedItem as AudioOutput),true);
            var tone=Btn("播放测试音",()=>speaker?.TestTone());
            var system=Link("系统声音设置",()=>Process.Start(new ProcessStartInfo("ms-settings:sound"){UseShellExecute=true}));
            var output=Card("电脑声音   →   手机扬声器",Actions(system,refresh));
            try{
                var outputs=Loopback.List();
                source.ItemsSource=outputs;
                source.SelectedItem=outputs.Find(o=>o.Id==(speaker?.Output.Id??outputId))??outputs.FirstOrDefault();
            }catch(Exception e){Notify("读取音频设备失败 · "+e.Message,true);}
            source.SelectionChanged+=(s,e)=>outputId=(source.SelectedItem as AudioOutput)?.Id;
            var options=new DockPanel();
            latency.Width=179;latency.Margin=new Thickness(12,0,0,0);
            DockPanel.SetDock(latency,Dock.Right);
            Add(options,latency,source);
            var gainText=Text(sendGain+"%",14,"#355EEA",true);
            var gain=SoundSlider("发送音量",0,100,sendGain,v=>{
                gainText.Text=v+"%";sendGain=v;if(speaker!=null)speaker.Gain=v;
            });
            var down=Btn("−",()=>ReadVolume("lower"));var up=Btn("＋",()=>ReadVolume("raise"));
            down.Padding=up.Padding=new Thickness(10,4,10,4);
            var level=Text("读取中",14,"#355EEA",true);
            level.MinWidth=57;level.TextAlignment=TextAlignment.Center;
            var gainBox=new DockPanel{Height=32};DockPanel.SetDock(gainText,Dock.Right);
            gainText.Margin=new Thickness(10,0,0,0);Add(gainBox,gainText,gain);
            var phoneVolume=Actions(Text("手机音量",13,"#53627C"),down,level,up);
            var controls=new DockPanel();
            DockPanel.SetDock(phoneVolume,Dock.Right);
            var send=Text("发送音量",13,"#53627C",false,new Thickness(0,0,12,0));
            phoneVolume.Margin=new Thickness(24,0,0,0);
            Add(controls,phoneVolume,send,gainBox);
            var status=Text("",13,"#606E88");
            var transport=new DockPanel();
            Add(transport,Actions(start,tone),status);
            Add(output,options,Gap(9),controls,Gap(9),transport);

            var sound=settings.Sound;
            var toggle=new CheckBox{IsChecked=sound.Enabled,ToolTip="切换原声与音效，保留当前调音参数"};
            var preset=new ComboBox{ItemsSource=SoundSettings.Names,SelectedIndex=sound.Preset,Width=139,ToolTip="切换场景预设"};
            var rack=Card("音效中心",Actions(toggle,preset));
            Page.Margin=new Thickness(32,0,32,0);
            ((Border)rack.Parent).Margin=new Thickness(0,0,0,4);
            foreach(var card in new[]{output,rack}){
                ((Border)card.Parent).Padding=new Thickness(22,14,22,14);
                ((DockPanel)card.Children[0]).Margin=new Thickness(0,0,0,10);
            }
            var tabs=new StackPanel{Orientation=Orientation.Horizontal};
            var body=new StackPanel();
            var spectrum=new SoundSpectrum();
            var meter=new ProgressBar{Minimum=0,Maximum=72,Height=5,Foreground=Brush("#1B8A6B"),Background=Brush("#E1E9F1"),BorderThickness=new Thickness(0)};
            var signals=Text("",13,"#526B81");
            Button reset=null;
            reset=Link("恢复默认",()=>{
                if(soundTab==1)Edit(p=>Array.Clear(p.Eq,0,10));
                else {sound.Preset=0;Apply();}
                Draw();
            });
            var top=new DockPanel();
            DockPanel.SetDock(reset,Dock.Right);Add(top,reset,tabs);
            Add(rack,top,Gap(10),body,Gap(10),meter,Gap(5),signals);
            var names=new[]{"音效调节","10 段均衡器","实时频谱"};
            for(int i=0;i<names.Length;i++){
                int index=i;
                var tab=Btn(names[i],()=>{soundTab=index;Draw();});
                tab.Padding=new Thickness(14,7,14,7);tab.BorderThickness=new Thickness(0);
                tabs.Children.Add(tab);
            }
            bool syncing=false;
            void Apply(){
                syncing=true;
                preset.SelectedIndex=sound.Preset;
                toggle.IsChecked=sound.Enabled;
                toggle.Content=sound.Enabled?"音效开启":"原声直通";
                syncing=false;
                speaker?.SetEffects(sound);
                Changed();
            }
            void Edit(Action<SoundProfile> change){
                if(sound.Preset!=SoundSettings.Names.Length-1){
                    sound.Custom=sound.Current.Copy();
                    sound.Preset=SoundSettings.Names.Length-1;
                }
                change(sound.Custom);sound.Enabled=true;
                Apply();
            }
            toggle.Click+=(s,e)=>{sound.Enabled=toggle.IsChecked==true;Apply();};
            toggle.Content=sound.Enabled?"音效开启":"原声直通";
            preset.SelectionChanged+=(s,e)=>{
                if(syncing||preset.SelectedIndex<0)return;
                sound.Preset=preset.SelectedIndex;sound.Enabled=true;Apply();Draw();
            };
            FrameworkElement Dial(string name,string tip,int value,Action<SoundProfile,int> change,bool ceiling=false){
                var label=Text(name,14,"#25314C",true);
                var read=Text("",13,"#355EEA",true);
                var head=new DockPanel{ToolTip=tip};DockPanel.SetDock(read,Dock.Right);
                Add(head,read,label);
                string Format(int n)=>ceiling?n+" dBFS":n+"%";
                read.Text=Format(value);
                var slider=SoundSlider(name,ceiling?-12:0,ceiling?-1:100,value,v=>{
                    read.Text=Format(v);Edit(p=>change(p,v));
                });
                slider.ToolTip=tip;
                var field=new StackPanel();Add(field,head,Gap(3),slider);
                return field;
            }
            void Draw(){
                body.Children.Clear();
                for(int i=0;i<tabs.Children.Count;i++){
                    var tab=(Button)tabs.Children[i];
                    tab.Background=i==soundTab?Brush("#EAF0FF"):Brushes.Transparent;
                    tab.Foreground=Brush(i==soundTab?"#355EEA":"#606E88");
                }
                reset.Content=soundTab==1?"均衡器归零":"恢复默认";
                reset.Visibility=soundTab==2?Visibility.Collapsed:Visibility.Visible;
                var p=sound.Current;
                if(soundTab==0){
                    Add(body,Row(
                        Dial("人声清晰度","突出居中的对白与人声频段",p.Voice,(a,v)=>a.Voice=v),
                        Dial("虚拟低音","为低频生成手机更容易播放的谐波",p.Bass,(a,v)=>a.Bass=v)),
                        Gap(12),Row(
                        Dial("动态压缩","收窄大声和小声之间的差距",p.Compression,(a,v)=>a.Compression=v),
                        Dial("自动响度","缓慢调整不同节目之间的平均音量",p.Level,(a,v)=>a.Level=v)),
                        Gap(12),Row(
                        Dial("峰值限幅","音效开启时限制输出采样峰值",p.Ceiling,(a,v)=>a.Ceiling=v,true),
                        Text("调节后自动保存到「自定义」。关闭音效可对比原声。",13,"#606E88")));
                }else if(soundTab==1){
                    var keys=new System.Windows.Controls.Primitives.UniformGrid{Rows=1};
                    string[] labels={"31","63","125","250","500","1k","2k","4k","8k","16k"};
                    for(int j=0;j<10;j++){
                        int band=j;
                        var db=Text(p.Eq[j].ToString("+0;-0;0"),13,"#355EEA",true);
                        var hz=Text(labels[j],13,"#53627C");
                        hz.TextAlignment=db.TextAlignment=TextAlignment.Center;
                        var slider=SoundSlider(labels[j]+" Hz",-12,12,p.Eq[j],v=>{
                            db.Text=v.ToString("+0;-0;0");Edit(a=>a.Eq[band]=v);
                        },true);
                        slider.Height=92;
                        var col=new StackPanel();Add(col,db,Gap(5),slider,Gap(5),hz);keys.Children.Add(col);
                    }
                    Add(body,keys,Gap(6),Text("频率 [Hz]    ·    增益范围 −12 至 +12 dB",13,"#606E88"));
                }else{
                    Add(body,spectrum);
                    spectrum.Update(speaker?.Spectrum);
                }
            }
            Draw();
            updateSound=()=>{
                var live=speaker;
                bool free=live==null,connected=live?.BufferFrames>0&&!live.Stopping;
                refresh.IsEnabled=source.IsEnabled=latency.IsEnabled=free;
                start.IsEnabled=free&&Selected?.Ready==true&&source.SelectedItem!=null;
                start.Content=free?"启动手机音箱":live.Stopping?"正在停止":"音箱已启动";
                tone.IsEnabled=connected;
                up.IsEnabled=down.IsEnabled=SoundTarget!=null;
                level.Text=SoundTarget==null?"未连接":volumeDevice==SoundTarget?volumeDisplay??"读取中":"读取中";
                if(soundTab==2)spectrum.Update(live?.Spectrum);
                double Db(int n)=>20*Math.Log10(Math.Max(1,n)/32768.0);
                string FormatDb(int n)=>n==0?"−∞":Db(n).ToString("F1");
                meter.Value=Math.Max(0,Db(live?.Peak??0)+72);
                signals.Text=free?"播放时显示输入、输出和限幅量。":$"输入  {FormatDb(live.InputPeak)} dBFS     ·     输出  {FormatDb(live.Peak)} dBFS     ·     限幅  {live.LimitDb:F1} dB";
                bool silent=level.Text.StartsWith("0 /")||sendGain==0;
                status.Foreground=Brush(silent?"#B82E2E":"#526B81");
                status.Text=silent?"当前音量为零，请调整发送音量和手机媒体音量。":
                    source.SelectedItem==null?"请在 Windows 声音设置中启用一个播放设备。":
                    free?"选中正在使用的音源，调低手机音量再试听。投屏时请关闭「转发声音」。":
                    connected?$"已播放 {live.Played/48000.0:F1} 秒  ·  缓冲 {live.BufferFrames/48.0:F0} ms  ·  欠载 {live.Underruns} 次  ·  丢弃 {live.Dropped} 帧":live.Status;
            };
            SoundTick();
        }
    }
}
