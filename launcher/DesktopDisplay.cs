using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace MyPhone
{
    // Parsec VDD protocol documented at github.com/nomi-san/parsec-vdd (core/parsec-vdd.h).
    public sealed class DesktopDisplay : IDisposable
    {
        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)] static extern int CM_Get_Device_Interface_List_SizeW(out int size,ref Guid id,string device,int flags);
        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)] static extern int CM_Get_Device_Interface_ListW(ref Guid id,string device,char[] data,int count,int flags);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern SafeFileHandle CreateFile(string path,uint access,int share,IntPtr sa,int mode,int flags,IntPtr template);
        [DllImport("kernel32.dll",SetLastError=true)] static extern bool DeviceIoControl(SafeFileHandle handle,uint code,byte[] input,int len,out int output,int size,out int written,IntPtr async);
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct Adapter
        {
            public int length;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)]public string name;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)]public string description;
            public int state;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)]public string id;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)]public string key;
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool EnumDisplayDevices(string device,int index,ref Adapter result,int flags);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool EnumDisplaySettings(string device,int mode,byte[] settings);
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        static string PathToDriver()
        {
            var id=new Guid("00b41627-04c4-429e-a26e-0265cf50c8fa");
            if(CM_Get_Device_Interface_List_SizeW(out int count,ref id,null,0)!=0 || count<2)return null;
            var names=new char[count];
            if(CM_Get_Device_Interface_ListW(ref id,null,names,count,0)!=0)return null;
            return new string(names).Split('\0')[0];
        }
        public static bool Available=>!string.IsNullOrEmpty(PathToDriver());
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int ChangeDisplaySettingsEx(string device,byte[] mode,IntPtr window,uint flags,IntPtr param);
        static Dictionary<string,Rectangle> Outputs(bool all=false)
        {
            var screens=new Dictionary<string,Rectangle>();
            var info=new Adapter{length=Marshal.SizeOf(typeof(Adapter))};
            for(int i=0;EnumDisplayDevices(null,i,ref info,0);i++){
                if((info.state&1)==0 || (!all && !info.description.Contains("Parsec")))continue;
                // DEVMODEW dmSize, dmPosition, dmPelsWidth, dmPelsHeight.
                var mode=new byte[220];mode[68]=220;
                if(EnumDisplaySettings(info.name,-1,mode))
                    screens[info.name]=new Rectangle(BitConverter.ToInt32(mode,76),BitConverter.ToInt32(mode,80),BitConverter.ToInt32(mode,172),BitConverter.ToInt32(mode,176));
            }
            return screens;
        }
        static void Position(string name,Rectangle bounds,bool primary,bool resize)
        {
            var mode=new byte[220];mode[68]=220;
            if(!EnumDisplaySettings(name,-1,mode))throw new IOException("无法读取屏幕参数。");
            BitConverter.GetBytes(resize?0x180020:0x20).CopyTo(mode,72);
            BitConverter.GetBytes(bounds.X).CopyTo(mode,76);
            BitConverter.GetBytes(bounds.Y).CopyTo(mode,80);
            BitConverter.GetBytes(bounds.Width).CopyTo(mode,172);
            BitConverter.GetBytes(bounds.Height).CopyTo(mode,176);
            int code=ChangeDisplaySettingsEx(name,mode,IntPtr.Zero,primary?0x10000011u:0x10000001u,IntPtr.Zero);
            if(code!=0)throw new IOException("Windows 无法设置副屏位置，返回码 "+code);
        }

        SafeFileHandle driver;
        int index=-1;
        Thread heartbeat;
        volatile bool stop;
        volatile string driverError;
        string screen;
        public Rectangle Bounds {get; private set;}
        int Call(uint command)
        {
            byte[] data=new byte[32];
            if(command==0x22a008)data[1]=(byte)index;
            if(!DeviceIoControl(driver,command,data,data.Length,out int output,4,out _,IntPtr.Zero))throw new Win32Exception();
            return output;
        }
        public void Open(int width=1600)
        {
            var path=PathToDriver();
            if(string.IsNullOrEmpty(path))throw new InvalidOperationException("未找到 Parsec Virtual Display Adapter，请检查设备管理器。");
            var before=Outputs(true);
            driver=CreateFile(path,0xc0000000,3,IntPtr.Zero,3,0,IntPtr.Zero);
            if(driver.IsInvalid)throw new Win32Exception();
            index=Call(0x22e004);
            if(index<0 || index>=16){ index=-1;throw new InvalidOperationException("Parsec 未分配副屏。"); }
            heartbeat=new Thread(()=>{
                try {while(!stop){Call(0x22a00c);Thread.Sleep(50);}}
                catch(Win32Exception e){driverError=e.Message;}
            }){IsBackground=true};
            heartbeat.Start();
            for(int i=0;i<60;i++){
                Thread.Sleep(150);
                var after=Outputs();
                screen=after.Keys.FirstOrDefault(k=>!before.ContainsKey(k));
                if(screen==null)continue;
                var original=before.Single(p=>p.Value.Location==Point.Empty);
                var now=Outputs(true);
                if(before.Keys.Any(k=>!now.ContainsKey(k)))throw new IOException("原有显示器状态发生变化，已取消。");
                if(now[original.Key].Location!=Point.Empty){
                    Position(original.Key,original.Value,true,false);
                    foreach(var entry in before.Where(p=>p.Key!=original.Key))Position(entry.Key,entry.Value,false,false);
                }
                var target=new Rectangle(before.Values.Max(r=>r.Right),0,width,width*9/16);
                Position(screen,target,false,true);
                if(ChangeDisplaySettingsEx(null,null,IntPtr.Zero,0,IntPtr.Zero)!=0)throw new IOException("副屏布局设置失败。");
                Thread.Sleep(450);
                Bounds=Outputs()[screen];
                if(Bounds.Location==Point.Empty || Outputs(true)[original.Key].Location!=Point.Empty)
                    throw new IOException("Windows 未保留原主屏，已取消。");
                return;
            }
            throw new InvalidOperationException("未发现新增的 Parsec 扩展桌面。请在 Windows 显示设置中检查扩展模式。");
        }
        static readonly ImageCodecInfo jpeg=ImageCodecInfo.GetImageEncoders().Single(c=>c.MimeType=="image/jpeg");
        public void Stream(Func<bool> active,Action<byte[]> send,int width,int fps)
        {
            var previous=SetThreadDpiAwarenessContext(new IntPtr(-4));
            try {
                var b=Bounds;
                double scale=Math.Min(1.0,(double)width/b.Width);
                using(var full=new Bitmap(b.Width,b.Height,PixelFormat.Format24bppRgb))
                using(var g=Graphics.FromImage(full))
                using(var scaled=new Bitmap((int)(b.Width*scale),(int)(b.Height*scale),PixelFormat.Format24bppRgb))
                using(var resize=Graphics.FromImage(scaled))
                using(var options=new EncoderParameters(1))
                using(var memory=new MemoryStream()){
                    options.Param[0]=new EncoderParameter(Encoder.Quality,75L);
                    var clock=System.Diagnostics.Stopwatch.StartNew();
                    while(active()){
                        long start=clock.ElapsedMilliseconds;
                        if(driverError!=null)throw new IOException(driverError);
                        if(!Outputs().TryGetValue(screen,out var bounds) || bounds!=b)
                            throw new IOException("副屏位置或分辨率已改变，请重新启动副屏。");
                        g.CopyFromScreen(b.Location,Point.Empty,b.Size);
                        DrawCursor(g,b);
                        if(scale!=1)resize.DrawImage(full,0,0,scaled.Width,scaled.Height);
                        memory.SetLength(0);
                        (scale==1?full:scaled).Save(memory,jpeg,options);
                        send(memory.ToArray());
                        int idle=1000/fps-(int)(clock.ElapsedMilliseconds-start);
                        if(idle>0)Thread.Sleep(idle);
                    }
                }
            } finally {if(previous!=IntPtr.Zero)SetThreadDpiAwarenessContext(previous);}
        }
        [StructLayout(LayoutKind.Sequential)]struct CursorState {public int size,flags; public IntPtr handle;public Point point;}
        [DllImport("user32.dll")]static extern bool GetCursorInfo(ref CursorState info);
        [DllImport("user32.dll")]static extern bool DrawIconEx(IntPtr dc,int x,int y,IntPtr cursor,int w,int h,int step,IntPtr brush,int flags);
        static void DrawCursor(Graphics g,Rectangle b){
            var c=new CursorState {size=Marshal.SizeOf(typeof(CursorState))};
            if(!GetCursorInfo(ref c)||c.flags!=1||!b.Contains(c.point))return;
            var dc=g.GetHdc();
            try{DrawIconEx(dc,c.point.X-b.X,c.point.Y-b.Y,c.handle,0,0,0,IntPtr.Zero,3);}
            finally{g.ReleaseHdc(dc);}
        }

        [StructLayout(LayoutKind.Sequential)]struct Finger
        {
            public int type,id,frame,flags;
            public IntPtr device,window;
            public Point pixel,himetric,raw,rawMetric;
            public int time,history,input,keys;
            public long performance;
            public int change,touchFlags,mask;
            public int left,top,right,bottom,rawLeft,rawTop,rawRight,rawBottom,orientation,pressure;
        }
        [DllImport("user32.dll",SetLastError=true)] static extern bool InitializeTouchInjection(int max,int feedback);
        [DllImport("user32.dll",SetLastError=true)] static extern bool InjectTouchInput(int count,[In]Finger[] touches);
        readonly Dictionary<int,Point> fingers=new Dictionary<int,Point>();
        static bool initialized;
        public void Touch(int id,int action,int u,int v)
        {
            if(id<0 || id>31 || action<0 || action>2 || u<0 || u>10000 || v<0 || v>10000)return;
            if(!initialized && !(initialized=InitializeTouchInjection(10,3)))throw new Win32Exception();
            if(action!=0 && !fingers.ContainsKey(id))return;
            if(action==0 && fingers.Count>=10)return;
            var b=Bounds;
            if(!Outputs().TryGetValue(screen,out var actual)||actual!=b)return;
            if(action!=2)fingers[id]=new Point(b.X+(b.Width-1)*u/10000,b.Y+(b.Height-1)*v/10000);
            var contacts=fingers.Select(f=>new Finger { type=2,id=f.Key+1,pixel=f.Value,
                flags=f.Key==id && action==2 ? 0x40000 : (f.Key==id && action==0?0x10000:0x20000)|6 }).ToArray();
            if(!InjectTouchInput(contacts.Length,contacts)){
                int error=Marshal.GetLastWin32Error();
                if(error==21){Thread.Sleep(2);if(!InjectTouchInput(contacts.Length,contacts))throw new Win32Exception();}
                else throw new Win32Exception(error);
            }
            if(action==2)fingers.Remove(id);
        }
        public void Dispose()
        {
            foreach(int id in fingers.Keys.ToArray())try{Touch(id,2,0,0);}catch(Win32Exception){}
            stop=true;
            heartbeat?.Join();
            try {if(index>=0){Call(0x22a008);index=-1;}}
            finally {driver?.Dispose();}
        }
    }
}
