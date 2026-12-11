using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media.Imaging;
namespace MagpieProfileTool {
 internal static class UiPreview {
  [STAThread]public static int Main(){
   string root=AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
   var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
   using(var c=new MainController(root,"",Path.Combine(root,"config.json"),true)){
    using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("App.ico"))c.Window.Icon=BitmapFrame.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
    return app.Run(c.Window);
   }
  }
 }
}
