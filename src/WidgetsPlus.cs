using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Ostrovok;

/// <summary>Живые виджеты: лицо помощника, гифка или видео, часы на видео.</summary>
static class WidgetsPlus
{
    static Settings S => Settings.S;
    /// <summary>Лицо помощника: танцует под музыку, нажатие — поговорить.</summary>
    public static (FrameworkElement, Action) Face()
    {
        var f = new PixelFace(150); var move = new TranslateTransform(); var turn = new RotateTransform(); var size = new ScaleTransform(1, 1); f.RenderTransformOrigin = new(.5, .9); f.RenderTransform = new TransformGroup { Children = { size, turn, move } }; var box = new Grid { Width = 190, Height = 190, Background = Ui.B("#01000000"), Cursor = Cursors.Hand }; f.HorizontalAlignment = HorizontalAlignment.Center; f.VerticalAlignment = VerticalAlignment.Bottom; f.Margin = new(0, 0, 0, 6); box.Children.Add(f);
        var say = Ui.Text("", 13.5, null, false, true); say.MaxWidth = 240; say.TextAlignment = TextAlignment.Center; var cloud = new Border { Child = say, Background = Ui.B("#F0101218"), CornerRadius = new(14), Padding = new(13, 8, 13, 9), HorizontalAlignment = HorizontalAlignment.Center, Visibility = Visibility.Collapsed };
        Point at = default; box.ToolTip = "Нажмите и говорите. Перетащить можно за лицо"; // короткое нажатие — разговор, а если потянуть, окно поедет
        box.PreviewMouseLeftButtonDown += (_, _) => at = Native.CursorPos(out var p) ? new(p.X, p.Y) : default; double t = 0, amp = 0; var clock = DateTime.Now; var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(S.Perf <= 1 ? 66 : 33) };
        timer.Tick += (_, _) =>
        {
            if (Fx.Fullscreen) return; var n = DateTime.Now; double dt = Math.Min(.2, (n - clock).TotalSeconds); clock = n; f.Step(dt); bool dance = Media.Has && Media.Playing && !Assistant.Busy; amp += ((dance ? 1 : 0) - amp) * Math.Min(1, dt * 4); t += dt;
            double b = t * Math.PI * 2 * 1.0, hop = Math.Abs(Math.Sin(b)); move.Y = -hop * 15 * amp - (Assistant.Now == Assistant.Mood.Listening ? Assistant.Level * 12 : 0); move.X = Math.Sin(b / 2) * 12 * amp; turn.Angle = Math.Sin(b) * 9 * amp + Math.Sin(t * 1.3) * 1.5; size.ScaleY = 1 - (1 - hop) * .09 * amp + Math.Sin(t * 2) * .012; size.ScaleX = 1 + (1 - hop) * .07 * amp;
        };
        box.Loaded += (_, _) => { clock = DateTime.Now; timer.Start(); }; box.Unloaded += (_, _) => timer.Stop();
        var root = Ui.V(cloud, box); root.Tag = (Action)(() => { if (Native.CursorPos(out var p) && Math.Abs(p.X - at.X) + Math.Abs(p.Y - at.Y) < 6) Assistant.Toggle(); });
        return (root, () => { var s = Assistant.Bubble ?? Assistant.Line; cloud.Visibility = s == null ? Visibility.Collapsed : Visibility.Visible; if (s != null && say.Text != s) say.Text = s.Length > 420 ? s[..417] + "…" : s; f.InvalidateVisual(); });
    }

    // ---------- гифки и видео ----------
    static readonly string[] video = [".mp4", ".webm", ".mkv", ".mov", ".avi", ".wmv", ".m4v"];
    public static string Pick(string title)
    {
        var d = new Microsoft.Win32.OpenFileDialog { Title = title, Filter = "Гифки, видео и картинки|*.gif;*.mp4;*.webm;*.mov;*.avi;*.wmv;*.mkv;*.m4v;*.png;*.jpg;*.jpeg;*.webp|Все файлы|*.*" }; return d.ShowDialog() == true ? d.FileName : null;
    }
    /// <summary>Картинка, гифка или видео без звука по кругу. В играх и полноэкранном видео замирает.</summary>
    static FrameworkElement Media_(string file, double w, double h, Action<string> fail)
    {
        if (!video.Contains(Path.GetExtension(file).ToLowerInvariant())) { if (Path.GetExtension(file).Equals(".gif", StringComparison.OrdinalIgnoreCase)) { var g = new GifImage(file, 420) { Stretch = Stretch.UniformToFill }; Hook(g, v => g.Paused = v); return g; } return new Image { Source = Ui.LoadImage(file, 700), Stretch = Stretch.UniformToFill }; }
        var m = new MediaElement { Source = new Uri(file), LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Close, IsMuted = true, Volume = 0, Stretch = Stretch.UniformToFill, Width = w, Height = h }; m.MediaEnded += (_, _) => { m.Position = TimeSpan.Zero; m.Play(); }; m.MediaFailed += (_, e) => { Program.Log("видео виджета: " + e.ErrorException?.Message); fail("Windows не умеет играть это видео. Попробуйте MP4"); }; m.Loaded += (_, _) => m.Play(); Hook(m, v => { if (v) m.Pause(); else m.Play(); }); return m;
    }
    static void Hook(FrameworkElement e, Action<bool> pause) { bool was = false; var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; t.Tick += (_, _) => { if (Fx.Fullscreen != was) pause(was = Fx.Fullscreen); }; e.Loaded += (_, _) => t.Start(); e.Unloaded += (_, _) => t.Stop(); }
    static Border Frame(UIElement child, double w, double h) => new() { Width = w, Height = h, Child = child, Background = Ui.B("#D0101218"), CornerRadius = new(20), Clip = new RectangleGeometry(new(0, 0, w, h), 20, 20) };
    static FrameworkElement Empty(string text, Action pick) { var b = Ui.TextBtn("Выбрать файл", pick, true, "\uE8B7"); b.HorizontalAlignment = HorizontalAlignment.Center; b.Margin = new(0, 10, 0, 0); var t = Ui.Text(text, 13, Ui.Dim, false, true); t.TextAlignment = TextAlignment.Center; t.MaxWidth = 200; var v = Ui.V(t, b); v.VerticalAlignment = VerticalAlignment.Center; return v; }
    static (double W, double H) SizeOf(string f) { try { if (!video.Contains(Path.GetExtension(f).ToLowerInvariant())) { using var i = System.Drawing.Image.FromFile(f); double k = Math.Min(260.0 / i.Width, 240.0 / i.Height); return (Math.Max(60, i.Width * k), Math.Max(60, i.Height * k)); } } catch { } return (288, 162); }
    public static void ChooseGif() { if (Pick("Гифка, картинка или видео") is { } f) { S.GifFile = f; Settings.Save(); Widgets.Remake("gif"); } }
    public static void ChooseClock() { if (Pick("Видео или гифка для часов") is { } f) { S.ClockFile = f; Settings.Save(); Widgets.Remake("clockvideo"); } }

    public static (FrameworkElement, Action) Gif()
    {
        var f = S.GifFile; if (f == null || !File.Exists(f)) return (Frame(Empty(f == null ? "Гифка, картинка или видео" : "Файл не найден: его удалили или перенесли", ChooseGif), 230, 150), null); var (w, h) = SizeOf(f); Border b = null; try { b = Frame(Media_(f, w, h, s => b.Child = Empty(s, ChooseGif)), w, h); } catch (Exception e) { Program.Log("гифка: " + e.Message); b = Frame(Empty("Этот файл не открывается", ChooseGif), 230, 150); } b.Background = Brushes.Transparent; return (b, null);
    }
    public static (FrameworkElement, Action) ClockVideo()
    {
        const double W = 340, H = 191; var f = S.ClockFile; var g = new Grid(); var t = Ui.Text("", 62, Brushes.White, true); var d = Ui.Text("", 16, Brushes.White); t.HorizontalAlignment = d.HorizontalAlignment = HorizontalAlignment.Center; foreach (var x in new[] { t, d }) x.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 12, ShadowDepth = 1, Opacity = .85 }; var text = Ui.V(t, d); text.VerticalAlignment = VerticalAlignment.Center; text.IsHitTestVisible = false;
        if (f != null && File.Exists(f)) try { g.Children.Add(Media_(f, W, H, s => { g.Children.Clear(); g.Children.Add(Empty(s, ChooseClock)); })); } catch (Exception e) { Program.Log("часы: " + e.Message); f = null; }
        if (f == null || !File.Exists(f)) { g.Background = new LinearGradientBrush(Ui.C("#27407A"), Ui.C("#5A2C6E"), 30); var b = Ui.TextBtn("Выбрать видео", ChooseClock, false, "\uE8B7"); b.HorizontalAlignment = HorizontalAlignment.Center; b.VerticalAlignment = VerticalAlignment.Bottom; b.Margin = new(0, 0, 0, 10); g.Children.Add(b); text.Margin = new(0, 0, 0, 34); } g.Children.Add(text);
        return (Frame(g, W, H), () => { var n = DateTime.Now; var s = n.ToString("HH:mm"); if (t.Text == s) return; t.Text = s; d.Text = n.ToString("dddd, d MMMM", Ui.Ru); });
    }
}
