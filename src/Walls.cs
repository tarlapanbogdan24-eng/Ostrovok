using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Ostrovok;

/// <summary>Обычные обои ставит через Windows, живые показывает в окне позади значков.</summary>
static class Walls
{
    static Window win; static MediaElement video; static GifImage gif; static LiveScene scene; static bool paused; public static string Error;
    static Settings S => Settings.S;
    public static bool IsVideo(string f) => Path.GetExtension(f).ToLowerInvariant() is ".mp4" or ".wmv" or ".m4v" or ".mov" or ".avi";
    static bool IsLive(string f) => f.StartsWith("scene:") || IsVideo(f) || f.EndsWith(".gif", StringComparison.OrdinalIgnoreCase);

    public static void Start() { if (S.Live != null) ShowLive(S.Live); }
    public static void Use(string f)
    {
        Error = null; if (IsLive(f)) { S.Live = f; ShowLive(f); }
        else
        {
            S.OriginalWallpaper ??= Native.GetWallpaper(); CloseLive(); S.Live = null; Native.SetWallpaper(f);
        }
        Settings.Save(); Program.Island.Refresh(5);
    }
    public static void StopLive() { S.Live = null; Error = null; Settings.Save(); CloseLive(); Program.Island.Refresh(5); }
    public static void Restore()
    {
        S.Live = null; CloseLive(); if (S.OriginalWallpaper != null) { Native.SetWallpaper(S.OriginalWallpaper); S.OriginalWallpaper = null; } Settings.Save(); Program.Island.Refresh(5);
    }
    static void ShowLive(string f)
    {
        CloseLive();
        try
        {
            FrameworkElement view;
            if (f.StartsWith("scene:")) view = scene = new LiveScene(f[6..]);
            else if (!File.Exists(f)) { Error = "Файл обоев не найден: " + Path.GetFileName(f); return; }
            else if (IsVideo(f))
            {
                video = new MediaElement { Source = new Uri(f), LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Close, Stretch = Stretch.UniformToFill, Volume = S.WallVolume, IsMuted = S.WallVolume < .01 };
                var v = video; v.MediaEnded += (_, _) => { v.Position = TimeSpan.FromMilliseconds(1); v.Play(); }; v.MediaFailed += (_, e) => { Program.Log("video: " + e.ErrorException?.Message); Error = "Windows не смогла открыть это видео. Попробуйте MP4 с кодеком H.264"; CloseLive(); }; view = v;
            }
            else { gif = new GifImage(f, (int)Math.Min(1280, Scr.W)) { Stretch = Stretch.UniformToFill }; view = gif; }
            var b = Scr.Bounds; var vs = System.Windows.Forms.SystemInformation.VirtualScreen;
            win = new Window { Title = "Островок: обои", WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Background = Brushes.Black, Width = Scr.W, Height = Scr.H, Left = 0, Top = 0, Content = view, IsHitTestVisible = false };
            win.SourceInitialized += (_, _) =>
            {
                var h = new WindowInteropHelper(win).Handle; Native.AddEx(h, Native.EX_TOOL | Native.EX_NOACTIVATE); var host = Native.WallpaperHost();
                Native.SetWindowLong(h, Native.GWL_STYLE, (IntPtr)((Native.GetWindowLong(h, Native.GWL_STYLE).ToInt64() & ~0x80000000L) | 0x40000000L)); Native.SetParent(h, host); Native.SetWindowPos(h, IntPtr.Zero, b.X - vs.X, b.Y - vs.Y, b.Width, b.Height, 0x14);
            };
            win.Show(); video?.Play(); paused = false; Tick();
        }
        catch (Exception e) { Program.Log("wall: " + e); Error = "Не получилось показать эти обои"; CloseLive(); }
    }
    /// <summary>Уменьшенный кадр живых обоев для стекла.</summary>
    public static System.Windows.Media.Imaging.BitmapSource Snapshot(int w, int h)
    {
        if (win?.Content is not FrameworkElement { ActualWidth: > 10 } v) return null; var d = new DrawingVisual(); using (var dc = d.RenderOpen()) dc.DrawRectangle(new VisualBrush(v), null, new(0, 0, w, h)); var t = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); t.Render(d); return t;
    }
    public static void CloseLive()
    {
        var w = win; win = null; video?.Close(); video = null; gif = null; scene = null; if (w == null) return; try { w.Close(); } catch { }
        Native.SetWallpaper(Native.GetWallpaper()); // перерисовать обычные обои
    }
    public static void Reattach() { if (S.Live != null) ShowLive(S.Live); }
    public static void SetVolume() { if (video != null) { video.Volume = S.WallVolume; video.IsMuted = S.WallVolume < .01; } }
    public static void Tick()
    {
        if (win == null) return; bool p = S.Perf == 0 || Fx.Fullscreen || Native.ForegroundIsMaximized(); if (p == paused && scene?.Running == !p) return; if (p == paused && scene == null) return; paused = p;
        if (video != null) { if (p) video.Pause(); else video.Play(); } if (gif != null) gif.Paused = p; if (scene != null) scene.Running = !p;
    }
}

/// <summary>Встроенные живые обои. Рисуются видеокартой, поэтому почти не нагружают процессор.</summary>
class LiveScene : Canvas
{
    public static readonly (string, string)[] Names = [("aurora", "Северное сияние"), ("village", "Зимняя деревня"), ("space", "Звёздный полёт")];
    readonly string kind; readonly List<Action<double>> anim = new(); readonly DispatcherTimer timer = new(); double t; DateTime last; bool built; const double W = 1600, H = 900; readonly Random r = new(7);
    public bool Running { get => timer.IsEnabled; set { if (value) { timer.Interval = TimeSpan.FromMilliseconds(new[] { 1000, 110, 45, 28 }[Settings.S.Perf]); last = DateTime.Now; timer.Start(); } else timer.Stop(); } }
    public LiveScene(string kind)
    {
        this.kind = kind; ClipToBounds = true; timer.Tick += (_, _) => { var n = DateTime.Now; t += Math.Min(.2, (n - last).TotalSeconds); last = n; foreach (var a in anim) a(t); }; SizeChanged += (_, _) => Build(); Unloaded += (_, _) => timer.Stop();
    }
    void Build()
    {
        if (!built) { built = true; switch (kind) { case "aurora": Aurora(); break; case "village": Village(); break; default: Space(); break; } foreach (var a in anim) a(3); }
        double k = Math.Max(ActualWidth / W, ActualHeight / H); foreach (FrameworkElement c in Children) c.RenderTransform = new MatrixTransform(k, 0, 0, k, (ActualWidth - W * k) / 2, (ActualHeight - H * k) / 2);
    }
    static LinearGradientBrush Grad(double angle, params (string, double)[] s) { var b = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = angle == 0 ? new(1, 0) : new(0, 1) }; foreach (var (c, o) in s) b.GradientStops.Add(new(Ui.C(c), o)); b.Freeze(); return b; }
    Layer Add(Action<DrawingContext> d) { var l = new Layer(d); Children.Add(l); return l; }

    void Stars(int n, double maxY) => Add(dc => { for (int i = 0; i < n; i++) { double s = .5 + r.NextDouble() * 1.3; dc.PushOpacity(.35 + r.NextDouble() * .65); dc.DrawEllipse(Brushes.White, null, new(r.NextDouble() * W, r.NextDouble() * maxY), s, s); dc.Pop(); } });
    void Twinkle(int groups, double maxY) { for (int g = 0; g < groups; g++) { double ph = g * 1.9; var l = Add(dc => { for (int i = 0; i < 14; i++) { double s = 1.4 + r.NextDouble() * 1.2; dc.DrawEllipse(Brushes.White, null, new(r.NextDouble() * W, r.NextDouble() * maxY), s, s); } }); anim.Add(x => l.Opacity = .5 + .5 * Math.Sin(x * 1.3 + ph)); } }
    static Geometry Hills(double y, double amp, double seed, double step = 8) { var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(new(0, H), true, true); for (double x = 0; x <= W; x += step) c.LineTo(new(x, y - amp * (.5 + .3 * Math.Sin(x * .004 + seed) + .15 * Math.Sin(x * .011 + seed * 2.3) + .05 * Math.Sin(x * .03 + seed))), true, true); c.LineTo(new(W, H), true, true); } g.Freeze(); return g; }
    static void Fir(DrawingContext dc, double x, double y, double h, Brush b, Brush snow = null)
    {
        for (int i = 0; i < 4; i++) { double w = h * (.13 + i * .075), top = y - h + i * h * .2; var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(new(x, top), true, true); c.LineTo(new(x + w, top + h * .32), true, true); c.LineTo(new(x - w, top + h * .32), true, true); } dc.DrawGeometry(b, null, g); if (snow != null) dc.DrawLine(new(snow, h * .018), new(x - w * .75, top + h * .24), new(x, top + h * .02)); }
    }

    void Aurora()
    {
        Add(dc => dc.DrawRectangle(Grad(1, ("#050A1E", 0), ("#0C2440", .55), ("#1A4258", 1)), null, new(0, 0, W, H))); Stars(260, 620); Twinkle(3, 520);
        string[] c = ["#3DF2A2", "#35D6C8", "#7C6CFF", "#46F58C"];
        for (int i = 0; i < 4; i++)
        {
            int n = i; double y = 150 + i * 55; var col = c[i][1..];
            var l = Add(dc =>
            {
                // Лента из тонких вертикальных лучей с мягкими краями
                var b = Grad(1, ("#00" + col, 0), ("#50" + col, .55), ("#90" + col, .82), ("#00" + col, 1));
                for (double x = -400; x < W + 400; x += 14) { double yy = y + Math.Sin(x * .0042 + n) * 70 + Math.Sin(x * .011 + n * 2) * 24, hh = 210 + Math.Sin(x * .017 + n * 3) * 60 + Math.Sin(x * .05) * 22; dc.DrawRectangle(b, null, new(x, yy, 14.6, hh)); }
            });
            var mv = new TranslateTransform(); l.Shift = mv; anim.Add(x => { mv.X = Math.Sin(x * .09 + n * 1.4) * 190; mv.Y = Math.Sin(x * .16 + n) * 18; l.Opacity = .45 + .3 * Math.Sin(x * .33 + n * 1.8); });
        }
        Add(dc => { dc.DrawGeometry(Ui.B("#12293B"), null, Hills(760, 190, 1.2)); dc.DrawGeometry(Ui.B("#0B1B2A"), null, Hills(830, 120, 4)); var b = Ui.B("#06111C"); for (int i = 0; i < 52; i++) Fir(dc, i * 32 + r.Next(-12, 12), 905, 90 + r.Next(110), b); });
    }

    void Village()
    {
        Add(dc => { dc.DrawRectangle(Grad(1, ("#101B42", 0), ("#34477F", .5), ("#8D7FAE", .8)), null, new(0, 0, W, H)); dc.DrawEllipse(Ui.B("#22FFF3D0"), null, new(1220, 170), 105, 105); dc.DrawEllipse(Ui.B("#FFF3D0"), null, new(1220, 170), 56, 56); }); Stars(150, 420); Twinkle(3, 380);
        Add(dc => { dc.DrawGeometry(Ui.B("#6D7DB2"), null, Hills(620, 170, .6)); dc.DrawGeometry(Ui.B("#93A5D2"), null, Hills(700, 120, 3.1)); for (int i = 0; i < 22; i++) Fir(dc, r.Next(1600), 690 + r.Next(30), 70 + r.Next(60), Ui.B("#37507A"), Ui.B("#B8C8E8")); dc.DrawGeometry(Grad(1, ("#D5E1F6", 0), ("#A9BCE2", 1)), null, Hills(800, 90, 5)); });
        (double X, double Y, double S)[] houses = [(190, 760, 1), (440, 795, 1.2), (760, 770, 1), (1030, 800, 1.25), (1330, 765, 1.05)];
        Add(dc =>
        {
            foreach (var (x, y, s) in houses)
            {
                dc.PushTransform(new MatrixTransform(s, 0, 0, s, x, y)); dc.DrawRectangle(Ui.B("#5B3A3E"), null, new(-60, -70, 120, 70)); dc.DrawRectangle(Ui.B("#452B30"), null, new(30, -140, 18, 45)); dc.DrawGeometry(Ui.B("#EEF4FF"), null, Geometry.Parse("M-76,-66 L0,-132 L76,-66 Z")); dc.DrawGeometry(Ui.B("#6E474B"), null, Geometry.Parse("M-56,-66 L0,-114 L56,-66 Z"));
                dc.DrawRectangle(Ui.B("#3A2226"), null, new(-12, -42, 24, 42)); dc.DrawRectangle(Ui.B("#FFD47A"), null, new(-48, -52, 26, 24)); dc.DrawRectangle(Ui.B("#FFD47A"), null, new(22, -52, 26, 24)); dc.Pop();
            }
            dc.DrawGeometry(Grad(1, ("#F2F7FF", 0), ("#C3D3F0", 1)), null, Hills(872, 62, 2.4)); foreach (var (x, h) in new[] { (70.0, 250.0), (610, 190), (900, 160), (1210, 210), (1530, 280) }) Fir(dc, x, 868, h, Ui.B("#1E4A48"), Ui.B("#E4EEFF"));
        });
        for (int i = 0; i < houses.Length; i++)
        {
            var (x, y, s) = houses[i]; int n = i; var glow = Add(dc => { var b = new RadialGradientBrush(Ui.C("#70FFC85A"), Ui.C("#00FFC85A")); dc.DrawEllipse(b, null, new(x - 35 * s, y - 40 * s), 55 * s, 45 * s); dc.DrawEllipse(b, null, new(x + 35 * s, y - 40 * s), 55 * s, 45 * s); }); anim.Add(t => glow.Opacity = .65 + .35 * Math.Sin(t * 1.1 + n * 2));
            for (int k = 0; k < 3; k++) { int q = k; var smoke = Add(dc => dc.DrawEllipse(Ui.B("#D8DEEE"), null, new(x + 39 * s, y - 145 * s), 13, 11)); var mv = new TranslateTransform(); smoke.Shift = mv; anim.Add(t => { double p = (t * .16 + q / 3.0 + n * .17) % 1; mv.Y = -p * 95; mv.X = Math.Sin(p * 5 + n) * 14 + p * 22; smoke.Opacity = .45 * Math.Sin(p * Math.PI); }); }
        }
    }

    void Space()
    {
        Add(dc => { dc.DrawRectangle(Grad(1, ("#070716", 0), ("#140F2E", .6), ("#22153F", 1)), null, new(0, 0, W, H)); foreach (var (c, x, y, s) in new[] { ("#5B3FD0", 420.0, 320.0, 520.0), ("#C04A9E", 1120, 560, 460), ("#2C7BD6", 1300, 200, 400) }) dc.DrawEllipse(new RadialGradientBrush(Ui.C("#58" + c[1..]), Ui.C("#00" + c[1..])), null, new(x, y), s, s * .7); });
        for (int g = 0; g < 6; g++)
        {
            int n = g; var l = Add(dc => { for (int i = 0; i < 70; i++) { double a = r.NextDouble() * Math.Tau, d = 60 + r.NextDouble() * 1100, s = .7 + r.NextDouble() * 1.1; dc.DrawEllipse(Brushes.White, null, new(800 + Math.Cos(a) * d, 450 + Math.Sin(a) * d), s, s); } }); var z = new ScaleTransform(1, 1, 800, 450); l.Shift = z;
            anim.Add(t => { double p = (t * .035 + n / 6.0) % 1; z.ScaleX = z.ScaleY = .25 + p * p * 2.6; l.Opacity = Math.Sin(p * Math.PI); });
        }
        var shot = Add(dc => dc.DrawLine(new(Grad(0, ("#00FFFFFF", 0), ("#FFFFFF", 1)), 2.6), new(0, 0), new(190, 72))); var m = new TranslateTransform(); shot.Shift = m; anim.Add(t => { double p = t % 7; int k = (int)(t / 7); if (p > 1) { shot.Opacity = 0; return; } shot.Opacity = Math.Sin(p * Math.PI); m.X = (k * 377 % 1000) + p * 620; m.Y = (k * 151 % 320) + p * 236; });
    }

    /// <summary>Слой рисуется один раз, потом только сдвигается и меняет прозрачность.</summary>
    class Layer : FrameworkElement
    {
        readonly DrawingVisual v = new(); public Transform Shift { set => v.Transform = value; }
        public Layer(Action<DrawingContext> d) { using (var dc = v.RenderOpen()) d(dc); AddVisualChild(v); }
        protected override int VisualChildrenCount => 1; protected override Visual GetVisualChild(int i) => v;
    }
}
