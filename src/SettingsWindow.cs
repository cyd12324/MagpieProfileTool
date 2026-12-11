using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace MagpieProfileTool {
    internal sealed class AppearanceDialog {
        internal readonly Window Window;
        internal readonly ComboBox Theme,Fit,Density;
        internal readonly Slider Strength,Shade,Surface;
        internal readonly TextBlock ImagePath,Feedback,BackgroundHint;
        internal readonly Button ApplyButton,PresetButton;
        readonly Action<AppearanceOptions> preview;readonly Func<AppearanceOptions,AppearanceOptions> commit;
        AppearanceOptions saved,draft;bool loading;
        internal AppearanceDialog(Window owner,AppearanceOptions initial,Action<AppearanceOptions> preview,Func<AppearanceOptions,AppearanceOptions> commit){
            this.preview=preview;this.commit=commit;saved=initial.Clone();draft=initial.Clone();loading=true;
            Window=new Window{Owner=owner,Title="外观设置 · Magpie",Width=630,Height=680,MinWidth=500,MinHeight=420,ShowInTaskbar=false,Icon=owner.Icon,
                WindowStartupLocation=WindowStartupLocation.CenterOwner,FontFamily=owner.FontFamily,FontSize=13,Resources=owner.Resources,UseLayoutRounding=true};
            Window.SetResourceReference(Control.BackgroundProperty,"Canvas");Window.SetResourceReference(Control.ForegroundProperty,"Ink");
            Window.SourceInitialized+=delegate{AppearanceManager.TitleBar(Window,AppearanceManager.IsDark(draft.Theme));};
            var layout=new DockPanel {Margin=new Thickness(24)};Window.Content=layout;
            var footer=new StackPanel();DockPanel.SetDock(footer,Dock.Bottom);layout.Children.Add(footer);
            Feedback=new TextBlock{Text="实时预览；点击应用后记住外观设置。",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,12,0,10)};Feedback.SetResourceReference(TextBlock.ForegroundProperty,"Muted");footer.Children.Add(Feedback);
            var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};footer.Children.Add(actions);
            var cancel=new Button{Content="取消",IsCancel=true,MinWidth=76};cancel.Click+=delegate{Window.Close();};actions.Children.Add(cancel);
            ApplyButton=new Button{Content="应用",MinWidth=90,Margin=new Thickness(0)};ApplyButton.SetResourceReference(FrameworkElement.StyleProperty,"Primary");ApplyButton.Click+=delegate{Apply();};actions.Children.Add(ApplyButton);
            var scroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};layout.Children.Add(scroll);
            var body=new StackPanel{Margin=new Thickness(0,0,6,0)};scroll.Content=body;
            body.Children.Add(new TextBlock{Text="让列表更合你的习惯",FontSize=21,FontWeight=FontWeights.SemiBold});
            var intro=new TextBlock{Text="主题、背景与密度，随时调整。",Margin=new Thickness(0,6,0,22)};intro.SetResourceReference(TextBlock.ForegroundProperty,"Muted");body.Children.Add(intro);
            Theme=Choice(body,"主题",new[]{"浅色","黑色","跟随系统"},draft.Theme=="Dark"?1:draft.Theme=="System"?2:0);
            Density=Choice(body,"列表密度",new[]{"标准 · 舒适留白","紧凑 · 显示更多应用"},draft.Density=="Compact"?1:0);
            body.Children.Add(new TextBlock{Text="背景图片",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,8,0,8)});
            ImagePath=new TextBlock{Text=String.IsNullOrEmpty(draft.Background)?"未设置 · 使用纯色背景":draft.Background,TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(0,0,0,8)};
            ImagePath.SetResourceReference(TextBlock.ForegroundProperty,"Muted");ImagePath.ToolTip=ImagePath.Text;body.Children.Add(ImagePath);
            var imageActions=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,0,14)};body.Children.Add(imageActions);
            var browse=new Button{Content="选择图片…"};browse.Click+=delegate{var file=new OpenFileDialog{Title="选择背景图片",Filter="图片|*.png;*.jpg;*.jpeg;*.bmp"};if(file.ShowDialog(Window)==true)SelectImage(file.FileName);};imageActions.Children.Add(browse);
            var clear=new Button{Content="清除背景"};clear.Click+=delegate{draft.Background="";ImagePath.Text="未设置 · 使用纯色背景";ImagePath.ToolTip=ImagePath.Text;Changed();};imageActions.Children.Add(clear);
            PresetButton=new Button{Content="一键铺满背景",ToolTip="铺满主窗口，恢复清晰的背景强度与遮罩设置；点击应用后保存。"};PresetButton.Click+=delegate{UseWallpaperPreset();};imageActions.Children.Add(PresetButton);
            Fit=Choice(body,"图片显示",new[]{"铺满窗口 · 等比裁切","适应 · 显示完整图片","居中 · 不拉伸"},draft.Fit=="Fit"?1:draft.Fit=="Center"?2:0);
            Strength=Range(body,"背景强度",draft.ImageOpacity,0);Shade=Range(body,"主题遮罩",draft.ShadeOpacity,0);Surface=Range(body,"列表底色不透明度",draft.ListOpacity,0);
            BackgroundHint=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,4)};body.Children.Add(BackgroundHint);
            var hint=new TextBlock{Text="图片覆盖主窗口内容区（含列表），并随窗口缩放。遮罩与底色越低，背景越清晰；文字始终保持不透明。支持 PNG / JPG / JPEG / BMP。",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,0)};hint.SetResourceReference(TextBlock.ForegroundProperty,"Muted");body.Children.Add(hint);
            Theme.SelectionChanged+=delegate{Changed();};Fit.SelectionChanged+=delegate{Changed();};Density.SelectionChanged+=delegate{Changed();};
            Strength.ValueChanged+=delegate{Changed();};Shade.ValueChanged+=delegate{Changed();};Surface.ValueChanged+=delegate{Changed();};
            Window.Closed+=delegate{preview(saved.Clone());};Window.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Escape){e.Handled=true;Window.Close();}};
            loading=false;UpdateBackgroundHint();
        }
        static ComboBox Choice(Panel parent,string label,string[] items,int index){
            var row=new Grid{Margin=new Thickness(0,0,0,14)};row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(130)});row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
            row.Children.Add(new TextBlock{Text=label,VerticalAlignment=VerticalAlignment.Center});var combo=new ComboBox{ItemsSource=items,SelectedIndex=index,Height=34};System.Windows.Automation.AutomationProperties.SetName(combo,label);Grid.SetColumn(combo,1);row.Children.Add(combo);parent.Children.Add(row);return combo;
        }
        static Slider Range(Panel parent,string label,double value,double min){
            var row=new Grid{Margin=new Thickness(0,0,0,12)};row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(145)});row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(44)});
            row.Children.Add(new TextBlock{Text=label,VerticalAlignment=VerticalAlignment.Center});
            var slider=new Slider{Minimum=min,Maximum=1,Value=value,SmallChange=0.01,LargeChange=0.1,TickFrequency=0.01,IsSnapToTickEnabled=true,VerticalAlignment=VerticalAlignment.Center};System.Windows.Automation.AutomationProperties.SetName(slider,label);Grid.SetColumn(slider,1);row.Children.Add(slider);
            var number=new TextBlock{Text=value.ToString("P0"),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center};Grid.SetColumn(number,2);row.Children.Add(number);slider.ValueChanged+=delegate{number.Text=slider.Value.ToString("P0");};parent.Children.Add(row);return slider;
        }
        internal void SelectImage(string path){try{AppearanceManager.ReadImage(path);draft.Background=path;ImagePath.Text=path;ImagePath.ToolTip=path;Changed();}catch(Exception ex){Feedback.Text="图片未更换："+ex.Message;Feedback.SetResourceReference(TextBlock.ForegroundProperty,"Danger");}}
        void Changed(){if(loading)return;draft.Theme=Theme.SelectedIndex==1?"Dark":Theme.SelectedIndex==2?"System":"Light";draft.Density=Density.SelectedIndex==1?"Compact":"Standard";draft.Fit=Fit.SelectedIndex==1?"Fit":Fit.SelectedIndex==2?"Center":"Fill";draft.ImageOpacity=Strength.Value;draft.ShadeOpacity=Shade.Value;draft.ListOpacity=Surface.Value;UpdateBackgroundHint();preview(draft.Clone());AppearanceManager.TitleBar(Window,AppearanceManager.IsDark(draft.Theme));Feedback.Text="正在预览 · 应用后保存，取消还原未应用的更改。";Feedback.SetResourceReference(TextBlock.ForegroundProperty,"Muted");}
        internal void UseWallpaperPreset(){
            loading=true;
            try{draft.UseWallpaperDefaults();Fit.SelectedIndex=0;Strength.Value=draft.ImageOpacity;Shade.Value=draft.ShadeOpacity;Surface.Value=draft.ListOpacity;}
            finally{loading=false;}
            Changed();
        }
        void UpdateBackgroundHint(){
            bool hasImage=!String.IsNullOrEmpty(draft.Background);PresetButton.IsEnabled=hasImage;
            double visible=draft.ImageOpacity*(1-draft.ShadeOpacity)*(1-draft.ListOpacity);
            BackgroundHint.Text=!hasImage?"选择图片后，可一键设置为全窗口背景。":visible<0.15?"当前遮罩或底色较强，背景可能看不清。可降低遮罩/底色，或点击“一键铺满背景”。":"背景贯穿列表与窗口。选择“铺满窗口”可避免留白。";
            BackgroundHint.SetResourceReference(TextBlock.ForegroundProperty,hasImage&&visible<0.15?"Warning":"Muted");
        }
        internal bool Apply(){try{saved=commit(draft.Clone()).Clone();draft=saved.Clone();ImagePath.Text=String.IsNullOrEmpty(draft.Background)?"未设置 · 使用纯色背景":draft.Background;ImagePath.ToolTip=ImagePath.Text;Feedback.Text="外观已保存。应用列表及未保存的调整保持不变。";Feedback.SetResourceReference(TextBlock.ForegroundProperty,"Success");return true;}catch(Exception ex){Feedback.Text="外观未保存："+ex.Message;Feedback.SetResourceReference(TextBlock.ForegroundProperty,"Danger");return false;}}
    }
}
