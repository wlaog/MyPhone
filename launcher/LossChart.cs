using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace MyPhone
{
    sealed class LossChart : FrameworkElement
    {
        public double[] Values=Array.Empty<double>();
        protected override void OnRender(DrawingContext c)
        {
            if(Values.Length<2 || ActualWidth<160)return;
            var ink=new SolidColorBrush(Color.FromRgb(31,78,121));
            double min=Values.Min(),max=Values.Max(),range=Math.Max(1e-12,max-min);
            double left=77,right=ActualWidth-12,top=34,bottom=ActualHeight-23;
            void Label(string s,double x,double y){
                c.DrawText(new FormattedText(s,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
                    new Typeface("Times New Roman"),15,ink,VisualTreeHelper.GetDpi(this).PixelsPerDip),new Point(x,y));
            }
            Label("Loss",ActualWidth/2,9);
            c.DrawLine(new Pen(ink,1.7),new Point(ActualWidth/2-32,18),new Point(ActualWidth/2-8,18));
            for(int i=0;i<=2;i++){
                double y=top+(bottom-top)*i/2;
                Label((max-i*range/2).ToString("G4",CultureInfo.InvariantCulture),2,y-9);
                c.DrawLine(new Pen(Brushes.Gainsboro,1),new Point(left,y),new Point(right,y));
            }
            Label("Sample",ActualWidth/2-14,bottom+4);
            Label("1",left-3,bottom+4);Label(Values.Length.ToString(),right-14,bottom+4);
            var path=new StreamGeometry();
            using(var g=path.Open()){
                for(int i=0;i<Values.Length;i++){
                    var point=new Point(left+(right-left)*i/(Values.Length-1),top+(bottom-top)*(max-Values[i])/range);
                    if(i==0)g.BeginFigure(point,false,false);else g.LineTo(point,true,false);
                }
            }
            c.DrawGeometry(null,new Pen(ink,1.7),path);
        }
    }
}
