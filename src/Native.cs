using System.Runtime.InteropServices;
using System.Text;

namespace Ostrovok;

/// <summary>Вызовы Windows API.</summary>
static unsafe class Native
{
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int W, H; }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLEND { public byte Op, Flags, Alpha, Format; }
    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAPINFO
    {
        public int Size, Width, Height; public short Planes, Bits;
        public int Compression, SizeImage, XP, YP, Used, Important, Colors;
    }
    [StructLayout(LayoutKind.Sequential)]
    public struct MEMORYSTATUSEX
    {
        public uint Length, Load; public ulong TotalPhys, AvailPhys, TotalPage, AvailPage, TotalVirt, AvailVirt, Ext;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DISPLAY_DEVICE
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Desc;
        public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }
    [StructLayout(LayoutKind.Sequential)]
    public struct WINDOWPOS { public IntPtr Hwnd, After; public int X, Y, Cx, Cy; public uint Flags; }

    public delegate bool EnumProc(IntPtr h, IntPtr l);

    [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO bi, uint usage, out IntPtr bits, IntPtr sec, uint off);
    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref POINT pos, ref SIZE size, IntPtr src, ref POINT srcPos, int key, ref BLEND blend, int flags);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLong(IntPtr h, int i, IntPtr v);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern IntPtr SetParent(IntPtr h, IntPtr p);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr p, IntPtr after, string cls, string name);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint t, out IntPtr res);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessage(string s);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool SystemParametersInfo(uint a, uint p, string v, uint f);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool SystemParametersInfo(uint a, uint p, StringBuilder v, uint f);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool EnumDisplayDevices(string dev, uint i, ref DISPLAY_DEVICE d, uint f);
    [DllImport("kernel32.dll")] public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32.dll")] public static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);

    public const int GWL_EXSTYLE = -20, GWL_OWNER = -8, GWL_STYLE = -16;
    public const int EX_TRANSPARENT = 0x20, EX_TOOL = 0x80, EX_LAYERED = 0x80000, EX_NOACTIVATE = 0x08000000, EX_TOPMOST = 8;

    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool LockWorkStation();
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, IntPtr extra);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [StructLayout(LayoutKind.Explicit, Size = 40)] struct INPUT { [FieldOffset(0)] public int Type; [FieldOffset(8)] public ushort Vk; [FieldOffset(10)] public ushort Scan; [FieldOffset(12)] public uint Flags; }
    [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] i, int size);

    public static void MediaKey(byte vk) { keybd_event(vk, 0, 1, IntPtr.Zero); keybd_event(vk, 0, 3, IntPtr.Zero); }
    public static IntPtr FindByTitle(string title)
    {
        IntPtr r = IntPtr.Zero; var sb = new StringBuilder(200); EnumWindows((h, _) => { if (!ClassOf(h).StartsWith("Chrome_WidgetWin")) return true; GetWindowText(h, sb, 200); if (sb.ToString() != title) return true; r = h; return false; }, IntPtr.Zero); return r;
    }
    /// <summary>Печатает текст туда, где стоит курсор. В остров и на рабочий стол не печатает.</summary>
    public static bool TypeText(string s)
    {
        var h = GetForegroundWindow(); if (h == IntPtr.Zero || !IsAppWindow(h)) return false; var l = new List<INPUT>();
        foreach (var c in s) { l.Add(new() { Type = 1, Scan = c, Flags = 4 }); l.Add(new() { Type = 1, Scan = c, Flags = 6 }); }
        return SendInput((uint)l.Count, l.ToArray(), Marshal.SizeOf<INPUT>()) == l.Count;
    }

    public static void AddEx(IntPtr h, int bits) => SetWindowLong(h, GWL_EXSTYLE, (IntPtr)(GetWindowLong(h, GWL_EXSTYLE).ToInt64() | (uint)bits));

    public static string ClassOf(IntPtr h) { var sb = new StringBuilder(128); GetClassName(h, sb, 128); return sb.ToString(); }

    static bool IsShell(IntPtr h)
    {
        var c = ClassOf(h);
        return c is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Windows.UI.Core.CoreWindow";
    }

    /// <summary>Игра или видео на весь основной экран.</summary>
    public static bool ForegroundIsFullscreen()
    {
        var h = GetForegroundWindow();
        if (h == IntPtr.Zero || IsShell(h) || !GetWindowRect(h, out var r)) return false;
        GetWindowThreadProcessId(h, out var pid);
        if (pid == Environment.ProcessId) return false;
        var b = Scr.Bounds;
        return r.L <= b.Left && r.T <= b.Top && r.R >= b.Right && r.B >= b.Bottom && !(IsZoomed(h) && r.T < b.Top);
    }
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);

    public static bool ForegroundIsMaximized()
    {
        var h = GetForegroundWindow();
        return h != IntPtr.Zero && !IsShell(h) && IsZoomed(h);
    }

    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    public static bool CursorPos(out POINT p) => GetCursorPos(out p);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int k);
    /// <summary>Нажата ли сейчас какая-нибудь кнопка мыши, даже в чужом окне.</summary>
    public static bool MouseDown => ((GetAsyncKeyState(1) | GetAsyncKeyState(2)) & 0x8000) != 0;
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int size);

    /// <summary>Обычное окно программы, которое сейчас действительно видно.</summary>
    public static bool IsAppWindow(IntPtr h)
    {
        if (!IsWindowVisible(h) || IsIconic(h) || IsShell(h) || (GetWindowLong(h, GWL_EXSTYLE).ToInt64() & (EX_TOOL | EX_NOACTIVATE | EX_TRANSPARENT)) != 0) return false;
        if (DwmGetWindowAttribute(h, 14, out var cloaked, 4) == 0 && cloaked != 0) return false;
        GetWindowThreadProcessId(h, out var pid); return pid != Environment.ProcessId && GetWindowRect(h, out var r) && r.R - r.L > 120 && r.B - r.T > 80 && r.R > -1000 && r.B > -1000;
    }
    static bool inApp = true;
    /// <summary>Пользователь в программе, а не на рабочем столе. Панель задач и сам остров ничего не меняют, пока видно окно программы.</summary>
    public static bool InApp()
    {
        var h = GetForegroundWindow();
        if (h != IntPtr.Zero && ClassOf(h) is "Progman" or "WorkerW") return inApp = false;
        if (h != IntPtr.Zero && IsAppWindow(h)) return inApp = true;
        if (!inApp) return false;
        bool any = false; EnumWindows((w, _) => { any = IsAppWindow(w) && (GetWindowLong(w, GWL_EXSTYLE).ToInt64() & EX_TOPMOST) == 0; return !any; }, IntPtr.Zero); return inApp = any;
    }

    static readonly HashSet<string> browsers = new(StringComparer.OrdinalIgnoreCase) { "chrome", "msedge", "firefox", "opera", "browser", "brave", "vivaldi", "avastbrowser", "chromium", "arc", "waterfox", "librewolf" };
    static IntPtr lastApp; static int browserPid; static bool isBrowser;
    /// <summary>Мышь на полосе вкладок браузера, и эта полоса находится там же, где остров.</summary>
    public static bool OverBrowserTabs(bool was)
    {
        var h = GetForegroundWindow(); GetWindowThreadProcessId(h, out var pid); if (pid == Environment.ProcessId) { h = lastApp; GetWindowThreadProcessId(h, out pid); } else lastApp = h;
        if (h == IntPtr.Zero || pid == 0 || !GetCursorPos(out var p)) return false;
        if (pid != browserPid) { browserPid = pid; try { using var pr = System.Diagnostics.Process.GetProcessById(pid); isBrowser = browsers.Contains(pr.ProcessName); } catch { isBrowser = false; } }
        if (!isBrowser || !IsAppWindow(h) || !GetWindowRect(h, out var r)) return false;
        double k = GetDpiForWindow(h) / 96.0; int top = Math.Max(r.T, Scr.Bounds.Top);
        return top < 110 * k && p.X >= r.L && p.X < r.R && p.Y >= top && p.Y < top + (IsZoomed(h) ? 42 : 48) * k + (was ? 12 * k : 0);
    }

    public static void MinimizeAll(bool restore = false)
    {
        var tray = FindWindow("Shell_TrayWnd", null);
        if (tray != IntPtr.Zero) PostMessage(tray, 0x111, restore ? 416 : 419, IntPtr.Zero);
    }

    /// <summary>Окно позади значков рабочего стола, куда кладутся живые обои.</summary>
    public static IntPtr WallpaperHost()
    {
        var progman = FindWindow("Progman", null);
        SendMessageTimeout(progman, 0x052C, 0xD, 1, 0, 1000, out _);
        IntPtr host = IntPtr.Zero;
        EnumWindows((h, _) =>
        {
            if (FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero && ClassOf(h) == "WorkerW")
                host = FindWindowEx(IntPtr.Zero, h, "WorkerW", null);
            return true;
        }, IntPtr.Zero);
        if (host == IntPtr.Zero) host = FindWindowEx(progman, IntPtr.Zero, "WorkerW", null); // Windows 11 24H2
        return host == IntPtr.Zero ? progman : host;
    }

    [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
    /// <summary>Окно со значками рабочего стола. После запуска живых обоев это уже не Progman, а отдельный WorkerW.</summary>
    public static IntPtr DesktopHost()
    {
        var r = FindWindow("Progman", null); if (FindWindowEx(r, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) return r;
        EnumWindows((h, _) => { if (FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null) == IntPtr.Zero) return true; r = h; return false; }, IntPtr.Zero); return r;
    }

    public static string GetWallpaper() { var sb = new StringBuilder(520); SystemParametersInfo(0x73, 520, sb, 0); return sb.ToString(); }
    public static void SetWallpaper(string path) => SystemParametersInfo(0x14, 0, path, 3);
}

/// <summary>Общая громкость Windows.</summary>
static class Volume
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator { }
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumerator { int EnumEndpoints(int f, int s, out IntPtr c); int GetDefault(int flow, int role, out IDevice d); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice { int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEndpoint
    {
        int A(IntPtr p); int B(IntPtr p); int C(out uint n); int D(float f, ref Guid g);
        int SetScalar(float f, ref Guid g); int E(out float f); int GetScalar(out float f);
    }
    // Общий для всей программы: два класса с одним номером COM не различает
    public static object NewEnumerator() => new Enumerator();
    static IEndpoint Get()
    {
        try
        {
            ((IEnumerator)new Enumerator()).GetDefault(0, 1, out var d);
            var id = typeof(IEndpoint).GUID;
            d.Activate(ref id, 23, IntPtr.Zero, out var o);
            return (IEndpoint)o;
        }
        catch { return null; }
    }
    public static double Value
    {
        get { try { float f = 0; Get()?.GetScalar(out f); return f; } catch { return 0; } }
        set { try { var g = Guid.Empty; Get()?.SetScalar((float)Math.Clamp(value, 0, 1), ref g); } catch { } }
    }
}
