using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

public static class MockMagpie {
    delegate IntPtr WndProc(IntPtr h,uint m,IntPtr w,IntPtr l);
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct WC {public uint Style;public WndProc Proc;public int ClsExtra,WndExtra;public IntPtr Instance,Icon,Cursor,Background;public string Menu,Class;}
    [StructLayout(LayoutKind.Sequential)] struct MSG {public IntPtr Hwnd;public uint Message;public UIntPtr W;public IntPtr L;public uint Time;public int X,Y;public uint Private;}
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern ushort RegisterClass(ref WC wc);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr CreateWindowEx(uint ex,string cls,string name,uint style,int x,int y,int w,int h,IntPtr parent,IntPtr menu,IntPtr instance,IntPtr param);
    [DllImport("user32.dll")] static extern IntPtr DefWindowProc(IntPtr h,uint m,IntPtr w,IntPtr l);
    [DllImport("user32.dll")] static extern int GetMessage(out MSG msg,IntPtr h,uint min,uint max);
    [DllImport("user32.dll")] static extern bool TranslateMessage(ref MSG msg);
    [DllImport("user32.dll")] static extern IntPtr DispatchMessage(ref MSG msg);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr window);
    static WndProc callback=DefWindowProc;
    [STAThread] public static int Main(){
        Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);
        var wc=new WC {Class="Magpie_NotifyIcon",Proc=callback};RegisterClass(ref wc);
        var window=CreateWindowEx(0,wc.Class,"Isolated Magpie restart fixture",0,0,0,0,0,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
        uint quit=RegisterWindowMessage("WM_MAGPIE_QUIT");
        File.AppendAllText("lifecycle.log","start "+System.Diagnostics.Process.GetCurrentProcess().Id+Environment.NewLine);
        MSG msg;
        while(GetMessage(out msg,IntPtr.Zero,0,0)>0){
            if(msg.Message==quit){
                if(File.Exists("exit-write.json"))File.WriteAllText(Path.Combine("config","config.json"),File.ReadAllText("exit-write.json"),new UTF8Encoding(false));
                File.AppendAllText("lifecycle.log","normal quit"+Environment.NewLine);break;
            }
            TranslateMessage(ref msg);DispatchMessage(ref msg);
        }
        DestroyWindow(window);return 0;
    }
}
