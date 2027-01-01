using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using D = System.Drawing;

namespace Ostrovok;

static class Ui
{
    public static readonly SolidColorBrush Accent = new(C("#6CB8FF"));
    public static readonly SolidColorBrush WidgetBg = new(C("#D0101218"));
    public static readonly SolidColorBrush Fg = B("#F4F6FB"), Dim = B("#A3ACBE"), Card = B("#14FFFFFF"), Hover = B("#30FFFFFF"), Dark = B("#0B0C11"), Red = B("#FF6B6B"), Green = B("#63D98B");
    public static readonly FontFamily Mdl = new("Segoe MDL2 Assets"), Font = new("Segoe UI"), Sym = new("Segoe UI Symbol");
    public static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");

    public static Color C(string s) => (Color)ColorConverter.ConvertFromString(s);
    public static SolidColorBrush B(string s) { var b = new SolidColorBrush(C(s)); b.Freeze(); return b; }

    public static TextBlock Text(string s, double size = 13, Brush fg = null, bool bold = false, bool wrap = false) => new()
    {
        Text = s, FontSize = size, Foreground = fg ?? Fg, FontFamily = Font, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
        TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center
    };
    public static TextBlock Icon(string g, double size = 16, Brush fg = null) => new()
    { Text = g, FontFamily = g[0] < 0xE000 ? Sym : Mdl, FontSize = size, Foreground = fg ?? Fg, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };

    public static T At<T>(this T e, double l = 0, double t = 0, double r = 0, double b = 0) where T : FrameworkElement { e.Margin = new(l, t, r, b); return e; }
    public static T Tip<T>(this T e, string s) where T : FrameworkElement { e.ToolTip = s; return e; }

    public static StackPanel V(params UIElement[] c) { var p = new StackPanel(); foreach (var x in c) p.Children.Add(x); return p; }
    public static StackPanel H(params UIElement[] c) { var p = V(c); p.Orientation = Orientation.Horizontal; return p; }
    public static WrapPanel Wrap(params UIElement[] c) { var p = new WrapPanel(); foreach (var x in c) p.Children.Add(x); return p; }

    /// <summary>Сетка с колонками: "*" — растягивается, "auto" или число — ширина.</summary>
    public static Grid Cols(string spec, params UIElement[] c)
    {
        var g = new Grid();
        foreach (var s in spec.Split(' '))
            g.ColumnDefinitions.Add(new() { Width = s == "auto" ? GridLength.Auto : s.EndsWith('*') ? new(s == "*" ? 1 : double.Parse(s[..^1], CultureInfo.InvariantCulture), GridUnitType.Star) : new(double.Parse(s, CultureInfo.InvariantCulture)) });
        for (int i = 0; i < c.Length; i++) if (c[i] != null) { Grid.SetColumn(c[i], i); g.Children.Add(c[i]); }
        return g;
    }

    public static Border Box(UIElement child, double pad = 14) => new() { Background = Card, CornerRadius = new(14), Padding = new(pad), Child = child, Margin = new(0, 0, 0, 10) };

    /// <summary>Кнопка. Нажатие не доходит до окна, поэтому виджет при этом не перетаскивается.</summary>
    public static Border Btn(UIElement content, Action act, Brush bg = null, double pad = 12, double radius = 10)
    {
        var normal = bg ?? Card;
        var b = new Border { Background = normal, CornerRadius = new(radius), Padding = new(pad, pad * .55, pad, pad * .55), Child = content, Cursor = Cursors.Hand };
        b.MouseEnter += (_, _) => { if (bg == null) b.Background = Hover; else b.Opacity = .85; };
        b.MouseLeave += (_, _) => { if (bg == null) b.Background = normal; b.Opacity = 1; };
        b.MouseLeftButtonDown += (_, e) => e.Handled = true;
        b.MouseLeftButtonUp += (_, e) => { e.Handled = true; act(); };
        return b;
    }
    public static Border TextBtn(string s, Action act, bool primary = false, string icon = null)
    {
        var t = Text(s, 13, primary ? Dark : Fg, primary);
        UIElement c = icon == null ? t : H(Icon(icon, 14, primary ? Dark : Fg).At(0, 0, 8), t);
        var b = Btn(c, act, primary ? Accent : null); b.Margin = new(0, 0, 8, 8); return b;
    }
    public static Border IconBtn(string g, double size, Action act, Brush bg = null, Brush fg = null)
    {
        var b = Btn(Icon(g, size, fg), act, bg ?? Brushes.Transparent, 0, size * 1.1);
        b.Width = b.Height = size * 2.2; b.Padding = new(0);
        if (bg == null) { b.MouseEnter += (_, _) => b.Background = Hover; b.MouseLeave += (_, _) => b.Background = Brushes.Transparent; }
        return b;
    }

    public static FrameworkElement Row(string title, string sub, FrameworkElement right)
    {
        var l = V(Text(title, 13.5)); if (sub != null) l.Children.Add(Text(sub, 11.5, Dim, false, true));
        l.VerticalAlignment = VerticalAlignment.Center; l.Margin = new(0, 0, 14, 0); right.VerticalAlignment = VerticalAlignment.Center;
        return Cols("* auto", l, right).At(0, 5, 0, 5);
    }
    public static FrameworkElement Switch(string title, string sub, Func<bool> get, Action<bool> set) => Row(title, sub, new Toggle(get(), v => { set(v); Settings.Save(); }));

    /// <summary>Переключатель из нескольких вариантов.</summary>
    public static FrameworkElement Seg(string[] names, int sel, Action<int> set)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal }; var items = new List<Border>();
        void Paint(int s) { for (int i = 0; i < items.Count; i++) { items[i].Background = i == s ? Accent : Brushes.Transparent; ((TextBlock)items[i].Child).Foreground = i == s ? Dark : Fg; } }
        for (int i = 0; i < names.Length; i++)
        {
            int n = i; var b = new Border { CornerRadius = new(8), Padding = new(10, 5, 10, 5), Child = Text(names[i], 12.5), Cursor = Cursors.Hand };
            b.MouseLeftButtonDown += (_, e) => e.Handled = true; // иначе виджет примет нажатие за перетаскивание
            b.MouseLeftButtonUp += (_, e) => { e.Handled = true; Paint(n); set(n); Settings.Save(); }; items.Add(b); p.Children.Add(b);
        }
        Paint(sel);
        return new Border { Background = Card, CornerRadius = new(10), Padding = new(3), Child = p, HorizontalAlignment = HorizontalAlignment.Left };
    }

    public static TextBox Input(string text, double width) => new()
    { Text = text, Width = width, FontSize = 13, Padding = new(8, 5, 8, 5), Background = B("#22252F"), Foreground = Fg, CaretBrush = Fg, BorderBrush = B("#3A3F4D"), FontFamily = Font };

    public static FormattedText Ft(string s, double size, Brush b, bool bold = false, FontFamily f = null) =>
        new(s, Ru, FlowDirection.LeftToRight, new Typeface(f ?? Font, FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), size, b, 1.0);

    public static string Time(double s) { if (s < 0 || double.IsNaN(s)) s = 0; return s >= 3600 ? $"{(int)s / 3600}:{(int)s / 60 % 60:00}:{(int)s % 60:00}" : $"{(int)s / 60}:{(int)s % 60:00}"; }

    public static void Anim(this UIElement e, DependencyProperty p, double to, int ms, Action done = null)
    {
        var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(Settings.S.Perf == 0 ? 0 : ms)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        if (done != null) a.Completed += (_, _) => done();
        e.BeginAnimation(p, a);
    }

    public static BitmapSource LoadImage(string path, int width)
    {
        var bi = new BitmapImage(); bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        if (width > 0) bi.DecodePixelWidth = width; bi.UriSource = new Uri(path); bi.EndInit(); bi.Freeze(); return bi;
    }

    public const string ScrollStyle = """
<Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ScrollBar">
 <Setter Property="Width" Value="6"/><Setter Property="MinWidth" Value="6"/><Setter Property="Background" Value="Transparent"/>
 <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ScrollBar">
  <Track x:Name="PART_Track" IsDirectionReversed="True"><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType="Thumb"><Border CornerRadius="3" Background="#50FFFFFF"/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track>
 </ControlTemplate></Setter.Value></Setter>
</Style>
""";
}

class Toggle : Border
{
    bool on; readonly Border knob = new() { Width = 16, Height = 16, CornerRadius = new(8), Background = Brushes.White, Margin = new(3) };
    public Toggle(bool v, Action<bool> set)
    {
        on = v; Width = 40; Height = 22; CornerRadius = new(11); Child = knob; Cursor = Cursors.Hand; Paint();
        MouseLeftButtonDown += (_, e) => e.Handled = true;
        MouseLeftButtonUp += (_, e) => { e.Handled = true; on = !on; Paint(); set(on); };
    }
    void Paint() { Background = on ? Ui.Accent : Ui.B("#3B404D"); knob.HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left; }
}

/// <summary>Полоса: ползунок песни, громкость или просто индикатор.</summary>
class Bar : FrameworkElement
{
    double val; bool drag; readonly bool live; public Action<double> OnSet; public Brush Fill = Ui.Accent; public double Thick = 5;
    public Bar(Action<double> set = null, bool live = false) { OnSet = set; this.live = live; Height = 16; if (set != null) Cursor = Cursors.Hand; }
    public double Value { get => val; set { if (drag) return; value = double.IsFinite(value) ? Math.Clamp(value, 0, 1) : 0; if (Math.Abs(value - val) < .0008) return; val = value; InvalidateVisual(); } }
    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, y = ActualHeight / 2, r = Thick / 2; if (w < 12) return;
        dc.DrawRectangle(Brushes.Transparent, null, new(0, 0, w, ActualHeight));
        dc.DrawRoundedRectangle(Ui.Hover, null, new(0, y - r, w, Thick), r, r);
        if (val > .001) dc.DrawRoundedRectangle(Fill, null, new(0, y - r, Math.Max(Thick, w * val), Thick), r, r);
        if (OnSet != null) dc.DrawEllipse(Brushes.White, null, new(Math.Clamp(w * val, 5, w - 5), y), 5, 5);
    }
    void Move(MouseEventArgs e) { val = Math.Clamp(e.GetPosition(this).X / Math.Max(1, ActualWidth), 0, 1); InvalidateVisual(); if (live) OnSet(val); }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { if (OnSet == null) return; e.Handled = true; drag = true; CaptureMouse(); Move(e); }
    protected override void OnMouseMove(MouseEventArgs e) { if (drag) Move(e); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (!drag) return; e.Handled = true; drag = false; ReleaseMouseCapture(); if (!live) OnSet(val); }
    protected override void OnLostMouseCapture(MouseEventArgs e) => drag = false;
}

/// <summary>Обложка песни.</summary>
class CoverBox : Border
{
    BitmapSource shown; readonly TextBlock note;
    public CoverBox(double size, double radius)
    { Width = Height = size; CornerRadius = new(radius); note = Ui.Icon("\uE8D6", size * .42, Ui.Dim); Child = note; Background = Ui.B("#262A35"); }
    public void Update()
    {
        if (ReferenceEquals(shown, Media.Cover)) return; shown = Media.Cover;
        Background = shown == null ? Ui.B("#262A35") : new ImageBrush(shown) { Stretch = Stretch.UniformToFill };
        note.Visibility = shown == null ? Visibility.Visible : Visibility.Collapsed;
    }
}

/// <summary>Прыгающие столбики рядом с песней.</summary>
class Eq : FrameworkElement
{
    double t;
    public Eq() { Width = 18; Height = 14; }
    public void Step() { t += .55; InvalidateVisual(); }
    protected override void OnRender(DrawingContext dc)
    {
        for (int i = 0; i < 4; i++)
        {
            double h = Media.Playing ? 4 + 9 * Math.Abs(Math.Sin(t * (1 + i * .23) + i * 1.7)) : 3;
            dc.DrawRoundedRectangle(Ui.Accent, null, new(i * 5, Height - h, 3, h), 1.5, 1.5);
        }
    }
}

/// <summary>Значок погоды.</summary>
class WeatherIcon : FrameworkElement
{
    int code; bool day = true;
    public WeatherIcon(double size, int code = 0, bool day = true) { Width = Height = size; this.code = code; this.day = day; }
    public void Set(int c, bool d) { if (c == code && d == day) return; code = c; day = d; InvalidateVisual(); }
    protected override void OnRender(DrawingContext dc)
    {
        dc.PushTransform(new ScaleTransform(Width / 48, Height / 48));
        Brush sun = Ui.B("#FFC94A"), moon = Ui.B("#DCE4FF"), cloud = Ui.B("#E3E9F4"), grey = Ui.B("#A9B4C8"), rain = Ui.B("#6CB8FF");
        if (code <= 2)
        {
            double cx = code == 0 ? 24 : 17, cy = code == 0 ? 24 : 17, r = code == 0 ? 10 : 8;
            if (day)
            {
                dc.DrawEllipse(sun, null, new(cx, cy), r, r); var pen = new Pen(sun, 2.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                for (int i = 0; i < 8; i++) { double a = i * Math.PI / 4; dc.DrawLine(pen, new(cx + Math.Cos(a) * (r + 4), cy + Math.Sin(a) * (r + 4)), new(cx + Math.Cos(a) * (r + 8), cy + Math.Sin(a) * (r + 8))); }
            }
            else dc.DrawGeometry(moon, null, new CombinedGeometry(GeometryCombineMode.Exclude, new EllipseGeometry(new(cx, cy), r + 3, r + 3), new EllipseGeometry(new(cx + 7, cy - 4), r + 1, r + 1)));
        }
        if (code >= 1)
        {
            double y = code <= 3 ? 6 : 0; var b = code is 3 || code >= 45 ? grey : cloud;
            dc.DrawEllipse(b, null, new(18, 24 + y), 9, 9); dc.DrawEllipse(b, null, new(28, 19 + y), 11, 11); dc.DrawEllipse(b, null, new(37, 26 + y), 7, 7);
            dc.DrawRoundedRectangle(b, null, new(10, 23 + y, 34, 10), 5, 5);
        }
        var p = new Pen(rain, 2.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (code is 45 or 48) { var g = new Pen(cloud, 2.6); dc.DrawLine(g, new(10, 38), new(38, 38)); dc.DrawLine(g, new(14, 43), new(42, 43)); }
        else if (code is >= 71 and <= 77 or 85 or 86) for (int i = 0; i < 3; i++) { dc.DrawEllipse(Brushes.White, null, new(16 + i * 9, 38), 2.2, 2.2); dc.DrawEllipse(Brushes.White, null, new(20 + i * 9, 44), 2.2, 2.2); }
        else if (code >= 95) dc.DrawGeometry(sun, null, Geometry.Parse("M27,30 L19,40 L25,40 L22,48 L33,37 L27,37 L31,30 Z"));
        else if (code >= 51) for (int i = 0; i < 3; i++) dc.DrawLine(p, new(18 + i * 9, 37), new(15 + i * 9, 44));
        dc.Pop();
    }
}

/// <summary>Полный текст песни с подсветкой текущей строки. Нажатие на строку перематывает песню.</summary>
class LyricsView : ScrollViewer
{
    static readonly DependencyProperty OffProp = DependencyProperty.Register("Off", typeof(double), typeof(LyricsView), new(0.0, (d, e) => ((LyricsView)d).ScrollToVerticalOffset((double)e.NewValue)));
    readonly StackPanel list = new(); int version = -1, index = -2; DateTime manual; readonly double size;
    public LyricsView(double size) { this.size = size; Content = list; VerticalScrollBarVisibility = ScrollBarVisibility.Auto; HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled; Focusable = false; }
    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e) { manual = DateTime.Now; BeginAnimation(OffProp, null); base.OnPreviewMouseWheel(e); }
    public void Update()
    {
        if (version != Lyrics.Version)
        {
            version = Lyrics.Version; index = -2; list.Children.Clear(); BeginAnimation(OffProp, null); ScrollToTop();
            if (Lyrics.Lines.Count == 0) list.Children.Add(Ui.Text(Lyrics.Status, size, Ui.Dim, false, true));
            foreach (var l in Lyrics.Lines)
            {
                var t = Ui.Text(l.Text, size, Lyrics.Synced ? Ui.Dim : Ui.Fg, false, true).At(0, 3, 10, 3);
                if (Lyrics.Synced) { t.Cursor = Cursors.Hand; t.MouseLeftButtonDown += (_, e) => e.Handled = true; t.MouseLeftButtonUp += (_, _) => Media.Seek(l.Time); }
                list.Children.Add(t);
            }
            UpdateLayout();
        }
        int i = Lyrics.Index; if (i == index || !Lyrics.Synced) return;
        if (index >= 0 && index < list.Children.Count) { var o = (TextBlock)list.Children[index]; o.Foreground = Ui.Dim; o.FontWeight = FontWeights.Normal; }
        index = i; if (i < 0 || i >= list.Children.Count) return;
        var c = (TextBlock)list.Children[i]; c.Foreground = Ui.Accent; c.FontWeight = FontWeights.SemiBold;
        if ((DateTime.Now - manual).TotalSeconds < 4) return;
        double y = c.TranslatePoint(new(0, 0), list).Y - ViewportHeight / 2 + c.ActualHeight / 2;
        SetValue(OffProp, VerticalOffset); this.Anim(OffProp, Math.Clamp(y, 0, Math.Max(0, ScrollableHeight)), 350);
    }
}

/// <summary>Проигрывает GIF: кадры собирает System.Drawing, поэтому прозрачность и задержки верные.</summary>
class GifImage : Image
{
    readonly D.Image gif; readonly int frames; readonly int[] delays; int cur; readonly WriteableBitmap wb; readonly D.Bitmap buf; readonly DispatcherTimer timer = new();
    bool paused;
    public bool Paused { set { paused = value; if (value || frames < 2) timer.Stop(); else timer.Start(); } }
    public GifImage(string file, int maxW)
    {
        gif = D.Image.FromStream(new MemoryStream(File.ReadAllBytes(file)));
        double k = Math.Min(1, maxW / (double)gif.Width); int w = Math.Max(1, (int)(gif.Width * k)), h = Math.Max(1, (int)(gif.Height * k));
        buf = new(w, h, D.Imaging.PixelFormat.Format32bppPArgb); wb = new(w, h, 96, 96, PixelFormats.Pbgra32, null); Source = wb;
        frames = gif.GetFrameCount(new D.Imaging.FrameDimension(gif.FrameDimensionsList[0])); delays = new int[frames];
        try { var p = gif.GetPropertyItem(0x5100).Value; for (int i = 0; i < frames; i++) delays[i] = Math.Max(30, BitConverter.ToInt32(p, i * 4) * 10); } catch { Array.Fill(delays, 100); }
        timer.Tick += (_, _) => Show((cur + 1) % frames);
        Show(0);
        Unloaded += (_, _) => timer.Stop(); Loaded += (_, _) => { if (frames > 1 && !paused) timer.Start(); };
    }
    void Show(int i)
    {
        cur = i; if (frames > 1) gif.SelectActiveFrame(D.Imaging.FrameDimension.Time, i);
        using (var g = D.Graphics.FromImage(buf)) { g.CompositingMode = D.Drawing2D.CompositingMode.SourceCopy; g.InterpolationMode = D.Drawing2D.InterpolationMode.Bilinear; g.DrawImage(gif, 0, 0, buf.Width, buf.Height); }
        var d = buf.LockBits(new(0, 0, buf.Width, buf.Height), D.Imaging.ImageLockMode.ReadOnly, D.Imaging.PixelFormat.Format32bppPArgb);
        wb.WritePixels(new(0, 0, buf.Width, buf.Height), d.Scan0, d.Stride * buf.Height, d.Stride); buf.UnlockBits(d);
        timer.Interval = TimeSpan.FromMilliseconds(Math.Max(delays[i], Settings.S.Perf <= 1 ? 60 : 30));
    }
}
