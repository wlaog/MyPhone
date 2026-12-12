using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace MyPhone
{
    public sealed class ImuSample
    {
        public const string Header="acc_ns,ax_m_s2,ay_m_s2,az_m_s2,gyro_ns,gx_rad_s,gy_rad_s,gz_rad_s,rotation_ns,qx,qy,qz,qw";
        public long Time;
        public double[] A,G;
        public Quaternion Q;
        public string Csv;
        public static ImuSample Parse(string data)
        {
            var a=data.Split(',');
            if(a.Length!=13)throw new FormatException("IMU 数据需要 13 列。");
            double Read(int i){
                double x=double.Parse(a[i],CultureInfo.InvariantCulture);
                if(double.IsInfinity(x)||double.IsNaN(x))throw new FormatException("IMU 数值无效。");
                return x;
            }
            var q=new Quaternion(Read(9),Read(10),Read(11),Read(12));
            q.Normalize();
            return new ImuSample{Csv=data,Time=long.Parse(a[0]),A=new[]{Read(1),Read(2),Read(3)},G=new[]{Read(5),Read(6),Read(7)},Q=q};
        }
    }
    public sealed class Inertial
    {
        readonly Queue<ImuSample> window=new Queue<ImuSample>();
        readonly object gate=new object();
        public static readonly string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"MyPhone","IMU");
        public long Count,Gaps;
        public int Hz=100;
        public long Last;
        public string LastPath;
        public bool Recording=>writer!=null;
        StreamWriter writer;
        public Quaternion Reference=Quaternion.Identity;
        public ImuSample[] Samples(){lock(gate)return window.ToArray();}
        public void Clear(){
            lock(gate){window.Clear();Count=Gaps=Last=0;Reference=Quaternion.Identity;}
        }
        public void Accept(string line)=>Push(ImuSample.Parse(line.Substring(2).Replace(' ',',')));
        public void Push(ImuSample sample)
        {
            lock(gate){
                if(Last!=0 && sample.Time<=Last)return;
                if(Last!=0 && sample.Time-Last>2.5e9/Hz)Gaps++;
                Last=sample.Time;
                window.Enqueue(sample);Count++;
                while(window.Count>1200)window.Dequeue();
                writer?.WriteLine(sample.Csv);
            }
        }
        public void Record()
        {
            lock(gate){
                Directory.CreateDirectory(Folder);
                LastPath=Path.Combine(Folder,"imu-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+".csv");
                writer=new StreamWriter(new FileStream(LastPath,FileMode.CreateNew,FileAccess.Write,FileShare.Read)){AutoFlush=true};
                writer.WriteLine(ImuSample.Header);
            }
        }
        public void Finish(){lock(gate){writer?.Dispose();writer=null;}}
        public static double Rate(ImuSample[] a){
            int start=Math.Max(0,a.Length-201);
            return a.Length<2?0:1e9*(a.Length-start-1)/(a[a.Length-1].Time-a[start].Time);
        }
        public static Vector3D Angles(Quaternion q){
            const double d=180/Math.PI;
            double x=q.X,y=q.Y,z=q.Z,w=q.W;
            return new Vector3D(d*Math.Atan2(2*(w*x+y*z),1-2*(x*x+y*y)),d*Math.Asin(Math.Max(-1,Math.Min(1,2*(w*y-z*x)))),d*Math.Atan2(2*(w*z+x*y),1-2*(y*y+z*z)));
        }
        public CardState Status(){
            var data=Samples();
            var sample=data.LastOrDefault();
            var r=sample==null?new Vector3D():Angles(Reference*sample.Q);
            string Axes(double[] a)=>a==null?"等待数据":$"X    {a[0]:F3}          Y    {a[1]:F3}          Z    {a[2]:F3}";
            return new CardState {mode="imu",hz=Hz,clock=Recording?"●  正在记录":"USB   ·   "+DateTime.Now.ToString("HH:mm:ss"),
                names=new[]{"实际采样率","横滚角","俯仰角","偏航角"},
                values=new[]{$"{Rate(data):F1} Hz",$"{r.X:F1}°",$"{r.Y:F1}°",$"{r.Z:F1}°"},
                bars=new[]{100*Rate(data)/Hz,Math.Abs(r.X)/1.8,Math.Abs(r.Y)/.9,Math.Abs(r.Z)/1.8},
                task=Axes(sample?.A),detail="加速度 [m/s²]     ·     含重力",agent=Axes(sample?.G),extra=$"角速度 [rad/s]     ·     {Count} 帧",
                buttons=new[]{Recording?"停止记录":"开始记录","姿态归零","恢复参考系","断开连接"}};
        }
        public static ImuSample[] Load(string path){
            using(var reader=new StreamReader(path)){
                if(reader.ReadLine()!=ImuSample.Header)throw new FormatException("请选择 MyPhone 采集的 IMU CSV。");
                var result=new List<ImuSample>();string line;
                while((line=reader.ReadLine())!=null){
                    var s=ImuSample.Parse(line);
                    if(result.Count>0&&s.Time<=result[result.Count-1].Time)throw new FormatException("时间戳必须递增。");
                    result.Add(s);
                }
                if(result.Count<2)throw new FormatException("文件中采样点不足。");
                return result.ToArray();
            }
        }
        public static void ExportMat(string csv,string path){
            var a=Load(csv);
            using(var w=new BinaryWriter(File.Create(path))){
                // MATLAB level 4, column-major real doubles. Nanosecond counters become relative seconds.
                string[] names={"t_acc","ax","ay","az","t_gyro","gx","gy","gz","t_rotation","qx","qy","qz","qw"};
                var columns=a.Select(row=>row.Csv.Split(',')).ToArray();
                for(int i=0;i<names.Length;i++){
                    w.Write(0);w.Write(a.Length);w.Write(1);w.Write(0);w.Write(names[i].Length+1);
                    w.Write(System.Text.Encoding.ASCII.GetBytes(names[i]+"\0"));
                    foreach(var row in columns){
                        if(i==0||i==4||i==8){
                            long t=long.Parse(row[i]);w.Write(t==0?double.NaN:(t-a[0].Time)/1e9);
                        }else w.Write(double.Parse(row[i],CultureInfo.InvariantCulture));
                    }
                }
            }
        }
        public static double[] Spectrum(double[] data)
        {
            int n=data.Length;
            if(n<4 || (n&(n-1))!=0)throw new ArgumentException("FFT 长度须为 2 的幂。");
            var re=new double[n];var im=new double[n];
            double mean=data.Average();
            for(int i=0,j=0;i<n;i++){
                re[j]=(data[i]-mean)*(.5-.5*Math.Cos(2*Math.PI*i/(n-1)));
                int mask=n/2;
                while(mask>0 && (j&mask)!=0){j^=mask;mask>>=1;}
                j|=mask;
            }
            for(int len=2;len<=n;len*=2)
                for(int start=0;start<n;start+=len)
                    for(int k=0;k<len/2;k++){
                        double angle=-2*Math.PI*k/len,c=Math.Cos(angle),s=Math.Sin(angle);
                        int u=start+k,v=u+len/2;
                        double x=c*re[v]-s*im[v],y=s*re[v]+c*im[v];
                        re[v]=re[u]-x;im[v]=im[u]-y;re[u]+=x;im[u]+=y;
                    }
            return Enumerable.Range(0,n/2).Select(i=>Math.Sqrt(re[i]*re[i]+im[i]*im[i])*4/(n-1)).ToArray();
        }
    }

    public sealed class ImuPlot : FrameworkElement
    {
        static readonly Brush[] Ink={new SolidColorBrush(Color.FromRgb(31,78,121)),new SolidColorBrush(Color.FromRgb(27,138,107)),new SolidColorBrush(Color.FromRgb(184,46,46))};
        public ImuSample[] Data=Array.Empty<ImuSample>();
        public int Channel;
        public Quaternion Rotation=Quaternion.Identity;
        void Label(DrawingContext c,string s,double x,double y,Brush color=null){
            var text=new FormattedText(s,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Times New Roman, Microsoft YaHei UI"),15,color??Brushes.DimGray,VisualTreeHelper.GetDpi(this).PixelsPerDip);
            c.DrawText(text,new Point(x,y));
        }
        protected override void OnRender(DrawingContext c)
        {
            double w=ActualWidth,h=ActualHeight;
            if(w<140||h<100)return;
            if(Channel==3){
                var m=Matrix3D.Identity;m.Rotate(Rotation);m.Rotate(new Quaternion(new Vector3D(1,0,0),-35));
                Point Project(double x,double y,double z){
                    var p=m.Transform(new Point3D(x,y,z));double k=Math.Min(w,h)/3.35;
                    return new Point(w/2+p.X*k,h*.48-p.Y*k);
                }
                for(int i=0;i<2;i++){
                    double z=i==0?-.065:.065;
                    Point[] p={Project(-.57,-1,z),Project(.57,-1,z),Project(.57,1,z),Project(-.57,1,z)};
                    for(int j=0;j<4;j++){
                        c.DrawLine(new Pen(Ink[0],2),p[j],p[(j+1)%4]);
                        if(i==0)c.DrawLine(new Pen(Ink[0],1),p[j],Project(j==0||j==3?-.57:.57,j<2?-1:1,.065));
                    }
                }
                var o=Project(0,0,0);
                Point[] ends={Project(1,0,0),Project(0,1.3,0),Project(0,0,1)};
                for(int i=0;i<3;i++){c.DrawLine(new Pen(Ink[i],2.5),o,ends[i]);Label(c,"XYZ"[i].ToString(),ends[i].X,ends[i].Y,Ink[i]);}
                Label(c,"(b)  3D",w/2-19,h-23);return;
            }
            if(Data.Length<3){Label(c,"等待 IMU 数据…",w/2-55,h/2);return;}
            bool fft=Channel==2;
            int n=Data.Length;
            if(fft){n=1;while(2*n<=Data.Length&&n<1024)n*=2;if(n<32){Label(c,"等待 32 帧…",w/2-40,h/2);return;}}
            var samples=Data.Skip(Data.Length-n).ToArray();
            double span=(samples[n-1].Time-samples[0].Time)/1e9;
            var series=new double[3][];
            for(int axis=0;axis<3;axis++){
                double[] a=samples.Select(p=>Channel==1?p.G[axis]:p.A[axis]).ToArray();
                if(fft){
                    int j=1;
                    var uniform=new double[n];
                    for(int i=0;i<n;i++){
                        double t=samples[0].Time+i*span*1e9/(n-1);
                        while(j<n-1&&samples[j].Time<t)j++;
                        uniform[i]=a[j-1]+(a[j]-a[j-1])*(t-samples[j-1].Time)/(samples[j].Time-samples[j-1].Time);
                    }
                    a=Inertial.Spectrum(uniform);
                }
                series[axis]=a;
            }
            double max=Math.Max(.01,series.SelectMany(a=>a).Max(x=>Math.Abs(x))*1.1),min=fft?0:-max;
            double right=w-14,bottom=h-46,left=60,top=39;
            double end=fft?(n-1)/(2*span):span;
            for(int i=0;i<5;i++){
                double y=bottom-i*(bottom-top)/4;
                c.DrawLine(new Pen(Brushes.Gainsboro,1),new Point(left,y),new Point(right,y));
                Label(c,(min+(max-min)*i/4).ToString("0.###",CultureInfo.InvariantCulture),1,y-9);
                Label(c,(end*i/4).ToString("0.##",CultureInfo.InvariantCulture),left+i*(right-left)/4-10,bottom+4);
            }
            Label(c,Channel==1?"[rad/s]":"[m/s²]",0,4);
            Label(c,fft?"(a)  Frequency [Hz]":"(a)  Time [s]",w/2-46,h-21);
            for(int a=0;a<3;a++){
                var pen=new Pen(Ink[a],1.6);
                double lx=w/2-80+a*64;
                c.DrawLine(pen,new Point(lx,14),new Point(lx+23,14));Label(c,"XYZ"[a].ToString(),lx+29,5,Ink[a]);
                var geom=new StreamGeometry();
                using(var ctx=geom.Open()){
                    for(int i=0;i<series[a].Length;i++){
                        double pos=fft?2.0*i/n:(samples[i].Time-samples[0].Time)/(span*1e9);
                        Point pt=new Point(left+pos*(right-left),bottom-(series[a][i]-min)*(bottom-top)/(max-min));
                        if(i==0)ctx.BeginFigure(pt,false,false);else ctx.LineTo(pt,true,false);
                    }
                }
                c.DrawGeometry(null,pen,geom);
            }
        }
    }
}
