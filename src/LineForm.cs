using System.Drawing.Drawing2D;
using D = System.Drawing;
using F = System.Windows.Forms;

namespace Ostrovok;

/// <summary>Рисование линии, до которой растёт куча. Экран затемняется, пользователь ведёт мышью.</summary>
sealed unsafe class LineForm : LayeredForm
{
    /// <summary>Столько отрезков хранится в настройках. Высота — в тысячных долях экрана, поэтому линия переживёт смену разрешения.</summary>
    public const int Parts = 256;
    readonly int ground; readonly float[] top; readonly Action<int[]> done; readonly F.Timer timer = new() { Interval = 30 };
    readonly Sprite hint; readonly (Sprite Img, D.Rectangle R, Action Act)[] buttons; bool drawing, dirty = true, closed; int lastX, lastY;

    public LineForm(D.Rectangle b, int ground, int[] old, Action<int[]> done) : base(b, false)
    {
        this.ground = ground; this.done = done; top = new float[W]; Cursor = F.Cursors.Cross;
        if (old != null) for (int x = 0; x < W; x++) top[x] = At(old, x / (float)W) * ground;
        hint = MakeSprite(720, 64, g =>
        {
            using var f1 = new D.Font("Segoe UI Semibold", 15f); using var f2 = new D.Font("Segoe UI", 10.5f); using var dim = new D.SolidBrush(D.Color.FromArgb(205, 212, 226)); using var sf = new D.StringFormat { Alignment = D.StringAlignment.Center };
            g.DrawString("Зажмите мышь и нарисуйте линию, до которой насыплет", f1, D.Brushes.White, new D.RectangleF(0, 0, 720, 34), sf);
            g.DrawString("Где линии нет, ничего копиться не будет. Любой участок можно провести заново", f2, dim, new D.RectangleF(0, 36, 720, 26), sf);
        });
        (string, Action)[] acts = [("Готово", () => Finish(true)), ("Стереть", () => { Array.Clear(top); dirty = true; }), ("Отмена", () => Finish(false))];
        buttons = acts.Select((a, i) => (Button(a.Item1, i == 0), new D.Rectangle(W / 2 - 207 + i * 142, 118, 130, 38), a.Item2)).ToArray();
        timer.Tick += (_, _) => { if (dirty) Paint_(); }; timer.Start(); FormClosed += (_, _) => { timer.Dispose(); if (!closed) { closed = true; done(null); } };
    }
    protected override void OnShown(EventArgs e) { base.OnShown(e); Paint_(); }

    /// <summary>Высота сохранённой линии в точке t (0…1), доля экрана.</summary>
    public static float At(int[] line, float t)
    {
        if (line == null || line.Length < 2) return 0; float p = Math.Clamp(t, 0, 1) * (line.Length - 1); int i = Math.Min((int)p, line.Length - 2); return (line[i] + (line[i + 1] - line[i]) * (p - i)) / 1000f;
    }

    static Sprite Button(string s, bool main) => MakeSprite(130, 38, g =>
    {
        using var p = new GraphicsPath(); p.AddArc(0, 0, 20, 20, 180, 90); p.AddArc(109, 0, 20, 20, 270, 90); p.AddArc(109, 17, 20, 20, 0, 90); p.AddArc(0, 17, 20, 20, 90, 90); p.CloseFigure();
        using var bg = new D.SolidBrush(main ? D.ColorTranslator.FromHtml(Settings.S.Accent) : D.Color.FromArgb(255, 44, 48, 60)); g.FillPath(bg, p);
        using var f = new D.Font("Segoe UI Semibold", 11f); using var fg = new D.SolidBrush(main ? D.Color.FromArgb(11, 12, 17) : D.Color.White); using var sf = new D.StringFormat { Alignment = D.StringAlignment.Center, LineAlignment = D.StringAlignment.Center };
        g.DrawString(s, f, fg, new D.RectangleF(0, 0, 130, 38), sf);
    });

    void Finish(bool save)
    {
        if (closed) return; if (save && top.Max() < 4) save = false; closed = true; int[] line = null;
        if (save) { line = new int[Parts + 1]; for (int i = 0; i <= Parts; i++) line[i] = (int)Math.Round(top[Math.Min(W - 1, i * W / Parts)] / ground * 1000); }
        Close(); done(line);
    }

    protected override void OnMouseDown(F.MouseEventArgs e)
    {
        if (e.Button == F.MouseButtons.Right) { Finish(false); return; }
        foreach (var b in buttons) if (b.R.Contains(e.Location)) { b.Act(); return; }
        drawing = true; lastX = e.X; lastY = e.Y; Stroke(e.X, e.Y);
    }
    protected override void OnMouseMove(F.MouseEventArgs e) { if (drawing) Stroke(e.X, e.Y); }
    protected override void OnMouseUp(F.MouseEventArgs e) => drawing = false;

    void Stroke(int x, int y)
    {
        // Мышь прыгает через несколько точек, промежуток заполняем прямой
        int a = Math.Min(lastX, x), b = Math.Max(lastX, x);
        for (int i = Math.Max(0, a); i <= Math.Min(W - 1, b); i++) { float t = x == lastX ? 1 : (i - lastX) / (float)(x - lastX); top[i] = Math.Clamp(ground - (lastY + (y - lastY) * t), 0, ground); }
        lastX = x; lastY = y; dirty = true;
    }

    void Paint_()
    {
        dirty = false; Clear(150 << 24 | 6 << 16 | 8 << 8 | 14);
        var c = D.ColorTranslator.FromHtml(Settings.S.Accent); int fill = 190 << 24 | (c.R * 70 / 255 + 5) << 16 | (c.G * 70 / 255 + 6) << 8 | (c.B * 70 / 255 + 10);
        for (int x = 0; x < W; x++) { int h = (int)top[x]; int* p = Px + (ground - h) * W + x; for (int k = 0; k < h; k++, p += W) *p = fill; }
        using var pen = new D.Pen(c, 4) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round }; var run = new List<D.PointF>();
        void Flush_() { if (run.Count > 1) G.DrawLines(pen, run.ToArray()); run.Clear(); }
        for (int x = 0; x < W; x++) if (top[x] > .5f) run.Add(new(x, ground - top[x])); else Flush_();
        Flush_(); Blit(hint, (W - hint.W) / 2, 44); foreach (var b in buttons) Blit(b.Img, b.R.X, b.R.Y); Present();
    }
}
