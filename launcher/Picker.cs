using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace MyPhone
{
    public class DeviceChoice
    {
        public string Label, Value, Size;
        public override string ToString()=>Label;

        public static IEnumerable<DeviceChoice> Read(string option,string output,string codec)
        {
            if(option=="--list-apps")
            {
                var apps=Regex.Matches(output,@"(?m)^[ \t]+[*-] (.+?)\s+([\w]+(?:\.[\w]+)+)[ \t]*\r?$");
                foreach(Match app in apps)
                {
                    string package=app.Groups[2].Value;
                    yield return new DeviceChoice {Label=app.Groups[1].Value.Trim()+"     ·     "+package,Value=package};
                }
                yield break;
            }
            string id=null,facing="";
            foreach(string line in output.Split('\n'))
            {
                if(option=="--list-encoders")
                {
                    var m=Regex.Match(line,@"--video-codec=(\S+)\s+--video-encoder=(\S+)");
                    if(m.Success && m.Groups[1].Value==codec)
                        yield return new DeviceChoice {Label=(line.Contains("(hw)")?"硬件":"软件")+"     ·     "+m.Groups[2].Value,Value=m.Groups[2].Value};
                    continue;
                }
                var camera=Regex.Match(line,@"--camera-id=(\S+)\s+\((\w+)");
                if(camera.Success)
                {
                    id=camera.Groups[1].Value;
                    facing=camera.Groups[2].Value.Replace("front","前置").Replace("back","后置").Replace("external","外接");
                    yield return new DeviceChoice {Label=facing+"  ID "+id+"     ·     自动选择（最长边 1920）",Value=id,Size=""};
                }
                var size=Regex.Match(line,@"^\s*-\s+(\d+x\d+)\s*$");
                if(id!=null && size.Success)
                    yield return new DeviceChoice {Label=facing+"  ID "+id+"     ·     "+size.Groups[1].Value,Value=id,Size=size.Groups[1].Value};
            }
        }
    }

    public partial class MainWindow
    {
        void Pick(string option,string title,Action<DeviceChoice> selected)
        {
            var d=Selected;
            if(d?.Ready!=true){Notify("请先连接设备。",true);return;}
            int sourcePage=page;
            var window=Subwindow(title);
            var body=new DockPanel {Margin=new Thickness(22)};
            var search=Input("");
            var list=new ListBox {BorderBrush=Brush("#CBD8E5"),Padding=new Thickness(6),Foreground=Brush("#213851")};
            var style=new Style(typeof(ListBoxItem));
            style.Setters.Add(new Setter(PaddingProperty,new Thickness(10,8,10,8)));
            list.ItemContainerStyle=style;
            void Accept()
            {
                if(!(list.SelectedItem is DeviceChoice item))return;
                if(Selected?.Serial==d.Serial && page==sourcePage)selected(item);
                else Notify("当前设备已切换，请重新查询。",true);
                window.Close();
            }
            var status=Text("正在读取 "+d.Model+" …",13,"#537087");
            var actions=new DockPanel {Margin=new Thickness(0,14,0,0)};
            var buttons=Actions(Btn("选用",Accept,true),Btn("取消",()=>window.Close()));
            DockPanel.SetDock(buttons,Dock.Right); Add(actions,buttons,status);
            var head=Heading(title+"  ·  搜索名称或编号");
            DockPanel.SetDock(head,Dock.Top); DockPanel.SetDock(search,Dock.Top);
            DockPanel.SetDock(actions,Dock.Bottom); search.Margin=new Thickness(0,0,0,12);
            Add(body,head,search,actions,list);
            window.Content=body;
            window.Loaded+=async (s,e)=>{
                search.Focus();
                try
                {
                    var result=await Engine.Query("scrcpy.exe","--serial="+d.Serial,option);
                    var items=DeviceChoice.Read(option,result,Current.Codec).ToList();
                    void Filter()
                    {
                        var filtered=items.Where(x=>x.Label.IndexOf(search.Text.Trim(),StringComparison.CurrentCultureIgnoreCase)>=0).ToList();
                        list.ItemsSource=filtered;
                        if(filtered.Count>0)list.SelectedIndex=0;
                        status.Text=filtered.Count+" 项";
                    }
                    search.TextChanged+=(o,a)=>Filter();
                    Filter();
                    if(items.Count==0)status.Text="没有匹配项，可在设备信息中查看原始列表。";
                }
                catch(Exception ex){Log(ex.Message);status.Text="读取失败，请查看运行日志。";}
            };
            list.MouseDoubleClick+=(s,e)=>{if(ItemsControl.ContainerFromElement(list,e.OriginalSource as DependencyObject)!=null)Accept();};
            window.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Enter){e.Handled=true;Accept();}};
            window.ShowDialog();
        }
    }
}
