using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Ostrovok;

/// <summary>Обычная панель задач Windows: спрятать и обязательно вернуть.</summary>
static class Taskbar
{
    [StructLayout(LayoutKind.Sequential)] struct BAR { public int Size; public IntPtr Hwnd; public uint Msg, Edge; public Native.RECT Rc; public IntPtr L; }
    [DllImport("shell32.dll")] static extern IntPtr SHAppBarMessage(uint m, ref BAR d); [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    static IntPtr Main => Native.FindWindow("Shell_TrayWnd", null); static BAR New() => new() { Size = Marshal.SizeOf<BAR>(), Hwnd = Main };
    static IEnumerable<IntPtr> All() { if (Main != IntPtr.Zero) yield return Main; for (var h = Native.FindWindowEx(0, 0, "Shell_SecondaryTrayWnd", null); h != IntPtr.Zero; h = Native.FindWindowEx(0, h, "Shell_SecondaryTrayWnd", null)) yield return h; }
    public static int State { get { var b = New(); return (int)SHAppBarMessage(4, ref b); } set { var b = New(); b.L = value; SHAppBarMessage(10, ref b); } }
    public static bool Hidden => Main != IntPtr.Zero && !IsWindowVisible(Main);
    static Process guard; public static bool Off; static DateTime peek;
    public static void Hide()
    {
        if (Main == IntPtr.Zero) return; if (!Off) { Off = true; if (Settings.S.DockOld < 0) { Settings.S.DockOld = State; Settings.SaveNow(); } Guard(); State = Settings.S.DockOld | 1; } foreach (var h in All()) Native.ShowWindow(h, 0);
    }
    /// <summary>Отдельный маленький сторож: если Островок закроется с ошибкой, он вернёт панель Windows.</summary>
    static void Guard() { try { if (guard is { HasExited: false }) return; guard = Process.Start(new ProcessStartInfo(Environment.ProcessPath, $"--guard {Environment.ProcessId} {Settings.S.DockOld}") { UseShellExecute = false }); } catch (Exception e) { Program.Log("guard: " + e.Message); } }
    public static void Watch(int pid, int old) { try { using var p = Process.GetProcessById(pid); p.WaitForExit(); } catch { } Thread.Sleep(300); Restore(old); }
    static void Restore(int old) { for (int i = 0; i < 20 && Main == IntPtr.Zero; i++) Thread.Sleep(500); State = Math.Max(0, old); foreach (var h in All()) Native.ShowWindow(h, 5); }
    public static void Show() { peek = default; if (!Off && Settings.S.DockOld < 0) return; Off = false; Restore(Settings.S.DockOld); Settings.S.DockOld = -1; Settings.SaveNow(); try { if (guard is { HasExited: false }) guard.Kill(); } catch { } guard = null; }
    /// <summary>Показывает панель Windows на несколько секунд: там часы и значки программ.</summary>
    public static void Peek() { peek = DateTime.Now.AddSeconds(12); State = Settings.S.DockOld & ~1; foreach (var h in All()) Native.ShowWindow(h, 5); }
    public static bool Peeking => DateTime.Now < peek;
    public static void Tick() { if (!Off || Peeking) return; if (peek != default) { peek = default; State = Settings.S.DockOld | 1; } if (Main != IntPtr.Zero && IsWindowVisible(Main)) foreach (var h in All()) Native.ShowWindow(h, 0); if (guard is { HasExited: true }) { guard = null; Guard(); } }
    public static void Reserve(IntPtr h, int px, bool on) { var b = new BAR { Size = Marshal.SizeOf<BAR>(), Hwnd = h, Edge = 3, Msg = 0x8001 }; if (!on) { SHAppBarMessage(1, ref b); return; } SHAppBarMessage(0, ref b); var s = Scr.Bounds; b.Rc = new() { L = s.Left, R = s.Right, B = s.Bottom, T = s.Bottom - px }; SHAppBarMessage(2, ref b); b.Rc.T = b.Rc.B - px; SHAppBarMessage(3, ref b); }
}

/// <summary>Значки и окна программ.</summary>
static class Shell
{
    [StructLayout(LayoutKind.Sequential)] struct PKEY { public Guid F; public int P; } [StructLayout(LayoutKind.Explicit, Size = 24)] struct PV { [FieldOffset(0)] public ushort T; [FieldOffset(8)] public IntPtr P; }
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IStore { [PreserveSig] int Count(out int n); [PreserveSig] int At(int i, out PKEY k); [PreserveSig] int Get(ref PKEY k, out PV v); }
    [ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IImage { [PreserveSig] int Get(Native.SIZE s, int flags, out IntPtr bmp); }
    [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid iid, out IStore s); [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHGetPropertyStoreFromParsingName(string p, IntPtr bc, int flags, ref Guid iid, out IStore s); [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string p, IntPtr bc, ref Guid iid, out IImage o); [DllImport("ole32.dll")] static extern int PropVariantClear(ref PV v);
    [StructLayout(LayoutKind.Sequential)] struct DIB { public int Type, W, H, Stride; public ushort Planes, Bpp; public IntPtr Bits; public int HSize, HW, HH; public ushort HPlanes, HBits; public int Comp, Img, X, Y, Used, Imp, M1, M2, M3; public IntPtr Sec; public int Off; } [DllImport("gdi32.dll", EntryPoint = "GetObjectW")] static extern int GetObject(IntPtr h, int n, ref DIB d);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n); [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h); [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h); [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int size); [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint a, bool i, int pid); [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h); [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int f, StringBuilder s, ref int n); [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h, Native.EnumProc p, IntPtr l);
    static string Aumid(IStore s) { if (s == null) return null; var k = new PKEY { F = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), P = 5 }; if (s.Get(ref k, out var v) != 0) return null; try { return v.T == 31 ? Marshal.PtrToStringUni(v.P) : null; } finally { PropVariantClear(ref v); Marshal.ReleaseComObject(s); } }
    public static string FileId(string path) { try { var g = typeof(IStore).GUID; return SHGetPropertyStoreFromParsingName(path, 0, 0, ref g, out var s) == 0 ? Aumid(s) : null; } catch { return null; } }
    static string WindowId(IntPtr h) { try { var g = typeof(IStore).GUID; return SHGetPropertyStoreForWindow(h, ref g, out var s) == 0 ? Aumid(s) : null; } catch { return null; } }
    static string Exe(int pid) { var h = OpenProcess(0x1000, false, pid); if (h == IntPtr.Zero) return ""; try { var b = new StringBuilder(600); int n = 600; return QueryFullProcessImageName(h, 0, b, ref n) ? b.ToString() : ""; } finally { CloseHandle(h); } }
    public record Win(IntPtr H, string Title, string Exe, string Id); static readonly Dictionary<IntPtr, (int Pid, string Exe, string Id)> known = new();
    public static string TitleOf(IntPtr h) { var t = new StringBuilder(200); GetWindowText(h, t, 200); return t.ToString(); }
    /// <summary>Окна, которые Windows показала бы на панели задач.</summary>
    public static List<Win> Windows()
    {
        var l = new List<Win>(); var seen = new HashSet<IntPtr>();
        Native.EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h)) return true; long ex = Native.GetWindowLong(h, Native.GWL_EXSTYLE).ToInt64(); bool app = (ex & 0x40000) != 0; if (!app && ((ex & (Native.EX_TOOL | Native.EX_NOACTIVATE)) != 0 || Native.GetWindow(h, 4) != IntPtr.Zero)) return true; if (DwmGetWindowAttribute(h, 14, out var c, 4) == 0 && c != 0) return true; var cls = Native.ClassOf(h); if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Windows.UI.Core.CoreWindow") return true;
            var title = TitleOf(h); if (title == "") return true; Native.GetWindowThreadProcessId(h, out var pid); if (pid == Environment.ProcessId) return true; seen.Add(h);
            if (!known.TryGetValue(h, out var k) || k.Pid != pid || (cls == "ApplicationFrameWindow" && k.Exe.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))) { int real = pid; if (cls == "ApplicationFrameWindow") EnumChildWindows(h, (q, _) => { Native.GetWindowThreadProcessId(q, out var p2); if (p2 == pid) return true; real = p2; return false; }, 0); known[h] = k = (pid, Exe(real), WindowId(h)); }
            l.Add(new(h, title, k.Exe, k.Id)); return true;
        }, IntPtr.Zero); foreach (var h in known.Keys.Where(h => !seen.Contains(h)).ToList()) known.Remove(h); return l;
    }
    static readonly System.Collections.Concurrent.BlockingCollection<Action> jobs = new(); static Thread worker;
    /// <summary>Медленная работа со значками и ярлыками идёт отдельно, чтобы остров не замирал.</summary>
    public static void Later(Action a) { jobs.Add(a); if (worker != null) return; worker = new(() => { foreach (var j in jobs.GetConsumingEnumerable()) try { j(); } catch (Exception e) { Program.Log("icons: " + e.Message); } }) { IsBackground = true, Name = "Icons" }; worker.SetApartmentState(ApartmentState.STA); worker.Start(); }
    /// <summary>Готовые значки лежат на диске: после перезагрузки панель появляется сразу.</summary>
    public static BitmapSource Cached(string path)
    {
        try
        {
            var stamp = File.Exists(path) ? File.GetLastWriteTimeUtc(path).Ticks : 0; var dir = Path.Combine(Settings.Dir, "icons"); var file = Path.Combine(dir, Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(Encoding.UTF8.GetBytes(path + stamp)))[..20] + ".png"); if (File.Exists(file)) return Ui.LoadImage(file, 0);
            var s = Icon(path, 128); if (s == null) return null; Directory.CreateDirectory(dir); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(s)); using (var f = File.Create(file)) e.Save(f); return s;
        }
        catch (Exception e) { Program.Log("icon: " + e.Message); return null; }
    }
    /// <summary>Большой значок с прозрачностью: файл, ярлык или программа из меню «Пуск».</summary>
    public static BitmapSource Icon(string path, int size)
    {
        IntPtr bmp = IntPtr.Zero; try
        {
            var g = typeof(IImage).GUID; if (SHCreateItemFromParsingName(path, 0, ref g, out var f) != 0) return null; int hr = f.Get(new() { W = size, H = size }, 0x104, out bmp); if (hr != 0) hr = f.Get(new() { W = size, H = size }, 4, out bmp); if (hr != 0) hr = f.Get(new() { W = size, H = size }, 0, out bmp); Marshal.ReleaseComObject(f); if (hr != 0) return null;
            var d = new DIB(); if (GetObject(bmp, Marshal.SizeOf<DIB>(), ref d) == 0 || d.Bits == IntPtr.Zero || d.Bpp != 32) { var s0 = Imaging.CreateBitmapSourceFromHBitmap(bmp, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); s0.Freeze(); return s0; }
            var px = new byte[d.Stride * d.H]; for (int y = 0; y < d.H; y++) Marshal.Copy(d.Bits + (d.HH > 0 ? d.H - 1 - y : y) * d.Stride, px, y * d.Stride, d.Stride); int A(int c) => px[c * d.Stride + c * 4 + 3]; if (size > 48 && A(1) > 30 && A(5) < 12 && A(d.H - 2) > 30) return Icon(path, 48); /* маленький значок Windows рисует в рамке, без неё лучше */ var s = BitmapSource.Create(d.W, d.H, 96, 96, PixelFormats.Pbgra32, null, px, d.Stride); s.Freeze(); return s;
        }
        catch (Exception e) { Program.Log("icon: " + e.Message); return null; } finally { if (bmp != IntPtr.Zero) Native.DeleteObject(bmp); }
    }
    public static (string Target, string Args) Link(string lnk) { try { dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); dynamic l = sh.CreateShortcut(lnk); return ((string)l.TargetPath ?? "", (string)l.Arguments ?? ""); } catch { return ("", ""); } }
}

class DockItem { public string Path, Name, Exe = "", Id; public bool Pin, App; public BitmapSource Icon; public List<Shell.Win> Wins = new(); public double At, Scale = 1, Jump; public string Kind = "app"; }

/// <summary>Панель внизу по центру: значки растут под мышкой, под открытыми программами точка.</summary>
class DockBar : Window
{
    static DockBar one; static Settings S => Settings.S; const double Pad = 11, Gap = 7, Label = 40, Low = 7; readonly View view; IntPtr hwnd; readonly List<DockItem> items = new(); double mouse = -1; DockItem hot, drag; Point downAt; bool down, reserved, tucked; DateTime outside; readonly DispatcherTimer anim = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) }; double grow; readonly Popup menu = new() { AllowsTransparency = true, StaysOpen = true, Placement = PlacementMode.AbsolutePoint, PopupAnimation = PopupAnimation.Fade }; DateTime menuAt; double Size => S.DockSize; double BarH => Size + 22; readonly TranslateTransform slide = new(); ImageSource glass; Rect glassAt; IntPtr front;
    static readonly DockItem start = new() { Kind = "start", Name = "Пуск" }, tray = new() { Kind = "tray", Name = "Часы и значки Windows" };

    public static void Apply() { if (S.DockOn && !Program.Shots_) { if (one == null) { one = new(); one.Show(); } one.Setup(); if (S.DockHide) Taskbar.Hide(); else Taskbar.Show(); } else { Shut(); } }
    public static void Shut() { Launch.Hide_(); if (one != null) { one.Free(); one.Close(); one = null; } Taskbar.Show(); }
    public static void Tick() { if (one == null) return; if (S.DockHide) Taskbar.Tick(); long t0 = Stopwatch.GetTimestamp(); one.Update_(); spent += Stopwatch.GetElapsedTime(t0).TotalMilliseconds; if (Program.Testing && ++ticks % 15 == 0) { Program.Log($"панель: обновление {spent / 15:0.0} мс, рисунков {draws}, анимаций {frames}"); spent = draws = frames = 0; } } static double spent; static int ticks, draws, frames; public static void Skin() { if (one == null) return; one.glass = null; one.view.InvalidateVisual(); } public static void Moved() { if (one != null) { one.Free(); one.Setup(); } }
    public static async Task<FrameworkElement> ForShot() { { var d = new DockBar(); d.LoadPins(); d.Sync(); for (int i = 0; i < 600 && d.waiting > 0; i++) await Task.Delay(100); d.Sync(); for (int i = 0; i < 300 && d.waiting > 0; i++) await Task.Delay(100); d.Width = 1300; d.mouse = 0; d.Layout(); d.mouse = d.items.Count > 4 ? d.items[4].At : -1; d.grow = 1; d.hot = d.items.ElementAtOrDefault(4); d.Layout(); d.view.Width = 1300; d.view.Height = d.Tall; d.Content = null; return d.view; } }

    DockBar()
    {
        Title = "Панель Островка"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ShowInTaskbar = false; ShowActivated = false; Topmost = true; ResizeMode = ResizeMode.NoResize; view = new(this) { RenderTransform = slide }; Content = view; AllowDrop = true; anim.Tick += (_, _) => Anim_();
        SourceInitialized += (_, _) => { hwnd = new WindowInteropHelper(this).Handle; Native.AddEx(hwnd, Native.EX_TOOL | Native.EX_NOACTIVATE); HwndSource.FromHwnd(hwnd).AddHook((IntPtr h, int m, IntPtr w, IntPtr l, ref bool done) => { if (m == 0x21) { done = true; return 3; } return IntPtr.Zero; }); };
        MouseMove += (_, e) => { var p = e.GetPosition(view); if (down && drag == null && Math.Abs(p.X - downAt.X) > 9 && hot is { Pin: true }) drag = hot; mouse = p.X; if (drag != null) { Reorder(); view.InvalidateVisual(); } anim.Start(); }; MouseLeave += (_, _) => { if (menu.IsOpen) return; mouse = -1; drag = null; down = false; anim.Start(); };
        MouseLeftButtonDown += (_, e) => { front = Native.GetForegroundWindow(); down = true; downAt = e.GetPosition(view); }; MouseLeftButtonUp += (_, e) => { bool was = down; down = false; if (drag != null) { drag = null; SavePins(); return; } if (was && hot != null) Click(hot); }; MouseRightButtonUp += (_, _) => Menu(hot); MouseDown += (_, e) => { if (e.ChangedButton == MouseButton.Middle && hot?.Kind == "app") New(hot); };
        DragEnter += Over; DragOver += Over; Drop += (_, e) => { if (e.Data.GetData(DataFormats.FileDrop) is not string[] f) return; foreach (var x in f.Where(x => File.Exists(x) || Directory.Exists(x))) Pin(x); }; void Over(object s, DragEventArgs e) { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link : DragDropEffects.None; e.Handled = true; }
        Closing += (_, _) => anim.Stop();
    }
    double Tall => BarH + Size * .6 + Label + Low;
    void Setup() { double w = Scr.W, h = Tall; Width = w; Height = h; Left = 0; Top = Scr.H - h; glass = null; if (items.All(i => !i.Pin)) LoadPins(); bool want = S.DockMode == 0 && S.DockHide; if (hwnd != IntPtr.Zero && want) { Taskbar.Reserve(hwnd, (int)((BarH + Low * 2) * Scr.Scale), true); reserved = true; } else if (reserved) Free(); Sync(); Layout(); view.InvalidateVisual(); }
    void Free() { if (reserved) Taskbar.Reserve(hwnd, 0, false); reserved = false; }

    // ---------- что на панели ----------
    static string PinDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
    void LoadPins()
    {
        if (S.DockPins == null) { S.DockPins = new(); try { S.DockPins.AddRange(Directory.GetFiles(PinDir).Where(f => !f.EndsWith("desktop.ini", StringComparison.OrdinalIgnoreCase))); } catch { } if (!S.DockPins.Any(p => p.Contains("Explorer", StringComparison.OrdinalIgnoreCase))) S.DockPins.Insert(0, "shell:AppsFolder\\Microsoft.Windows.Explorer"); Settings.Save(); }
        items.RemoveAll(i => i.Pin); int n = 0; foreach (var p in S.DockPins.ToList()) if (Make(p) is { } d) { items.Insert(n++, d); Fetch(d); }
    }
    static DockItem Make(string p)
    {
        bool shell = p.StartsWith("shell:"); if (!shell && !File.Exists(p) && !Directory.Exists(p)) return null; var d = new DockItem { Path = p, Pin = true, Name = shell ? "" : Path.GetFileNameWithoutExtension(p).Replace("Recents – ", "").Trim() }; if (Directory.Exists(p)) d.Name = Path.GetFileName(p);
        if (shell) { d.Id = p[(p.IndexOf('\\') + 1)..]; d.Name = Apps.NameOf(d.Id) ?? (d.Id.Contains("Explorer") ? "Проводник" : d.Id); if (d.Id == "Microsoft.Windows.Explorer") d.Exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"); } else if (p.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) { if (d.Name == "File Explorer") { d.Name = "Проводник"; d.Exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"); } } else if (p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) d.Exe = p; return d;
    }
    int waiting;
    /// <summary>Значок, программа и номер ярлыка узнаются в стороне и появляются по мере готовности.</summary>
    void Fetch(DockItem d)
    {
        waiting++; var sw = Stopwatch.StartNew(); Shell.Later(() =>
        {
            long t0 = sw.ElapsedMilliseconds; string id = null, exe = null; bool app = false; if (d.Path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) { id = Shell.FileId(d.Path); (exe, var a) = Shell.Link(d.Path); app = a.Contains("--app"); } var icon = Shell.Cached(d.Path) ?? (File.Exists(d.Exe) ? Shell.Cached(d.Exe) : null); if (Program.Testing) Program.Log($"значок {d.Name}: {sw.ElapsedMilliseconds - t0} мс");
            Dispatcher.BeginInvoke(() => { waiting--; d.Icon = icon; if (id != null) d.Id = id; if (!string.IsNullOrEmpty(exe) && d.Name != "Проводник") d.Exe = exe; d.App |= app; if (waiting == 0) Sync(); Layout(); view.InvalidateVisual(); });
        });
    }
    void SavePins() { S.DockPins = items.Where(i => i.Pin).Select(i => i.Path).ToList(); Settings.Save(); }
    void Pin(string p) { if (items.Any(i => i.Pin && i.Path == p) || Make(p) is not { } d) return; items.Insert(items.FindLastIndex(i => i.Pin) + 1, d); Fetch(d); SavePins(); Sync(); Layout(); view.InvalidateVisual(); }
    public static void PinApp(string id) => one?.Pin("shell:AppsFolder\\" + id);
    static bool Mine(DockItem d, Shell.Win w) => (d.Id != null && w.Id != null && string.Equals(d.Id, w.Id, StringComparison.OrdinalIgnoreCase)) || (!d.App && d.Exe != "" && string.Equals(d.Exe, w.Exe, StringComparison.OrdinalIgnoreCase) && (w.Id == null || !w.Id.Contains("_crx_")));
    static string key;
    void Sync()
    {
        var wins = Shell.Windows(); foreach (var i in items) i.Wins.Clear(); foreach (var w in wins)
        {
            var d = items.FirstOrDefault(i => i.Id != null && i.Id == w.Id) ?? items.FirstOrDefault(i => Mine(i, w)); if (d == null) { if (waiting > 0 && items.Any(i => i.Pin && i.Icon == null)) continue; var path = w.Id != null && Apps.NameOf(w.Id) != null ? "shell:AppsFolder\\" + w.Id : w.Exe; if (path == "") continue; d = new() { Path = path, Exe = w.Id?.Contains("_crx_") == true ? "" : w.Exe, Id = w.Id, Name = (w.Id != null ? Apps.NameOf(w.Id) : null) ?? Desc(w.Exe) }; items.Add(d); Fetch(d); } d.Wins.Add(w);
        }
        items.RemoveAll(i => !i.Pin && i.Wins.Count == 0);
    }
    static string Desc(string exe) { try { return FileVersionInfo.GetVersionInfo(exe).FileDescription is { Length: > 0 } s ? s : Path.GetFileNameWithoutExtension(exe); } catch { return Path.GetFileNameWithoutExtension(exe); } }
    void Update_()
    {
        if (menu.IsOpen && (DateTime.Now - menuAt).TotalMilliseconds > 350 && Native.MouseDown && !(menu.Child?.IsMouseOver ?? false)) CloseMenu(); if (drag == null) Sync(); var k = string.Join("|", items.Select(i => i.Path + i.Wins.Count)) + Native.GetForegroundWindow(); if (k != key) { key = k; Layout(); view.InvalidateVisual(); }
        bool full = Fx.Fullscreen || Fx.FireOn; if (full != (Visibility != Visibility.Visible)) Visibility = full ? Visibility.Collapsed : Visibility.Visible; Tuck(); if (!full) Native.SetWindowPos(hwnd, -1, 0, 0, 0, 0, 0x13);
    }
    /// <summary>В режиме «прятать под окнами» панель уезжает, пока её место занято, и выезжает, когда мышь у нижнего края.</summary>
    void Tuck()
    {
        var (mx, my) = Scr.Mouse; bool near = my > Scr.H - 3 || (!tucked && my > Scr.H - Tall + Label && Math.Abs(mx - Scr.W / 2) < Wide / 2 + 60) || menu.IsOpen || Launch.Open; if (near) outside = DateTime.Now; bool cover = false; if (S.DockMode == 1 && !near) { var h = Native.GetForegroundWindow(); if (h != IntPtr.Zero && h != hwnd && Native.ClassOf(h) is not ("Progman" or "WorkerW" or "Shell_TrayWnd") && !Shell.IsIconic(h) && Native.GetWindowRect(h, out var r)) { double s = Scr.Scale; cover = r.B / s > Scr.H - BarH - Low && r.L / s < Scr.W / 2 + Wide / 2 && r.R / s > Scr.W / 2 - Wide / 2; Native.GetWindowThreadProcessId(h, out var pid); if (pid == Environment.ProcessId) cover = false; } }
        bool v = S.DockMode == 1 && cover && (DateTime.Now - outside).TotalSeconds > .5; if (v == tucked) return; tucked = v; slide.BeginAnimation(TranslateTransform.YProperty, new System.Windows.Media.Animation.DoubleAnimation(v ? BarH + Low + 4 : 0, TimeSpan.FromMilliseconds(S.Perf == 0 ? 0 : 230)) { EasingFunction = new System.Windows.Media.Animation.CubicEase() });
    }
    public static void Quick() { if (one is { } d && S.DockMode == 1 && d.IsVisible) d.Tuck(); }

    // ---------- рисунок ----------
    IEnumerable<DockItem> Order => items.Where(i => i.Pin).Prepend(start).Concat(items.Where(i => !i.Pin)).Append(tray); double Wide; double X0; double sep1 = -1, sep2;
    void Layout()
    {
        var l = Order.ToList(); double Sep(int i) => i > 0 && (l[i].Kind == "tray" || (!l[i].Pin && l[i].Kind == "app" && (l[i - 1].Pin || l[i - 1].Kind == "start"))) ? 15 : 0; double flat = Pad * 2 + l.Count * Size + (l.Count - 1) * Gap + Enumerable.Range(0, l.Count).Sum(Sep), room = Width > 100 ? Width : Scr.W, k = Math.Min(1, (room - 40) / flat), fx = (room - flat * k) / 2 + Pad * k; for (int i = 0; i < l.Count; i++) { fx += Sep(i) * k; double c = fx + Size * k / 2; double d = mouse < 0 ? 9 : Math.Abs(mouse - c) / (Size * 2.1); l[i].Scale = k * (1 + (d < 1 && S.DockZoom ? .5 * (.5 + .5 * Math.Cos(d * Math.PI)) * grow : 0)); fx += (Size + Gap) * k; }
        double w = Pad * 2 * k + l.Sum(i => i.Scale * Size) + (l.Count - 1) * Gap * k + Enumerable.Range(0, l.Count).Sum(Sep) * k; X0 = (room - w) / 2; Wide = w; double x = X0 + Pad * k; sep1 = sep2 = -1; for (int i = 0; i < l.Count; i++) { if (Sep(i) > 0) { if (l[i].Kind == "tray") sep2 = x + 4 * k; else sep1 = x + 4 * k; x += 15 * k; } l[i].At = x + l[i].Scale * Size / 2; x += l[i].Scale * Size + Gap * k; }
        hot = mouse < 0 ? null : l.FirstOrDefault(i => Math.Abs(mouse - i.At) <= i.Scale * Size / 2 + Gap / 2);
    }
    void Anim_() { frames++; double to = mouse >= 0 ? 1 : 0; grow += (to - grow) * .34; if (Math.Abs(to - grow) < .01) grow = to; bool jump = false; foreach (var i in items.Where(i => i.Jump > 0)) { i.Jump -= .03; jump = true; } Layout(); view.InvalidateVisual(); if (grow == to && !jump) { anim.Stop(); if (to == 0) { mouse = -1; Layout(); } } }
    class View(DockBar d) : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc)
        {
            draws++; double h = d.Tall, bar = d.BarH, y = h - Low - bar; var r = new Rect(d.X0, y, Math.Max(20, d.Wide), bar); var tint = Glass.Tint(S.DockColor); Brush bg; if (!S.DockGlass) bg = new SolidColorBrush(Glass.Solid(S.DockColor, .95)); else { if (!Fx.InApp && !d.tucked) { double k = Scr.Scale; var room = new Rect(d.X0, y, d.Wide, bar); if (d.glass == null || (d.grow == 0 && Math.Abs(d.glassAt.Width - room.Width) > 1)) { d.glass = Glass.Render(room.X * k, (Scr.H - h + y) * k, (int)(room.Width * k), (int)(bar * k), 22 * k, tint); d.glassAt = room; } bg = d.glass != null ? new ImageBrush(d.glass) { Stretch = Stretch.Fill } : Glass.Plain(tint, .8); } else bg = Glass.Plain(tint, .8); }
            dc.DrawRoundedRectangle(bg, new(S.DockGlass ? Glass.Rim : Ui.B("#30FFFFFF"), 1), r, 22, 22); foreach (double s in new[] { d.sep1, d.sep2 }) if (s > 0) dc.DrawRectangle(Ui.B("#38FFFFFF"), null, new(s, y + 14, 1.2, bar - 28)); var fg = Native.GetForegroundWindow();
            foreach (var i in d.Order)
            {
                double z = Size_ * i.Scale, x = i.At - z / 2, up = i.Jump > 0 ? Math.Abs(Math.Sin(i.Jump * Math.PI * 2)) * 18 : 0, t = y + bar - 13 - z - up; if (i == d.drag) t -= 10; var q = new Rect(x, t, z, z); if (i.Kind == "start") Start(dc, q); else if (i.Kind == "tray") { dc.DrawRoundedRectangle(Ui.B("#24FFFFFF"), null, q, z * .24, z * .24); var g = Ui.Ft("\uE70E", z * .36, Ui.Fg, false, Ui.Mdl); dc.DrawText(g, new(i.At - g.Width / 2, t + (z - g.Height) / 2)); } else if (i.Icon != null) dc.DrawImage(i.Icon, q); else { dc.DrawRoundedRectangle(Ui.Accent, null, q, z * .24, z * .24); var g = Ui.Ft(i.Name is { Length: > 0 } ? i.Name[..1] : "?", z * .5, Ui.Dark, true); dc.DrawText(g, new(i.At - g.Width / 2, t + (z - g.Height) / 2)); }
                if (i.Wins.Count > 0) { bool act = i.Wins.Any(w => w.H == fg); int n = Math.Min(3, i.Wins.Count); for (int k = 0; k < n; k++) dc.DrawRoundedRectangle(act ? Ui.Accent : Ui.Fg, null, new(i.At - n * 3.5 + k * 7 + 1, y + bar - 8, act && n == 1 ? 5 : 4.5, 4.5), 2.3, 2.3); }
            }
            if (d.hot is { } o && d.drag == null && !d.menu.IsOpen && d.grow > .3) { var s = Ui.Ft(o.Name, 13, Ui.Fg, true); s.MaxTextWidth = 260; s.MaxLineCount = 1; s.Trimming = TextTrimming.CharacterEllipsis; double w = s.Width + 24, x = Math.Clamp(o.At - w / 2, 4, Math.Max(4, d.Width - w - 4)), t = y + bar - 13 - Size_ * o.Scale - 36; dc.DrawRoundedRectangle(Ui.B("#F0101218"), new(Ui.B("#40FFFFFF"), 1), new(x, t, w, 27), 13.5, 13.5); dc.DrawText(s, new(x + 12, t + (27 - s.Height) / 2)); }
        }
        static double Size_ => S.DockSize; static readonly Brush[] dots = new[] { "#7A4DFF", "#A04DFF", "#FF4D6A", "#35C98A", "#3D8BFF", "#4DB4FF", "#FFA03D", "#FFC93D", "#FF5CA8" }.Select(Ui.B).ToArray();
        static void Start(DrawingContext dc, Rect q) { dc.DrawRoundedRectangle(Brushes.White, null, q, q.Width * .24, q.Width * .24); double c = q.Width * .19, g = q.Width * .06, o = (q.Width - c * 3 - g * 2) / 2; for (int i = 0; i < 9; i++) dc.DrawRoundedRectangle(dots[i], null, new(q.X + o + i % 3 * (c + g), q.Y + o + i / 3 * (c + g), c, c), c * .25, c * .25); }
        protected override HitTestResult HitTestCore(PointHitTestParameters p) => p.HitPoint.Y > d.Tall - Low - d.BarH - (d.grow > .2 ? Size_ * .5 : 0) && p.HitPoint.X >= d.X0 - 4 && p.HitPoint.X <= d.X0 + d.Wide + 4 ? new PointHitTestResult(this, p.HitPoint) : null;
    }

    // ---------- нажатия ----------
    void New(DockItem i) { i.Jump = 1; anim.Start(); LaunchFx.Play(i.Path, i.Name); if (i.Path.StartsWith("shell:")) Commands.Shell("explorer.exe", "\"" + i.Path + "\""); else Commands.Shell(i.Path); }
    static void Focus(IntPtr h) { if (Shell.IsIconic(h)) Native.ShowWindow(h, 9); Native.SetForegroundWindow(h); }
    void Click(DockItem i)
    {
        CloseMenu(); if (i.Kind == "start") { Launch.Toggle(); return; } Launch.Hide_(); if (i.Kind == "tray") { if (Taskbar.Off) Taskbar.Peek(); else Native.MediaKey(0); return; } if (i.Wins.Count == 0) { New(i); return; }
        if (i.Wins.Count == 1) { var h = i.Wins[0].H; if (h == front && !Shell.IsIconic(h)) Native.ShowWindow(h, 6); else Focus(h); return; } Menu(i);
    }
    void Reorder() { var pins = items.Where(i => i.Pin).ToList(); int from = pins.IndexOf(drag), to = pins.FindIndex(i => i != drag && Math.Abs(mouse - i.At) < Size * .4); if (from < 0 || to < 0) return; int a = items.IndexOf(drag), b = items.IndexOf(pins[to]); items.RemoveAt(a); items.Insert(b, drag); }
    void CloseMenu() { if (!menu.IsOpen) return; menu.IsOpen = false; if (!IsMouseOver) { mouse = -1; anim.Start(); } }
    void Menu(DockItem i)
    {
        var l = new StackPanel { MinWidth = 210, MaxWidth = 330 }; void Add(string icon, string name, Action a) { var ic = Ui.Icon(icon, 13); ic.Width = 18; var b = new Border { CornerRadius = new(9), Padding = new(10, 7, 12, 7), Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = Ui.Cols("28 *", ic, Ui.Text(name, 13)) }; b.MouseEnter += (_, _) => b.Background = Ui.Hover; b.MouseLeave += (_, _) => b.Background = Brushes.Transparent; b.MouseLeftButtonUp += (_, e) => { e.Handled = true; CloseMenu(); a(); }; l.Children.Add(b); } void Line() { if (l.Children.Count > 0) l.Children.Add(new Border { Height = 1, Background = Ui.Hover, Margin = new(8, 4, 8, 4) }); }
        if (i?.Kind == "app") { foreach (var w in i.Wins) { var h = w.H; Add("\uE737", w.Title, () => Focus(h)); } Line(); Add("\uE710", i.Wins.Count > 0 ? "Открыть ещё одно окно" : "Открыть", () => New(i)); if (i.Pin) Add("\uE77A", "Убрать с панели", () => { i.Pin = false; SavePins(); Sync(); Layout(); view.InvalidateVisual(); }); else Add("\uE718", "Закрепить на панели", () => { int n = items.Count(x => x.Pin); items.Remove(i); i.Pin = true; items.Insert(n, i); SavePins(); Layout(); view.InvalidateVisual(); }); if (i.Wins.Count > 0) Add("\uE8BB", i.Wins.Count > 1 ? "Закрыть все окна" : "Закрыть", () => { foreach (var w in i.Wins) Native.PostMessage(w.H, 0x10, 0, 0); }); Line(); }
        Add("\uE713", "Настройки панели", () => Program.Island.Expand(Pages.Bar_)); Add("\uE9D9", "Диспетчер задач", () => Commands.Shell("taskmgr.exe")); if (Taskbar.Off) Add("\uE70E", "Часы и значки Windows", Taskbar.Peek); Add("\uE7E8", "Вернуть панель Windows", () => { S.DockOn = false; Settings.Save(); Program.Island.Refresh(Pages.Bar_); Dispatcher.BeginInvoke(Apply); });
        var box = new Border { Background = Ui.B("#FA14161D"), BorderBrush = Ui.B("#30FFFFFF"), BorderThickness = new(1), CornerRadius = new(14), Padding = new(6), Child = l }; box.Measure(new(340, 900)); double k = 1; menu.Child = box; menu.HorizontalOffset = (Math.Clamp((i?.At ?? Scr.Mouse.X) - box.DesiredSize.Width / 2, 6, Scr.W - box.DesiredSize.Width - 6)) * k; menu.VerticalOffset = Scr.H - BarH - Low * 2 - (i != null ? Size * .5 : 0) - box.DesiredSize.Height; menuAt = DateTime.Now; menu.IsOpen = true; view.InvalidateVisual();
    }
}

static partial class Pages
{
    public const int Bar_ = 16;
    static (FrameworkElement, Action) DockPage()
    {
        void Look() { Settings.Save(); Program.Island.Dispatcher.BeginInvoke(DockBar.Apply); }
        return (Scroll(Ui.V(
            Ui.Box(Ui.V(Head("Своя панель внизу"), Ui.Switch("Включить панель", "Значки по центру, растут под мышкой", () => S.DockOn, v => { S.DockOn = v; Look(); }), Ui.Switch("Убрать панель задач Windows", "Вернётся сама, если выключить или закрыть Островок", () => S.DockHide, v => { S.DockHide = v; Look(); }),
                Ui.Row("Когда открыты окна", null, Ui.Seg(["Всегда видна", "Прячется под окнами"], S.DockMode, v => { S.DockMode = v; Look(); })), Slide("Размер значков", null, 32, 72, () => S.DockSize, v => { S.DockSize = Math.Round(v); Look(); }, v => $"{v:0}", false), Ui.Switch("Увеличивать под мышкой", null, () => S.DockZoom, v => S.DockZoom = v))),
            Ui.Box(Ui.V(Head("Меню «Пуск»"), Ui.Switch("Открывать клавишей Win", "Сочетания вроде Win + E работают как раньше", () => S.StartWin, v => S.StartWin = v), Ui.Row("Где открывать", null, Ui.Seg(["По центру", "Слева"], S.StartLeft ? 1 : 0, v => S.StartLeft = v == 1)), Ui.Switch("Показывать недавние файлы", "Новые файлы из «Загрузок», «Документов» и с рабочего стола", () => S.StartRecent, v => S.StartRecent = v), Ui.Wrap(Ui.TextBtn("Открыть Пуск", () => { Program.Island.Collapse(); Launch.Toggle(); }, true)).At(0, 8))),
            Ui.Box(Ui.V(Head("Цвет панели и Пуска"), Ui.Switch("Жидкое стекло", "Сквозь панель видны обои", () => S.DockGlass, v => { S.DockGlass = v; DockBar.Skin(); }), Glass.Colors_("Цвет", () => S.DockColor, v => S.DockColor = v))),
            Ui.Box(Ui.V(Head("Как пользоваться"), Ui.Text("Первая кнопка или клавиша Win открывает «Пуск»: там поиск, все приложения и питание. Правая кнопка по значку закрепляет, убирает и закрывает. Закреплённые значки можно перетаскивать, а ярлык или файл бросить прямо на панель. Стрелка в конце на 12 секунд показывает панель Windows с часами, языком и значками программ.", 12.5, Ui.Dim, false, true), Ui.Wrap(Ui.TextBtn("Взять значки с панели Windows заново", () => { S.DockPins = null; DockBar.Shut(); Look(); })).At(0, 10))))), null);
    }
}
