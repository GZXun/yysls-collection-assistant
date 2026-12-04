using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

internal static class Game
{
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd,StringBuilder text,int capacity);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hwnd, ref Point point);
    [DllImport("user32.dll")] internal static extern bool SetProcessDPIAware();
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access,bool inherit,int pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("advapi32.dll")] static extern bool OpenProcessToken(IntPtr process,uint access,out IntPtr token);
    [DllImport("advapi32.dll")] static extern bool GetTokenInformation(IntPtr token,int kind,out int elevated,int size,out int returned);
    internal static bool NeedsElevation(int pid)
    {
        using(var user=WindowsIdentity.GetCurrent())
            if(new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator)) return false;
        IntPtr process=OpenProcess(0x1000,false,pid); // PROCESS_QUERY_LIMITED_INFORMATION
        if(process==IntPtr.Zero) return false;
        try {
            IntPtr token;
            if(!OpenProcessToken(process,8,out token)) return false;
            try {
                int elevated,returned;
                return GetTokenInformation(token,20,out elevated,sizeof(int),out returned) && elevated!=0;
            } finally {CloseHandle(token);}
        } finally {CloseHandle(process);}
    }
    internal static bool NeedsElevation(IntPtr hwnd)
    {
        int pid; GetWindowThreadProcessId(hwnd,out pid); return pid>0 && NeedsElevation(pid);
    }
    [StructLayout(LayoutKind.Sequential)] struct KeyData { public ushort vk, scan; public uint flags, time; public UIntPtr extra; }
    [StructLayout(LayoutKind.Sequential)] struct MouseData { public int x,y; public uint data,flags,time; public UIntPtr extra; }
    [StructLayout(LayoutKind.Explicit)] struct InputData { [FieldOffset(0)] public KeyData key; [FieldOffset(0)] public MouseData mouse; }
    [StructLayout(LayoutKind.Sequential)] struct Input { public uint type; public InputData data; }
    [DllImport("user32.dll")] static extern uint SendInput(uint count, Input[] events, int size);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint key, uint map);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);

    internal static IntPtr Foreground()
    {
        string detail;
        return Foreground(out detail);
    }
    internal static IntPtr Foreground(out string detail)
    {
        return MatchWindow(GetForegroundWindow(),out detail);
    }
    internal static IntPtr MatchWindow(IntPtr hwnd,out string detail)
    {
        detail="Windows 暂未返回前台窗口";
        if(hwnd==IntPtr.Zero) return IntPtr.Zero;
        int pid;
        GetWindowThreadProcessId(hwnd, out pid);
        if (pid == 0) return IntPtr.Zero;
        string name=null;
        try { using(var p=Process.GetProcessById(pid)) name=p.ProcessName; }
        catch(ArgumentException) {return IntPtr.Zero;}
        catch(InvalidOperationException) { }
        catch(System.ComponentModel.Win32Exception) { }
        if(String.Equals(name,"yysls",StringComparison.OrdinalIgnoreCase)) {
            detail="yysls.exe"; return hwnd;
        }
        detail=String.IsNullOrEmpty(name) ? "无法读取前台进程名（PID "+pid+"）" : "当前前台进程："+name+".exe";
        // Some desktop sessions expose the window title and PID but restrict process queries.
        if(String.IsNullOrEmpty(name)) {
            var title=new StringBuilder(128);
            GetWindowText(hwnd,title,title.Capacity);
            if(title.ToString().Trim()=="燕云十六声") {
                detail="燕云十六声（按窗口标题识别）"; return hwnd;
            }
        }
        return IntPtr.Zero;
    }
    internal static void Guard(IntPtr hwnd)
    {
        if (hwnd==IntPtr.Zero || Foreground()!=hwnd) throw new FocusChanged();
    }
    internal static Rectangle Area(IntPtr hwnd, bool left)
    {
        Guard(hwnd);
        Rect r; Point p=new Point();
        if (!GetClientRect(hwnd,out r) || !ClientToScreen(hwnd,ref p) || r.Right<3 || r.Bottom<1) throw new FocusChanged();
        return new Rectangle(p.X,p.Y,left ? r.Right/3 : r.Right,r.Bottom);
    }
    internal static Bitmap Capture(Rectangle area)
    {
        var bmp=new Bitmap(area.Width,area.Height,PixelFormat.Format32bppArgb);
        try { using(var g=Graphics.FromImage(bmp)) g.CopyFromScreen(area.Location,Point.Empty,area.Size); return bmp; }
        catch { bmp.Dispose(); throw; }
    }
    internal static OcrEngine Chinese()
    {
        var engine=OcrEngine.TryCreateFromLanguage(new Language("zh-Hans-CN"));
        if(engine==null) throw new InvalidOperationException("请在 Windows 设置的“语言和区域”中安装简体中文的文字识别功能，然后重新打开助手。");
        return engine;
    }
    internal static async Task<OcrResult> Read(OcrEngine engine, Bitmap bmp, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var bits=bmp.LockBits(new Rectangle(Point.Empty,bmp.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        byte[] bytes;
        try {
            bytes=new byte[bmp.Width*bmp.Height*4];
            for (int y=0;y<bmp.Height;y++) Marshal.Copy(IntPtr.Add(bits.Scan0,y*bits.Stride),bytes,y*bmp.Width*4,bmp.Width*4);
        } finally { bmp.UnlockBits(bits); }
        using(var image=SoftwareBitmap.CreateCopyFromBuffer(bytes.AsBuffer(),BitmapPixelFormat.Bgra8,bmp.Width,bmp.Height,BitmapAlphaMode.Ignore))
            return await engine.RecognizeAsync(image).AsTask(token);
    }
    internal static Rectangle ReportArea(Rectangle left)
    {
        return new Rectangle(left.X,left.Y+left.Height/3,Math.Max(1,left.Width*3/5),Math.Max(1,left.Height/2));
    }
    internal static async Task<List<PickupLine>> LeftReport(IntPtr hwnd,OcrEngine engine,PickupReader reader,CancellationToken token)
    {
        using(var bmp=Capture(ReportArea(Area(hwnd,true)))) {
            var result=await Read(engine,bmp,token);
            Guard(hwnd);
            return reader.Frame(result,bmp);
        }
    }
    internal static string Compact(string s) { return String.Concat((s??"").Where(c=>!Char.IsWhiteSpace(c))); }
    static void Send(IntPtr hwnd,Input a,Input b)
    {
        Guard(hwnd);
        if (SendInput(2,new[]{a,b},Marshal.SizeOf(typeof(Input)))!=2)
            throw new InvalidOperationException("Windows 未能发送输入。请确认游戏与助手的运行权限相同。");
    }
    internal static void Key(IntPtr hwnd,char c)
    {
        ushort scan=(ushort)MapVirtualKey(Char.ToUpperInvariant(c),0);
        var down=new Input {type=1};
        down.data.key.scan=scan; down.data.key.flags=8;
        var up=down; up.data.key.flags|=2;
        Send(hwnd,down,up);
    }
    static Input BoundInput(Binding binding,bool release)
    {
        var input=new Input();
        if(binding.Mouse!=System.Windows.Forms.MouseButtons.None) {
            switch(binding.Mouse) {
                case System.Windows.Forms.MouseButtons.Left: input.data.mouse.flags=release?4u:2u;break;
                case System.Windows.Forms.MouseButtons.Right: input.data.mouse.flags=release?16u:8u;break;
                case System.Windows.Forms.MouseButtons.Middle: input.data.mouse.flags=release?64u:32u;break;
                default:
                    input.data.mouse.flags=release?256u:128u;
                    input.data.mouse.data=binding.Mouse==System.Windows.Forms.MouseButtons.XButton1?1u:2u;
                    break;
            }
        } else {
            input.type=1;
            if(binding.Scan!=0 && binding.Vk!=(int)System.Windows.Forms.Keys.Pause) {
                input.data.key.scan=(ushort)binding.Scan;
                input.data.key.flags=8;
            } else input.data.key.vk=(ushort)binding.Vk;
            if(binding.Extended) input.data.key.flags|=1;
            if(release) input.data.key.flags|=2;
        }
        return input;
    }
    static void SendBound(Binding binding,bool release)
    {
        if(SendInput(1,new[]{BoundInput(binding,release)},Marshal.SizeOf(typeof(Input)))!=1)
            throw new InvalidOperationException("Windows 未能发送"+binding.Label+"的"+(release?"松开":"按下")+"事件。请检查游戏与助手的运行权限是否相同。");
    }
    internal static Task Tap(IntPtr hwnd,Binding binding,CancellationToken token)
    {
        return Task.Run(delegate {
            token.ThrowIfCancellationRequested();
            Guard(hwnd);
            SendBound(binding,false);
            try { token.WaitHandle.WaitOne(100); }
            finally { SendBound(binding,true); }
            token.ThrowIfCancellationRequested();
        },token);
    }
    internal static void Click(IntPtr hwnd,Point p)
    {
        Guard(hwnd);
        if(!SetCursorPos(p.X,p.Y)) throw new InvalidOperationException("无法移动鼠标。");
        var down=new Input(); down.data.mouse.flags=2;
        var up=down; up.data.mouse.flags=4; Send(hwnd,down,up);
    }
}
internal sealed class FocusChanged : Exception {}
