using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MagpieProfileTool {
 public static partial class Tests {
  static string legacyAppearanceRoot;
  static string BackgroundFixture(string name,int width,int height,Brush brush){
   string path=Path.Combine(output,name+".png");var visual=new DrawingVisual();using(var dc=visual.RenderOpen())dc.DrawRectangle(brush,null,new Rect(0,0,width,height));
   var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);bitmap.Render(visual);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using(var file=File.Create(path))encoder.Save(file);return path;
  }
  static byte[] Pixels(FrameworkElement content,int width,int height){
   content.Measure(new Size(width,height));content.Arrange(new Rect(0,0,width,height));content.UpdateLayout();Pump();content.UpdateLayout();
   var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);bitmap.Render(content);byte[] pixels=new byte[width*height*4];bitmap.CopyPixels(pixels,width*4,0);return pixels;
  }
  static int RedBlueDifference(byte[] red,byte[] blue,int width,int x,int y){int at=(y*width+x)*4;return Math.Abs(red[at+2]-blue[at+2]);}
  static void V6UiTests(){
   string config=NewConfig("v6-ui",Fixture(124)),root=Path.Combine(output,"v6-state");string configHash=PortableFiles.Hash(config);
   string red=BackgroundFixture("signal-red",1200,800,Brushes.Red),blue=BackgroundFixture("signal-blue",1200,800,Brushes.Blue);
   string portrait=BackgroundFixture("portrait",300,900,Brushes.Crimson),wide=BackgroundFixture("ultrawide",1800,250,Brushes.RoyalBlue);
   string gradient=BackgroundFixture("background-gradient",1200,800,new LinearGradientBrush(Color.FromRgb(60,130,190),Color.FromRgb(228,186,122),90));
   using(var c=new MainController(root,"",config,true)){
    var content=(FrameworkElement)c.Window.Content;var grid=c.Find<DataGrid>("Profiles");
    foreach(string theme in new[]{"Light","Dark"}){
     c.PreviewAppearance(new AppearanceOptions{Theme=theme,Background=red});byte[] r=Pixels(content,1140,780);
     c.PreviewAppearance(new AppearanceOptions{Theme=theme,Background=blue});byte[] b=Pixels(content,1140,780);
     int normal=RedBlueDifference(r,b,1140,900,450),header=RedBlueDifference(r,b,1140,900,80);
     Check(normal>=100,theme+" list visibly shows wallpaper: red/blue pixel difference="+normal+" (V5 reproduction: 5)");
     Check(header>=75,theme+" header also shows wallpaper: pixel difference="+header);
     Check(((SolidColorBrush)c.Window.Resources["ChromeSurface"]).Opacity<1,theme+" toolbar backing remains translucent for readable controls");
     Check(RedBlueDifference(r,b,1140,900,3)>=180&&RedBlueDifference(r,b,1140,1135,400)>=180&&RedBlueDifference(r,b,1140,900,777)>=180,theme+" wallpaper covers top, side and bottom of client area");
     string key=((RowModel)grid.Items[0]).Key;c.Edit(l=>l.Pin(new[]{key},true));grid.SelectedItems.Clear();
     c.PreviewAppearance(new AppearanceOptions{Theme=theme,Background=red});r=Pixels(content,1140,780);c.PreviewAppearance(new AppearanceOptions{Theme=theme,Background=blue});b=Pixels(content,1140,780);
     Check(RedBlueDifference(r,b,1140,900,120)>=80,theme+" pinned row retains wallpaper");
     grid.SelectedItems.Add(grid.Items[2]);c.PreviewAppearance(new AppearanceOptions{Theme=theme,Background=red});r=Pixels(content,1140,780);c.PreviewAppearance(new AppearanceOptions{Theme=theme,Background=blue});b=Pixels(content,1140,780);
     Check(RedBlueDifference(r,b,1140,900,230)>=45,theme+" selected row retains wallpaper with distinct selection tint");
     Check(grid.Opacity==1&&((FrameworkElement)grid.ItemContainerGenerator.ContainerFromIndex(2)).Opacity==1,theme+" row/text opacity remains fully opaque");
     c.Session.Undo();c.RefreshRows(false);grid.SelectedItems.Clear();
    }
    foreach(string picture in new[]{portrait,wide})foreach(var size in new[]{new Size(1140,780),new Size(1600,1000),new Size(840,520)}){
     c.PreviewAppearance(new AppearanceOptions{Background=picture,ImageOpacity=1,ShadeOpacity=0,ListOpacity=0});var p=Pixels(content,(int)size.Width,(int)size.Height);var image=c.Find<Border>("BackgroundImage");
     Check(Math.Abs(image.ActualWidth-size.Width)<1&&Math.Abs(image.ActualHeight-size.Height)<1,"background size tracks viewport "+Path.GetFileName(picture)+" "+size);
     Color expected=picture==portrait?Colors.Crimson:Colors.RoyalBlue;
     bool corners=true;foreach(var pt in new[]{new Point(2,2),new Point(size.Width-3,2),new Point(2,size.Height-3),new Point(size.Width-3,size.Height-3)}){
      int at=((int)pt.Y*(int)size.Width+(int)pt.X)*4;corners&=Math.Abs(p[at+2]-expected.R)<3&&Math.Abs(p[at+1]-expected.G)<3&&Math.Abs(p[at]-expected.B)<3;
     }
     Check(corners,"Fill leaves no uncovered corners for "+Path.GetFileName(picture)+" "+size);
    }
    c.PreviewAppearance(new AppearanceOptions{Background=gradient,ImageOpacity=1,ShadeOpacity=0,ListOpacity=0});var before=Pixels(content,1140,780);var scroll=MainController.Descendant<ScrollViewer>(grid);scroll.ScrollToVerticalOffset(156);var after=Pixels(content,1140,780);
    Check(RedBlueDifference(before,after,1140,900,450)<=1,"wallpaper stays fixed in window coordinates while rows scroll");
    c.GoPage(1);after=Pixels(content,1140,780);Check(RedBlueDifference(before,after,1140,900,450)<=1,"wallpaper does not restart at page boundaries");
    c.GoPage(0);grid.SelectedItems.Add(grid.Items[1]);var keys=c.Selected().ToArray();var order=c.Session.Current.Order.ToArray();
    c.PreviewAppearance(new AppearanceOptions{Background=gradient,ImageOpacity=0.53,ShadeOpacity=0.9,ListOpacity=0.65});
    new System.Windows.Interop.WindowInteropHelper(c.Window).EnsureHandle();
    var dialog=new AppearanceDialog(c.Window,c.Appearance,c.PreviewAppearance,c.CommitAppearance);
    Check(dialog.BackgroundHint.Text.Contains("看不清"),"settings explains when combined masks hide wallpaper");
    dialog.PresetButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    Check(c.Appearance.Fit=="Fill"&&c.Appearance.ImageOpacity==1&&c.Appearance.ShadeOpacity==0.20&&c.Appearance.ListOpacity==0.30,"one-click full-window preset fixes compounded opacity");
    Check(c.Selected().SequenceEqual(keys)&&c.Session.Current.Order.SequenceEqual(order),"preset preserves list selection and order");
    Snapshot((FrameworkElement)dialog.Window.Content,610,640,"v6-settings.png");
    Check(!File.Exists(Path.Combine(root,"settings.json")),"preset is preview-only until Apply");dialog.Window.Close();
    Check(c.Appearance.ShadeOpacity==0.9,"cancel restores previous wallpaper choices");
    dialog=new AppearanceDialog(c.Window,c.Appearance,c.PreviewAppearance,c.CommitAppearance);dialog.UseWallpaperPreset();Check(dialog.Apply(),"recommended preset can be saved");dialog.Window.Close();
    Check(Preferences.Read(root).Appearance.ListOpacity==0.30,"saved wallpaper preset survives reload");
    c.PreviewAppearance(new AppearanceOptions{Background=gradient});Snapshot(content,1140,780,"v6-wallpaper-light.png");c.PreviewAppearance(new AppearanceOptions{Theme="Dark",Background=gradient});Snapshot(content,1140,780,"v6-wallpaper-dark.png");
    c.PreviewAppearance(new AppearanceOptions{Theme="Dark"});Pixels(content,1140,780);Check(((SolidColorBrush)c.Window.Resources["HeaderSurface"]).Opacity==1&&((SolidColorBrush)c.Window.Resources["RowSelected"]).Opacity==1,"clearing wallpaper restores solid theme surfaces");
    Check(PortableFiles.Hash(config)==configHash,"wallpaper tests do not write Magpie configuration");
   }
   string migration=Path.Combine(output,"v6-migration"),v5=Path.Combine(migration,"MagpieProfileToolV5"),v6=Path.Combine(migration,"MagpieProfileToolV6");Directory.CreateDirectory(v5);
   File.Copy(gradient,Path.Combine(v5,"wallpaper.png"));
   File.WriteAllText(Path.Combine(v5,"settings.json"),ConfigDocument.Json().Serialize(new{Config=config,PageSize=50,Appearance=new{Theme="Dark",Background="wallpaper.png",Fit="Center",Density="Compact",ImageOpacity=0.53,ShadeOpacity=0.9,ListOpacity=0.65}}));
   string legacyHash=PortableFiles.Hash(Path.Combine(v5,"settings.json")),pictureHash=PortableFiles.Hash(Path.Combine(v5,"wallpaper.png"));
   var prefs=Preferences.ReadWithLegacy(v6);Check(prefs.Appearance.Theme=="Dark"&&prefs.PageSize==50&&prefs.Appearance.Density=="Compact"&&prefs.Appearance.Fit=="Fill"&&prefs.Appearance.ImageOpacity==1&&prefs.Appearance.ListOpacity==0.30,"V5 migration preserves theme/page/density and upgrades wallpaper visibility once");
   prefs.Appearance.Background=AppearanceManager.ImportImage(v6,prefs.Appearance.Background);prefs.Save(v6);
   Check(PortableFiles.Hash(Path.Combine(v5,"settings.json"))==legacyHash&&PortableFiles.Hash(Path.Combine(v5,"wallpaper.png"))==pictureHash,"migration leaves V5 settings and picture unchanged");
   Check(prefs.Appearance.Background.StartsWith(Path.Combine(v6,"assets")),"migrated wallpaper is portable inside V6");
   prefs.Appearance.ListOpacity=0;prefs.Appearance.ShadeOpacity=0.90;prefs.Appearance.ImageOpacity=0.53;prefs.Appearance.Fit="Fit";prefs.Save(v6);var reload=Preferences.Read(v6);
   Check(reload.Appearance.ListOpacity==0&&reload.Appearance.ShadeOpacity==0.90&&reload.Appearance.ImageOpacity==0.53&&reload.Appearance.Fit=="Fit","V6 explicit user opacity and fit choices are not reset on restart");
   var doc=ConfigDocument.Read(config);PortableFiles.Write(Storage.StatePath(v5,config),ConfigDocument.Json().Serialize(new{pins=new[]{doc.Entries[3].Key}}));var session=new EditSession(v6,config);Check(session.Current.Pins.Contains(doc.Entries[3].Key),"V6 inherits V5 pinned records first");
   if(!String.IsNullOrEmpty(legacyAppearanceRoot)){
    var actual=Preferences.Read(legacyAppearanceRoot);string state=Path.Combine(output,"actual-background-copy");var appearance=actual.Appearance.Clone();appearance.Background=AppearanceManager.ImportImage(state,appearance.Background);
    new Preferences{Config=config,Appearance=appearance}.Save(state);
    using(var c=new MainController(state,"",config,true)){var content=(FrameworkElement)c.Window.Content;Snapshot(content,1140,780,"v6-user-background-light.png");Check(((ImageBrush)c.Find<Border>("BackgroundImage").Background).ImageSource!=null&&c.Appearance.ImageOpacity==1&&c.Appearance.ListOpacity==0.30,"actual V5 background loads with corrected full-window visibility");appearance.Theme="Dark";c.PreviewAppearance(appearance);Snapshot(content,1140,780,"v6-user-background-dark.png");}
   }
  }
 }
}
