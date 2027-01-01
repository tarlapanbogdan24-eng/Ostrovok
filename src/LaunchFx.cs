using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Ostrovok;

/// <summary>Красивое открытие программ: значок вылетает из-под мыши в центр, светится и растворяется, когда окно появилось.</summary>
class LaunchFx : Window
{
    const double Box = 300; static LaunchFx one; static int job;
    class View : FrameworkElement
    {
        public ImageSource Icon; public string Title_; public Color Glow; public double T, Out = -1;
        protected override void OnRender(DrawingContext dc)
        {
            double c = Box / 2, fly = Math.Min(1, T / .42), e = 1 - Math.Pow(1 - fly, 3), o = Out < 0 ? 1 : Math.Max(0, 1 - Out / .32), grow = Out < 0 ? 0 : Out / .32; if (o <= 0) return; dc.PushOpacity(o);
            var halo = new RadialGradientBrush(Color.FromArgb((byte)(150 * e), Glow.R, Glow.G, Glow.B), Color.FromArgb(0, Glow.R, Glow.G, Glow.B)); dc.DrawEllipse(halo, null, new(c, c), 132 * e, 132 * e);
            if (fly >= 1) for (int i = 0; i < 2; i++) { double p = ((T - .42) * .85 + i * .5) % 1; dc.DrawEllipse(null, new(new SolidColorBrush(Color.FromArgb((byte)(190 * (1 - p)), 255, 255, 255)), 2.2), new(c, c), 54 + p * 74, 54 + p * 74); }
            for (int i = 0; i < 10; i++) { double a = i * Math.Tau / 10 + T * 1.6, r = 30 + 66 * e + 5 * Math.Sin(T * 5 + i); dc.DrawEllipse(i % 2 == 0 ? Brushes.White : new SolidColorBrush(Glow), null, new(c + Math.Cos(a) * r, c + Math.Sin(a) * r), 2.6 * e, 2.6 * e); }
            double z = (26 + 62 * e + 4 * Math.Sin(T * 6) * e) * (1 + grow * .9); var q = new Rect(c - z / 2, c - z / 2, z, z); dc.PushTransform(new RotateTransform((1 - e) * -40, c, c));
            if (Icon != null) dc.DrawImage(Icon, q); else { dc.DrawRoundedRectangle(new SolidColorBrush(Glow), null, q, z * .24, z * .24); var g = Ui.Ft(Title_ is { Length: > 0 } ? Title_[..1].ToUpper() : "?", Math.Max(1, z * .5), Ui.Dark, true); dc.DrawText(g, new(c - g.Width / 2, c - g.Height / 2)); } dc.Pop();
            if (fly >= 1 && !string.IsNullOrEmpty(Title_)) { var n = Ui.Ft(Title_, 15, Brushes.White, true); n.MaxTextWidth = Box - 20; n.MaxLineCount = 1; n.Trimming = TextTrimming.CharacterEllipsis; double w = Math.Min(Box - 20, n.Width), y = Box - 36; dc.DrawRoundedRectangle(Ui.B("#C0101218"), null, new(c - w / 2 - 12, y - 4, w + 24, 28), 14, 14); dc.DrawText(n, new(c - w / 2, y)); }
            dc.Pop();
        }
    }
    readonly View view = new() { Width = Box, Height = Box };
    LaunchFx()
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ShowInTaskbar = false; ShowActivated = false; Topmost = true; ResizeMode = ResizeMode.NoResize; IsHitTestVisible = false; Focusable = false; Width = Height = Box; Content = view; Title = "Островок: запуск";
        SourceInitialized += (_, _) => Native.AddEx(new WindowInteropHelper(this).Handle, Native.EX_TOOL | Native.EX_NOACTIVATE | Native.EX_TRANSPARENT);
    }
    /// <summary>path — путь к файлу или shell:AppsFolder\…; значок достаётся в отдельном потоке.</summary>
    public static void Play(string path, string name)
    {
        if (!Settings.S.LaunchFxOn || Settings.S.Perf == 0 || Program.Shots_ || Application.Current == null) return; var d = Application.Current.Dispatcher; int my = Interlocked.Increment(ref job);
        Shell.Later(() => { ImageSource icon = null; try { if (path != null) icon = Shell.Icon(path, 96); } catch { } d.BeginInvoke(() => { if (my == job) try { Run(icon, name); } catch (Exception e) { Program.Log("запуск: " + e.Message); } }); });
    }
    static DispatcherTimer timer;
    static void Run(ImageSource icon, string name)
    {
        one ??= new(); var v = one.view; v.Icon = icon; v.Title_ = name; v.Glow = Ui.Accent.Color; v.T = 0; v.Out = -1; var (mx, my) = Scr.Mouse; double x0 = mx - Box / 2, y0 = my - Box / 2, x1 = Scr.W / 2 - Box / 2, y1 = Scr.H / 2 - Box / 2; one.Left = x0; one.Top = y0; v.InvalidateVisual(); one.Show();
        var before = Native.GetForegroundWindow(); var clock = System.Diagnostics.Stopwatch.StartNew(); double outAt = -1; timer?.Stop(); timer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(Settings.S.Perf == 1 ? 33 : 16) };
        timer.Tick += (s, _) =>
        {
            if (s != timer) { ((DispatcherTimer)s).Stop(); return; } double t = v.T = clock.Elapsed.TotalSeconds, k = Math.Min(1, t / .42), e = 1 - Math.Pow(1 - k, 3); if (k < 1 || one.Left != x1) { one.Left = x0 + (x1 - x0) * e; one.Top = y0 + (y1 - y0) * e - Math.Sin(k * Math.PI) * 40; }
            if (outAt < 0 && t > .75 && (t > 3 || Native.GetForegroundWindow() is var f && f != before && f != IntPtr.Zero && Native.IsAppWindow(f))) outAt = t; if (outAt >= 0) { v.Out = t - outAt; if (v.Out > .32) { timer.Stop(); one.Hide(); return; } } v.InvalidateVisual();
        };
        timer.Start();
    }
    /// <summary>Кадр для самопроверки.</summary>
    public static FrameworkElement ForShot(double t) => new View { Width = Box, Height = Box, Title_ = "Google Chrome", Glow = Ui.Accent.Color, T = t };
}
