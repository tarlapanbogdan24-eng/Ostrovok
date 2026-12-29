using System.Diagnostics;
using System.Drawing.Drawing2D;
using D = System.Drawing;
using F = System.Windows.Forms;

namespace Ostrovok;

/// <summary>Прозрачное окно на весь экран с собственным буфером пикселей: намного легче, чем прозрачное окно WPF.</summary>
abstract unsafe class LayeredForm : F.Form
{
    protected readonly int W, H; protected readonly int* Px; protected readonly D.Graphics G; readonly D.Bitmap bmp;
    readonly IntPtr dc, dib, old; readonly bool through; readonly D.Rectangle area;

    protected LayeredForm(D.Rectangle b, bool clickThrough)
    {
        through = clickThrough; area = b; W = b.Width; H = b.Height; FormBorderStyle = F.FormBorderStyle.None; StartPosition = F.FormStartPosition.Manual; ShowInTaskbar = false; Bounds = b;
        var bi = new Native.BITMAPINFO { Size = 40, Width = W, Height = -H, Planes = 1, Bits = 32 };
        dc = Native.CreateCompatibleDC(IntPtr.Zero); dib = Native.CreateDIBSection(dc, ref bi, 0, out var p, IntPtr.Zero, 0);
        if (dib == IntPtr.Zero) throw new OutOfMemoryException("Не хватило памяти для эффектов");
        old = Native.SelectObject(dc, dib); Px = (int*)p;
        bmp = new D.Bitmap(W, H, W * 4, D.Imaging.PixelFormat.Format32bppPArgb, p); G = D.Graphics.FromImage(bmp); G.SmoothingMode = SmoothingMode.AntiAlias;
    }
    public D.Rectangle Place => area;
    protected override bool ShowWithoutActivation => true;
    protected override F.CreateParams CreateParams
    {
        get { var c = base.CreateParams; c.ExStyle |= Native.EX_LAYERED | Native.EX_TOOL | Native.EX_NOACTIVATE | Native.EX_TOPMOST | (through ? Native.EX_TRANSPARENT : 0); return c; }
    }
    protected void Clear(int v = 0) => new Span<int>(Px, W * H).Fill(v);
    protected void Present(byte alpha = 255)
    {
        G.Flush(FlushIntention.Sync);
        var pos = new Native.POINT { X = area.X, Y = area.Y }; var size = new Native.SIZE { W = W, H = H }; var src = new Native.POINT();
        var bl = new Native.BLEND { Alpha = Program.Shots_ ? (byte)0 : alpha, // при проверочных снимках экран пользователя не трогаем
            Format = 1 };
        Native.UpdateLayeredWindow(Handle, IntPtr.Zero, ref pos, ref size, dc, ref src, 0, ref bl, 2);
    }
    public void SaveShot(string file) { G.Flush(FlushIntention.Sync); bmp.Save(file, D.Imaging.ImageFormat.Png); }

    protected void White(int x, int y, int a)
    {
        if ((uint)x >= (uint)W || (uint)y >= (uint)H || a <= 0) return;
        int* p = Px + y * W + x; uint d = (uint)*p; int ia = 255 - a;
        *p = d == 0 ? a * 0x01010101 : (int)(((((d >> 24) * (uint)ia / 255) + (uint)a) << 24) | (((d >> 16 & 255) * (uint)ia / 255 + (uint)a) << 16) | (((d >> 8 & 255) * (uint)ia / 255 + (uint)a) << 8) | ((d & 255) * (uint)ia / 255 + (uint)a));
    }

    protected sealed class Sprite { public int W, H; public int[] Px; }
    protected static Sprite MakeSprite(int w, int h, Action<D.Graphics> draw)
    {
        using var b = new D.Bitmap(w, h, D.Imaging.PixelFormat.Format32bppPArgb);
        using (var g = D.Graphics.FromImage(b)) { g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = D.Text.TextRenderingHint.AntiAlias; draw(g); }
        var s = new Sprite { W = w, H = h, Px = new int[w * h] };
        var d = b.LockBits(new(0, 0, w, h), D.Imaging.ImageLockMode.ReadOnly, D.Imaging.PixelFormat.Format32bppPArgb);
        System.Runtime.InteropServices.Marshal.Copy(d.Scan0, s.Px, 0, w * h); b.UnlockBits(d); return s;
    }
    protected void Blit(Sprite s, int x, int y)
    {
        int x0 = Math.Max(0, -x), x1 = Math.Min(s.W, W - x), y0 = Math.Max(0, -y), y1 = Math.Min(s.H, H - y);
        for (int j = y0; j < y1; j++)
        {
            int* p = Px + (y + j) * W + x;
            for (int i = x0; i < x1; i++)
            {
                uint c = (uint)s.Px[j * s.W + i]; uint a = c >> 24; if (a == 0) continue;
                uint d = (uint)p[i]; if (a == 255 || d == 0) { p[i] = (int)c; continue; }
                uint ia = 255 - a; p[i] = (int)(c + (((d >> 24) * ia / 255) << 24 | ((d >> 16 & 255) * ia / 255) << 16 | ((d >> 8 & 255) * ia / 255) << 8 | (d & 255) * ia / 255));
            }
        }
    }
    protected override void OnPaint(F.PaintEventArgs e) { }
    protected override void OnPaintBackground(F.PaintEventArgs e) { }
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) { G.Dispose(); bmp.Dispose(); Native.SelectObject(dc, old); Native.DeleteObject(dib); Native.DeleteDC(dc); }
    }
}

/// <summary>Эффекты живут в отдельном потоке, чтобы не тормозить остров.</summary>
static class Fx
{
    static SnowForm snow; static FireForm fire; static readonly ManualResetEventSlim ready = new();
    /// <summary>InApp — сверху открыта программа, Preview — в острове открыта страница оформления.</summary>
    public static volatile bool Fullscreen, InApp, Preview, Drawing;
    /// <summary>Даёт нарисовать линию. Ответ приходит в поток острова: null, если пользователь передумал.</summary>
    public static void DrawLine(Action<int[]> done)
    {
        if (Drawing) return; Drawing = true;
        Do(() =>
        {
            LineForm f = null; void Reply(int[] line) { Drawing = false; Program.Island.Dispatcher.BeginInvoke(() => done(line)); }
            try { f = new LineForm(Scr.Bounds, Scr.Ground, Settings.S.PileLine, Reply); f.FormClosed += (_, _) => snow.BeginInvoke(f.Dispose); f.Show(); }
            catch (Exception e) { Program.Log("line: " + e); Reply(null); }
        });
    }
    public static bool Sculpt => snow?.Sculpting == true;
    public static bool FireOn => fire != null;
    public static event Action SculptChanged;

    public static void Start()
    {
        var t = new Thread(() =>
        {
            try
            {
                snow = new SnowForm(Scr.Bounds); _ = snow.Handle; snow.Show(); ready.Set();
                F.Application.Run();
            }
            catch (Exception e) { Program.Log("fx: " + e); ready.Set(); }
        }) { IsBackground = true, Name = "Effects" };
        t.SetApartmentState(ApartmentState.STA); t.Start(); ready.Wait(8000);
    }
    static void Do(Action a) { try { snow?.BeginInvoke(a); } catch (Exception e) { Program.Log("fx: " + e.Message); } }
    public static void Tractor() => Do(() => snow.StartTractor());
    public static void Pour() => Do(() => snow.Pour(35));
    public static void Wind() => Do(() => snow.Wind(true));
    public static void Melt() => Do(() => snow.Melt());
    public static void Snowman() => Do(() => snow.AddSnowman());
    public static void SetSculpt(bool on) => Do(() => { snow.SetSculpt(on); SculptChanged?.Invoke(); });
    public static void Rebuild() => Do(() =>
    {
        // Сменился экран: сугробы переезжают на новое окно
        var o = snow; var n = new SnowForm(Scr.Bounds); n.Adopt(o); _ = n.Handle; snow = n; n.Show(); o.Close(); o.Dispose();
    });
    /// <summary>На какой экран сейчас рассчитаны эффекты.</summary>
    public static D.Rectangle Area => snow?.Place ?? default;
    public static void SculptTest() => Do(() => snow.SculptTest());
    public static void Fireworks(int seconds, bool restore, bool minimize = true) => Do(() =>
    {
        if (fire != null) return;
        if (minimize) Native.MinimizeAll();
        fire = new FireForm(Scr.Bounds, seconds);
        fire.FormClosed += (_, _) => { var f = fire; fire = null; if (restore && minimize) Native.MinimizeAll(true); f.BeginInvoke(f.Dispose); };
        fire.Show();
    });
    public static void StopFireworks() => Do(() => fire?.Finish());
    public static void Shot(string dir) { snow?.Invoke(() => { snow.SaveShot(System.IO.Path.Combine(dir, "fx-snow.png")); fire?.SaveShot(System.IO.Path.Combine(dir, "fx-fire.png")); }); }
}

/// <summary>Снег, сугробы, снеговики, трактор и гирлянды по краям экрана.</summary>
sealed unsafe partial class SnowForm : LayeredForm
{
    struct Flake { public float X, Y, V, Ph; public int R, Kind; }
    struct Bit { public float X, Y, Vx, Vy, Life, Ph; public int Kind; }
    sealed class Stack { public float X, Y; public List<float> R = new(); public Sprite Img; public int Ox, Oy; public float V; public bool Falling; }

    readonly F.Timer timer = new(); readonly Stopwatch clock = Stopwatch.StartNew(); readonly Random rnd = new(); double last;
    Flake[] flakes = []; readonly float[] pile; int ground; double groundAt; readonly List<Stack> men = new(); readonly List<Bit> bits = new();
    static readonly int[][] masks = MakeMasks();
    float held = 0, heldX, heldY, heldRot; List<float> heldFrom; bool sculpt; public bool Sculpting => sculpt;
    float tractorX = float.NaN, tractorLoad, vis = 1; bool blank; int garKey = -1; int[] wireIdx = [], wirePx = []; readonly List<(int x, int y)> bulbs = new();
    Sprite[] bulbOn, bulbOff; Sprite hint; bool relaxDir; bool dirty = true;

    public SnowForm(D.Rectangle b) : base(b, true)
    {
        pile = new float[W]; FindGround(); timer.Interval = 40; timer.Tick += (_, _) => { try { Frame(); } catch (Exception e) { Program.Log("snow: " + e.Message); } }; timer.Start();
        FormClosed += (_, _) => timer.Dispose();
    }

    /// <summary>Забирает снег и снеговиков у окна, сделанного под прошлый экран.</summary>
    public void Adopt(SnowForm o)
    {
        if (o.season < 0) return; SetSeason(o.season); FindLimit(); float k = ground / (float)Math.Max(1, o.ground);
        for (int i = 0; i < W; i++) pile[i] = Math.Min(limit[i], o.pile[(int)((long)i * o.W / W)] * (Settings.S.PileShape >= 4 ? k : 1));
        foreach (var m in o.men) { m.X = m.X * W / o.W; m.Falling = true; m.Y = Math.Min(m.Y, ground - 5); men.Add(m); }
    }
    void FindGround()
    {
        int g = Math.Min(H, Scr.Ground);
        if (g != ground) { ground = g; garKey = -1; dirty = true; foreach (var m in men) m.Falling = true; }
        groundAt = clock.Elapsed.TotalSeconds;
    }

    static int[][] MakeMasks()
    {
        var m = new int[5][];
        for (int r = 1; r <= 4; r++)
        {
            int n = r * 2 + 1; m[r] = new int[n * n];
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            { double d = Math.Sqrt((x - r) * (x - r) + (y - r) * (y - r)); m[r][y * n + x] = (int)(235 * Math.Clamp((r + .4 - d) / (r * .7), 0, 1)); }
        }
        return m;
    }

    // ---------- команды ----------
    public void StartTractor() { if (!float.IsNaN(tractorX)) return; if (sculpt) { SetSculpt(false); Fx.SetSculpt(false); } tractorX = Leafy ? -60 : -190; cleanedAt = last; tractorLoad = 0; dirty = true; }
    public void Pour(float n) { FindLimit(); for (int i = 0; i < W; i++) pile[i] = Math.Max(pile[i], Math.Min(limit[i], pile[i] + (n * tall + (float)(Math.Sin(i * .013) * 5 + Math.Sin(i * .031 + 2) * 3)) * Math.Min(1, shape[i] * 1.2f))); dirty = true; }
    public void Melt() { Array.Clear(pile); men.Clear(); bits.Clear(); held = 0; dirty = true; }
    public void AddSnowman()
    {
        if (Leafy) return;
        float x = 120; for (int i = 0; i < 40; i++) { x = rnd.Next(80, W - 80); if (men.All(m => Math.Abs(m.X - x) > 95)) break; }
        var s = new Stack { X = x, Y = -20, Falling = true }; float k = .85f + (float)rnd.NextDouble() * .3f; s.R.AddRange([36 * k, 27 * k, 19 * k]); Draw(s); men.Add(s); if (men.Count > 14) men.RemoveAt(0); dirty = true;
    }
    public void SetSculpt(bool on)
    {
        if (on == sculpt || (on && Leafy)) return; sculpt = on; held = 0;
        long ex = Native.GetWindowLong(Handle, Native.GWL_EXSTYLE).ToInt64();
        Native.SetWindowLong(Handle, Native.GWL_EXSTYLE, (IntPtr)(on ? ex & ~Native.EX_TRANSPARENT : ex | Native.EX_TRANSPARENT));
        if (on && pile.Average() < 18) Pour(35);
        dirty = true;
    }

    // ---------- лепка мышью ----------
    protected override void OnMouseDown(F.MouseEventArgs e)
    {
        if (!sculpt) return;
        for (int i = men.Count - 1; i >= 0; i--)
        {
            var m = men[i]; float y = m.Y;
            for (int k = 0; k < m.R.Count; k++)
            {
                y -= m.R[k]; float dx = e.X - m.X, dy = e.Y - y; bool hit = dx * dx + dy * dy < m.R[k] * m.R[k];
                y -= m.R[k] * .72f; if (!hit) continue;
                if (e.Button == F.MouseButtons.Right) { Puff(m.X, m.Y - 30, 30); men.RemoveAt(i); dirty = true; return; }
                // Нижний ком двигает снеговика целиком, верхние снимаются по одному
                heldFrom = k == 0 ? m.R.ToList() : null; held = k == 0 ? m.R[0] : m.R[^1];
                if (k == 0) men.RemoveAt(i); else { m.R.RemoveAt(m.R.Count - 1); Draw(m); }
                heldX = e.X; heldY = e.Y; dirty = true; return;
            }
        }
        if (e.Button == F.MouseButtons.Left && e.Y > ground - pile[Math.Clamp(e.X, 0, W - 1)] - 14) { held = 9; heldFrom = null; heldX = e.X; heldY = e.Y; heldRot = 0; dirty = true; }
    }
    protected override void OnMouseMove(F.MouseEventArgs e)
    {
        if (held <= 0) return;
        float d = Math.Abs(e.X - heldX); int cx = Math.Clamp(e.X, 0, W - 1);
        if (heldFrom == null && d > 0 && e.Y > ground - pile[cx] - held * 2.2f)
        {
            float got = 0; int a = Math.Max(0, (int)(Math.Min(e.X, heldX) - held * .6f)), b = Math.Min(W - 1, (int)(Math.Max(e.X, heldX) + held * .6f));
            for (int i = a; i <= b; i++) { float t = Math.Min(pile[i], .9f); pile[i] -= t; got += t; }
            held = Math.Min(44, MathF.Sqrt(held * held + got * .6f)); heldRot += d / held;
        }
        heldX = e.X; heldY = e.Y; dirty = true;
    }
    protected override void OnMouseUp(F.MouseEventArgs e)
    {
        if (held <= 0) return;
        var on = heldFrom != null ? null : men.Where(m => m.R.Count < 3 && Math.Abs(m.X - heldX) < m.R[^1] * 1.3f && heldY < m.Y - m.R[0]).OrderBy(m => Math.Abs(m.X - heldX)).FirstOrDefault();
        if (on != null) { on.R.Add(held); Draw(on); if (on.R.Count == 3) Puff(on.X, on.Y - 90, 24); }
        else
        {
            var s = new Stack { X = Math.Clamp(heldX, 30, W - 30), Y = Math.Min(ground, heldY + held), Falling = true }; if (heldFrom != null) s.R.AddRange(heldFrom); else s.R.Add(held);
            Draw(s); men.Add(s); if (men.Count > 14) men.RemoveAt(0);
        }
        held = 0; heldFrom = null; dirty = true;
    }

    /// <summary>Самопроверка лепки: катает три кома и ставит их друг на друга.</summary>
    public void SculptTest()
    {
        Melt(); Pour(40); SetSculpt(true); int[] roll = [700, 420, 230];
        for (int k = 0; k < 3; k++)
        {
            int x0 = 150, y = ground - 25; void Ev(Action<F.MouseEventArgs> f, int x, int yy) => f(new(F.MouseButtons.Left, 1, x, yy, 0)); Pour(20);
            Ev(OnMouseDown, x0, y); for (int d = 0; d <= roll[k]; d += 6) Ev(OnMouseMove, x0 + d, y); Ev(OnMouseMove, 900, k == 0 ? y : ground - 120 - k * 60); Ev(OnMouseUp, 900, y);
            foreach (var m in men) { m.Falling = false; m.Y = ground; }
        }
        Program.Log($"sculpt test: снеговиков {men.Count}, комов {string.Join(" / ", men.Select(m => string.Join(",", m.R.Select(r => (int)r))))}");
    }
    void Puff(float x, float y, int n) { for (int i = 0; i < n; i++) bits.Add(new() { X = x + rnd.Next(-18, 19), Y = y + rnd.Next(-25, 26), Vx = rnd.Next(-130, 131), Vy = rnd.Next(-190, 20), Life = .9f }); }

    static void Ball(D.Graphics g, float x, float y, float r)
    {
        using var p = new GraphicsPath(); p.AddEllipse(x - r, y - r, r * 2, r * 2);
        using var b = new PathGradientBrush(p) { CenterPoint = new(x - r * .35f, y - r * .4f), CenterColor = D.Color.White, SurroundColors = [D.Color.FromArgb(255, 186, 208, 234)] };
        g.FillPath(b, p);
    }

    /// <summary>Рисует снеговика один раз. Три кома — появляются шляпа, морковка, шарф и руки.</summary>
    void Draw(Stack s)
    {
        float hgt = 0; for (int i = 0; i < s.R.Count; i++) hgt += s.R[i] * (i == s.R.Count - 1 ? 2 : 1.72f);
        float mr = s.R.Max(); int w = (int)(mr * 2 + 70), h = (int)hgt + 44; float cx = w / 2f;
        s.Ox = w / 2; s.Oy = h;
        s.Img = MakeSprite(w, h, g =>
        {
            float y = h; var c = new List<(float y, float r)>();
            foreach (var r in s.R) { y -= r; c.Add((y, r)); y -= r * .72f; }
            foreach (var (by, r) in c) Ball(g, cx, by, r);
            if (s.R.Count < 3) return;
            using var coal = new D.SolidBrush(D.Color.FromArgb(38, 40, 50)); using var wood = new D.Pen(D.Color.FromArgb(112, 74, 48), 3.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            var (hy, hr) = c[2]; var (my, mrr) = c[1];
            foreach (int k in new[] { -1, 1 })
            {
                float ax = cx + k * mrr * .85f, bx = cx + k * (mrr + 23); g.DrawLine(wood, ax, my, bx, my - 17); g.DrawLine(wood, bx - k * 7, my - 12, bx - k * 3, my - 24);
                g.FillEllipse(coal, cx + k * hr * .36f - 2.4f, hy - hr * .32f - 2.4f, 4.8f, 4.8f);
            }
            for (int k = 0; k < 3; k++) g.FillEllipse(coal, cx - 2.4f, my - mrr * .35f + k * mrr * .38f, 4.8f, 4.8f);
            using var red = new D.SolidBrush(D.Color.FromArgb(222, 62, 74)); using var car = new D.SolidBrush(D.Color.FromArgb(255, 142, 46));
            g.FillPolygon(car, new D.PointF[] { new(cx, hy - 2), new(cx + hr * 1.05f, hy + hr * .16f), new(cx, hy + hr * .25f) });
            g.FillEllipse(red, cx - hr * .95f, hy + hr * .62f, hr * 1.9f, hr * .5f); g.FillRectangle(red, cx + hr * .28f, hy + hr * .9f, hr * .4f, hr * .95f);
            g.FillRectangle(coal, cx - hr * .98f, hy - hr * .94f, hr * 1.96f, 4.5f); g.FillRectangle(coal, cx - hr * .62f, hy - hr * .94f - hr * .95f, hr * 1.24f, hr); g.FillRectangle(red, cx - hr * .62f, hy - hr * .94f - 5, hr * 1.24f, 5);
        });
    }

    // ---------- кадр ----------
    void Frame()
    {
        double now = clock.Elapsed.TotalSeconds; float dt = (float)Math.Clamp(now - last, 0, .1); last = now;
        var s = Settings.S; int perf = s.Perf;
        if ((Fx.Fullscreen && s.HideFullscreen) || Fx.FireOn) { if (!blank) { Clear(); Present(); blank = true; } timer.Interval = 700; dirty = true; return; }
        if (s.Season != season) SetSeason(Math.Clamp(s.Season, 0, 3)); FindLimit();
        if (now - groundAt > 2)
        {
            FindGround();
            if (Leafy && perf > 0 && s.Snow)
            {
                if (s.AutoClean && float.IsNaN(tractorX) && now - cleanedAt > 30 && pile.Sum() > limit.Sum() * .8f) StartTractor();
                if (s.WindAuto && now > nextGust) { Wind(false); nextGust = now + 45 + rnd.Next(55); }
            }
        }
        if (perf == 0 && !sculpt && float.IsNaN(tractorX) && (men.Count > 0 || pile[0] + pile[W / 2] > 0)) Melt();

        int want = !s.Snow || perf == 0 ? 0 : (int)(new[] { 0, 70, 150, 300 }[perf] * (Leafy ? .55f : 1) * W / 1366f);
        if (want != flakes.Length)
        {
            int n = flakes.Length; Array.Resize(ref flakes, want);
            for (int i = n; i < want; i++) flakes[i] = NewFlake((float)(rnd.NextDouble() * 1.5 - 1) * H);
            dirty = true;
        }
        bool tractor = !float.IsNaN(tractorX), gar = perf > 0 && (s.GarTop || s.GarSides || s.GarBottom);
        // В программах эффекты плавно исчезают и ждут, пока снова не откроется рабочий стол
        bool away = Fx.InApp && s.HideInApps && !sculpt && !tractor && !Fx.Preview, garStay = gar && s.GarInApps;
        float seen = vis; vis = Math.Clamp(vis + (away ? -dt : dt) / .5f, 0, 1);
        if (vis <= 0)
        {
            timer.Interval = garStay && s.GarMode > 0 ? 300 : 150;
            if (!garStay) { if (!blank) { Clear(); Present(); blank = true; } dirty = true; return; }
            if (seen <= 0 && !blank && s.GarMode == 0 && garKey == GarKey()) return;
            Clear(); Garland(now); Present(); blank = false; dirty = true; return;
        }
        bool moving = want > 0 || seen != vis || Gusty || tractor || held > 0 || bits.Count > 0 || men.Any(m => m.Falling);
        timer.Interval = moving ? new[] { 60, 60, 32, 20 }[perf] : gar && s.GarMode > 0 ? 300 : 300;
        if (!moving && !(gar && s.GarMode > 0) && !dirty && garKey == GarKey()) return;
        dirty = false;

        Clear();
        Physics(dt, now); if (Leafy) DrawLeafPile(); else DrawPile();
        foreach (var m in men) Blit(m.Img, (int)m.X - m.Ox, (int)m.Y - m.Oy);
        if (held > 0) DrawHeld();
        foreach (ref var f in flakes.AsSpan())
        {
            if (f.Kind > 0) { var l = leaf[f.Kind - 1][(int)(now * (1.5 + f.V * .05) + f.Ph * 3) & 15]; Blit(l, (int)f.X - l.W / 2, Math.Min(ground - l.H, (int)f.Y - l.H / 2)); continue; }
            int r = f.R, n = r * 2 + 1, x = (int)f.X - r, y = (int)f.Y - r; var mask = masks[r];
            for (int j = 0; j < n; j++) for (int i = 0; i < n; i++) White(x + i, y + j, mask[j * n + i]);
        }
        foreach (var b in bits) if (b.Kind > 0) { var l = leaf[b.Kind - 1][(int)(now * 9 + b.Ph) & 15]; Blit(l, (int)b.X - l.W / 2, (int)b.Y - l.H / 2); } else for (int j = 0; j < 3; j++) for (int i = 0; i < 3; i++) White((int)b.X + i, (int)b.Y + j, (int)(220 * Math.Clamp(b.Life * 1.5f, 0, 1)));
        if (tractor) { if (Leafy) DrawJanitor(now); else DrawTractor(now); }
        if (Gusty) DrawWind(Gust());
        if (vis < 1 && garStay) Dim(vis);
        if (gar) Garland(now); else garKey = -1;
        if (sculpt) { hint ??= MakeHint(); Blit(hint, (W - hint.W) / 2, 150); }
        Present(garStay ? (byte)255 : (byte)(vis * 255)); blank = false;
    }

    Flake NewFlake(float y) { int r = rnd.Next(10) switch { < 4 => 1, < 8 => 2, < 9 => 3, _ => 4 }; if (Leafy) return new() { X = rnd.Next(W), Y = y, V = 34 + rnd.Next(34), Ph = (float)rnd.NextDouble() * 6.3f, R = rnd.Next(2, 4), Kind = AnyLeaf() }; return new() { X = rnd.Next(W), Y = y, V = 28 + r * 14 + rnd.Next(18), Ph = (float)rnd.NextDouble() * 6.3f, R = r }; }

    void Physics(float dt, double now)
    {
        var s = Settings.S; float wind = (float)(Math.Sin(now * .13) * 16 + Math.Sin(now * .05) * 12), avg = 0; for (int i = 0; i < W; i += 8) avg += pile[i]; avg /= (W + 7) / 8;
        float speed = (float)Math.Clamp(s.FallSpeed, .2, 4), g = Gust(), push = MathF.Sqrt(g) * 420 * gustDir, sway = Leafy ? 34 : 13; if (g > 0) BlowPile(g, dt);
        // Скорость роста задана временем: от пустого экрана до предела 12, 5 или 1,5 минуты. Число и скорость снежинок на неё не влияют
        float grow = limit.Max() / new[] { 720f, 300f, 90f }[Math.Clamp(s.SnowRate, 0, 2)], lands = Math.Max(1, flakes.Length * (Leafy ? 51 : 63) * speed / Math.Max(120, ground - avg)), volume = grow * W / lands;
        for (int i = 0; i < flakes.Length; i++)
        {
            ref var f = ref flakes[i]; f.Y += f.V * speed * dt; f.X += (push + wind * (f.R * .3f + .4f) + MathF.Sin((float)now * 1.4f + f.Ph) * sway) * dt;
            if (f.X < -5) f.X += W + 10; else if (f.X > W + 5) f.X -= W + 10;
            int x = Math.Clamp((int)f.X, 0, W - 1); if (f.Y < ground - pile[x]) continue;
            if (s.Pile)
            {
                // Каждая снежинка ложится широким пологим слоем, поэтому пики не растут
                float vol = volume * f.R / (Leafy ? 2.5f : 2f) * (.15f + 1.1f * shape[x]); int r = (int)Math.Clamp(MathF.Sqrt(vol) * 9, Leafy ? 26 : 60, 220); float amt = vol / r;
                for (int k = -r; k <= r; k++) { int c = x + k; if ((uint)c < (uint)W && pile[c] < limit[c]) pile[c] = Math.Min(limit[c], pile[c] + amt * (.5f + .5f * MathF.Cos(MathF.PI * k / r))); }
            }
            f = NewFlake(-8);
        }
        // Осыпание: слишком крутые склоны сглаживаются
        for (int pass = 0; pass < 2 + (int)tall * 2; pass++) { relaxDir = !relaxDir;
        for (int n = 0; n < W - 1; n++) { int i = relaxDir ? n : W - 2 - n; float d = pile[i] - pile[i + 1], steep = (Leafy ? .7f : .3f) + Math.Abs(limit[i] - limit[i + 1]); if (Math.Abs(d) > steep) { d = (d - Math.Sign(d) * steep) * .3f; pile[i] -= d; pile[i + 1] += d; } } }
        Smooth(Leafy ? 1 : 3);
        for (int i = 0; i < W; i++) if (pile[i] > limit[i] + 2) pile[i] -= Math.Min(pile[i] - limit[i] - 2, Math.Max(30, pile[i] - limit[i]) * dt); // предел уменьшили — куча плавно оседает

        foreach (var m in men)
        {
            float floor = ground - Math.Max(0, pile[Math.Clamp((int)m.X, 0, W - 1)] * .35f);
            if (m.Falling) { m.V += 1500 * dt; m.Y += m.V * dt; if (m.Y >= floor) { m.Y = floor; m.V = 0; m.Falling = false; Puff(m.X, floor - 8, 12); } }
            else m.Y = floor;
        }
        for (int i = bits.Count - 1; i >= 0; i--) { var b = bits[i]; b.Life -= dt; b.Vy += (b.Kind > 0 ? 110 : 520) * dt; b.X += b.Vx * dt; b.Y += b.Vy * dt; if (b.Life <= 0 || b.Y > ground || b.X < -20 || b.X > W + 20) bits.RemoveAt(i); else bits[i] = b; }

        if (float.IsNaN(tractorX)) return;
        float prev = tractorX; int reach = Leafy ? 58 : 172; tractorX += (Leafy ? 105 : 165) * dt; int from = Math.Max(0, (int)prev - (Leafy ? 30 : 170)), to = Math.Min(W, (int)tractorX + reach);
        for (int i = from; i < to; i++) { tractorLoad += pile[i]; pile[i] = 0; }
        if (Leafy) for (int k = 0; k < 540 && to + k < W; k++) { float cut = pile[Math.Max(0, to + k)] - 12 - k * 1.4f; if (to + k >= 0 && cut > 0) { pile[to + k] -= cut; tractorLoad += cut; } } // высокая куча осыпается под метлу
        for (int i = men.Count - 1; i >= 0; i--) if (men[i].X < tractorX + 180) { Puff(men[i].X, men[i].Y - 45, 50); tractorLoad += 4000; men.RemoveAt(i); }
        if (tractorX < W && rnd.NextDouble() < .5 && tractorLoad > 0) bits.Add(new() { X = Math.Min(W - 3, tractorX + reach + rnd.Next(30)), Y = ground - 25 - rnd.Next(30), Vx = rnd.Next(20, 120), Vy = -rnd.Next(60, 200), Life = .7f, Kind = AnyLeaf(), Ph = rnd.Next(16) });
        if (tractorX > W + 40) { tractorX = float.NaN; dirty = true; }
    }

    void DrawPile()
    {
        for (int x = 0; x < W; x++)
        {
            float h = pile[x]; if (h < .15f) continue; h = Math.Min(h, ground); int full = (int)h, top = ground - full; White(x, top - 1, (int)((h - full) * 255));
            int* p = Px + top * W + x;
            for (int k = 0; k < full; k++, p += W) { int sh = Math.Min(46, k / 2); *p = unchecked((int)0xFF000000) | (252 - sh) << 16 | (254 - sh * 2 / 3) << 8 | 255; }
        }
    }

    void DrawHeld()
    {
        if (heldFrom != null)
        {
            float y = heldY + held; foreach (var r in heldFrom) { y -= r; Ball(G, heldX, y, r); y -= r * .72f; }
            return;
        }
        Ball(G, heldX, heldY, held); using var b = new D.SolidBrush(D.Color.FromArgb(90, 150, 180, 215));
        for (int i = 0; i < 4; i++) { double a = heldRot + i * 1.57; G.FillEllipse(b, heldX + (float)Math.Cos(a) * held * .6f - 2, heldY + (float)Math.Sin(a) * held * .6f - 2, 4, 4); }
    }

    Sprite MakeHint() => MakeSprite(560, 62, g =>
    {
        using var p = new GraphicsPath(); p.AddArc(0, 0, 24, 24, 180, 90); p.AddArc(535, 0, 24, 24, 270, 90); p.AddArc(535, 37, 24, 24, 0, 90); p.AddArc(0, 37, 24, 24, 90, 90); p.CloseFigure();
        using var bg = new D.SolidBrush(D.Color.FromArgb(225, 12, 14, 20)); g.FillPath(bg, p);
        using var f1 = new D.Font("Segoe UI Semibold", 10.5f); using var f2 = new D.Font("Segoe UI", 9f); using var dim = new D.SolidBrush(D.Color.FromArgb(180, 190, 208));
        using var sf = new D.StringFormat { Alignment = D.StringAlignment.Center };
        g.DrawString("Зажмите мышь на снегу и катайте ком, затем поставьте три кома друг на друга", f1, D.Brushes.White, new D.RectangleF(0, 9, 560, 24), sf);
        g.DrawString("Правая кнопка — убрать. Закончить лепку можно в меню острова", f2, dim, new D.RectangleF(0, 33, 560, 22), sf);
    });

    void DrawTractor(double now)
    {
        var st = G.Save(); float bob = (float)Math.Sin(now * 22) * .8f; G.TranslateTransform(tractorX, ground + bob);
        using var red = new D.SolidBrush(D.Color.FromArgb(226, 58, 58)); using var dark = new D.SolidBrush(D.Color.FromArgb(42, 45, 56)); using var deep = new D.SolidBrush(D.Color.FromArgb(178, 38, 44));
        using var glass = new D.SolidBrush(D.Color.FromArgb(205, 176, 222, 250)); using var yel = new D.SolidBrush(D.Color.FromArgb(255, 205, 74)); using var steel = new D.SolidBrush(D.Color.FromArgb(150, 160, 178));
        using var arm = new D.Pen(D.Color.FromArgb(96, 104, 120), 7);
        // Снежный вал перед ковшом растёт по мере уборки
        float heap = Math.Clamp(MathF.Sqrt(tractorLoad) * .28f, 0, 62);
        if (heap > 4) { for (int i = 0; i < 4; i++) Ball(G, 176 + i * heap * .33f, -heap * (.62f - i * .13f), heap * (.62f - i * .12f)); }
        G.DrawLine(arm, 92, -30, 160, -20);
        G.FillPolygon(steel, new D.PointF[] { new(158, -48), new(168, -46), new(164, -22), new(178, 0), new(160, 0), new(154, -22) });
        G.FillRectangle(dark, 84, -84, 6, 24); for (int i = 0; i < 3; i++) { double t = (now * 1.6 + i * .33) % 1; using var sm = new D.SolidBrush(D.Color.FromArgb((int)(110 * (1 - t)), 200, 205, 215)); float r = 5 + (float)t * 10; G.FillEllipse(sm, 87 - r - (float)t * 34, -90 - (float)t * 30 - r, r * 2, r * 2); }
        G.FillRectangle(red, 50, -62, 72, 34); G.FillRectangle(deep, 50, -38, 72, 10); G.FillRectangle(red, 4, -56, 52, 28);
        G.FillRectangle(dark, 8, -104, 52, 6); G.FillRectangle(red, 12, -98, 44, 44); G.FillRectangle(glass, 17, -94, 34, 28);
        // Тракторист
        using var skin = new D.SolidBrush(D.Color.FromArgb(255, 214, 178)); G.FillEllipse(skin, 27, -86, 14, 14); G.FillPie(deep, 25, -91, 18, 16, 180, 180); G.FillEllipse(D.Brushes.White, 31, -95, 6, 6);
        G.FillEllipse(yel, 116, -57, 9, 9); if (Math.Sin(now * 12) > 0) G.FillRectangle(yel, 28, -110, 10, 7);
        Wheel(28, 27, now * 6); Wheel(102, 18, now * 9);
        G.Restore(st);
        void Wheel(float x, float r, double a)
        {
            G.FillEllipse(dark, x - r, -r * 2, r * 2, r * 2); G.FillEllipse(yel, x - r * .52f, -r * 1.52f, r * 1.04f, r * 1.04f);
            using var p = new D.Pen(D.Color.FromArgb(42, 45, 56), 2.5f); for (int i = 0; i < 3; i++) { float cx = (float)Math.Cos(a + i * 1.047) * r * .45f, cy = (float)Math.Sin(a + i * 1.047) * r * .45f; G.DrawLine(p, x - cx, -r - cy, x + cx, -r + cy); }
        }
    }

    // ---------- гирлянды ----------
    public static readonly D.Color[] Colors = [D.Color.FromArgb(255, 82, 82), D.Color.FromArgb(255, 200, 62), D.Color.FromArgb(82, 220, 120), D.Color.FromArgb(84, 164, 255), D.Color.FromArgb(222, 110, 255)];
    static int GarKey() { var s = Settings.S; return (s.GarTop ? 1 : 0) | (s.GarSides ? 2 : 0) | (s.GarBottom ? 4 : 0) | s.GarMode << 4; }

    void BuildGarland()
    {
        garKey = GarKey(); bulbs.Clear(); var s = Settings.S; var pts = new List<D.PointF[]>();
        void Swag(float x0, float y0, float x1, float y1, float sx, float sy)
        {
            float len = MathF.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0)); int n = Math.Max(1, (int)(len / 150));
            for (int i = 0; i < n; i++)
            {
                var line = new D.PointF[13];
                for (int k = 0; k <= 12; k++) { float t = (i + k / 12f) / n, q = k / 12f, sag = 4 * q * (1 - q); line[k] = new(x0 + (x1 - x0) * t + sx * sag, y0 + (y1 - y0) * t + sy * sag); if (k % 3 == 1) bulbs.Add(((int)line[k].X, (int)line[k].Y)); }
                pts.Add(line);
            }
        }
        if (s.GarTop) Swag(0, 2, W, 2, 0, 24);
        if (s.GarSides) { Swag(3, 0, 3, ground, 20, 0); Swag(W - 4, 0, W - 4, ground, -20, 0); }
        if (s.GarBottom) Swag(0, ground - 34, W, ground - 34, 0, 20);
        // Провод рисуем один раз и запоминаем только закрашенные точки
        var full = MakeSprite(W, H, g => { using var p = new D.Pen(D.Color.FromArgb(34, 92, 58), 2.2f); foreach (var l in pts) g.DrawCurve(p, l); });
        var idx = new List<int>(); var px = new List<int>(); for (int i = 0; i < full.Px.Length; i++) if (full.Px[i] != 0) { idx.Add(i); px.Add(full.Px[i]); }
        wireIdx = idx.ToArray(); wirePx = px.ToArray();
        Sprite Bulb(D.Color c, bool on) => MakeSprite(34, 34, g =>
        {
            if (on) { using var gp = new GraphicsPath(); gp.AddEllipse(0, 0, 34, 34); using var gb = new PathGradientBrush(gp) { CenterColor = D.Color.FromArgb(150, c), SurroundColors = [D.Color.FromArgb(0, c)] }; g.FillPath(gb, gp); }
            using var b = new D.SolidBrush(on ? c : D.Color.FromArgb(255, c.R / 3, c.G / 3, c.B / 3)); g.FillRectangle(D.Brushes.DarkGreen, 14.5f, 9, 5, 5); g.FillEllipse(b, 12, 12, 10, 13);
            if (on) { using var w = new D.SolidBrush(D.Color.FromArgb(190, 255, 255, 255)); g.FillEllipse(w, 14, 14, 3.5f, 5); }
        });
        bulbOn = Colors.Select(c => Bulb(c, true)).ToArray(); bulbOff = Colors.Select(c => Bulb(c, false)).ToArray();
    }
    public static bool Lit(int i, double now, int mode) => mode switch { 0 => true, 1 => (i + (int)(now * 1.6)) % 2 == 0, 2 => (i - (int)(now * 3.3) % 4 + 4) % 4 != 0, _ => (i * 7919 + (int)(now * 1.8) * 104729) % 5 > 1 };
    void Garland(double now)
    {
        if (garKey != GarKey()) BuildGarland();
        for (int i = 0; i < wireIdx.Length; i++) Px[wireIdx[i]] = wirePx[i];
        int mode = Settings.S.GarMode; for (int i = 0; i < bulbs.Count; i++) Blit((Lit(i, now, mode) ? bulbOn : bulbOff)[i % 5], bulbs[i].x - 17, bulbs[i].y - 11);
    }
}

/// <summary>Новогодний салют. Закрывается щелчком мыши.</summary>
sealed unsafe class FireForm : LayeredForm
{
    struct P { public float X, Y, Px, Py, Vx, Vy, Life, Max; public byte R, G, B; public bool Rocket; public int Kind; }
    readonly F.Timer timer = new() { Interval = Settings.S.Perf >= 2 ? 20 : 33 }; readonly Stopwatch clock = Stopwatch.StartNew(); readonly Random rnd = new();
    readonly P[] ps = new P[new[] { 900, 1500, 2200, 3200 }[Settings.S.Perf]]; int count; double last, next, end; readonly Sprite title; System.Media.SoundPlayer boom; double boomAt;

    public FireForm(D.Rectangle b, int seconds) : base(b, false)
    {
        end = seconds; var n = DateTime.Now; int year = n.Month == 1 ? n.Year : n.Year + 1;
        title = MakeSprite(Math.Min(W, 1000), 190, g =>
        {
            using var sf = new D.StringFormat { Alignment = D.StringAlignment.Center, LineAlignment = D.StringAlignment.Center }; int w = Math.Min(W, 1000);
            using var gp = new GraphicsPath(); using var fam = new D.FontFamily("Segoe UI"); gp.AddString("С Новым годом!", fam, (int)D.FontStyle.Bold, 76, new D.RectangleF(0, 0, w, 100), sf);
            using var br = new LinearGradientBrush(new D.Rectangle(0, 0, w, 100), D.Color.FromArgb(255, 228, 140), D.Color.FromArgb(255, 168, 92), 90f); using var pen = new D.Pen(D.Color.FromArgb(120, 0, 0, 0), 6) { LineJoin = LineJoin.Round };
            g.DrawPath(pen, gp); g.FillPath(br, gp);
            using var f = new D.Font("Segoe UI Light", 50, D.GraphicsUnit.Pixel); g.DrawString(year.ToString(), f, D.Brushes.White, new D.RectangleF(0, 95, w, 80), sf);
        });
        if (Settings.S.FireSound) try { boom = new(MakeBoom()); boom.Load(); } catch { boom = null; }
        timer.Tick += (_, _) => Frame(); timer.Start(); MouseDown += (_, _) => Finish(); FormClosed += (_, _) => timer.Dispose();
    }
    protected override void OnShown(EventArgs e) { base.OnShown(e); Clear(1 << 24); Present(); }
    public void Finish() => end = Math.Min(end, clock.Elapsed.TotalSeconds + .6);

    static System.IO.MemoryStream MakeBoom()
    {
        const int rate = 22050, n = rate * 13 / 10; var r = new Random(5); var ms = new System.IO.MemoryStream(); var w = new System.IO.BinaryWriter(ms);
        w.Write("RIFF"u8); w.Write(36 + n * 2); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(n * 2);
        double lp = 0;
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)rate, noise = r.NextDouble() * 2 - 1; lp += (noise - lp) * .07;
            double v = lp * 2.6 * Math.Exp(-t * 4.5) + Math.Sin(6.283 * 62 * t) * .4 * Math.Exp(-t * 7) + (r.NextDouble() < .012 ? noise * .35 : 0) * Math.Exp(-Math.Pow((t - .55) * 4, 2));
            w.Write((short)(Math.Clamp(v, -1, 1) * 15000));
        }
        ms.Position = 0; return ms;
    }

    void Add(in P p) { if (count < ps.Length) ps[count++] = p; }
    static (byte, byte, byte) Hue(double h)
    {
        double f(double n) { double k = (n + h * 6) % 6; return 1 - Math.Max(0, Math.Min(Math.Min(k, 4 - k), 1)); }
        return ((byte)(60 + 195 * f(5)), (byte)(60 + 195 * f(3)), (byte)(60 + 195 * f(1)));
    }
    void Explode(in P r)
    {
        int kind = r.Kind, n = Math.Min(ps.Length - count, (int)(new[] { 70, 95, 120, 160 }[Settings.S.Perf] * (.8 + rnd.NextDouble() * .5))); double h = rnd.NextDouble(); var c1 = Hue(h); var c2 = Hue((h + .3 + rnd.NextDouble() * .3) % 1); float sp = 150 + rnd.Next(130);
        for (int i = 0; i < n; i++)
        {
            double a = rnd.NextDouble() * Math.Tau, v = Math.Sqrt(rnd.NextDouble()); var c = i % 3 == 0 ? c2 : c1; float vx, vy;
            if (kind == 1) { a = i * Math.Tau / n; v = i % 2 == 0 ? 1 : .55; }                         // кольца
            if (kind == 2) { double t = i * Math.Tau / n; vx = (float)(Math.Pow(Math.Sin(t), 3)) * sp; vy = -(float)(13 * Math.Cos(t) - 5 * Math.Cos(2 * t) - 2 * Math.Cos(3 * t) - Math.Cos(4 * t)) / 16 * sp; c = (255, 90, 120); } // сердце
            else { vx = (float)(Math.Cos(a) * v) * sp; vy = (float)(Math.Sin(a) * v) * sp; }
            if (kind == 3) c = (255, 205, 110);                                                         // золотая ива
            float life = kind == 3 ? 2.6f : 1.5f + (float)rnd.NextDouble() * .7f; Add(new() { X = r.X, Y = r.Y, Px = r.X, Py = r.Y, Vx = vx, Vy = vy, Life = life, Max = life, R = c.Item1, G = c.Item2, B = c.Item3, Kind = kind });
        }
        double now = clock.Elapsed.TotalSeconds; if (boom != null && now - boomAt > .4) { boomAt = now; try { boom.Play(); } catch { } }
    }

    void Frame()
    {
        double now = clock.Elapsed.TotalSeconds; float dt = (float)Math.Clamp(now - last, 0, .08); last = now;
        if (now > end) { timer.Stop(); boom?.Stop(); Close(); return; }
        const int A = 205; Clear(A << 24 | 5 << 16 | 7 << 8 | 20);
        if (now > next && now < end - 2)
        {
            next = now + .25 + rnd.NextDouble() * (Settings.S.Perf <= 1 ? .55 : .4); float tx = rnd.Next(W / 10, W * 9 / 10), h = H * (.5f + (float)rnd.NextDouble() * .33f);
            Add(new() { X = tx, Y = H, Px = tx, Py = H, Vx = rnd.Next(-30, 31), Vy = -MathF.Sqrt(2 * 330 * h), Life = 5, Max = 5, R = 255, G = 220, B = 150, Rocket = true, Kind = rnd.Next(8) switch { 0 => 2, 1 or 2 => 1, 3 or 4 => 3, _ => 0 } });
        }
        for (int i = 0; i < count; i++)
        {
            ref var p = ref ps[i]; p.Life -= dt;
            if (p.Rocket && p.Vy > -40) { var r = p; ps[i--] = ps[--count]; Explode(r); continue; }
            if (p.Life <= 0) { ps[i--] = ps[--count]; continue; }
            float ox = p.X, oy = p.Y; p.X += p.Vx * dt; p.Y += p.Vy * dt;
            if (p.Rocket) p.Vy += 330 * dt; else { float k = MathF.Exp(-dt * (p.Kind == 3 ? 1.2f : 1.5f)); p.Vx *= k; p.Vy = p.Vy * k + (p.Kind == 3 ? 95 : 70) * dt; }
            float tk = Math.Min(1, dt * 5.5f); p.Px += (ox - p.Px) * tk; p.Py += (oy - p.Py) * tk;
            float a = p.Rocket ? 1 : Math.Clamp(p.Life / p.Max * 1.5f, 0, 1); if (!p.Rocket && p.Life < .5f && rnd.Next(3) == 0) a *= .3f;
            Trail(p, a);
        }
        double ta = Math.Min(1, now / 1.2); Blit(title, (W - title.W) / 2, (int)(H * .3 - 60 + (1 - ta) * -260));
        Present((byte)(255 * Math.Clamp(Math.Min(now / .7, (end - now) / .6), 0, 1)));
    }

    void Trail(in P p, float a)
    {
        float dx = p.Px - p.X, dy = p.Py - p.Y; int n = Math.Clamp((int)Math.Max(Math.Abs(dx), Math.Abs(dy)), 1, 60);
        for (int i = 1; i <= n; i++) { float t = i / (float)n; Dot((int)(p.X + dx * t), (int)(p.Y + dy * t), p, a * (1 - t) * .7f); }
        int x = (int)p.X, y = (int)p.Y; Dot(x, y, p, a * 1.6f); Dot(x + 1, y, p, a); Dot(x - 1, y, p, a); Dot(x, y + 1, p, a); Dot(x, y - 1, p, a);
        for (int j = -4; j <= 4; j++) for (int i = -4; i <= 4; i++) { int d2 = i * i + j * j; if (d2 is > 0 and < 18) Dot(x + i, y + j, p, a * .42f * (1 - d2 / 18f)); }
    }
    void Dot(int x, int y, in P p, float a)
    {
        if ((uint)x >= (uint)W || (uint)y >= (uint)H) return; int* q = Px + y * W + x; int d = *q;
        int r = Math.Min(255, (d >> 16 & 255) + (int)(p.R * a)), g = Math.Min(255, (d >> 8 & 255) + (int)(p.G * a)), b = Math.Min(255, (d & 255) + (int)(p.B * a)), al = Math.Max((int)((uint)d >> 24), Math.Max(r, Math.Max(g, b)));
        *q = al << 24 | r << 16 | g << 8 | b;
    }
}
