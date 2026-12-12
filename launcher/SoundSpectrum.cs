using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using NWaves.Transforms;

namespace MyPhone
{
    public sealed class SpectrumBuffer
    {
        public const int Size=4096;
        readonly byte[] ring=new byte[4*Size];
        int next;
        internal void Push(byte[] data,int bytes)
        {
            int count=Math.Min(ring.Length,bytes);
            lock(ring){
                int first=Math.Min(count,ring.Length-next);
                Buffer.BlockCopy(data,bytes-count,ring,next,first);
                Buffer.BlockCopy(data,bytes-count+first,ring,0,count-first);
                next=(next+count)%ring.Length;
            }
        }
        internal void Copy(byte[] dest)
        {
            lock(ring){
                Buffer.BlockCopy(ring,next,dest,0,ring.Length-next);
                Buffer.BlockCopy(ring,0,dest,ring.Length-next,next);
            }
        }
    }

    // FFT runs on the display side. Combining channel powers preserves opposite-phase signals.
    sealed class SoundSpectrum : FrameworkElement
    {
        const int N=SpectrumBuffer.Size;
        readonly RealFft fft=new RealFft(N);
        readonly float[] window=new float[N],samples=new float[N],real=new float[N],imag=new float[N];
        readonly float[] power=new float[N/2+1];
        readonly byte[] pcm=new byte[N*4];
        bool active;
        public SoundSpectrum(){
            Height=154;
            for(int i=0;i<N;i++)window[i]=(float)(.5-.5*Math.Cos(2*Math.PI*i/N))/32768;
        }
        public void Update(SpectrumBuffer buffer)
        {
            if(!active && buffer==null)return;
            active=buffer!=null;
            Array.Clear(power,0,power.Length);
            if(active){
                buffer.Copy(pcm);
                for(int ch=0;ch<2;ch++){
                    for(int i=0;i<N;i++){
                        int k=4*i+ch*2;
                        samples[i]=(short)(pcm[k]|pcm[k+1]<<8)*window[i];
                    }
                    fft.Direct(samples,real,imag);
                    for(int i=0;i<power.Length;i++)power[i]+=(real[i]*real[i]+imag[i]*imag[i])*8/(N*N);
                }
            }
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext c)
        {
            if(ActualWidth<180)return;
            double x0=39,y0=24,w=ActualWidth-x0-22,h=ActualHeight-y0-39;
            var ink=new SolidColorBrush(Color.FromRgb(31,78,121));
            var grid=new Pen(new SolidColorBrush(Color.FromRgb(226,231,242)),1);
            var type=new Typeface("Times New Roman");
            void Label(string s,double x,double y,double anchor=.5){
                var ft=new FormattedText(s,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
                    type,14,Brushes.DimGray,VisualTreeHelper.GetDpi(this).PixelsPerDip);
                c.DrawText(ft,new Point(x-ft.Width*anchor,y));
            }
            double X(double f)=>x0+w*Math.Log(f/30)/Math.Log(20000.0/30);
            Label("Level [dBFS]",0,0,0);
            for(int i=0;i<=3;i++){
                double y=y0+h*i/3;
                Label((-24*i).ToString(),x0-7,y-8,1);
                c.DrawLine(grid,new Point(x0,y),new Point(x0+w,y));
            }
            foreach(int f in new[]{32,63,125,250,500,1000,2000,4000,8000,16000})
                Label(f<1000?f.ToString():(f/1000)+"k",X(f),y0+h+1);
            Label("Frequency [Hz]",x0+w/2,ActualHeight-19);
            if(!active){Label("—",x0+w/2,y0+h/2-9);return;}
            var curve=new StreamGeometry();
            using(var g=curve.Open()){
                g.BeginFigure(new Point(x0,y0+h),true,false);
                double last=x0,top=y0+h;
                for(int i=3;i<=20000*N/Loopback.Rate;i++){
                    double x=X(i*(double)Loopback.Rate/N);
                    double db=Math.Max(-72,Math.Min(0,10*Math.Log10(Math.Max(power[i],1e-10))));
                    top=Math.Min(top,y0-h*db/72);
                    if(x-last<2)continue;
                    g.LineTo(new Point(x,top),true,false);
                    last=x;top=y0+h;
                }
                g.LineTo(new Point(x0+w,y0+h),false,false);
            }
            c.DrawGeometry(new SolidColorBrush(Color.FromArgb(51,31,78,121)),new Pen(ink,1.6),curve);
        }
    }
}
