using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MagpieProfileTool {
    internal static class ApplicationLauncher {
        internal static string Unavailable(ProfileEntry entry) {
            if (entry == null) return "请选择一个应用";
            if (entry.Packaged) return "此项是商店应用标识，不能作为 EXE 路径启动";
            try {
                string file = entry.Path;
                if (String.IsNullOrWhiteSpace(file) || file.IndexOfAny(new[]{'*','?','"'}) >= 0 ||
                    (!Path.IsPathRooted(file) || Path.GetPathRoot(file).Length < 3) || !String.Equals(Path.GetExtension(file), ".exe", StringComparison.OrdinalIgnoreCase))
                    return "程序路径须为完整、明确的 EXE 文件路径";
                if (!File.Exists(file)) return "程序文件不存在，请检查程序路径";
                return null;
            } catch { return "程序路径无效"; }
        }
        internal static ProcessStartInfo Prepare(ProfileEntry entry) {
            string reason = Unavailable(entry);
            if (reason != null) throw new InvalidOperationException(reason);
            return new ProcessStartInfo(entry.Path) { WorkingDirectory = Path.GetDirectoryName(entry.Path), UseShellExecute = true };
        }
    }

    // Shell extraction runs on a background STA, never on the WPF dispatcher.
    internal sealed class ApplicationIcons : IDisposable {
        readonly BlockingCollection<Action> queue = new BlockingCollection<Action>();
        readonly Dictionary<string,ImageSource> cache = new Dictionary<string,ImageSource>(StringComparer.OrdinalIgnoreCase);
        volatile bool disposed;
        internal static readonly ImageSource Fallback = MakeFallback();
        internal ApplicationIcons() {
            var worker = new Thread(delegate() { foreach (var action in queue.GetConsumingEnumerable()) action(); });
            worker.Name = "Application icons"; worker.IsBackground = true; worker.SetApartmentState(ApartmentState.STA); worker.Start();
        }
        static ImageSource MakeFallback() {
            var drawing = new DrawingGroup();
            using (var dc = drawing.Open()) {
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(226,235,250)), new Pen(new SolidColorBrush(Color.FromRgb(125,151,192)),1), new Rect(2,3,26,24),4,4);
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(93,134,199)),null,new Rect(6,7,18,4),1,1);
                dc.DrawRectangle(Brushes.White,null,new Rect(6,15,7,7));
                dc.DrawRectangle(Brushes.White,null,new Rect(17,15,7,7));
            }
            drawing.Freeze(); var image = new DrawingImage(drawing); image.Freeze(); return image;
        }
        internal Task<ImageSource> Load(string path, bool packaged) {
            var result = new TaskCompletionSource<ImageSource>();
            if (disposed) { result.SetResult(Fallback); return result.Task; }
            lock(queue) {
            if(disposed){result.SetResult(Fallback);return result.Task;}
            queue.Add(delegate {
                try {
                    string identity = packaged ? "shell:AppsFolder\\" + path : path;
                    string stamp = packaged ? "" : File.GetLastWriteTimeUtc(path).Ticks.ToString();
                    string key = identity + "|" + stamp;
                    ImageSource value;
                    if (!cache.TryGetValue(key,out value)) {
                        value = Extract(identity);
                        if (cache.Count >= 512) cache.Clear();
                        // Failures may be temporary; allow a later page visit to retry.
                        if (value != null) cache[key] = value;
                    }
                    result.SetResult(value ?? Fallback);
                } catch { result.SetResult(Fallback); }
            });
            }
            return result.Task;
        }
        internal static ImageSource Extract(string parsingName) {
            IShellItemImageFactory factory = null; IntPtr bitmap = IntPtr.Zero;
            try {
                Guid iid = typeof(IShellItemImageFactory).GUID;
                if (SHCreateItemFromParsingName(parsingName,IntPtr.Zero,ref iid,out factory) != 0 || factory == null) return null;
                if (factory.GetImage(new NativeSize { Width=48, Height=48 }, 4, out bitmap) != 0 || bitmap == IntPtr.Zero) return null;
                var source = Imaging.CreateBitmapSourceFromHBitmap(bitmap,IntPtr.Zero,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                source.Freeze(); return source;
            } catch { return null; }
            finally { if (bitmap != IntPtr.Zero) DeleteObject(bitmap); if (factory != null) Marshal.ReleaseComObject(factory); }
        }
        public void Dispose() { lock(queue) { if(disposed)return; disposed=true; queue.CompleteAdding(); } }
        [StructLayout(LayoutKind.Sequential)] struct NativeSize { public int Width,Height; }
        [ComImport,Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory { [PreserveSig] int GetImage(NativeSize size,uint flags,out IntPtr bitmap); }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,PreserveSig=true)]
        static extern int SHCreateItemFromParsingName(string name,IntPtr context,ref Guid iid,[MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory result);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr value);
    }
}
