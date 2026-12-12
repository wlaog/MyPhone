using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.IO;
using System.Web.Script.Serialization;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Text;

namespace MyPhone
{
    public sealed class CardState
    {
        public string mode,clock,task,detail,agent,extra;
        public string[] names,values,buttons;
        public double[] bars;
        public double progress=-1;
        public int hz;
        public bool buzz;
        [ScriptIgnore]public double[] Loss=Array.Empty<double>();
    }

    public sealed class Dashboard
    {
        [DllImport("kernel32.dll")]static extern bool GetSystemTimes(out long idle,out long kernel,out long user);
        [DllImport("kernel32.dll")]static extern bool GlobalMemoryStatusEx([In,Out]long[] data);
        [DllImport("user32.dll")]static extern void keybd_event(byte key,byte scan,int flags,UIntPtr extra);
        public static void Media(byte key){keybd_event(key,0,0,UIntPtr.Zero);keybd_event(key,0,2,UIntPtr.Zero);}
        public static readonly string Tasks=Environment.GetEnvironmentVariable("MYPHONE_TASKS")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MyPhone","tasks");
        static readonly string Codex=Path.Combine(Environment.GetEnvironmentVariable("CODEX_HOME")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex"),"sessions");
        long lastIdle,lastTotal;
        readonly JavaScriptSerializer json=new JavaScriptSerializer();
        string previous="";
        string selectedTask;
        public volatile bool Next, MonitorCodex, CanLaunch;
        public volatile CardState Latest;
        public string Resources="";
        public string Jobs="";
        public string AgentSummary="";
        public int Count;
        public Dashboard(){Directory.CreateDirectory(Tasks);GetSystemTimes(out lastIdle,out long k,out long u);lastTotal=k+u;}
        static string Val(Dictionary<string,object> d,string key,string fallback="")=>d.TryGetValue(key,out object value)?Convert.ToString(value,CultureInfo.InvariantCulture):fallback;
        static string Short(string s)=>s.Length<90?s:s.Substring(0,88)+"…";
        void Research(CardState state)
        {
            var files=new DirectoryInfo(Tasks).GetFiles("*.json").Where(f=>f.Length<65536).OrderByDescending(f=>f.LastWriteTimeUtc).Take(30).ToList();
            int pos=files.FindIndex(f=>f.Name==selectedTask);
            if(Next && files.Count>0){pos=(pos+1)%files.Count;Next=false;}
            if(pos<0)pos=0;
            state.task="等待科研任务";state.detail="在实验中调用 hub.update() 上报进度";
            var rows=new List<string>();
            for(int i=0;i<files.Count;i++){
                var f=files[i];
                try{
                    var d=json.Deserialize<Dictionary<string,object>>(File.ReadAllText(f.FullName));
                    if(d==null)continue;
                    string name=Short(Val(d,"experiment",f.Name));
                    string status=Short(Val(d,"status","运行中"));
                    double p=double.TryParse(Val(d,"progress"),NumberStyles.Float,CultureInfo.InvariantCulture,out var v)&&v>=0&&v<=1?v:-1;
                    string title=name+"   ·   "+status+(p>=0?"   "+p.ToString("P0"):"");
                    var details=new List<string>();
                    foreach(string k in new[]{"iteration","epoch","loss","eta","message"})
                        if(d.ContainsKey(k))details.Add(k+" "+Short(Val(d,k)));
                    details.Add(f.LastWriteTime.ToString("MM-dd HH:mm:ss"));
                    string desc=string.Join("    ·    ",details);
                    rows.Add((i==pos?"•  ":"   ")+title+"\r\n    "+desc);
                    if(i==pos){
                        selectedTask=f.Name;state.task=title;state.detail=desc;state.progress=p;
                        if(d.TryGetValue("loss_history",out var history)&&history is System.Collections.IEnumerable points)
                            state.Loss=points.Cast<object>().Take(120).Select(x=>Convert.ToDouble(x,CultureInfo.InvariantCulture)).Where(x=>!double.IsNaN(x)&&!double.IsInfinity(x)).ToArray();
                        string now=f.Name+"|"+status;
                        state.buzz=previous!=""&&now!=previous&&(status=="完成"||status=="失败"||status=="error");
                        previous=now;
                    }
                } catch(Exception ex) when(ex is IOException || ex is ArgumentException || ex is InvalidOperationException || ex is FormatException || ex is OverflowException || ex is InvalidCastException) {rows.Add("无法读取 "+f.Name);}
            }
            Count=files.Count;
            Jobs=string.Join("\r\n\r\n",rows);
        }
        // Only lifecycle, model and token counters from the tail are used. Never forward chat content.
        void Agent(CardState state)
        {
            state.agent=MonitorCodex?"没有近期会话":"本地 Codex 状态未开启";
            state.extra=MonitorCodex?"等待会话日志":"可在电脑端开启 · 不发送对话内容";
            AgentSummary="";
            if(!MonitorCodex||!Directory.Exists(Codex))return;
            var days=new DirectoryInfo(Codex).GetDirectories("20??").OrderByDescending(f=>f.Name).Take(2)
                .SelectMany(y=>y.GetDirectories("??").OrderByDescending(f=>f.Name).Take(2))
                .SelectMany(m=>m.GetDirectories("??").OrderByDescending(f=>f.Name).Take(3));
            var newest=days.SelectMany(d=>d.GetFiles("rollout-*.jsonl")).OrderByDescending(f=>f.LastWriteTimeUtc).Take(3);
            var rows=new List<string>();
            foreach(var f in newest){
                string status="最近有活动",model="",usage="";
                using(var file=new FileStream(f.FullName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                    file.Position=Math.Max(0,file.Length-196608);
                    using(var reader=new StreamReader(file,Encoding.UTF8)){
                        if(file.Position>0)reader.ReadLine();
                        string line;
                        while((line=reader.ReadLine())!=null){
                            if(line.Length>24000 || (!line.Contains("\"event_msg\"")&&!line.Contains("\"turn_context\"")))continue;
                            Dictionary<string,object> entry;
                            try{entry=json.Deserialize<Dictionary<string,object>>(line);}catch(ArgumentException){continue;}
                            if(entry==null||!entry.TryGetValue("payload",out var obj)||!(obj is Dictionary<string,object> payload))continue;
                            if(Val(entry,"type")=="turn_context")model=Short(Val(payload,"model"));
                            if(Val(entry,"type")!="event_msg")continue;
                            switch(Val(payload,"type")){
                                case "task_started": status="处理中";break;
                                case "task_complete": status="已完成";break;
                                case "turn_aborted": status="已中止";break;
                                case "token_count":
                                    if(payload.TryGetValue("info",out object info)&&info is Dictionary<string,object> w &&
                                        w.TryGetValue("total_token_usage",out var t)&&t is Dictionary<string,object> totals)
                                        usage=Val(totals,"total_tokens")+" tokens";
                                    break;
                            }
                        }
                    }
                }
                if((DateTime.UtcNow-f.LastWriteTimeUtc).TotalMinutes>10 && (status=="处理中"||status=="最近有活动"))status="暂无新事件";
                string label="Codex  ·  "+Path.GetFileNameWithoutExtension(f.Name).Substring(Math.Max(0,f.Name.Length-12))+"  ·  "+status;
                string details=string.Join("    ",new[]{model,usage,f.LastWriteTime.ToString("MM-dd HH:mm:ss")}.Where(v=>v.Length>0));
                if(rows.Count==0){state.agent=label;state.extra=details;}
                rows.Add(label+"    "+details);
            }
            AgentSummary=string.Join("\r\n",rows);
        }
        public CardState Read()
        {
            GetSystemTimes(out long idle,out long k,out long u);
            double cpu=Math.Max(0,Math.Min(100,100-100.0*(idle-lastIdle)/Math.Max(1,k+u-lastTotal)));
            lastIdle=idle;lastTotal=k+u;
            long[] mem=new long[8];mem[0]=64;GlobalMemoryStatusEx(mem);
            double ram=(double)(mem[1]-mem[2])*100/Math.Max(1,mem[1]);
            var state=new CardState{mode="panel",clock="USB   ·   "+DateTime.Now.ToString("HH:mm:ss"),
                names=new[]{"CPU","GPU","内存","显存"},values=new[]{cpu.ToString("F0")+"%","—",ram.ToString("F0")+"%","—"},
                bars=new[]{cpu,0,ram,0},buttons=new[]{"切换任务",CanLaunch?"启动实验":"上一曲","播放 / 暂停","下一曲"}};
            Resources=$"内存 {(mem[1]-mem[2])/1073741824.0:F1} / {mem[1]/1073741824.0:F1} GB";
            string smi=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),"nvidia-smi.exe");
            if(File.Exists(smi)){
                using(var p=Process.Start(new ProcessStartInfo(smi,"--query-gpu=utilization.gpu,memory.used,memory.total,temperature.gpu,power.draw --format=csv,noheader,nounits -i 0"){UseShellExecute=false,RedirectStandardOutput=true,CreateNoWindow=true})){
                    if(!p.WaitForExit(1800))p.Kill();
                    else if(p.ExitCode==0){
                        var a=p.StandardOutput.ReadToEnd().Trim().Split(',').Select(s=>s.Trim()).ToArray();
                        if(a.Length==5 && int.TryParse(a[0],out var gpu) && int.TryParse(a[1],out var used) && int.TryParse(a[2],out var capacity)){
                            state.bars[1]=gpu;state.bars[3]=100.0*used/Math.Max(1,capacity);
                            state.values[1]=gpu+"%";state.values[3]=$"{used/1024.0:F1} GB";
                            state.names[1]="GPU   ·   "+a[3]+" °C";state.names[3]=$"显存   /   {capacity/1024.0:F0} GB";
                            Resources+=$"     ·     GPU {a[3]} °C    {a[4]} W     ·     显存 {used} / {capacity} MiB";
                        }
                    }
                }
            }
            Research(state);Agent(state);Latest=state;
            return state;
        }
    }
}
