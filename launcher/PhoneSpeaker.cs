using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;

namespace MyPhone
{
    public sealed class PhoneSpeaker
    {
        public readonly string Serial;
        public readonly AudioOutput Output;
        readonly int buffer;
        readonly string remote="/data/local/tmp/myphone-speaker-"+Guid.NewGuid().ToString("N")+".jar";
        public volatile int Gain=75,Peak,Underruns,BufferFrames;
        public volatile int InputPeak;
        public volatile float LimitDb;
        public readonly SpectrumBuffer Spectrum=new SpectrumBuffer();
        readonly SoundDsp dsp=new SoundDsp();
        volatile SoundProfile pending;
        public void SetEffects(SoundSettings value)
        {
            var next=value.Current.Copy();
            next.Bypass=!value.Enabled;
            pending=next;
        }
        public volatile string Status="正在连接手机";
        public volatile bool Stopping;
        public long Sent,Played,Dropped;
        long acknowledged;
        int tone;
        [DllImport("winmm.dll")]static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")]static extern uint timeEndPeriod(uint ms);
        public PhoneSpeaker(string serial,AudioOutput output,int bufferMs){
            Serial=serial;Output=output;buffer=bufferMs;
        }
        public void Stop(){Stopping=true;}
        public void TestTone(){Interlocked.Exchange(ref tone,1);}
        public async Task Run()
        {
            try{
                var jar=Path.Combine(Engine.Root,"MyPhone-Speaker.jar");
                if(!File.Exists(jar))throw new FileNotFoundException("找不到 MyPhone-Speaker.jar，请将它放回启动器目录。");
                await Engine.Query("adb.exe","-s",Serial,"push",jar,remote);
                if(!Stopping)await Task.Run(StreamAudio);
            }finally{
                try{await Engine.Query("adb.exe","-s",Serial,"shell","rm","-f",remote);}
                catch(Exception e)when(Stopping || e.Message.Contains("not found") || e.Message.Contains("offline")){}
            }
        }
        void StreamAudio(){
            string cmd="chmod 444 "+remote+" && CLASSPATH="+remote+" exec app_process / io.myphone.sound.Speaker "+Loopback.Rate+" "+buffer;
            var psi=new ProcessStartInfo(Path.Combine(Engine.Root,"adb.exe"),Engine.Join(new[]{"-s",Serial,"shell","-T","-e","none",cmd})){
                WorkingDirectory=Engine.Root,UseShellExecute=false,CreateNoWindow=true,
                RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
                StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8
            };
            var errors=new StringBuilder();
            var clock=Stopwatch.StartNew();
            long lastResponse=0;
            using(var input=new Loopback(Output.Id))
            using(var adb=new Process{StartInfo=psi}){
                adb.OutputDataReceived+=(s,e)=>{
                    if(e.Data==null)return;
                    var fields=e.Data.Split(' ');
                    if(fields.Length==2 && fields[0]=="READY" && int.TryParse(fields[1],out int actual)){
                        BufferFrames=actual;
                    }else if(fields.Length==4 && fields[0]=="ACK" && long.TryParse(fields[1],out var total) && long.TryParse(fields[2],out var head)){
                        Interlocked.Exchange(ref acknowledged,total);
                        Interlocked.Exchange(ref Played,head);
                        if(int.TryParse(fields[3],out var n))Underruns=n;
                    }else return;
                    Interlocked.Exchange(ref lastResponse,clock.ElapsedMilliseconds);
                };
                adb.ErrorDataReceived+=(s,e)=>{if(e.Data!=null && errors.Length<1200)errors.AppendLine(e.Data);};
                adb.Start();adb.BeginErrorReadLine();adb.BeginOutputReadLine();
                bool fastClock=timeBeginPeriod(1)==0;
                try{
                    var pipe=new StreamWriter(adb.StandardInput.BaseStream,Encoding.ASCII,4096){NewLine="\n"};
                    pipe.WriteLine("MPS2");
                    pipe.Flush();
                    while(BufferFrames==0&&!Stopping&&!adb.HasExited&&clock.ElapsedMilliseconds<8000)Thread.Sleep(15);
                    if(Stopping)return;
                    if(BufferFrames==0 && !adb.HasExited)throw new TimeoutException("手机播放器启动超时，请重新连接 USB。");
                    var pcm=new byte[65536];
                    var encoded=new char[(pcm.Length+2)/3*4];
                    int chime=0;
                    long due=clock.ElapsedMilliseconds;
                    bool idle=true;
                    SoundProfile applied=null;
                    Status="已连接";
                    while(!Stopping&&!adb.HasExited){
                        long now=clock.ElapsedMilliseconds;
                        if(now-Interlocked.Read(ref lastResponse)>4000)throw new TimeoutException("手机停止响应，请检查 USB 连接。");
                        if(Interlocked.Exchange(ref tone,0)!=0)chime=Loopback.Rate/2;
                        int bytes=input.Read(pcm);
                        if(bytes==0){
                            if(now<due){Thread.Sleep(2);continue;}
                            bytes=idle?1920:3840;
                            idle=true;
                            Array.Clear(pcm,0,bytes);
                            due=Math.Max(now-20,due)+10;
                        }else{idle=false;due=now+21;}
                        // Bound outstanding audio even when USB or the phone stalls.
                        if(Sent-Interlocked.Read(ref acknowledged)>BufferFrames+Loopback.Rate/20){
                            Dropped+=bytes/4;continue;
                        }
                        var next=pending;
                        if(next!=applied){
                            dsp.Configure(next,!next.Bypass,applied==null);
                            applied=next;
                        }
                        int peak=dsp.Process(pcm,bytes,Gain,ref chime);
                        InputPeak=Math.Max(dsp.InputPeak,InputPeak*9/10);
                        LimitDb=Math.Max(dsp.ReductionDb,LimitDb*.96f);
                        Spectrum.Push(pcm,bytes);
                        Peak=Math.Max(peak,Peak*9/10);
                        WritePacket(pipe,pcm,bytes,encoded);
                        Sent+=bytes/4;
                    }
                    if(!Stopping){
                        adb.WaitForExit();
                        throw new IOException("手机播放器退出。"+errors);
                    }
                    if(!adb.HasExited){pipe.WriteLine();pipe.Flush();}
                }finally{
                    if(fastClock)timeEndPeriod(1);
                    if(!adb.HasExited && !adb.WaitForExit(650))adb.Kill();
                    adb.WaitForExit();
                }
            }
        }
        // Windows adb shell treats 0x1A on stdin as EOF and translates CRLF.
        static void WritePacket(TextWriter pipe,byte[] pcm,int length,char[] encoded)
        {
            int count=Convert.ToBase64CharArray(pcm,0,length,encoded,0);
            pipe.WriteLine(encoded,0,count);
            pipe.Flush();
        }
        public static int Scale(byte[] data,int length,int gain,ref int toneFrames)
            => new SoundDsp().Process(data,length,gain,ref toneFrames);
    }
}
