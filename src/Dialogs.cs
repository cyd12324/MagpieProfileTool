using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace MagpieProfileTool {
    public static class Dialogs {
        static Window Shell(Window owner,string title,double width,double height) {
            var window=new Window {Owner=owner,Title=title,Width=width,Height=height,MinWidth=500,MinHeight=350,
                WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=new SolidColorBrush(Color.FromRgb(245,247,251)),
                FontFamily=owner.FontFamily,FontSize=13,Resources=owner.Resources,ShowInTaskbar=false,Icon=owner.Icon};
            window.SetResourceReference(Control.BackgroundProperty,"Canvas");window.SetResourceReference(Control.ForegroundProperty,"Ink");
            window.SourceInitialized+=delegate{AppearanceManager.TitleBar(window,((SolidColorBrush)owner.FindResource("Canvas")).Color.R<80);};
            return window;
        }
        static Button Button(string title,Action click) {
            var b=new Button {Content=title}; b.Click+=delegate{click();}; return b;
        }
        public static bool ConfirmDelete(Window owner,IList<ProfileEntry> entries){
            return CreateDeleteConfirmation(owner,entries).ShowDialog()==true;
        }
        internal static Window CreateDeleteConfirmation(Window owner,IList<ProfileEntry> entries){
            var window=Shell(owner,entries.Count==1?"删除应用配置":"批量删除应用配置",680,450);
            var grid=new Grid {Margin=new Thickness(22)};window.Content=grid;
            grid.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            grid.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            grid.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            grid.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            grid.Children.Add(new TextBlock {Text="确认删除以下 "+entries.Count+" 个应用配置？",FontSize=17,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,12)});
            var list=new ListBox {Margin=new Thickness(0,0,0,12),HorizontalContentAlignment=HorizontalAlignment.Stretch};
            ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
            foreach(var entry in entries){
                var row=new StackPanel {Margin=new Thickness(6)};
                row.Children.Add(new TextBlock {Text=entry.Name,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap});
                row.Children.Add(new TextBlock {Text=entry.Path,Foreground=(Brush)owner.FindResource("Muted"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,0)});
                list.Items.Add(row);
            }
            Grid.SetRow(list,1);grid.Children.Add(list);
            var hint=new TextBlock {Text="只移除 Magpie 中的应用配置，不删除程序文件。默认配置始终保留。\n确认后可撤销，点击主窗口的保存按钮后才写入配置；保存前自动备份。",TextWrapping=TextWrapping.Wrap,Foreground=(Brush)owner.FindResource("Muted"),Margin=new Thickness(0,0,0,16)};
            Grid.SetRow(hint,2);grid.Children.Add(hint);
            var actions=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};Grid.SetRow(actions,3);grid.Children.Add(actions);
            var cancel=Button("取消",delegate{window.DialogResult=false;});cancel.IsCancel=true;cancel.IsDefault=true;actions.Children.Add(cancel);
            var accept=Button("确认删除 "+entries.Count+" 项",delegate{window.DialogResult=true;});accept.SetResourceReference(Control.ForegroundProperty,"Danger");actions.Children.Add(accept);
            window.Loaded+=delegate{cancel.Focus();};return window;
        }
        public static string[] ChooseConfig(Window owner,string currentExe,string currentConfig) {
            var window=Shell(owner,"选择程序与配置",780,440);
            var grid=new Grid {Margin=new Thickness(22)};
            foreach(double h in new double[]{24,40,24,40,60,40}) grid.RowDefinitions.Add(new RowDefinition {Height=new GridLength(h)});
            grid.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            window.Content=grid;
            var exe=new TextBox {Text=currentExe??"",IsReadOnly=true,Margin=new Thickness(0,0,10,0)};
            var config=new ComboBox {MinHeight=34,VerticalContentAlignment=VerticalAlignment.Center,DisplayMemberPath="Label"};
            var path=new TextBlock {TextWrapping=TextWrapping.Wrap,Foreground=(Brush)owner.FindResource("Muted"),Margin=new Thickness(0,7,0,0)};
            var info=new TextBlock {Text="便携配置优先；用户目录依据日志识别，旧版本配置不会按版本号猜选。",TextWrapping=TextWrapping.Wrap,Foreground=(Brush)owner.FindResource("Muted")};
            Action populate=delegate {
                var choices=Discovery.Find(exe.Text);
                string active=ProcessControl.ResolveConfig(exe.Text);
                foreach(var choice in choices) {
                    if(String.Equals(choice.Path,active,StringComparison.OrdinalIgnoreCase)) choice.Label="当前使用  ·  "+choice.Path;
                    else choice.Label="其他配置  ·  "+choice.Path;
                }
                config.ItemsSource=choices;
                config.SelectedItem=choices.FirstOrDefault(c=>String.Equals(c.Path,active,StringComparison.OrdinalIgnoreCase)) ?? choices.FirstOrDefault(c=>String.Equals(c.Path,currentConfig,StringComparison.OrdinalIgnoreCase));
                if(config.SelectedItem==null && File.Exists(currentConfig)) {
                    var c=new ConfigChoice {Path=currentConfig,Label="上次选择  ·  "+currentConfig};choices.Add(c);config.ItemsSource=null;config.ItemsSource=choices;config.SelectedItem=c;
                }
            };
            var label1=new TextBlock {Text="Magpie 程序",FontWeight=FontWeights.SemiBold}; grid.Children.Add(label1);
            var exeLine=new DockPanel(); Grid.SetRow(exeLine,1);grid.Children.Add(exeLine);
            var browseExe=Button("选择 Magpie.exe…",delegate {
                var fd=new OpenFileDialog {Title="选择 Magpie.exe",Filter="Magpie 程序|Magpie.exe"};
                if(fd.ShowDialog(window)==true) {exe.Text=fd.FileName;populate();}
            });DockPanel.SetDock(browseExe,Dock.Right);exeLine.Children.Add(browseExe);exeLine.Children.Add(exe);
            var label2=new TextBlock {Text="配置文件",FontWeight=FontWeights.SemiBold};Grid.SetRow(label2,2);grid.Children.Add(label2);
            var configLine=new DockPanel();Grid.SetRow(configLine,3);grid.Children.Add(configLine);
            var browseConfig=Button("浏览 JSON…",delegate {
                var fd=new OpenFileDialog {Title="选择 config.json",Filter="Magpie 配置|config.json|JSON 文件|*.json"};
                if(fd.ShowDialog(window)!=true)return;
                var choices=((IEnumerable<ConfigChoice>)config.ItemsSource ?? new List<ConfigChoice>()).ToList();
                var choice=choices.FirstOrDefault(c=>String.Equals(c.Path,fd.FileName,StringComparison.OrdinalIgnoreCase));
                if(choice==null){choice=new ConfigChoice {Path=fd.FileName,Label="手动选择  ·  "+fd.FileName};choices.Add(choice);}
                config.ItemsSource=choices;config.SelectedItem=choice;
            });DockPanel.SetDock(browseConfig,Dock.Right);configLine.Children.Add(browseConfig);configLine.Children.Add(config);
            Grid.SetRow(path,4);grid.Children.Add(path);Grid.SetRow(info,5);grid.Children.Add(info);
            config.SelectionChanged+=delegate {var c=config.SelectedItem as ConfigChoice;path.Text=c==null?"请选择配置；不会同时修改多个 JSON。":c.Path;};
            var buttons=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom};Grid.SetRow(buttons,6);grid.Children.Add(buttons);
            buttons.Children.Add(Button("取消",delegate{window.DialogResult=false;}));
            var accept=Button("打开配置",delegate {
                var choice=config.SelectedItem as ConfigChoice;
                if(choice==null) {MessageBox.Show(window,"请选择配置文件。");return;}
                try {ConfigDocument.Read(choice.Path);window.DialogResult=true;}
                catch(Exception ex){MessageBox.Show(window,ex.Message,"无法打开配置");}
            });accept.Style=(Style)owner.FindResource("Primary");buttons.Children.Add(accept);
            try {populate();}catch(Exception ex){info.Text=ex.Message;}
            return window.ShowDialog()==true ? new string[]{exe.Text,((ConfigChoice)config.SelectedItem).Path} : null;
        }
        public static string ChooseTarget(Window owner,EditSession session,IEnumerable<string> selected) {
            var excluded=new HashSet<string>(selected);var entries=session.Document.Entries.Skip(1).ToDictionary(p=>p.Key);
            var targets=session.Current.Order.Where(k=>!excluded.Contains(k)).Select(k=>new ConfigChoice {Path=k,Label=(session.Current.Pins.Contains(k)?"[固定]  ":"")+entries[k].Name+"   ·   "+entries[k].Path}).ToList();
            var window=Shell(owner,"移动到指定应用之前",740,510);var grid=new Grid {Margin=new Thickness(20)};
            grid.RowDefinitions.Add(new RowDefinition {Height=new GridLength(42)});grid.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            grid.RowDefinitions.Add(new RowDefinition {Height=new GridLength(42)});grid.RowDefinitions.Add(new RowDefinition {Height=new GridLength(42)});window.Content=grid;
            var search=new TextBox {ToolTip="输入目标应用名称或路径"};grid.Children.Add(search);
            var list=new ListBox {Margin=new Thickness(0,8,0,8),DisplayMemberPath="Label",ItemsSource=targets};Grid.SetRow(list,1);grid.Children.Add(list);
            var hint=new TextBlock {Text="选择目标应用。移入固定区会自动固定；移入普通区会取消固定。",TextWrapping=TextWrapping.Wrap,Foreground=(Brush)owner.FindResource("Muted")};Grid.SetRow(hint,2);grid.Children.Add(hint);
            var actions=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};Grid.SetRow(actions,3);grid.Children.Add(actions);
            actions.Children.Add(Button("取消",delegate{window.DialogResult=false;}));
            var move=Button("移到所选应用之前",delegate{if(list.SelectedItem!=null)window.DialogResult=true;});move.Style=(Style)owner.FindResource("Primary");actions.Children.Add(move);
            search.TextChanged+=delegate {list.ItemsSource=targets.Where(t=>t.Label.IndexOf(search.Text.Trim(),StringComparison.CurrentCultureIgnoreCase)>=0).ToList();};
            list.MouseDoubleClick+=delegate{if(list.SelectedItem!=null)window.DialogResult=true;};window.Loaded+=delegate{search.Focus();};
            return window.ShowDialog()==true ? ((ConfigChoice)list.SelectedItem).Path : null;
        }
    }
}
