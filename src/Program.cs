using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

[assembly: AssemblyTitle("Magpie 配置管理")]
[assembly: AssemblyProduct("Magpie Profile Tool")]
[assembly: AssemblyVersion("6.0.0.0")]
[assembly: AssemblyFileVersion("6.0.0.0")]
[assembly: AssemblyDescription("Portable Magpie profile manager with compact layout, themes and custom backgrounds")]

namespace MagpieProfileTool {
    public static class Program {
        [STAThread]
        public static int Main(string[] args) {
            string root=AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
            if(args.Length>0&&args[0]=="--quit-only") {
                try {
                    if(args.Length!=4)return 2;
                    var target=new TargetProcess {Id=Int32.Parse(args[1]),StartTicks=Int64.Parse(args[2]),Exe=Encoding.UTF8.GetString(Convert.FromBase64String(args[3]))};
                    if(!String.Equals(Path.GetFileName(target.Exe),"Magpie.exe",StringComparison.OrdinalIgnoreCase))return 3;
                    ProcessControl.RequestExit(target);return 0;
                }catch{return 1;}
            }
            var app=new Application {ShutdownMode=ShutdownMode.OnMainWindowClose};
            app.DispatcherUnhandledException+=delegate(object sender,System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e){
                Log(root,e.Exception);MessageBox.Show("发生错误，未完成的调整仍保留。\n"+e.Exception.Message,"Magpie 配置管理",MessageBoxButton.OK,MessageBoxImage.Warning);e.Handled=true;
            };
            try {
                string exe=null,config=null,preview=null;
                for(int i=0;i<args.Length;i++) {
                    if(args[i]=="--magpie"&&i+1<args.Length)exe=args[++i];
                    else if(args[i]=="--config"&&i+1<args.Length)config=args[++i];
                    else if(args[i]=="--preview"&&i+1<args.Length)preview=args[++i];
                    else throw new ArgumentException("未知参数："+args[i]);
                }
                var controller=new MainController(root,exe,config,preview!=null);
                try {
                    using(var icon=Assembly.GetExecutingAssembly().GetManifestResourceStream("App.ico")) if(icon!=null){var image=BitmapFrame.Create(icon,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);controller.Window.Icon=image;}
                }catch { }
                if(preview!=null) {
                    var window=controller.Window;
                    // An unopened Window has no native rendering surface. Render its content.
                    var content=(FrameworkElement)window.Content;
                    content.Measure(new Size(window.Width,window.Height));content.Arrange(new Rect(0,0,window.Width,window.Height));content.UpdateLayout();
                    var image=new RenderTargetBitmap((int)window.Width,(int)window.Height,96,96,PixelFormats.Pbgra32);
                    var background=new DrawingVisual();using(var dc=background.RenderOpen())dc.DrawRectangle(window.Background,null,new Rect(0,0,window.Width,window.Height));
                    image.Render(background);image.Render(content);
                    var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));using(var stream=File.Create(preview))encoder.Save(stream);
                    controller.Dispose();return 0;
                }
                return app.Run(controller.Window);
            }catch(Exception ex){Log(root,ex);MessageBox.Show(ex.Message,"Magpie 配置管理启动失败",MessageBoxButton.OK,MessageBoxImage.Error);return 1;}
        }
        static void Log(string root,Exception ex){try{File.AppendAllText(Path.Combine(root,"error.log"),DateTime.Now.ToString("s")+Environment.NewLine+ex+Environment.NewLine,Encoding.UTF8);}catch{}}
    }
}
