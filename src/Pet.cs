using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Ostrovok;

enum Mood { Idle, Dance, Sleep }

/// <summary>Питомец: танцует под музыку, без музыки засыпает.</summary>
class PetView : Grid
{
    public static readonly (string Id, string Name)[] Kinds = [("cat", "Котик"), ("fox", "Лисёнок"), ("bear", "Мишка"), ("bunny", "Зайка"), ("penguin", "Пингвин"), ("panda", "Панда")];
    public const double BaseW = 64, BaseH = 72;
    PetArt art; Image pic; GifImage gif; double t; DateTime quietSince = DateTime.Now, hop; readonly RotateTransform rot = new(); readonly TranslateTransform move = new(); readonly ScaleTransform scale = new(); TextBlock zzz;
    public Mood Mood;

    public PetView() { Background = Brushes.Transparent; Cursor = Cursors.Hand; Reload(); MouseLeftButtonDown += (_, e) => { e.Handled = true; Hop(); }; }
    public void Hop() => hop = DateTime.Now.AddSeconds(2.5);

    public void Reload()
    {
        var s = Settings.S; Children.Clear(); art = null; pic = null; gif = null; Width = BaseW * s.PetSize; Height = BaseH * s.PetSize;
        if (s.PetKind == "custom" && File.Exists(s.PetFile))
            try
            {
                pic = s.PetFile.EndsWith(".gif", StringComparison.OrdinalIgnoreCase) ? gif = new GifImage(s.PetFile, 160) : new Image { Source = Ui.LoadImage(s.PetFile, 160) };
                pic.Stretch = Stretch.Uniform; pic.VerticalAlignment = s.PetPose == 0 ? VerticalAlignment.Top : VerticalAlignment.Bottom;
                pic.RenderTransformOrigin = new(.5, s.PetPose == 0 ? 0 : 1); pic.RenderTransform = new TransformGroup { Children = { scale, rot, move } };
                Children.Add(pic); zzz = Ui.Text("z z", 12, Ui.Fg, true); zzz.HorizontalAlignment = HorizontalAlignment.Right; zzz.VerticalAlignment = VerticalAlignment.Top; Children.Add(zzz); return;
            }
            catch (Exception e) { Program.Log("pet: " + e.Message); pic = null; }
        art = new PetArt { Kind = Kinds.Any(k => k.Id == s.PetKind) ? s.PetKind : "cat", Width = BaseW, Height = BaseH, LayoutTransform = new ScaleTransform(s.PetSize, s.PetSize) }; Children.Add(art);
    }

    public void Step(double dt)
    {
        if (Media.Playing) quietSince = DateTime.Now;
        var m = DateTime.Now < hop || Media.Playing ? Mood.Dance : (DateTime.Now - quietSince).TotalSeconds > 25 ? Mood.Sleep : Mood.Idle;
        if (Settings.S.Perf == 0) { if (m == Mood && art?.Drawn == true) return; } else t += dt;
        Mood = m;
        if (art != null) { art.T = t; art.Mood = m; art.Lie = Settings.S.PetPose == 1; art.InvalidateVisual(); return; }
        if (pic == null) return;
        bool hang = Settings.S.PetPose == 0; zzz.Visibility = m == Mood.Sleep ? Visibility.Visible : Visibility.Collapsed;
        if (gif != null) gif.Paused = m == Mood.Sleep || Settings.S.Perf == 0;
        rot.Angle = m == Mood.Dance ? Math.Sin(t * 6.5) * 10 : m == Mood.Sleep && !hang ? 0 : Math.Sin(t * 1.5) * 2.5;
        move.Y = m == Mood.Dance && !hang ? -Math.Abs(Math.Sin(t * 6.5)) * 6 : 0;
        scale.ScaleY = m == Mood.Sleep ? .9 + Math.Sin(t * 1.6) * .03 : 1; scale.ScaleX = m == Mood.Sleep ? 1.04 : 1;
    }
}

/// <summary>Нарисованные зверята, без картинок и скачиваний.</summary>
class PetArt : FrameworkElement
{
    public string Kind = "cat"; public double T; public Mood Mood; public bool Lie, Drawn;
    record Look(Color Body, Color Belly, Color Inner);
    static readonly Dictionary<string, Look> looks = new()
    {
        ["cat"] = new(Ui.C("#F2A35B"), Ui.C("#FFE9CF"), Ui.C("#FFB7B0")), ["fox"] = new(Ui.C("#EE7A3A"), Ui.C("#FFF4E8"), Ui.C("#4A3030")), ["bear"] = new(Ui.C("#A9764C"), Ui.C("#E6C39C"), Ui.C("#E6C39C")),
        ["bunny"] = new(Ui.C("#ECEAF4"), Ui.C("#FFFFFF"), Ui.C("#FFC1D0")), ["penguin"] = new(Ui.C("#3E4A66"), Ui.C("#FFFFFF"), Ui.C("#FFB03A")), ["panda"] = new(Ui.C("#F5F5F7"), Ui.C("#FFFFFF"), Ui.C("#33363F"))
    };
    static Brush Br(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    static Pen Rp(Brush b, double w) => new(b, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

    protected override void OnRender(DrawingContext dc)
    {
        Drawn = true; var l = looks[Kind]; Brush body = Br(l.Body), belly = Br(l.Belly), limb = Kind == "panda" ? Br(l.Inner) : body;
        bool dance = Mood == Mood.Dance, sleep = Mood == Mood.Sleep; double beat = T * 6.5, breath = Math.Sin(T * 1.7);
        if (Lie && sleep)
        {
            Tail(dc, body, belly, 8, 56, -30 + breath * 4); dc.DrawEllipse(body, null, new(28, 58), 22, 11 + breath * .6); dc.DrawEllipse(belly, null, new(30, 63), 13, 5);
            dc.DrawEllipse(limb, null, new(16, 67), 7, 4); dc.DrawEllipse(limb, null, new(40, 67), 7, 4); Head(dc, l, 46, 53 + breath * .5, true, false); Zzz(dc, 50, 30); return;
        }
        double sway = dance ? Math.Sin(beat) * (Lie ? 5 : 11) : breath * 2.2;
        if (Lie)
        {
            dc.PushTransform(new TranslateTransform(0, dance ? -Math.Abs(Math.Sin(beat)) * 5 : 0)); dc.PushTransform(new RotateTransform(sway, 32, 70));
            Tail(dc, body, belly, 21, 60, dance ? Math.Sin(beat) * 25 : breath * 8);
            double up = dance ? Math.Sin(beat) : -.8; dc.DrawLine(Rp(limb, 6.5), new(22, 46), new(11, 44 - up * 13)); dc.DrawLine(Rp(limb, 6.5), new(42, 46), new(53, 44 + (dance ? up : .8) * 13));
            dc.DrawEllipse(limb, null, new(25, 67), 6, 4); dc.DrawEllipse(limb, null, new(39, 67), 6, 4);
        }
        else
        {
            dc.PushTransform(new TranslateTransform()); dc.PushTransform(new RotateTransform(sway, 32, 0));
            Tail(dc, body, belly, 21, 58, dance ? Math.Sin(beat) * 25 : breath * 8);
            dc.DrawLine(Rp(limb, 6.5), new(23, 42), new(17, 4)); dc.DrawLine(Rp(limb, 6.5), new(41, 42), new(47, 4));
            double k = dance ? Math.Sin(beat) * 4 : 0; dc.DrawEllipse(limb, null, new(26 + k, 66), 5, 5.5); dc.DrawEllipse(limb, null, new(38 + k, 66), 5, 5.5);
        }
        dc.DrawEllipse(body, null, new(32, 53), 13, 14); dc.DrawEllipse(belly, null, new(32, 56), 8.5, 9.5);
        Head(dc, l, 32, 32 + (dance ? Math.Abs(Math.Cos(beat)) * 1.5 : 0), sleep || (!dance && T % 4.2 < .16), dance);
        if (!Lie) { dc.DrawEllipse(belly, null, new(17, 4), 4, 3.6); dc.DrawEllipse(belly, null, new(47, 4), 4, 3.6); }
        dc.Pop(); dc.Pop(); if (sleep) Zzz(dc, 48, 18);
    }

    void Tail(DrawingContext dc, Brush body, Brush tip, double x, double y, double ang)
    {
        if (Kind is "bear" or "panda" or "penguin") return;
        if (Kind == "bunny") { dc.DrawEllipse(tip, null, new(x - 2, y), 5, 5); return; }
        dc.PushTransform(new RotateTransform(ang, x, y));
        if (Kind == "fox") { dc.DrawEllipse(body, null, new(x - 9, y - 5), 11, 6); dc.DrawEllipse(tip, null, new(x - 17, y - 6), 4, 4); }
        else dc.DrawGeometry(null, Rp(body, 5), Geometry.Parse(FormattableString.Invariant($"M{x},{y} C{x - 14},{y + 4} {x - 16},{y - 8} {x - 12},{y - 16}")));
        dc.Pop();
    }

    void Head(DrawingContext dc, Look l, double x, double y, bool closed, bool happy)
    {
        Brush body = Br(l.Body), belly = Br(l.Belly), inner = Br(l.Inner), ink = Ui.B("#2A2430");
        foreach (int k in new[] { -1, 1 })
            switch (Kind)
            {
                case "cat": case "fox":
                    dc.DrawGeometry(body, null, Tri(x + k * 14, y - 3, x + k * 12.5, y - 20, x + k * 2, y - 11)); dc.DrawGeometry(inner, null, Tri(x + k * 11.5, y - 8, x + k * 11, y - 16, x + k * 5.5, y - 11)); break;
                case "bunny": dc.PushTransform(new RotateTransform(k * 13, x + k * 6, y - 8)); dc.DrawEllipse(body, null, new(x + k * 6, y - 18), 4.6, 12); dc.DrawEllipse(inner, null, new(x + k * 6, y - 18), 2.2, 8.5); dc.Pop(); break;
                case "bear": case "panda": dc.DrawEllipse(Kind == "panda" ? inner : body, null, new(x + k * 11, y - 10), 5.5, 5.5); if (Kind == "bear") dc.DrawEllipse(inner, null, new(x + k * 11, y - 10), 3, 3); break;
            }
        dc.DrawEllipse(body, null, new(x, y), 15.5, 13.5);
        if (Kind == "penguin") { dc.DrawEllipse(belly, null, new(x - 5, y + 1), 7, 9); dc.DrawEllipse(belly, null, new(x + 5, y + 1), 7, 9); }
        else if (Kind == "fox") { dc.DrawEllipse(belly, null, new(x - 7, y + 6), 7, 5.5); dc.DrawEllipse(belly, null, new(x + 7, y + 6), 7, 5.5); }
        else dc.DrawEllipse(belly, null, new(x, y + 6), 7, 5);
        foreach (int k in new[] { -1, 1 })
        {
            if (Kind == "panda") { dc.PushTransform(new RotateTransform(k * 25, x + k * 6, y)); dc.DrawEllipse(inner, null, new(x + k * 6, y), 3.8, 4.8); dc.Pop(); }
            Brush eye = Kind == "panda" && (closed || happy) ? Brushes.White : ink;
            if (closed) dc.DrawGeometry(null, Rp(eye, 1.6), Arc(x + k * 6, y, 2.6, 1.8));
            else if (happy) dc.DrawGeometry(null, Rp(eye, 1.7), Arc(x + k * 6, y, 2.6, -2.4));
            else { dc.DrawEllipse(ink, null, new(x + k * 6, y), 2, 2.5); dc.DrawEllipse(Brushes.White, null, new(x + k * 6 + .7, y - .9), .8, .8); }
            dc.DrawEllipse(Ui.B("#60FF7A86"), null, new(x + k * 10.5, y + 4.5), 2.6, 1.7);
        }
        if (Kind == "penguin") dc.DrawGeometry(inner, null, Tri(x - 3.5, y + 3, x + 3.5, y + 3, x, y + 8));
        else { dc.DrawEllipse(Kind is "cat" or "bunny" ? Ui.B("#E8717F") : ink, null, new(x, y + 4), 2, 1.4); dc.DrawGeometry(null, Rp(ink, 1.1), Arc(x - 1.8, y + 6, 1.8, 1.4)); dc.DrawGeometry(null, Rp(ink, 1.1), Arc(x + 1.8, y + 6, 1.8, 1.4)); }
        // Зимой питомец в шапке
        if (Settings.S.Season == 0)
        {
            dc.PushTransform(new RotateTransform(-10, x, y - 10)); dc.DrawGeometry(Ui.B("#E2414E"), null, Geometry.Parse(FormattableString.Invariant($"M{x - 9},{y - 11} Q{x - 3},{y - 27} {x + 13},{y - 21} Q{x + 5},{y - 19} {x + 9},{y - 11} Z")));
            dc.DrawRoundedRectangle(Brushes.White, null, new(x - 10.5, y - 13, 21, 4.6), 2.3, 2.3); dc.DrawEllipse(Brushes.White, null, new(x + 13, y - 20), 3, 3); dc.Pop();
        }
    }
    static Geometry Tri(double a, double b, double c, double d, double e, double f)
    { var g = new StreamGeometry(); using (var s = g.Open()) { s.BeginFigure(new(a, b), true, true); s.PolyLineTo([new(c, d), new(e, f)], true, true); } g.Freeze(); return g; }
    static Geometry Arc(double x, double y, double r, double h) => Geometry.Parse(FormattableString.Invariant($"M{x - r},{y} Q{x},{y + h * 2} {x + r},{y}"));
    void Zzz(DrawingContext dc, double x, double y)
    {
        for (int i = 0; i < 3; i++) { double p = (T * .35 + i / 3.0) % 1; dc.PushOpacity(Math.Sin(p * Math.PI)); dc.DrawText(Ui.Ft("z", 9 + p * 5, Ui.Fg, true), new(x + Math.Sin(p * 5) * 3, y - p * 16)); dc.Pop(); }
    }
}

/// <summary>Гирлянда под нижним краем острова.</summary>
class IslandGarland : FrameworkElement
{
    static readonly Brush[] on = SnowForm.Colors.Select(c => (Brush)Ui.B($"#{c.R:X2}{c.G:X2}{c.B:X2}")).ToArray(), glow = SnowForm.Colors.Select(c => (Brush)Ui.B($"#48{c.R:X2}{c.G:X2}{c.B:X2}")).ToArray(), off = SnowForm.Colors.Select(c => (Brush)Ui.B($"#{c.R / 3:X2}{c.G / 3:X2}{c.B / 3:X2}")).ToArray();
    static readonly Pen wire = new(Ui.B("#2C7A4C"), 1.8);
    public double W;
    public IslandGarland() { Height = 26; IsHitTestVisible = false; }
    protected override void OnRender(DrawingContext dc)
    {
        double x0 = 14, w = W - 28; if (w < 60) return; int n = Math.Max(1, (int)Math.Round(w / 78)); double seg = w / n, now = Environment.TickCount64 / 1000.0; int id = 0;
        for (int i = 0; i < n; i++)
        {
            double a = x0 + i * seg; dc.DrawGeometry(null, wire, Geometry.Parse(FormattableString.Invariant($"M{a},0 Q{a + seg / 2},20 {a + seg},0")));
            for (int k = 1; k <= 3; k++, id++)
            {
                double q = k / 4.0, x = a + seg * q, y = 40 * q * (1 - q) + 3; bool lit = SnowForm.Lit(id, now, Settings.S.Perf == 0 ? 0 : Settings.S.GarMode); int c = id % 5;
                if (lit) dc.DrawEllipse(glow[c], null, new(x, y + 2), 8, 8); dc.DrawEllipse(lit ? on[c] : off[c], null, new(x, y + 2), 3.4, 4.4); if (lit) dc.DrawEllipse(Brushes.White, null, new(x - 1, y + .6), 1, 1.4);
            }
        }
    }
}
