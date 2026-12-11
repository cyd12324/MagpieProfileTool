using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MagpieProfileTool {
 public static partial class Tests {
  static void Visible(MainController c,FrameworkElement content,int width,int height,string mode){
   foreach(string name in new[]{"Search","Sort","Pin","Move","Delete","BatchDelete","Undo","Redo","More","ChooseConfig","Launch","Settings","PageSize","FirstPage","PreviousPage","NextPage","LastPage","SaveOnly","SaveRestart"}){
    var e=c.Find<FrameworkElement>(name);var p=e.TranslatePoint(new Point(0,0),content);
    Check(e.ActualWidth>0&&e.ActualHeight>0&&p.X>=0&&p.Y>=0&&p.X+e.ActualWidth<=width+1&&p.Y+e.ActualHeight<=height+1,mode+" action visible: "+name);
   }
  }
  static void V5UiTests(){
   string config=NewConfig("v5-ui",Fixture(124)),root=Path.Combine(output,"v5-state"),source=Path.Combine(output,"背景 示例.png");
   var visual=new DrawingVisual();using(var dc=visual.RenderOpen()){
    dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(55,90,130),Color.FromRgb(184,138,175),35),null,new Rect(0,0,1400,900));
    dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(100,200,225,240)),null,new Point(1100,220),500,300);
    dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(140,40,70,100)),null,new Point(200,850),900,400);
   }
   var bmp=new RenderTargetBitmap(1400,900,96,96,PixelFormats.Pbgra32);bmp.Render(visual);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));using(var stream=File.Create(source))enc.Save(stream);
   string original=PortableFiles.Hash(config),imageHash=PortableFiles.Hash(source);
   using(var c=new MainController(root,"",config,true)){
    var content=(FrameworkElement)c.Window.Content;var grid=c.Find<DataGrid>("Profiles");
    grid.SelectedItems.Add(grid.Items[0]);string key=((RowModel)grid.Items[0]).Key;c.Edit(l=>l.Pin(new[]{key},true));
    Snapshot(content,1140,780,"v5-light.png");double ratio=c.Find<Border>("ListFrame").ActualHeight/780;
    Check(ratio>=0.85&&ratio<=0.90,"default content list ratio: "+ratio.ToString("P2"));Visible(c,content,1140,780,"default");
    Snapshot(content,1100,720,"v5-light-720.png");ratio=c.Find<Border>("ListFrame").ActualHeight/720;Check(ratio>=0.85,"720-height content list ratio: "+ratio.ToString("P2"));
    var order=c.Session.Current.Order.ToArray();var selected=c.Selected().ToArray();
    var dark=new AppearanceOptions{Theme="Dark"};c.PreviewAppearance(dark);Snapshot(content,1140,780,"v5-dark.png");
    Check(((SolidColorBrush)c.Window.Resources["Canvas"]).Color.R<30&&((SolidColorBrush)c.Window.Resources["Ink"]).Color.R>220,"dark theme has dark canvas and readable text");
    Check(c.Session.Current.Order.SequenceEqual(order)&&c.Selected().SequenceEqual(selected)&&c.Session.CanUndo&&c.Session.Dirty,"theme preview preserves selection, unsaved order and undo history");
    Check(!File.Exists(Path.Combine(root,"settings.json"))&&PortableFiles.Hash(config)==original,"preview never writes preferences or Magpie config");
    c.GoPage(3);FilterNow(c,"应用1");c.GoPage(1);int page=c.PageIndex;string query=c.Find<TextBox>("Search").Text;
    c.PreviewAppearance(new AppearanceOptions{Theme="Light",Density="Compact"});Check(c.PageIndex==page&&c.Find<TextBox>("Search").Text==query,"appearance retains current page and search");
    FilterNow(c,"");c.GoPage(0);c.PreviewAppearance(dark);
    new System.Windows.Interop.WindowInteropHelper(c.Window).EnsureHandle();
    var dialog=new AppearanceDialog(c.Window,c.Appearance,c.PreviewAppearance,c.CommitAppearance);
    dialog.Theme.SelectedIndex=0;dialog.SelectImage(source);dialog.Strength.Value=0.8;
    Snapshot((FrameworkElement)dialog.Window.Content,590,590,"v5-settings.png");
    Check(c.Appearance.Theme=="Light"&&((ImageBrush)c.Find<Border>("BackgroundImage").Background).ImageSource!=null,"settings previews theme and background immediately");
    dialog.Window.Close();Check(c.Appearance.Theme=="Dark"&&((ImageBrush)c.Find<Border>("BackgroundImage").Background).ImageSource==null&&!File.Exists(Path.Combine(root,"settings.json")),"closing settings cancels preview without saving");
    dialog=new AppearanceDialog(c.Window,c.Appearance,c.PreviewAppearance,c.CommitAppearance);dialog.SelectImage(source);dialog.Density.SelectedIndex=1;
    Check(dialog.Apply(),"settings Apply commits valid background and theme");
    var pref=Preferences.Read(root);Check(pref.Appearance.Theme=="Dark"&&pref.Appearance.Density=="Compact"&&File.Exists(pref.Appearance.Background)&&pref.Appearance.Background.StartsWith(Path.Combine(root,"assets")),"applied background copied into portable assets");
    Check(PortableFiles.Hash(source)==imageHash&&PortableFiles.Hash(pref.Appearance.Background)==imageHash,"background source and imported image bytes preserved");
    var stored=ConfigDocument.Json().Deserialize<Preferences>(File.ReadAllText(Path.Combine(root,"settings.json")));Check(stored.Appearance.Background.StartsWith("assets")&&!Path.IsPathRooted(stored.Appearance.Background),"tool-local settings paths are portable");
    dialog.Theme.SelectedIndex=0;dialog.Window.Close();Check(c.Appearance.Theme=="Dark"&&c.Appearance.Density=="Compact","cancel after Apply restores last applied settings");
    Snapshot(content,1140,780,"v5-background-dark.png");
    c.PreviewAppearance(new AppearanceOptions{Theme="Light",Background=source,ListOpacity=0.85});Snapshot(content,1140,780,"v5-background-light.png");
    Check(((SolidColorBrush)c.Window.Resources["ListSurface"]).Opacity==0.85,"list background opacity remains independent of text and image");
    foreach(string fit in new[]{"Fill","Fit","Center"}){var o=c.Appearance;o.Fit=fit;c.PreviewAppearance(o);Check(((ImageBrush)c.Find<Border>("BackgroundImage").Background).Stretch==(fit=="Fill"?Stretch.UniformToFill:fit=="Fit"?Stretch.Uniform:Stretch.None),"background fit mode: "+fit);}
    var missing=c.Appearance;missing.Background=source+".missing";c.PreviewAppearance(missing);Check(((ImageBrush)c.Find<Border>("BackgroundImage").Background).ImageSource==null&&((SolidColorBrush)c.Window.Resources["ListSurface"]).Opacity==1,"missing background falls back to opaque theme without disturbing list");
    string settingsHash=PortableFiles.Hash(Path.Combine(root,"settings.json"));Reject(()=>c.CommitAppearance(missing),"invalid background cannot overwrite saved settings");Check(PortableFiles.Hash(Path.Combine(root,"settings.json"))==settingsHash,"failed Apply leaves last persisted preferences intact");
    var clear=c.Appearance;clear.Background="";c.CommitAppearance(clear);Check(Preferences.Read(root).Appearance.Background==""&&File.Exists(source),"clear background is persisted without deleting source");
    string beforeLocked=PortableFiles.Hash(Path.Combine(root,"settings.json"));
    using(var locked=File.Open(Path.Combine(root,"settings.json"),FileMode.Open,FileAccess.Read,FileShare.None)){
     Reject(()=>c.CommitAppearance(new AppearanceOptions{Theme="Dark"}),"locked preferences report save failure");
    }
    Check(PortableFiles.Hash(Path.Combine(root,"settings.json"))==beforeLocked&&Preferences.Read(root).Appearance.Theme=="Light","failed preference write preserves last applied theme and file");
    c.PreviewAppearance(new AppearanceOptions{Theme="System"});Check(((SolidColorBrush)c.Window.Resources["Canvas"]).Color.R==(AppearanceManager.IsDark("System")?17:244),"follow-system palette matches Windows app preference");
    foreach(string theme in new[]{"Light","Dark"}){
     c.PreviewAppearance(new AppearanceOptions{Theme=theme,Density="Compact"});Snapshot(content,840,520,"v5-"+theme.ToLowerInvariant()+"-narrow.png");Visible(c,content,840,520,theme+" narrow");
    }
    c.PreviewAppearance(new AppearanceOptions{Theme="Dark"});Snapshot(content,1600,1000,"v5-dark-large.png");Check(c.Find<Border>("ListFrame").ActualHeight/1000>=0.89,"large content list ratio: "+(c.Find<Border>("ListFrame").ActualHeight/1000).ToString("P2"));
    foreach(double scale in new[]{1.5,2.0}){
     Snapshot(content,1100,720,"v5-dpi-layout.png");var scaled=new RenderTargetBitmap((int)(1100*scale),(int)(720*scale),96*scale,96*scale,PixelFormats.Pbgra32);scaled.Render(content);
     var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(scaled));using(var file=File.Create(Path.Combine(output,"v5-dark-dpi-"+(int)(scale*100)+".png")))png.Save(file);
     Check(scaled.PixelWidth==(int)(1100*scale)&&c.Find<Border>("ListFrame").ActualHeight/720>=0.85,"high-resolution render "+scale.ToString("P0")+" retains logical layout");
    }
    grid.SelectedItems.Add(grid.Items[0]);grid.SelectedItems.Add(grid.Items[1]);
    c.DeleteSelected(true,entries=>true);Check(c.Session.Current.Deleted.Count==2&&c.Find<TextBlock>("Counts").Text.Contains("待删除 2"),"batch delete retained after theme and layout changes");
    c.Find<Button>("Undo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(c.Session.Current.Deleted.Count==0,"undo still restores deletions after appearance changes");
    Check(PortableFiles.Hash(config)==original,"all appearance changes leave Magpie configuration untouched");
    var confirm=Dialogs.CreateDeleteConfirmation(c.Window,c.Session.Document.Entries.Skip(1).Take(2).ToList());Snapshot((FrameworkElement)confirm.Content,640,400,"v5-delete-dark.png");
    Check(((SolidColorBrush)confirm.Background).Color.R<30,"existing confirmation dialog follows dark theme");confirm.Close();
   }
   using(var c=new MainController(root,"",config,true)){Check(c.Appearance.Background==""&&c.Appearance.Theme=="Light","restart restores last applied appearance rather than later previews");}
   var malformed=new AppearanceOptions{Theme="invalid",Density="bad",Fit="unknown",ImageOpacity=Double.NaN,ShadeOpacity=2,ListOpacity=-1};malformed.Normalize();Check(malformed.Theme=="Light"&&malformed.Density=="Standard"&&malformed.Fit=="Fill"&&malformed.ImageOpacity==1&&malformed.ShadeOpacity==1&&malformed.ListOpacity==0,"invalid appearance values normalize safely");
   string broken=Path.Combine(output,"broken.png");File.WriteAllText(broken,"not an image");Reject(()=>AppearanceManager.ReadImage(broken),"corrupted picture rejected");
   string migration=Path.Combine(output,"v5-migration"),v4=Path.Combine(migration,"MagpieProfileToolV4"),v5=Path.Combine(migration,"MagpieProfileToolV5");
   new Preferences{Config=config,PageSize=50}.Save(v4);string hash=PortableFiles.Hash(Path.Combine(v4,"settings.json"));var inherited=Preferences.ReadWithLegacy(v5);Check(inherited.Config==config&&inherited.PageSize==50&&inherited.Appearance.Theme=="Light"&&PortableFiles.Hash(Path.Combine(v4,"settings.json"))==hash,"V5 inherits V4 settings without changing V4");
   var doc=ConfigDocument.Read(config);PortableFiles.Write(Storage.StatePath(v4,config),ConfigDocument.Json().Serialize(new{pins=new[]{doc.Entries[2].Key}}));hash=PortableFiles.Hash(Storage.StatePath(v4,config));var session=new EditSession(v5,config);Check(session.Current.Pins.Contains(doc.Entries[2].Key)&&PortableFiles.Hash(Storage.StatePath(v4,config))==hash,"V5 inherits V4 pins without changing source");
  }
 }
}
