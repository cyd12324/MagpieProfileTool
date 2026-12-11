using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace MagpieProfileTool {
    public sealed class TargetProcess {
        public int Id; public string Exe; public long StartTicks; public bool Elevated;
    }
    public static class ProcessControl {
        const uint QueryLimited = 0x1000;
        delegate bool EnumProc(IntPtr hwnd, IntPtr param);
        [DllImport("kernel32.dll", SetLastError=true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll", SetLastError=true, CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder name, ref int size);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("advapi32.dll", SetLastError=true)] static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
        [DllImport("advapi32.dll", SetLastError=true)] static extern bool GetTokenInformation(IntPtr token, int info, out int value, int size, out int returned);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback, IntPtr param);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder value, int size);
        [DllImport("user32.dll", SetLastError=true)] static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr w, IntPtr l);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string name);
        public static string Executable(int pid) {
            IntPtr h = OpenProcess(QueryLimited, false, pid); if (h == IntPtr.Zero) return null;
            try { int size=32768; var value=new StringBuilder(size); return QueryFullProcessImageName(h,0,value,ref size) ? value.ToString() : null; }
            finally { CloseHandle(h); }
        }
        static bool Elevated(int pid) {
            IntPtr h=OpenProcess(QueryLimited,false,pid), token;
            if (h==IntPtr.Zero) return false;
            try {
                if (!OpenProcessToken(h,8,out token)) return false;
                try { int value, returned; return GetTokenInformation(token,20,out value,4,out returned) && value != 0; }
                finally { CloseHandle(token); }
            } finally { CloseHandle(h); }
        }
        public static List<TargetProcess> Find(string exe) {
            var result=new List<TargetProcess>();
            foreach (var p in Process.GetProcessesByName("Magpie")) {
                try {
                    string path=Executable(p.Id);
                    if (path==null) throw new UnauthorizedAccessException("无法确认运行中的 Magpie 路径。请以相同权限运行工具，或手动退出 Magpie。");
                    if (String.IsNullOrEmpty(exe) || String.Equals(Path.GetFullPath(path),Path.GetFullPath(exe),StringComparison.OrdinalIgnoreCase))
                        result.Add(new TargetProcess {Id=p.Id,Exe=path,StartTicks=p.StartTime.ToUniversalTime().Ticks,Elevated=Elevated(p.Id)});
                } catch (InvalidOperationException) { }
                finally { p.Dispose(); }
            }
            return result;
        }
        public static bool IsAlive(TargetProcess p) {
            try { using(var process=Process.GetProcessById(p.Id)) return !process.HasExited && process.StartTime.ToUniversalTime().Ticks==p.StartTicks; }
            catch(ArgumentException) {return false;} catch(InvalidOperationException) {return false;}
        }
        public static void RequestExit(TargetProcess target) {
            if (!IsAlive(target)) return;
            string path=Executable(target.Id);
            if (path==null || !String.Equals(path,target.Exe,StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("目标进程身份已变化，已停止退出操作。");
            var windows=new List<IntPtr>();
            EnumWindows(delegate(IntPtr h, IntPtr unused) {
                uint pid; GetWindowThreadProcessId(h,out pid);
                if (pid==target.Id) {
                    var cls=new StringBuilder(256); GetClassName(h,cls,cls.Capacity);
                    if(cls.ToString()=="Magpie_Main" || cls.ToString()=="Magpie_NotifyIcon") windows.Add(h);
                }
                return true;
            },IntPtr.Zero);
            IntPtr hotkey=IntPtr.Zero;
            while ((hotkey=FindWindowEx(new IntPtr(-3),hotkey,"Magpie_Hotkey",null))!=IntPtr.Zero) {
                uint pid; GetWindowThreadProcessId(hotkey,out pid); if(pid==target.Id) windows.Add(hotkey);
            }
            if(windows.Count==0) throw new InvalidOperationException("未找到 Magpie 的退出消息窗口。请手动从托盘退出后再保存。");
            uint message=RegisterWindowMessage("WM_MAGPIE_QUIT"); int error=0;
            foreach(var window in windows) {
                if(PostMessage(window,message,IntPtr.Zero,IntPtr.Zero)) return;
                error=Marshal.GetLastWin32Error();
            }
            throw new Win32Exception(error,"无法请求 Magpie 正常退出。");
        }
        public static async Task StopAsync(string exe, Action<string> progress) {
            foreach(var target in Find(exe)) {
                progress("正在请求 Magpie 正常退出…");
                bool needsElevation=false;
                try { RequestExit(target); }
                catch(Win32Exception ex) {
                    if(ex.NativeErrorCode!=5) throw;
                    needsElevation=true;
                }
                if(needsElevation) {
                    progress("Magpie 以管理员权限运行，等待系统权限确认…");
                    var start=new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName) {
                        UseShellExecute=true,Verb="runas",Arguments="--quit-only " + target.Id + " " + target.StartTicks + " " + Convert.ToBase64String(Encoding.UTF8.GetBytes(target.Exe)),
                        WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory
                    };
                    using(var helper=Process.Start(start)) {
                        await Task.Run(delegate {helper.WaitForExit();});
                        if(helper.ExitCode!=0) throw new InvalidOperationException("管理员退出请求未完成。未写入配置，可手动退出后重试。");
                    }
                }
                var watch=Stopwatch.StartNew();
                while(IsAlive(target) && watch.ElapsedMilliseconds<15000) {await Task.Delay(120);}
                if(IsAlive(target)) throw new TimeoutException("Magpie 在 15 秒内未退出。没有强制结束或写入配置，请手动退出后重试。");
            }
            if(Find(exe).Count>0) throw new InvalidOperationException("检测到 Magpie 重新启动，未写入配置。");
        }
        public static async Task StartAsync(string exe, bool elevated) {
            if(!File.Exists(exe) || !String.Equals(Path.GetFileName(exe),"Magpie.exe",StringComparison.OrdinalIgnoreCase)) throw new FileNotFoundException("请选择有效的 Magpie.exe。",exe);
            if(Find(exe).Count>0) return;
            using(var started=Process.Start(new ProcessStartInfo(exe) {WorkingDirectory=Path.GetDirectoryName(exe),UseShellExecute=true,Verb=elevated?"runas":"open"})) { }
            var watch=Stopwatch.StartNew(); long firstSeen=-1;
            while(watch.ElapsedMilliseconds<12000) {
                if(Find(exe).Count>0) { if(firstSeen<0) firstSeen=watch.ElapsedMilliseconds; if(watch.ElapsedMilliseconds-firstSeen>1000) return; }
                else firstSeen=-1;
                await Task.Delay(180);
            }
            throw new InvalidOperationException("配置已保存，但未确认 Magpie 稳定启动。请检查系统权限提示或手动启动。");
        }
        public static string ResolveConfig(string exe) {
            if(String.IsNullOrEmpty(exe) || !File.Exists(exe)) return null;
            string portable=Path.Combine(Path.GetDirectoryName(exe),"config","config.json");
            if(File.Exists(portable)) return Path.GetFullPath(portable);
            string log=Path.Combine(Path.GetDirectoryName(exe),"logs","magpie.log");
            if(!File.Exists(log)) return null;
            string candidate=null;
            using(var stream=new FileStream(log,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
            using(var reader=new StreamReader(stream,Encoding.UTF8)) {
                string line;
                while((line=reader.ReadLine())!=null) {
                    if(line.Contains("便携模式:")) candidate=null;
                    var match=System.Text.RegularExpressions.Regex.Match(line,@"(?:读取|写入)文本文件: (.+[\\/]config(?:[\\/]v\d+)?[\\/]config\.json)(?:\.new)?\s*$");
                    if(match.Success) candidate=match.Groups[1].Value.Trim();
                }
            }
            string userRoot=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Magpie","config")+Path.DirectorySeparatorChar;
            if(candidate!=null && Path.GetFullPath(candidate).StartsWith(userRoot,StringComparison.OrdinalIgnoreCase) && File.Exists(candidate)) return Path.GetFullPath(candidate);
            return null;
        }
        public static void ValidateBinding(string exe, string config) {
            if(!File.Exists(exe)) throw new FileNotFoundException("请先选择 Magpie.exe。",exe);
            string active=ResolveConfig(exe);
            if(active==null || !String.Equals(active,Path.GetFullPath(config),StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("当前编辑文件未被确认为所选 Magpie 的实际配置。请在“切换配置”中选择当前使用项，或仅保存后自行启动。");
        }
        public static void Reveal(ProfileEntry entry) {
            if(entry.Packaged) throw new InvalidOperationException("这是商店应用的 AUMID，不是 EXE 文件路径。可右键复制应用标识。");
            if(!Path.IsPathRooted(entry.Path) || !File.Exists(entry.Path)) throw new FileNotFoundException("文件不存在或已移动："+entry.Path);
            string full=Path.GetFullPath(entry.Path);
            if(full.Contains('"')) throw new InvalidDataException("文件路径无效。");
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),"/select,\""+full+"\"") {UseShellExecute=true});
        }
    }
    public interface IRestartHost {
        bool Running { get; }
        Task Stop(); Task Start(); void Validate();
    }
    public sealed class RestartCoordinator {
        public static async Task<string> Run(EditSession session, IRestartHost host, Action<string> progress) {
            host.Validate(); session.CheckPinsUnchanged();
            // Preflight parsing before asking the running application to exit.
            ConfigDocument.Read(session.Document.FilePath);
            if(host.Running) {progress("正在退出 Magpie…"); await host.Stop();}
            host.Validate();
            if(host.Running) throw new InvalidOperationException("Magpie 尚未退出，未写入配置。");
            progress("正在合并最新配置并保存…");
            string backup=session.Save(delegate{return host.Running;});
            progress("配置调整已保存，正在启动 Magpie…");
            await host.Start(); return backup;
        }
    }
    public sealed class MagpieHost : IRestartHost {
        readonly string exe,config; readonly bool elevated; readonly Action<string> progress;
        public MagpieHost(string exe,string config,Action<string> progress) {this.exe=exe;this.config=config;this.progress=progress;elevated=ProcessControl.Find(exe).Any(p=>p.Elevated);}
        public bool Running {get{return ProcessControl.Find(exe).Count>0;}}
        public void Validate(){ProcessControl.ValidateBinding(exe,config);}
        public Task Stop(){return ProcessControl.StopAsync(exe,progress);}
        public Task Start(){return ProcessControl.StartAsync(exe,elevated);}
    }
}
