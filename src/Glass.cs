using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Ostrovok;

/// <summary>Цвета острова и виджетов и «жидкое стекло»: обои под виджетом размываются, преломляются у края и подкрашиваются.</summary>
static class Glass
{
    static Settings S => Settings.S; const int Shrink = 3;
    static int[] back; static int bw, bh; static string backKey; static DateTime liveAt;
    public static event Action Changed;
    static readonly Color night = Ui.C("#101218");
    public static Color Tint(string hex) { try { return hex == null ? night : Ui.C(hex); } catch { return night; } }
    static Color Mix(Color a, Color b, double k) => Color.FromRgb((byte)(a.R + (b.R - a.R) * k), (byte)(a.G + (b.G - a.G) * k), (byte)(a.B + (b.B - a.B) * k));
    /// <summary>Сплошной цвет всегда остаётся тёмным, чтобы белый текст читался.</summary>
    public static Color Solid(string hex, double alpha) { var c = hex == null ? night : Mix(night, Tint(hex), .42); c.A = (byte)(255 * alpha); return c; }

    // ---------- обои ----------
    static void Load()
    {
        var b = Scr.Bounds; bool live = S.Live != null; var path = Native.GetWallpaper(); var key = $"{b}|{S.Live ?? path}"; try { if (!live && File.Exists(path)) key += File.GetLastWriteTimeUtc(path); } catch { }
        if (key == backKey && (!live || (DateTime.Now - liveAt).TotalSeconds < 4)) return; backKey = key; liveAt = DateTime.Now; int w = b.Width / Shrink, h = b.Height / Shrink; BitmapSource src = null;
        try { src = live ? Walls.Snapshot(w, h) : Fit(path, w, h); } catch (Exception e) { Program.Log("glass: " + e.Message); }
        if (src == null) { back = null; return; } var px = new int[w * h]; new FormatConvertedBitmap(src, PixelFormats.Bgr32, null, 0).CopyPixels(px, w * 4, 0); Blur(px, w, h, 2); Blur(px, w, h, 1); back = px; bw = w; bh = h;
    }
    /// <summary>Кладёт картинку так же, как её показывает Windows.</summary>
    static BitmapSource Fit(string path, int w, int h)
    {
        var v = new DrawingVisual(); int style = 10; Color bg = Colors.Black;
        try { using var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop"); int.TryParse(k?.GetValue("WallpaperStyle") as string, out style); using var c = Registry.CurrentUser.OpenSubKey(@"Control Panel\Colors"); if ((c?.GetValue("Background") as string)?.Split(' ') is { Length: 3 } p) bg = Color.FromRgb(byte.Parse(p[0]), byte.Parse(p[1]), byte.Parse(p[2])); } catch { }
        using (var dc = v.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(bg), null, new(0, 0, w, h));
            if (File.Exists(path)) { var img = Ui.LoadImage(path, style == 0 ? 0 : w); double iw = img.PixelWidth, ih = img.PixelHeight, k = style switch { 6 => Math.Min(w / iw, h / ih), 0 => 1.0 / Shrink, _ => Math.Max(w / iw, h / ih) }; var r = style == 2 ? new Rect(0, 0, w, h) : new Rect((w - iw * k) / 2, (h - ih * k) / 2, iw * k, ih * k); dc.DrawImage(img, r); }
        }
        var t = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); t.Render(v); return t;
    }
    static void Blur(int[] p, int w, int h, int r)
    {
        var t = new int[p.Length]; int n = 2 * r + 1;
        void Pass(int[] a, int[] o, int len, int count, int step, int line)
        {
            for (int y = 0; y < count; y++)
            {
                int at = y * line, R = 0, G = 0, B = 0; int At(int i) => a[at + Math.Clamp(i, 0, len - 1) * step];
                for (int i = -r; i <= r; i++) { int c = At(i); R += c >> 16 & 255; G += c >> 8 & 255; B += c & 255; }
                for (int i = 0; i < len; i++) { o[at + i * step] = (R / n) << 16 | (G / n) << 8 | B / n; int c = At(i + r + 1), d = At(i - r); R += (c >> 16 & 255) - (d >> 16 & 255); G += (c >> 8 & 255) - (d >> 8 & 255); B += (c & 255) - (d & 255); }
            }
        }
        Pass(p, t, w, h, 1, w); Pass(t, p, h, w, w, 1);
    }

    // ---------- стекло ----------
    /// <summary>x, y — место на экране в пикселях. Возвращает null, если обои прочитать не удалось.</summary>
    public static BitmapSource Render(double x, double y, int w, int h, double radius, Color tint)
    {
        Load(); if (back == null || w < 8 || h < 8) return null; w = Math.Min(w, 2000); h = Math.Min(h, 1400); var o = new int[w * h]; double edge = Math.Min(26, Math.Min(w, h) * .45), hw = w / 2.0, hh = h / 2.0; radius = Math.Min(radius, Math.Min(hw, hh));
        Parallel.For(0, h, j =>
        {
            for (int i = 0; i < w; i++)
            {
                // Расстояние до края скруглённого прямоугольника и направление наружу
                double px = i + .5 - hw, py = j + .5 - hh, qx = Math.Abs(px) - (hw - radius), qy = Math.Abs(py) - (hh - radius), nx, ny, d;
                if (qx > 0 && qy > 0) { double l = Math.Sqrt(qx * qx + qy * qy); d = radius - l; nx = qx / l * Math.Sign(px); ny = qy / l * Math.Sign(py); } else if (qx > qy) { d = radius - qx; nx = Math.Sign(px); ny = 0; } else { d = radius - qy; nx = 0; ny = Math.Sign(py); }
                double t = Math.Clamp(1 - d / edge, 0, 1), bend = t * t * 34; var (r, g, b) = Sample((x + i - nx * bend * 1.6) / Shrink, (y + j - ny * bend * 1.6) / Shrink);
                double k = .34, shade = .58; r = (r + (tint.R - r) * k) * shade; g = (g + (tint.G - g) * k) * shade; b = (b + (tint.B - b) * k) * shade;
                // Блик сверху слева и слабее снизу справа, как на толстой капле
                double li = -(nx * .55 + ny * .83), rim = Math.Pow(t, 7), light = rim * (Math.Pow(Math.Max(0, li), 1.6) * .85 + Math.Pow(Math.Max(0, -li), 2.2) * .4 + .1) + (1 - j / (double)h) * .045; if (d < 1.4) light += .16;
                o[j * w + i] = unchecked((int)0xFF000000) | To(r + (255 - r) * light) << 16 | To(g + (255 - g) * light) << 8 | To(b + (255 - b) * light);
            }
        });
        var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, o, w * 4); bmp.Freeze(); return bmp;
    }
    static int To(double v) => (int)Math.Clamp(v, 0, 255);
    static (double, double, double) Sample(double x, double y)
    {
        x = Math.Clamp(x, 0, bw - 1.01); y = Math.Clamp(y, 0, bh - 1.01); int i = (int)x, j = (int)y; double u = x - i, v = y - j; int a = back[j * bw + i], b = back[j * bw + i + 1], c = back[(j + 1) * bw + i], d = back[(j + 1) * bw + i + 1];
        double Ch(int s) => ((a >> s & 255) * (1 - u) + (b >> s & 255) * u) * (1 - v) + ((c >> s & 255) * (1 - u) + (d >> s & 255) * u) * v; return (Ch(16), Ch(8), Ch(0));
    }
    /// <summary>Стекло поверх программ: что под ним, неизвестно, поэтому просто полупрозрачный слой с бликом.</summary>
    public static Brush Plain(Color tint, double alpha)
    {
        var c = Mix(night, tint, .38); Color A(double k, double a) { var m = Mix(c, Colors.White, k); m.A = (byte)(255 * a); return m; }
        var g = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(.12, 1) }; g.GradientStops.Add(new(A(.16, alpha), 0)); g.GradientStops.Add(new(A(.03, alpha), .35)); g.GradientStops.Add(new(A(0, alpha), .8)); g.GradientStops.Add(new(A(.1, alpha), 1)); g.Freeze(); return g;
    }
    static Brush rimBrush;
    public static Brush Rim { get { if (rimBrush != null) return rimBrush; var g = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 1) }; g.GradientStops.Add(new(Ui.C("#B0FFFFFF"), 0)); g.GradientStops.Add(new(Ui.C("#28FFFFFF"), .4)); g.GradientStops.Add(new(Ui.C("#18FFFFFF"), .7)); g.GradientStops.Add(new(Ui.C("#70FFFFFF"), 1)); g.Freeze(); return rimBrush = g; } }

    public static void Apply()
    {
        Ui.WidgetBg.Color = S.GlassWidgets ? Solid(S.WidgetColor, .5) : Solid(S.WidgetColor, Math.Clamp(S.WidgetOpacity, .05, 1)); Changed?.Invoke(); Program.Island?.Skin(); DockBar.Skin();
    }
    static int tick; static string wall;
    /// <summary>Раз в секунду: сменились обои — стекло перерисовывается.</summary>
    public static void Tick()
    {
        if (!S.GlassWidgets && !S.GlassIsland && !(S.DockOn && S.DockGlass)) return; bool live = S.Live != null; if (++tick % (live ? 5 : 3) != 0) return; var w = S.Live ?? Native.GetWallpaper(); if (w == wall && (!live || S.Perf < 2 || Fx.InApp)) return; wall = w; Changed?.Invoke(); Program.Island?.Skin(); DockBar.Skin();
    }

    // ---------- настройки ----------
    static readonly string[] palette = [null, "#6CB8FF", "#3D7BFF", "#8E6CFF", "#D65CFF", "#FF5CA8", "#FF5C5C", "#FF9A3D", "#FFD23D", "#5CE07A", "#2EDDC8", "#FFFFFF"];
    public static FrameworkElement Colors_(string title, Func<string> get, Action<string> set)
        {
            var row = new WrapPanel { Width = 366 }; void Fill()
            {
                row.Children.Clear(); foreach (var c in palette.Append(get() is { } own && !palette.Contains(own) ? own : "").Where(c => c != "")) { var hex = c; bool on = get() == c; var b = new Border { Width = 24, Height = 24, CornerRadius = new(12), Background = c == null ? Ui.B("#1A1D26") : Ui.B(c), BorderBrush = on ? Brushes.White : Ui.Hover, BorderThickness = new(on ? 2.5 : 1), Margin = new(0, 0, 6, 6), Cursor = Cursors.Hand, ToolTip = c ?? "Обычный тёмный" }; b.MouseLeftButtonUp += (_, _) => { set(hex); Settings.Save(); Apply(); Fill(); }; row.Children.Add(b); }
            }
            Fill(); var hue = new HueBar(h => { set(h); Apply(); }, () => { Settings.Save(); Fill(); }) { Width = 354, Height = 14, HorizontalAlignment = HorizontalAlignment.Left }; return Ui.Row(title, "Нажмите на цвет или на радугу", Ui.V(row, hue));
        }
    public static FrameworkElement Settings_()
    {
        return Ui.Box(Ui.V(Ui.Text("Цвет и жидкое стекло", 15, null, true).At(0, 0, 0, 8), Ui.Switch("Стеклянный остров", null, () => S.GlassIsland, v => { S.GlassIsland = v; Apply(); }), Colors_("Цвет острова", () => S.IslandColor, v => S.IslandColor = v), Ui.Switch("Стеклянные виджеты", "Сквозь них видны обои", () => S.GlassWidgets, v => { S.GlassWidgets = v; Apply(); }), Colors_("Цвет виджетов", () => S.WidgetColor, v => S.WidgetColor = v), Ui.Switch("Стеклянная панель", "Та, что внизу вместо панели задач", () => S.DockGlass, v => { S.DockGlass = v; Apply(); }), Colors_("Цвет панели", () => S.DockColor, v => S.DockColor = v)));
    }
}

/// <summary>Радуга для выбора любого оттенка.</summary>
class HueBar : FrameworkElement
{
    readonly Action<string> set; readonly Action done; bool down; static readonly Brush rainbow = Make();
    public HueBar(Action<string> set, Action done) { this.set = set; this.done = done; Cursor = Cursors.Hand; }
    static Brush Make() { var g = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 0) }; for (int i = 0; i <= 12; i++) g.GradientStops.Add(new(Ui.C(Hex(i / 12.0)), i / 12.0)); g.Freeze(); return g; }
    static string Hex(double h) { int F(double n) { double k = (n + h * 6) % 6; return (int)(255 * (1 - .75 * Math.Max(0, Math.Min(Math.Min(k, 4 - k), 1)))); } return $"#{F(5):X2}{F(3):X2}{F(1):X2}"; }
    protected override void OnRender(DrawingContext dc) => dc.DrawRoundedRectangle(rainbow, null, new(0, 0, ActualWidth, ActualHeight), 7, 7);
    void Pick(MouseEventArgs e) => set(Hex(Math.Clamp(e.GetPosition(this).X / ActualWidth, 0, .999)));
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { e.Handled = true; down = true; CaptureMouse(); Pick(e); }
    protected override void OnMouseMove(MouseEventArgs e) { if (down) Pick(e); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (!down) return; e.Handled = true; down = false; ReleaseMouseCapture(); done(); }
}
