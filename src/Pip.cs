using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using D = System.Drawing;

namespace Ostrovok;

/// <summary>
/// Видео поверх экрана. Человек обводит место, и оно живёт в маленьком окошке. Картинку показывает сама Windows, поэтому процессор почти не тратится.
/// Если окно с видео свернуть, оно тихо встаёт за край экрана и играет дальше. Если закрыть, знакомые сайты продолжают с того же места в своём проигрывателе.
/// </summary>
class Pip : Window
{
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; public int W => R - L; public int H => B - T; }
    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int W, H; }
    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct PROPS { public int Flags; public RECT Dest, Src; public byte Opacity; public int Visible, ClientOnly; }
    [StructLayout(LayoutKind.Sequential)] struct PLACE { public int Len, Flags, Show; public int MinX, MinY, MaxX, MaxY; public RECT Normal; }
    [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr to, IntPtr from, out IntPtr id); [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr id); [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr id, ref PROPS p); [DllImport("dwmapi.dll")] static extern int DwmQueryThumbnailSourceSize(IntPtr id, out SIZE s); [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int n);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r); [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h); [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h); [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h); [DllImport("user32.dll")] static extern IntPtr GetTopWindow(IntPtr h); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr after, string cls, string t); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n); [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr h, ref PLACE p); [DllImport("user32.dll")] static extern bool SetWindowPlacement(IntPtr h, ref PLACE p);
    static string TitleOf(IntPtr h) { var s = new StringBuilder(400); GetWindowText(h, s, 400); return s.ToString(); }

    static Pip one; static Settings S => Settings.S; public static bool On => one != null;
    readonly DispatcherTimer watch = new() { Interval = TimeSpan.FromMilliseconds(400) }; readonly Border bar; readonly TextBlock playIcon; IntPtr me, src, thumb; RECT part; double ratio; bool over, tucked, ours, loading, left; DateTime tuckAt; PLACE home; RECT stay; string url, name = ""; double at; DateTime atTime; int lost; Process player; string profile;

    // ---------- выбор места ----------
    public static void Start()
    {
        if (one != null) { one.Close(); return; }
        ScreenText.Pick("Обведите видео мышью. Esc — отмена", async (r, _) =>
        {
            await Task.Delay(180); var b = Scr.Bounds; var a = new D.Rectangle(r.X + b.X, r.Y + b.Y, r.Width, r.Height); var h = Under(a.X + a.Width / 2, a.Y + a.Height / 2); if (h == IntPtr.Zero) { Program.Island.Flash("Здесь нет окна с видео", null, 4); return; } Open(h, a);
        });
    }
    /// <summary>Верхнее чужое окно под точкой.</summary>
    static IntPtr Under(int x, int y)
    {
        for (var h = GetTopWindow(IntPtr.Zero); h != IntPtr.Zero; h = Native.GetWindow(h, 2))
        {
            if (!IsWindowVisible(h) || IsIconic(h) || !GetWindowRect(h, out var r) || x < r.L || x >= r.R || y < r.T || y >= r.B) continue; GetWindowThreadProcessId(h, out int pid); if (pid == Environment.ProcessId) continue;
            if (DwmGetWindowAttribute(h, 14, out int cloak, 4) == 0 && cloak != 0) continue; if ((Native.GetWindowLong(h, Native.GWL_EXSTYLE).ToInt64() & Native.EX_TRANSPARENT) != 0) continue; var c = Native.ClassOf(h); if (c is "Progman" or "WorkerW" or "Shell_TrayWnd") return IntPtr.Zero; return h;
        }
        return IntPtr.Zero;
    }
    public static void Open(IntPtr h, D.Rectangle area)
    {
        one?.Close(); var p = one = new Pip(); var c = Content_(h); p.src = h; p.part = new() { L = area.Left - c.L, T = area.Top - c.T, R = area.Right - c.L, B = area.Bottom - c.T }; p.ratio = area.Width / (double)area.Height; p.name = Media.Has && p.InTitle(Media.Title) ? Media.Title : "";
        double w = Math.Clamp(area.Width / Scr.Scale, 260, 480), hh = w / p.ratio; if (hh > Scr.H * .6) { hh = Scr.H * .6; w = hh * p.ratio; } p.Width = w; p.Height = hh; p.Left = Scr.W - w - 24; p.Top = Scr.WorkBottom - hh - 24; p.Show(); p.watch.Start();
        Task.Run(() => { var u = Address(h); p.Dispatcher.BeginInvoke(() => p.url = u); });
    }
    public static void Shut() => one?.Close();

    Pip()
    {
        Title = "Островок: видео"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; ShowActivated = false; Topmost = true; Background = Brushes.Black; UseLayoutRounding = true; Cursor = Cursors.Hand;
        var play = Ui.IconBtn("\uE769", 13, Toggle); playIcon = (TextBlock)play.Child; bar = new Border { Height = 38, VerticalAlignment = VerticalAlignment.Bottom, Background = Ui.B("#14161D"), Child = Ui.Cols("auto * auto auto", play.At(6, 0, 0).Tip("Пауза"), Ui.Text("Колёсико меняет размер", 11, Ui.Dim).At(6), Ui.IconBtn("\uE8A7", 12, Back).Tip("Вернуться к окну с видео"), Ui.IconBtn("\uE711", 12, Close).At(0, 0, 6).Tip("Закрыть")) }; Content = bar;
        SourceInitialized += (_, _) => { me = new WindowInteropHelper(this).Handle; Native.AddEx(me, Native.EX_TOOL | Native.EX_NOACTIVATE); Attach(); }; SizeChanged += (_, _) => Draw();
        MouseEnter += (_, _) => { over = true; Draw(); }; MouseLeave += (_, _) => { over = false; Draw(); };
        MouseWheel += (_, e) => { double w = Math.Clamp(Width * (e.Delta > 0 ? 1.1 : 1 / 1.1), 200, Scr.W * .9), h = w / ratio; if (h > Scr.H * .9 || h < 90) return; double cx = Left + Width, cy = Top + Height; Width = w; Height = h; Left = Math.Clamp(cx - w, 0, Math.Max(0, Scr.W - w)); Top = Math.Clamp(cy - h, 0, Math.Max(0, Scr.H - h)); };
        MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) { Back(); return; } double x = Left, y = Top; try { DragMove(); } catch { } if (Math.Abs(Left - x) + Math.Abs(Top - y) < 4) Toggle(); };
        watch.Tick += (_, _) => { try { Look(); } catch (Exception e) { Program.Log("видео: " + e.Message); } };
        Closed += (_, _) => { watch.Stop(); if (thumb != IntPtr.Zero) DwmUnregisterThumbnail(thumb); thumb = IntPtr.Zero; if (ours) StopPlayer(); else Untuck(false); if (one == this) one = null; };
    }
    void Toggle() { Media.Toggle(); }
    void Back() { if (!ours) { Untuck(true); Close(); } else { if (url != null) Commands.Shell(url.StartsWith("http") ? url : "https://" + url); Close(); } }

    // ---------- картинка ----------
    void Attach() { if (thumb != IntPtr.Zero) DwmUnregisterThumbnail(thumb); thumb = IntPtr.Zero; int r = DwmRegisterThumbnail(me, src, out thumb); if (r != 0) { Program.Log($"видео: {r:X}"); Program.Island.Flash("Это окно показать нельзя", null, 4); Dispatcher.BeginInvoke(Close); return; } Draw(); }
    /// <summary>Место самой страницы внутри окна: у браузеров она отдельная часть, и её положение не зависит от рамок.</summary>
    static RECT Content_(IntPtr h) { var c = IntPtr.Zero; RECT best = default; while ((c = FindWindowEx(h, c, "Chrome_RenderWidgetHostHWND", null)) != IntPtr.Zero) if (GetWindowRect(c, out var r) && r.W * r.H > best.W * best.H) best = r; if (best.W > 50) return best; GetWindowRect(h, out var w); return w; }
    void Draw()
    {
        if (thumb == IntPtr.Zero || !GetWindowRect(src, out var w)) return; var c = Content_(src); DwmQueryThumbnailSourceSize(thumb, out var s); int cutX = Math.Max(0, (w.W - s.W) / 2), cutY = Math.Max(0, (w.H - s.H) / 2), x = c.L - w.L - cutX, y = c.T - w.T - cutY; double k = Scr.Scale; int dw = (int)Math.Round(ActualWidth * k), dh = (int)Math.Round((ActualHeight - (over ? bar.Height : 0)) * k); if (dw < 2 || dh < 2) return;
        var from = ours ? new RECT { L = x, T = y, R = x + c.W, B = y + c.H } : new RECT { L = part.L + x, T = part.T + y, R = part.R + x, B = part.B + y }; double fw = Math.Max(1, from.W), fh = Math.Max(1, from.H), z = Math.Min(dw / fw, dh / fh); int ow = (int)(fw * z), oh = (int)(fh * z), ox = (dw - ow) / 2, oy = (dh - oh) / 2;
        var p = new PROPS { Flags = 1 | 2 | 4 | 8 | 16, Dest = new() { L = ox, T = oy, R = ox + ow, B = oy + oh }, Src = from, Opacity = 255, Visible = 1, ClientOnly = 0 }; DwmUpdateThumbnailProperties(thumb, ref p);
    }

    // ---------- слежение ----------
    void Look()
    {
        playIcon.Text = Media.Playing ? "\uE769" : "\uE768"; Native.SetWindowPos(me, (IntPtr)(-1), 0, 0, 0, 0, 0x13); if (Media.Has && Media.Playing && Same(Media.Title)) { at = Media.Position; atTime = DateTime.Now; }
        if (!Native.IsWindow(src)) { if (loading) return; if (ours) { Close(); return; } Continue_(); return; } Draw(); if (ours) return;
        var front = Native.GetForegroundWindow();
        if (tucked) { if (front != src && front != IntPtr.Zero) left = true; else if (front == src && !left) Yield_(); if ((DateTime.Now - tuckAt).TotalSeconds < 1.8) { if (IsIconic(src) || (GetWindowRect(src, out var early) && (early.L != stay.L || early.T != stay.T))) Tuck(); return; } /* браузер ещё сам двигает окно после сворачивания */ if (front == src && left || GetWindowRect(src, out var now) && (now.L != stay.L || now.T != stay.T) && !IsIconic(src)) { Untuck(front == src); return; } if (IsIconic(src)) { if (!left) { Untuck(true); return; } /* окно ещё считалось главным, и щелчок по значку на панели его свернул: человек хотел его открыть */ tuckAt = DateTime.Now; left = false; Tuck(); } }
        else if (IsIconic(src) || (front != src && Covers(front))) Tuck();
        // Открыли другую вкладку: в окошке была бы чужая страница, поэтому видео продолжается в своём проигрывателе
        if (Embed(url) != null && name != "" && !InTitle(name)) { if (++lost == 8) Continue_(); } else lost = 0;
    }
    /// <summary>Музыка может играть и в другой программе, поэтому название берём, только если оно есть в заголовке окна с видео. Сменилось видео во вкладке — сменился и адрес.</summary>
    bool Same(string t) { if (!ours && t != name && InTitle(t)) { name = t; lost = 0; var h = src; Task.Run(() => { var u = Address(h); if (u != null) Dispatcher.BeginInvoke(() => { if (!ours) url = u; }); }); } return t != "" && t == name; }
    bool InTitle(string t) => !string.IsNullOrEmpty(t) && TitleOf(src).Contains(t[..Math.Min(t.Length, 24)], StringComparison.OrdinalIgnoreCase);
    bool Covers(IntPtr f) { if (f == IntPtr.Zero || f == me || !GetWindowRect(f, out var a) || !GetWindowRect(src, out var b)) return false; GetWindowThreadProcessId(f, out int pid); if (pid == Environment.ProcessId || Native.ClassOf(f) is "Progman" or "WorkerW" or "Shell_TrayWnd") return false; return a.L <= Math.Max(b.L, 0) + 8 && a.T <= Math.Max(b.T, 0) + 8 && a.R >= b.R - 8 && a.B >= b.B - 8; }
    /// <summary>Браузер перестаёт рисовать видео, если его окна совсем не видно. Поэтому окно встаёт за угол экрана, на виду остаётся одна точка.</summary>
    void Tuck()
    {
        if (!tucked) { home = new() { Len = Marshal.SizeOf<PLACE>() }; GetWindowPlacement(src, ref home); } bool max = (home.Show == 3) || (home.Show == 2 && (home.Flags & 2) != 0); var b = Scr.Bounds; var n = home; n.Show = 4; n.Flags = 0; if (max) { var wa = Scr.Work; n.Normal = new() { L = 0, T = 0, R = wa.Width + 16, B = wa.Height + 8 }; }
        SetWindowPlacement(src, ref n); int w = n.Normal.W, h = n.Normal.H; Native.SetWindowPos(src, (IntPtr)(-1), b.Right - 9, b.Bottom - 1, w, h, 0x10); GetWindowRect(src, out stay); if (!tucked) { tuckAt = DateTime.Now; left = false; } tucked = true; if (Native.GetForegroundWindow() == src) Yield_(); lost = 0; Draw();
    }
    /// <summary>Свёрнутое окно не должно оставаться главным: иначе Windows считает, что его снова открыли. Главным становится следующее окно или рабочий стол.</summary>
    void Yield_()
    {
        Native.MediaKey(0); // без этого Windows не даёт фоновой программе сменить главное окно
        for (var h = GetTopWindow(IntPtr.Zero); h != IntPtr.Zero; h = Native.GetWindow(h, 2)) { if (h == src || !IsWindowVisible(h) || IsIconic(h) || !Native.IsAppWindow(h)) continue; GetWindowThreadProcessId(h, out int pid); if (pid == Environment.ProcessId || (DwmGetWindowAttribute(h, 14, out int cloak, 4) == 0 && cloak != 0)) continue; Native.SetForegroundWindow(h); return; }
        var desk = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Progman", null); if (desk != IntPtr.Zero) Native.SetForegroundWindow(desk);
    }
    void Untuck(bool focus)
    {
        if (!tucked) return; tucked = false; if (!Native.IsWindow(src)) return; Native.SetWindowPos(src, (IntPtr)(-2), 0, 0, 0, 0, 0x13); var p = home; bool max = p.Show == 3 || (p.Show == 2 && (p.Flags & 2) != 0); p.Show = focus ? (max ? 3 : 1) : max ? 3 : 4; if (!focus && one == this && !max) p.Show = 4; SetWindowPlacement(src, ref p); if (focus) Native.SetForegroundWindow(src);
    }

    // ---------- после закрытия ----------
    /// <summary>Адрес видео для встроенного проигрывателя или null, если сайт так не умеет.</summary>
    public static string Embed(string u, double sec = 0)
    {
        if (string.IsNullOrEmpty(u)) return null; int t = Math.Max(0, (int)sec); Match m; bool F(string p) => (m = Regex.Match(u, p, RegexOptions.IgnoreCase)).Success; m = null;
        if (F(@"(?:youtube\.com/(?:watch\?(?:[^#\s]*&)?v=|shorts/|live/|embed/)|youtu\.be/)([\w-]{11})")) return $"https://www.youtube.com/embed/{m.Groups[1].Value}?autoplay=1&start={t}&playsinline=1";
        if (F(@"tiktok\.com/(?:@[^/]+/video|player/v1)/(\d+)")) return $"https://www.tiktok.com/player/v1/{m.Groups[1].Value}?autoplay=1&loop=1&rel=0";
        if (F(@"(?:vk\.com|vk\.ru|vkvideo\.ru)/\S*?(?:video|clip)(-?\d+)_(\d+)")) return $"https://vk.com/video_ext.php?oid={m.Groups[1].Value}&id={m.Groups[2].Value}&hd=2&autoplay=1&t={t}s";
        if (F(@"rutube\.ru/(?:video|shorts|play/embed)/([0-9a-f]{32})")) return $"https://rutube.ru/play/embed/{m.Groups[1].Value}?t={t}&autoplay=1";
        if (F(@"ok\.ru/(?:video|videoembed|live)/(\d+)")) return $"https://ok.ru/videoembed/{m.Groups[1].Value}?autoplay=1&fromTime={t}";
        if (F(@"twitch\.tv/videos/(\d+)")) return $"https://player.twitch.tv/?video={m.Groups[1].Value}&parent=localhost&autoplay=true&time={t}s";
        if (F(@"twitch\.tv/(?!directory|videos|settings|p/)(\w{3,25})/?(?:$|\?)")) return $"https://player.twitch.tv/?channel={m.Groups[1].Value}&parent=localhost&autoplay=true";
        if (F(@"vimeo\.com/(?:video/)?(\d+)")) return $"https://player.vimeo.com/video/{m.Groups[1].Value}?autoplay=1#t={t}s";
        if (F(@"dailymotion\.com/video/(\w+)")) return $"https://www.dailymotion.com/embed/video/{m.Groups[1].Value}?autoplay=1&start={t}";
        return null;
    }
    async void Continue_()
    {
        if (ours) return; double sec = at + (atTime == default ? 0 : Math.Min(5, (DateTime.Now - atTime).TotalSeconds)); var e = Embed(url, sec); if (e == null) { Program.Island.Flash(url == null ? "Видео закрыто" : "Этот сайт после закрытия продолжить нельзя. В следующий раз сверните окно", null, 6); Close(); return; }
        ours = loading = true; if (Native.IsWindow(src)) { if (Media.Playing && Media.Title == name) Media.Toggle(); tucked = false; Native.SetWindowPos(src, (IntPtr)(-2), 0, 0, 0, 0, 0x13); if (home.Len > 0) { var p = home; SetWindowPlacement(src, ref p); } } Program.Island.Flash("Продолжаю видео…", null, 4);
        var h = await StartPlayer(e); loading = false; if (one != this) { StopPlayer(); return; } if (h == IntPtr.Zero) { Program.Island.Flash("Не получилось продолжить видео", null, 5); Close(); return; } src = h; Attach();
    }
    async Task<IntPtr> StartPlayer(string embed)
    {
        var page = Voice.LocalUrl("play/" + Convert.ToBase64String(Encoding.UTF8.GetBytes(embed)).Replace('+', '-').Replace('/', '_').TrimEnd('=')); var exe = Voice.Browser; if (page == null || exe == null) return IntPtr.Zero; profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ostrovok", Program.Testing ? "video-test" : "video"); Directory.CreateDirectory(profile);
        int w = 854, hh = (int)(854 / Math.Clamp(ratio, .5, 2.4)); if (hh > 760) { w = (int)(760 * ratio); hh = 760; } var b = Scr.Bounds; var si = new ProcessStartInfo(exe) { UseShellExecute = false };
        foreach (var a in new[] { "--app=" + page, "--user-data-dir=" + profile, "--no-first-run", "--no-default-browser-check", "--disable-sync", "--disable-extensions", "--hide-crash-restore-bubble", "--autoplay-policy=no-user-gesture-required", "--disable-backgrounding-occluded-windows", "--disable-renderer-backgrounding", "--disable-features=CalculateNativeWinOcclusion", $"--window-size={w + 16},{hh + 40}", $"--window-position={b.Right - 9},{b.Bottom - 1}" }) si.ArgumentList.Add(a); if (Program.Testing) si.ArgumentList.Add("--mute-audio");
        var before = Native.GetForegroundWindow(); player = Process.Start(si); for (int i = 0; i < 100; i++) { await Task.Delay(200); if (Native.FindByTitle("Островок: проигрыватель") is var h && h != IntPtr.Zero) { Native.AddEx(h, Native.EX_TOOL); Native.SetWindowPos(h, (IntPtr)(-1), b.Right - 9, b.Bottom - 1, w + 16, hh + 40, 0x10); if (Native.GetForegroundWindow() == h) Native.SetForegroundWindow(before); return h; } } return IntPtr.Zero;
    }
    void StopPlayer() { try { if (player is { HasExited: false }) player.Kill(true); } catch { } player = null; }
    /// <summary>Страница с одним проигрывателем на всё окно.</summary>
    public static string Page(string code)
    {
        string u; try { var s = code.Replace('-', '+').Replace('_', '/'); u = Encoding.UTF8.GetString(Convert.FromBase64String(s.PadRight((s.Length + 3) / 4 * 4, '='))); } catch { return null; } if (!u.StartsWith("https://")) return null;
        return "<!doctype html><meta charset=\"utf-8\"><meta name=\"referrer\" content=\"strict-origin-when-cross-origin\"><title>Островок: проигрыватель</title><style>html,body{margin:0;height:100%;background:#000;overflow:hidden}iframe{border:0;width:100%;height:100%;display:block}</style><iframe allow=\"autoplay; encrypted-media; fullscreen\" referrerpolicy=\"strict-origin-when-cross-origin\" src=\"" + System.Net.WebUtility.HtmlEncode(u) + "\"></iframe>";
    }

    /// <summary>Адрес открытой страницы из строки браузера. Нужен, только чтобы продолжить видео после закрытия, и остаётся на компьютере.</summary>
    public static string Address(IntPtr h)
    {
        try
        {
            var root = AutomationElement.FromHandle(h); var edit = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit); var q = new Queue<(AutomationElement E, int D)>(); q.Enqueue((root, 0)); int n = 0; var walk = TreeWalker.ControlViewWalker;
            while (q.Count > 0 && n++ < 400)
            {
                var (e, d) = q.Dequeue(); for (var c = walk.GetFirstChild(e); c != null; c = walk.GetNextSibling(c))
                {
                    var t = c.Current.ControlType; if (t == ControlType.Document) continue; // саму страницу не читаем
                    if (t == ControlType.Edit && c.TryGetCurrentPattern(ValuePattern.Pattern, out var v) && ((ValuePattern)v).Current.Value is { Length: > 4 } s && s.Contains('.') && !s.Contains(' ')) return s; if (d < 12) q.Enqueue((c, d + 1));
                }
            }
        }
        catch (Exception e) { Program.Log("адрес видео: " + e.Message); }
        return null;
    }

    public static string TestState => one == null ? "нет" : $"за углом {one.tucked}, свой проигрыватель {one.ours}, адрес {one.url ?? "—"}, место {one.Left:0},{one.Top:0} {one.Width:0}x{one.Height:0}";
}
