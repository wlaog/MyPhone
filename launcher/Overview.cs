using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MyPhone
{
    public partial class MainWindow
    {
        void DeviceHome()
        {
            banner.UpdateTime();
            banner.Preset.SelectedIndex = settings.Selected;
            Add(Page, banner,
                Heading("快捷启动", Link("全部工具   ›",()=>Go(Tools)),22),
                Row(Tile(12,"播放电脑声音"),Tile(11,"扩展电脑桌面"),Tile(10,"采集传感器数据")));
        }

        Button Tile(int index,string description,bool compact=false)
        {
            var button = Btn("",()=>Go(index));
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.Padding = compact ? new Thickness(18,16,18,16) : new Thickness(20,16,20,16);
            var icon = Glyph(glyphs[index],compact?19:22);
            bool audio=index==12, sensor=index==10;
            icon.Foreground = Brush(audio?"#7353D5":sensor?"#11836D":"#355EEA");
            icon.HorizontalAlignment=HorizontalAlignment.Center;
            var badge = new Border {
                Child=icon,Width=compact?36:44,Height=compact?36:44,
                CornerRadius=new CornerRadius(13),HorizontalAlignment=HorizontalAlignment.Left,
                Background=Brush(audio?"#F0EBFF":sensor?"#E4F5F1":"#EAF0FF")
            };
            var arrow=Text("↗",17,"#73819A");
            arrow.HorizontalAlignment=HorizontalAlignment.Right;
            arrow.VerticalAlignment=VerticalAlignment.Top;
            var top=new Grid();
            Add(top,badge,arrow);
            var body=new StackPanel();
            Add(body,top,Text(titles[index],16,"#18223B",true,new Thickness(0,compact?8:14,0,4)),
                Text(description,13,"#606E88"));
            button.Content=body;
            return button;
        }

        void ToolPage()
        {
            Add(Page,Heading("投屏与录制"),
                Row(Tile(0,"手机画面与控制",true),Tile(1,"保存手机画面",true),Tile(2,"独立应用窗口",true),Tile(3,"预览手机镜头",true)),
                Heading("工作站",null,22),
                Row(Tile(12,"播放电脑声音",true),Tile(11,"扩展电脑桌面",true),Tile(10,"采集与回放",true),Tile(9,"查看实验进度",true)),
                Heading("设备与帮助",null,22),
                Row(Tile(4,"配对与连接",true),Tile(5,"查询与独立模式",true),Tile(6,"查看会话记录",true),Tile(7,"操作与排障",true)));
        }
    }
}
