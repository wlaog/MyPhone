using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace MyPhone
{
    public sealed class DeskLink
    {
        public readonly string Serial, Mode;
        public volatile bool Connected,Stopping;
        public volatile string Status="正在准备 USB 通道";
        public int Frames, TouchEvents;
        public string Error;
        public Action<int> Action;
        public Action<string> Sample;
        public Func<object> State;
        readonly int width,fps;
        readonly string key=Guid.NewGuid().ToString("N");
        readonly AutoResetEvent ack=new AutoResetEvent(false);
        readonly TcpListener listener=new TcpListener(IPAddress.Loopback,0);
        readonly JavaScriptSerializer json=new JavaScriptSerializer();
        NetworkStream stream;
        TcpClient client;
        DesktopDisplay desktop;
        public DeskLink(string serial,string mode,int width=1280,int fps=20)
        { Serial=serial;Mode=mode;this.width=width;this.fps=fps; }

        public static async Task Install(string serial)
        {
            var log=new StringBuilder();
            using(var p=Engine.Start("adb.exe",new[]{"-s",serial,"install","-r",Path.Combine(Engine.Root,"MyPhone-Desk.apk")},line=>{lock(log)log.AppendLine(line);}))
            {
                await Task.Run(()=>p.WaitForExit());
                if(p.ExitCode!=0 || !log.ToString().Contains("Success"))throw new IOException("手机端安装失败。"+log);
            }
        }
        public void Stop()
        {
            Stopping=true;
            ack.Set();
            listener.Stop();
        }

        public async Task Run()
        {
            string phonePort=null;
            try{
                var path=await Engine.Query("adb.exe","-s",Serial,"shell","pm","list","packages","io.myphone.desk");
                if(!path.Split('\n').Any(s=>s.Trim()=="package:io.myphone.desk"))throw new IOException("请先点击「安装 / 更新手机端」，在手机上确认安装 MyPhone 桌面。");
                if(Stopping)return;
                listener.Start();
                int port=((IPEndPoint)listener.LocalEndpoint).Port;
                var result=await Engine.Query("adb.exe","-s",Serial,"reverse","tcp:0","tcp:"+port);
                if(!int.TryParse(result,out int mapped) || mapped<1 || mapped>65535)throw new IOException("ADB 反向端口分配失败。"+result);
                phonePort="tcp:"+mapped;
                if(Stopping)return;
                Status="等待手机端响应，请解锁手机";
                var response=await Engine.Query("adb.exe","-s",Serial,"shell","am","start","-n","io.myphone.desk/.Desk","--ei","port",mapped.ToString(),"--es","key",key);
                if(response.Contains("Error:"))throw new IOException(response);
                await Task.Run(()=>Serve());
            }
            catch(Exception e){if(!Stopping)Error=e.Message;}
            finally{
                Connected=false;Stopping=true;
                listener.Stop();
                client?.Close();
                if(phonePort!=null)try{await Engine.Query("adb.exe","-s",Serial,"reverse","--remove",phonePort);}
                catch(Exception e){if(Error==null && !e.Message.Contains("not found"))Error=e.Message;}
                Status="已断开";
            }
        }
        void Serve()
        {
            var wait=Stopwatch.StartNew();
            StreamReader reader=null;
            while(!Stopping){
                if(wait.ElapsedMilliseconds>15000)throw new TimeoutException("手机端连接超时，请解锁并重新连接。");
                if(!listener.Pending()){Thread.Sleep(40);continue;}
                client=listener.AcceptTcpClient();
                client.NoDelay=true;client.SendTimeout=4500;client.ReceiveTimeout=2500;
                stream=client.GetStream();
                reader=new StreamReader(stream,Encoding.UTF8,false,4096,true);
                if(reader.ReadLine()=="MY2 "+key)break;
                client.Close();
            }
            if(Stopping)return;
            listener.Stop();
            client.ReceiveTimeout=0;
            Connected=true;
            var receive=Task.Run(()=>Receive(reader));
            try{
                if(Mode=="display"){
                    Status="正在创建独立桌面";
                    SendState(new {mode="display"});
                    desktop=new DesktopDisplay();
                    desktop.Open(width);
                    Status=$"扩展桌面  {desktop.Bounds.Width} × {desktop.Bounds.Height}";
                    desktop.Stream(()=>!Stopping&&!receive.IsCompleted,bytes=>{
                        Send(bytes);
                        if(!ack.WaitOne(5000))throw new TimeoutException("副屏画面传输超时。");
                        if(!Stopping&&!receive.IsCompleted)Frames++;
                    },width,fps);
                }else{
                    Status=Mode=="imu"?"传感器已连接":"手机面板已连接";
                    while(!Stopping && !receive.IsCompleted){
                        SendState(State());
                        for(int i=0;i<10&&!Stopping&&!receive.IsCompleted;i++)Thread.Sleep(Mode=="imu"?20:100);
                    }
                }
                if(receive.IsFaulted)throw receive.Exception.GetBaseException();
                if(Stopping&&!receive.IsCompleted)SendState(new {mode="exit"});
            }
            finally{
                Connected=false;
                client.Close();
                try{receive.Wait(1500);}catch(AggregateException){}
                desktop?.Dispose();
            }
        }
        void Receive(StreamReader reader)
        {
            try{
                while(!Stopping){
                    string line=reader.ReadLine();
                    if(line==null)return;
                    if(line=="F"){ack.Set();continue;}
                    if(line.StartsWith("I ")&&Mode=="imu"){Sample(line);continue;}
                    if(line.StartsWith("M "))throw new IOException("手机缺少传感器，Android 类型 "+line.Substring(2));
                    if(line.Length==3 && line.StartsWith("A ") && line[2]>='0' && line[2]<='3' && Mode!="display")
                        Action?.Invoke(line[2]-'0');
                    if(line.StartsWith("T ")&&Mode=="display"&&desktop!=null){
                        var a=line.Split(' ');
                        if(a.Length==5 && Frames>0){desktop.Touch(int.Parse(a[1]),int.Parse(a[2]),int.Parse(a[3]),int.Parse(a[4]));TouchEvents++;}
                    }
                }
            }finally{ack.Set();}
        }
        void SendState(object state)=>Send(Encoding.UTF8.GetBytes(json.Serialize(state)));
        void Send(byte[] payload)
        {
            byte[] len=BitConverter.GetBytes(IPAddress.HostToNetworkOrder(payload.Length));
            stream.Write(len,0,4);
            stream.Write(payload,0,payload.Length);
        }
    }
}
