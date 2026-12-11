using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace MagpieProfileTool {
    // One resource palette is shared by the main window and its own dialogs.
    internal sealed class AppearanceManager : IDisposable {
        readonly Window window;readonly Action<string> report;
        AppearanceOptions current=new AppearanceOptions();string cachedPath="";long cachedWrite,cachedLength;BitmapSource cachedImage;bool disposed;
        internal AppearanceOptions Current {get{return current.Clone();}}
        internal AppearanceManager(Window owner,Action<string> report){
            window=owner;this.report=report;
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Theme.xaml"))window.Resources=(ResourceDictionary)XamlReader.Load(stream);
            window.SourceInitialized+=SourceInitialized;SystemEvents.UserPreferenceChanged+=SystemChanged;
        }
        void SourceInitialized(object sender,EventArgs e){TitleBar(window,IsDark(current.Theme));}
        void SystemChanged(object sender,UserPreferenceChangedEventArgs e){
            if(disposed||window.Dispatcher.HasShutdownStarted)return;
            try{window.Dispatcher.BeginInvoke(new Action(delegate{if(!disposed&&current.Theme=="System")Apply(current);}));}catch(InvalidOperationException){}
        }
        internal static bool IsDark(string theme){
            if(theme!="System")return theme=="Dark";
            try{using(var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")){return key!=null&&Convert.ToInt32(key.GetValue("AppsUseLightTheme",1))==0;}}catch{return false;}
        }
        [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
        internal static void TitleBar(Window target,bool dark){
            try{var handle=new WindowInteropHelper(target).Handle;if(handle==IntPtr.Zero)return;int value=dark?1:0;if(DwmSetWindowAttribute(handle,20,ref value,4)!=0)DwmSetWindowAttribute(handle,19,ref value,4);}catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
        }
        static SolidColorBrush Brush(string hex){var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));b.Freeze();return b;}
        static SolidColorBrush Overlay(Brush brush,double opacity){var b=new SolidColorBrush(((SolidColorBrush)brush).Color){Opacity=opacity};b.Freeze();return b;}
        internal static BitmapSource ReadImage(string path){
            string ext=Path.GetExtension(path).ToLowerInvariant();if(ext!=".png"&&ext!=".jpg"&&ext!=".jpeg"&&ext!=".bmp")throw new InvalidDataException("请选择 PNG、JPG、JPEG 或 BMP 图片。");
            var info=new FileInfo(path);if(!info.Exists)throw new FileNotFoundException("背景图片不存在。",path);if(info.Length>40L*1024*1024)throw new InvalidDataException("背景图片请控制在 40 MB 以内。");
            using(var stream=File.OpenRead(path)){
                var decoder=BitmapDecoder.Create(stream,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None);
                var frame=decoder.Frames[0];if((long)frame.PixelWidth*frame.PixelHeight>80000000)throw new InvalidDataException("背景图片分辨率过大，请缩小后重试。");
                int width=frame.PixelWidth,height=frame.PixelHeight;stream.Position=0;
                var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.StreamSource=stream;
                if(width>=height&&width>2560)bitmap.DecodePixelWidth=2560;else if(height>2560)bitmap.DecodePixelHeight=2560;
                bitmap.EndInit();bitmap.Freeze();return bitmap;
            }
        }
        internal static string ImportImage(string root,string source){
            if(String.IsNullOrEmpty(source))return "";
            ReadImage(source);byte[] bytes=File.ReadAllBytes(source);
            string directory=Path.Combine(root,"assets","backgrounds");Directory.CreateDirectory(directory);
            string path=Path.Combine(directory,ConfigDocument.Digest(bytes)+Path.GetExtension(source).ToLowerInvariant());
            if(!File.Exists(path))File.WriteAllBytes(path,bytes);
            ReadImage(path);return path;
        }
        internal void Apply(AppearanceOptions options){
            current=options.Clone();current.Normalize();bool dark=IsDark(current.Theme);
            string[] keys={"Canvas","Surface","Ink","Muted","Line","Hover","Selected","Pinned","Accent","AccentText","Danger","Success","Warning","Shade"};
            string[] light={"#F4F6FA","#FFFFFF","#25334A","#64748B","#DCE3ED","#EDF2FA","#DFEAFF","#F0F5FF","#2864D6","#2864D6","#B42336","#287650","#996300","#F4F6FA"};
            string[] night={"#111318","#1B1F27","#E5EAF3","#A5B1C4","#343C49","#262E3B","#28436B","#1D2B40","#3068D1","#8DB8FF","#FF9C9F","#8DD4AC","#F0C775","#111318"};
            for(int i=0;i<keys.Length;i++)window.Resources[keys[i]]=Brush((dark?night:light)[i]);
            window.Resources["RowMinimum"]=current.Density=="Compact"?42.0:52.0;
            window.Resources["CellMargin"]=new Thickness(10,current.Density=="Compact"?8:12,14,current.Density=="Compact"?8:12);
            window.Resources[SystemColors.WindowBrushKey]=window.Resources["Surface"];window.Resources[SystemColors.WindowTextBrushKey]=window.Resources["Ink"];
            window.Resources[SystemColors.ControlBrushKey]=window.Resources["Surface"];window.Resources[SystemColors.ControlTextBrushKey]=window.Resources["Ink"];
            window.Resources[SystemColors.HighlightBrushKey]=window.Resources["Selected"];window.Resources[SystemColors.HighlightTextBrushKey]=window.Resources["Ink"];
            var image=(Border)window.FindName("BackgroundImage");var shade=(Border)window.FindName("BackgroundShade");
            BitmapSource source=null;
            if(!String.IsNullOrEmpty(current.Background))try{
                var file=new FileInfo(current.Background);
                if(cachedImage==null||cachedPath!=current.Background||!file.Exists||cachedWrite!=file.LastWriteTimeUtc.Ticks||cachedLength!=file.Length){
                    cachedImage=ReadImage(current.Background);cachedPath=current.Background;cachedWrite=file.LastWriteTimeUtc.Ticks;cachedLength=file.Length;
                }
                source=cachedImage;
            }catch(Exception ex){cachedImage=null;report("背景未载入，已使用纯色主题："+ex.Message);}
            else{cachedImage=null;cachedPath="";}
            // An ImageBrush paints the actual viewport without contributing the
            // bitmap's natural dimensions to WPF measure/arrange or scrolling.
            var wallpaper=new ImageBrush(source){Opacity=current.ImageOpacity,AlignmentX=AlignmentX.Center,AlignmentY=AlignmentY.Center,
                Stretch=current.Fit=="Fit"?Stretch.Uniform:current.Fit=="Center"?Stretch.None:Stretch.UniformToFill};
            wallpaper.Freeze();image.Background=wallpaper;
            shade.Opacity=source==null?0:current.ShadeOpacity;
            var surface=(SolidColorBrush)window.Resources["Surface"];var list=new SolidColorBrush(surface.Color){Opacity=source==null?1:current.ListOpacity};list.Freeze();window.Resources["ListSurface"]=list;
            // The picture is drawn once in root coordinates. Headers and row
            // states tint that same picture instead of replacing it with panels.
            bool hasWallpaper=source!=null;
            window.Resources["ChromeSurface"]=Overlay(surface,hasWallpaper?0.65:0);
            if(hasWallpaper)window.Resources["Muted"]=Brush(dark?"#D7E0EF":"#243248");
            window.Resources["HeaderSurface"]=Overlay(surface,hasWallpaper?0.18:1);
            window.Resources["RowPinned"]=Overlay((Brush)window.Resources["Pinned"],hasWallpaper?0.22:1);
            window.Resources["RowHover"]=Overlay((Brush)window.Resources["Hover"],hasWallpaper?0.28:1);
            window.Resources["RowSelected"]=Overlay((Brush)window.Resources["Selected"],hasWallpaper?0.55:1);
            TitleBar(window,dark);
        }
        public void Dispose(){if(disposed)return;disposed=true;SystemEvents.UserPreferenceChanged-=SystemChanged;window.SourceInitialized-=SourceInitialized;cachedImage=null;}
    }
}
