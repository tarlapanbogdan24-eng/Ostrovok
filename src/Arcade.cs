using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Ostrovok;

/// <summary>Игра в реальном времени: поле 400×400, стрелки или мышь, пробел — пауза.</summary>
abstract class Arcade : Game
{
    protected const double W = 400, H = 400; protected readonly HashSet<Key> Held = new(); protected bool Run, Dead; protected double Mx = -1; readonly DispatcherTimer tm = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(22) }; DateTime last; protected static readonly Random Rnd = new();
    protected record struct Spark(double X, double Y, double Vx, double Vy, double Life, Brush B); protected readonly List<Spark> Sparks = new(); protected double Shake;
    protected Arcade() : base(W, H) { tm.Tick += (_, _) => { var n = DateTime.Now; double dt = Math.Min(.05, (n - last).TotalSeconds); last = n; Step(dt); for (int i = Sparks.Count - 1; i >= 0; i--) { var s = Sparks[i]; s.Life -= dt; if (s.Life <= 0) { Sparks.RemoveAt(i); continue; } Sparks[i] = s with { X = s.X + s.Vx * dt, Y = s.Y + s.Vy * dt, Vy = s.Vy + 220 * dt }; } Shake = Math.Max(0, Shake - dt * 26); InvalidateVisual(); }; IsVisibleChanged += (_, _) => { if (!IsVisible) Pause(); }; New(); }
    public override bool Hurry => Run; protected abstract void Reset(); protected abstract void Step(double dt); protected abstract void Draw(DrawingContext dc); protected virtual bool Tap(Key k) => false; protected abstract string Key_ { get; } protected int Score;
    public override void New() { Pause(); Dead = false; Score = 0; Sparks.Clear(); Shake = 0; Reset(); InvalidateVisual(); }
    protected void Pause() { Run = false; tm.Stop(); Held.Clear(); InvalidateVisual(); } void Go() { if (Dead) New(); Run = true; last = DateTime.Now; tm.Start(); }
    /// <summary>Шаг игры без часов: для самопроверки.</summary>
    public void Simulate(double sec, Action<double> play) { Run = true; for (double t = 0; t < sec && !Dead; t += .02) { play(t); Step(.02); } Run = false; tm.Stop(); InvalidateVisual(); }
    /// <summary>Простой игрок для самопроверки: случайно водит и нажимает.</summary>
    public void Bot(double t, Random r) { if (this is BlocksGame) { if (r.Next(14) == 0) Tap(new[] { Key.Left, Key.Right, Key.Up, Key.Space, Key.C }[r.Next(5)]); return; } if (this is BricksGame && r.Next(30) == 0) Tap(Key.Up); Mx = Aim() + r.Next(-14, 15); } protected virtual double Aim() => W / 2;
    protected void Lose() { Dead = true; if (Score > 0) Record(Key_, Score); Pause(); }
    protected void Boom(double x, double y, Brush b, int n = 12, double v = 130) { if (Sparks.Count > 160) return; for (int i = 0; i < n; i++) { double a = Rnd.NextDouble() * 6.283, s = v * (.3 + Rnd.NextDouble()); Sparks.Add(new(x, y, Math.Cos(a) * s, Math.Sin(a) * s, .3 + Rnd.NextDouble() * .4, b)); } }
    protected int Turn => (Held.Contains(Key.Right) || Held.Contains(Key.D) ? 1 : 0) - (Held.Contains(Key.Left) || Held.Contains(Key.A) ? 1 : 0);
    protected override void OnKeyDown(KeyEventArgs e) { if (e.Key is Key.P or Key.Escape || (e.Key == Key.Space && (!Run || !SpaceUsed))) { e.Handled = true; if (e.IsRepeat) return; if (Run) Pause(); else Go(); return; } if (Way(e.Key) < 0 && e.Key is not (Key.Space or Key.C)) return; e.Handled = true; if (!Run) { if (Dead) return; Go(); } if (Way(e.Key) is 1 or 3) Mx = -1; Held.Add(e.Key); Tap(e.Key); }
    protected virtual bool SpaceUsed => false; protected override void OnKeyUp(KeyEventArgs e) => Held.Remove(e.Key);
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnLostKeyboardFocus(e); Pause(); } protected override void Press(Point p) { if (!Run) Go(); } protected override void OnMouseMove(MouseEventArgs e) { if (Run) Mx = e.GetPosition(this).X; }
    public override string Status => $"Очки: {Score}   Рекорд: {Math.Max(Score, Best(Key_))}";
    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRoundedRectangle(Panel, new(Ui.Hover, 1), new(.5, .5, W - 1, H - 1), 12, 12); if (Shake > 0) dc.PushTransform(new TranslateTransform((Rnd.NextDouble() - .5) * Shake, (Rnd.NextDouble() - .5) * Shake)); Draw(dc); foreach (var s in Sparks) { double r = 1 + s.Life * 4; dc.DrawEllipse(s.B, null, new(s.X, s.Y), r, r); } if (Shake > 0) dc.Pop(); if (!Run) Curtain(dc, Dead ? "Игра окончена" : Score > 0 ? "Пауза" : Title, Dead ? $"Очки: {Score}. Пробел — ещё раз" : "Нажмите на поле или пробел");
    }
}

class BlocksGame : Arcade
{
    public override string Title => "Блоки"; public override string Help => "← → двигают, ↑ поворачивает, ↓ ускоряет, пробел роняет, C откладывает фигуру. P — пауза."; protected override string Key_ => "blocks"; protected override bool SpaceUsed => true;
    static readonly int[][] shapes = [[0, 1, 2, 3], [0, 4, 5, 6], [2, 4, 5, 6], [1, 2, 5, 6], [1, 2, 4, 5], [1, 4, 5, 6], [0, 1, 5, 6]]; static readonly Brush[] ink = new[] { "#4DD9FF", "#5C7CFF", "#FFA03D", "#FFD23D", "#5CE07A", "#C77DFF", "#FF5C7A" }.Select(Ui.B).ToArray();
    int[,] b; readonly List<int> bag = new(); (int X, int Y)[] cur; int kind, x, y, hold, lines, level; bool swapped; double fall, lockT, flash; List<int> gone = new(); const double Q = 19.5, Bx = 95, By = 5;
    static (int, int)[] Shape(int k) => k == 0 ? [(0, 1), (1, 1), (2, 1), (3, 1)] : shapes[k].Select(c => (c % 4, c / 4)).ToArray(); static int Size(int k) => k == 0 ? 4 : k == 3 ? 0 : 3;
    int Next() { while (bag.Count < 7) bag.AddRange(Enumerable.Range(0, 7).OrderBy(_ => Rnd.Next())); int k = bag[0]; bag.RemoveAt(0); return k; }
    protected override void Reset() { b = new int[10, 20]; bag.Clear(); hold = -1; lines = 0; level = 1; gone.Clear(); flash = 0; Take(Next()); }
    void Take(int k) { kind = k; cur = Shape(k); x = 3; y = 0; fall = lockT = 0; swapped = false; if (!Fits(cur, x, y)) Lose(); }
    bool Fits((int X, int Y)[] c, int px, int py) => c.All(q => q.X + px is >= 0 and < 10 && q.Y + py < 20 && (q.Y + py < 0 || b[q.X + px, q.Y + py] == 0));
    protected override bool Tap(Key k)
    {
        if (gone.Count > 0) return true; switch (Way(k)) { case 1: Move(1); return true; case 3: Move(-1); return true; case 2: Soft(); return true; case 0: { int n = Size(kind); if (n == 0) return true; var r = cur.Select(q => (n - 1 - q.Y, q.X)).ToArray(); foreach (var (dx, dy) in new[] { (0, 0), (-1, 0), (1, 0), (0, -1), (-2, 0), (2, 0), (-1, -1), (1, -1) }) if (Fits(r, x + dx, y + dy)) { cur = r; x += dx; y += dy; lockT = 0; break; } return true; } }
        if (k == Key.Space) { int d = 0; while (Fits(cur, x, y + 1)) { y++; d++; } Score += d * 2; Shake = 4; Land(); } else if (k == Key.C && !swapped) { int h = hold; hold = kind; Take(h < 0 ? Next() : h); swapped = true; } return true;
    }
    void Move(int d) { if (Fits(cur, x + d, y)) { x += d; lockT = 0; } } void Soft() { if (Fits(cur, x, y + 1)) { y++; Score++; fall = 0; } }
    void Land()
    {
        foreach (var q in cur) if (q.Y + y >= 0) b[q.X + x, q.Y + y] = kind + 1; gone = Enumerable.Range(0, 20).Where(r => Enumerable.Range(0, 10).All(c => b[c, r] != 0)).ToList(); if (gone.Count == 0) { Take(Next()); return; } flash = .2; Score += new[] { 0, 100, 300, 500, 800 }[gone.Count] * level; if (gone.Count == 4) Shake = 12; foreach (int r in gone) for (int c = 0; c < 10; c += 2) Boom(Bx + c * Q + Q, By + r * Q, ink[b[c, r] - 1], 3);
    }
    protected override void Step(double dt)
    {
        if (gone.Count > 0) { flash -= dt; if (flash > 0) return; foreach (int r in gone) for (int q = r; q >= 0; q--) for (int c = 0; c < 10; c++) b[c, q] = q > 0 ? b[c, q - 1] : 0; lines += gone.Count; level = 1 + lines / 8; gone.Clear(); Take(Next()); return; }
        if (!Fits(cur, x, y + 1)) { lockT += dt; if (lockT > .45) Land(); return; } fall += dt; double t = Math.Max(.05, .75 * Math.Pow(.82, level - 1)); while (fall > t && Fits(cur, x, y + 1)) { fall -= t; y++; lockT = 0; }
    }
    public override string Status => $"{base.Status}   Ряды: {lines}   Уровень: {level}";
    static void Cube(DrawingContext dc, double px, double py, double s, Brush c) { dc.DrawRoundedRectangle(c, null, new(px + .7, py + .7, s - 1.4, s - 1.4), 4, 4); dc.DrawRoundedRectangle(Ui.B("#38FFFFFF"), null, new(px + 3, py + 3, s - 6, 3.5), 1.7, 1.7); }
    protected override void Draw(DrawingContext dc)
    {
        dc.DrawRoundedRectangle(Ui.B("#50000000"), null, new(Bx - 3, By - 3, Q * 10 + 6, Q * 20 + 6), 8, 8); for (int c = 0; c < 10; c++) for (int r = 0; r < 20; r++) if (b[c, r] != 0) Cube(dc, Bx + c * Q, By + r * Q, Q, gone.Contains(r) ? Brushes.White : ink[b[c, r] - 1]);
        if (gone.Count == 0 && !Dead) { int g = y; while (Fits(cur, x, g + 1)) g++; foreach (var q in cur) { dc.DrawRoundedRectangle(null, new(ink[kind], 1.2), new(Bx + (q.X + x) * Q + 2, By + (q.Y + g) * Q + 2, Q - 4, Q - 4), 4, 4); Cube(dc, Bx + (q.X + x) * Q, By + (q.Y + y) * Q, Q, ink[kind]); } }
        void Small(int k, double px, double py) { foreach (var (a, c) in Shape(k)) Cube(dc, px + a * 14, py + c * 14, 14, ink[k]); } Say(dc, "Дальше", 12, Ui.Dim, new(300, 8, 96, 18), false); while (bag.Count < 3) bag.AddRange(Enumerable.Range(0, 7).OrderBy(_ => Rnd.Next())); for (int i = 0; i < 3; i++) Small(bag[i], 322, 36 + i * 46); Say(dc, "Запас", 12, Ui.Dim, new(2, 8, 88, 18), false); if (hold >= 0) Small(hold, 20, 36);
    }
}

class BricksGame : Arcade
{
    public override string Title => "Арканоид"; public override string Help => "Ракетка ездит за мышью или стрелками. Ловите подарки: шире, три мяча, лазер, жизнь."; protected override string Key_ => "bricks"; protected override double Aim() => balls.Count > 0 ? balls.OrderByDescending(b => b.Y).First().X : px;
    record struct Ball(double X, double Y, double Vx, double Vy); record struct Gift(double X, double Y, int Kind); int[,] wall; readonly List<Ball> balls = new(); readonly List<Gift> gifts = new(); readonly List<(double X, double Y)> shots = new(); double px, wide, laser, cool, speed; int lives, level; bool stuck; static readonly Brush[] ink = new[] { "#FF5C7A", "#FFA03D", "#FFD23D", "#5CE07A", "#4DB4FF", "#A47CFF" }.Select(Ui.B).ToArray(), kinds = new[] { "#4DB4FF", "#FFD23D", "#FF5C7A", "#5CE07A" }.Select(Ui.B).ToArray(); const int Cols = 10, Rows = 8; double Half => wide > 0 ? 52 : 34;
    protected override void Reset() { lives = 3; level = 0; px = W / 2; Level_(); }
    void Level_()
    {
        level++; wall = new int[Cols, Rows]; for (int c = 0; c < Cols; c++) for (int r = 0; r < Rows; r++) { bool on = (level % 5) switch { 1 => r < 5, 2 => (c + r) % 2 == 0, 3 => Math.Abs(c - 4.5) + Math.Abs(r - 3.5) < 5, 4 => c % 3 != 1, _ => r % 2 == 0 }; if (on) wall[c, r] = level > 2 && r % 3 == 0 ? 2 : 1; } speed = 210 + level * 18; gifts.Clear(); shots.Clear(); wide = laser = 0; Serve();
    }
    void Serve() { balls.Clear(); balls.Add(new(px, 366, 0, 0)); stuck = true; } protected override void Press(Point p) { base.Press(p); if (Run) Fire(); } protected override bool Tap(Key k) { if (Way(k) == 0) Fire(); return true; } void Fire() { if (!stuck) return; stuck = false; double a = (Rnd.NextDouble() - .5) * .9; balls[0] = balls[0] with { Vx = Math.Sin(a) * speed, Vy = -Math.Cos(a) * speed }; }
    void Hit(int c, int r) { if (--wall[c, r] > 0) { Boom(c * 40 + 20, r * 18 + 34, Brushes.White, 4); return; } Score += 10 * level; Boom(c * 40 + 20, r * 18 + 34, ink[r % 6], 9); if (Rnd.Next(100) < 15) gifts.Add(new(c * 40 + 20, r * 18 + 34, Rnd.Next(100) < 12 ? 3 : Rnd.Next(3))); }
    protected override void Step(double dt)
    {
        wide -= dt; laser -= dt; if (Mx >= 0) px = Mx; else px += Turn * 420 * dt; px = Math.Clamp(px, Half, W - Half); if (stuck) balls[0] = new(px, 366, 0, 0);
        else for (int i = balls.Count - 1; i >= 0; i--)
        {
            var q = balls[i]; for (int s = 0; s < 3; s++)
            {
                double nx = q.X + q.Vx * dt / 3, ny = q.Y + q.Vy * dt / 3; if (nx < 6 || nx > W - 6) { q.Vx = -q.Vx; nx = Math.Clamp(nx, 6, W - 6); } if (ny < 6) { q.Vy = Math.Abs(q.Vy); ny = 6; } int c = (int)(nx / 40), r = (int)Math.Floor((ny - 25) / 18);
                if (r is >= 0 and < Rows && c is >= 0 and < Cols && wall[c, r] > 0) { int pr = (int)Math.Floor((q.Y - 25) / 18); if (pr != r) q.Vy = -q.Vy; else q.Vx = -q.Vx; Hit(c, r); nx = q.X; ny = q.Y; }
                if (q.Vy > 0 && ny is > 368 and < 384 && Math.Abs(nx - px) < Half + 6) { double a = Math.Clamp((nx - px) / Half, -1, 1) * 1.05, v = Math.Min(430, Math.Sqrt(q.Vx * q.Vx + q.Vy * q.Vy) + 3); q.Vx = Math.Sin(a) * v; q.Vy = -Math.Cos(a) * v; } q.X = nx; q.Y = ny;
            }
            if (q.Y > H + 10) balls.RemoveAt(i); else balls[i] = q;
        }
        if (laser > 0 && (cool -= dt) <= 0 && !stuck) { cool = .28; shots.Add((px - Half + 5, 366)); shots.Add((px + Half - 5, 366)); } for (int i = shots.Count - 1; i >= 0; i--) { var (sx, sy) = shots[i]; sy -= 520 * dt; int c = Math.Clamp((int)(sx / 40), 0, 9), r = (int)Math.Floor((sy - 25) / 18); if (sy < 0) { shots.RemoveAt(i); continue; } if (r is >= 0 and < Rows && wall[c, r] > 0) { Hit(c, r); shots.RemoveAt(i); continue; } shots[i] = (sx, sy); }
        for (int i = gifts.Count - 1; i >= 0; i--) { var g = gifts[i]; g.Y += 105 * dt; if (g.Y > H + 10) { gifts.RemoveAt(i); continue; } if (g.Y > 362 && g.Y < 390 && Math.Abs(g.X - px) < Half + 12) { gifts.RemoveAt(i); Score += 25; Boom(g.X, g.Y, kinds[g.Kind], 14); if (g.Kind == 0) wide = 14; else if (g.Kind == 1) { if (balls.Count > 0 && !stuck) { var o = balls[0]; balls.Add(o with { Vx = -o.Vx + 40 }); balls.Add(o with { Vx = o.Vx * .4 - 70, Vy = -Math.Abs(o.Vy) }); } } else if (g.Kind == 2) laser = 8; else lives = Math.Min(5, lives + 1); continue; } gifts[i] = g; }
        if (balls.Count == 0) { Shake = 10; if (--lives <= 0) { Lose(); return; } Serve(); } bool any = false; foreach (int v in wall) any |= v > 0; if (!any) { Score += 200; Level_(); }
    }
    public override string Status => $"{base.Status}   Жизни: {lives}   Уровень: {level}";
    protected override void Draw(DrawingContext dc)
    {
        for (int c = 0; c < Cols; c++) for (int r = 0; r < Rows; r++) if (wall[c, r] > 0) { var q = new Rect(c * 40 + 1.5, r * 18 + 26, 37, 15); dc.DrawRoundedRectangle(ink[r % 6], wall[c, r] > 1 ? new(Brushes.White, 1.8) : null, q, 4, 4); } foreach (var (x, y) in shots) dc.DrawRoundedRectangle(kinds[2], null, new(x - 1.5, y, 3, 12), 1.5, 1.5);
        foreach (var g in gifts) { dc.DrawEllipse(kinds[g.Kind], null, new(g.X, g.Y), 11, 11); Say(dc, "↔3⚡+"[g.Kind].ToString(), 13, Ui.Dark, new(g.X - 11, g.Y - 11, 22, 22)); } dc.DrawRoundedRectangle(laser > 0 ? kinds[2] : Ui.Accent, null, new(px - Half, 374, Half * 2, 11), 5.5, 5.5); foreach (var q in balls) dc.DrawEllipse(Brushes.White, null, new(q.X, q.Y), 6, 6); if (stuck && Run) Say(dc, "Щелчок или ↑ запускает мяч", 13, Ui.Dim, new(0, 280, W, 20), false);
    }
}

class SpaceGame : Arcade
{
    public override string Title => "Космос"; public override string Help => "Корабль летит за мышью или стрелками и стреляет сам. Собирайте звёзды: пушка станет мощнее. Каждая пятая волна — босс."; protected override string Key_ => "space"; protected override double Aim() => foes.Count > 0 ? foes.OrderByDescending(f => f.Y).First().X : W / 2;
    class Foe { public double X, Y, T, Hp, Max, Sx, Cool; public int Kind; } record struct Shot(double X, double Y, double Vx, double Vy); double px, py, cool, safe, next; int gun, lives, wave; readonly List<Foe> foes = new(); readonly List<Shot> mine = new(), theirs = new(); readonly List<(double X, double Y, int Kind)> drops = new(); readonly (double X, double Y, double V)[] stars = Enumerable.Range(0, 45).Select(_ => (Rnd.NextDouble() * W, Rnd.NextDouble() * H, 20 + Rnd.NextDouble() * 90)).ToArray();
    static readonly Brush[] ink = new[] { "#FF5C7A", "#FFA03D", "#C77DFF", "#FF3D6E" }.Select(Ui.B).ToArray(); static readonly Brush beam = Ui.B("#7DF0FF"), fire = Ui.B("#FF8A5C"), star = Ui.B("#70FFFFFF"), gold = Ui.B("#FFD23D"); static readonly Geometry ship = Geometry.Parse("M0,-15 L5,-3 L15,8 L5,7 L3,12 L-3,12 L-5,7 L-15,8 L-5,-3 Z");
    protected override void Reset() { px = W / 2; py = 356; gun = 1; lives = 3; wave = 0; safe = 1.5; next = .6; foes.Clear(); mine.Clear(); theirs.Clear(); drops.Clear(); }
    void Wave()
    {
        wave++; if (wave % 5 == 0) { foes.Add(new() { X = W / 2, Y = -40, Kind = 3, Hp = 34 + wave * 7, Max = 34 + wave * 7, Sx = W / 2 }); return; }
        int n = Math.Min(16, 5 + wave), t = wave % 3; for (int i = 0; i < n; i++) { int k = wave > 2 && i % 4 == 0 ? 2 : i % 3 == 0 ? 1 : 0; double hp = k == 2 ? 4 + wave * .4 : k == 1 ? 2 : 1; foes.Add(new() { X = 0, Y = -20 - (t == 1 ? i * 34 : i / 6 * 42), Sx = t == 1 ? W / 2 : 45 + i % 6 * 62, T = t == 1 ? i * .22 : i * .1, Kind = k, Hp = hp, Max = hp, Cool = 1 + Rnd.NextDouble() * 3 }); }
    }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (Run) py = Math.Clamp(e.GetPosition(this).Y, 200, 380); }
    protected override void Step(double dt)
    {
        for (int i = 0; i < stars.Length; i++) { stars[i].Y += stars[i].V * dt; if (stars[i].Y > H) stars[i] = (Rnd.NextDouble() * W, 0, stars[i].V); } if (Mx >= 0) px += (Mx - px) * Math.Min(1, dt * 16); else { px += Turn * 310 * dt; int v = (Held.Contains(Key.Down) || Held.Contains(Key.S) ? 1 : 0) - (Held.Contains(Key.Up) || Held.Contains(Key.W) ? 1 : 0); py = Math.Clamp(py + v * 260 * dt, 200, 380); } px = Math.Clamp(px, 14, W - 14); safe -= dt;
        if ((cool -= dt) <= 0) { cool = Math.Max(.12, .24 - gun * .012); int n = Math.Min(5, gun); for (int i = 0; i < n; i++) { double o = i - (n - 1) / 2.0; mine.Add(new(px + o * 7, py - 12, o * 38, -470)); } } if (foes.Count == 0 && (next -= dt) <= 0) { Wave(); next = 1.1; }
        for (int i = mine.Count - 1; i >= 0; i--) { var s = mine[i]; s.X += s.Vx * dt; s.Y += s.Vy * dt; if (s.Y < -10) { mine.RemoveAt(i); continue; } mine[i] = s; var f = foes.FirstOrDefault(f => Math.Abs(f.X - s.X) < (f.Kind == 3 ? 38 : 14) && Math.Abs(f.Y - s.Y) < (f.Kind == 3 ? 24 : 13)); if (f == null) continue; mine.RemoveAt(i); f.Hp--; if (f.Hp > 0) { Boom(s.X, s.Y, Brushes.White, 2, 70); continue; } foes.Remove(f); Score += f.Kind == 3 ? 500 + wave * 40 : (f.Kind + 1) * 10; Boom(f.X, f.Y, ink[f.Kind], f.Kind == 3 ? 60 : 12, f.Kind == 3 ? 260 : 130); if (f.Kind == 3) { Shake = 16; drops.Add((f.X, f.Y, 0)); drops.Add((f.X + 24, f.Y, 1)); } else if (Rnd.Next(100) < 9) drops.Add((f.X, f.Y, Rnd.Next(5) == 0 ? 1 : 0)); }
        foreach (var f in foes)
        {
            f.T += dt; if (f.Kind == 3) { f.Y = Math.Min(66, f.Y + 50 * dt); f.X = W / 2 + Math.Sin(f.T * .9) * 135; if ((f.Cool -= dt) <= 0 && f.Y > 50) { f.Cool = Math.Max(.6, 1.35 - wave * .03); for (int k = -2; k <= 2; k++) theirs.Add(new(f.X + k * 11, f.Y + 22, k * 42 + (px - f.X) * .25, 165)); } }
            else { f.Y += (24 + wave * 2.2) * dt; f.X = f.Sx + Math.Sin(f.T * (1.5 + f.Kind * .4)) * (f.Sx == W / 2 ? 140 : 30); f.X = Math.Clamp(f.X, 14, W - 14); if (f.Y > H + 16) f.Y = -20; if (f.Y > 0 && (f.Cool -= dt) <= 0) { f.Cool = 2.2 + Rnd.NextDouble() * 3.5; double dx = px - f.X, dy = py - f.Y, l = Math.Max(1, Math.Sqrt(dx * dx + dy * dy)), v = 125 + wave * 4; if (dy > 0) theirs.Add(new(f.X, f.Y, dx / l * v, dy / l * v)); } }
            if (safe <= 0 && Math.Abs(f.X - px) < (f.Kind == 3 ? 44 : 19) && Math.Abs(f.Y - py) < 20) { f.Hp -= 5; Hurt(); }
        }
        foes.RemoveAll(f => f.Hp <= 0); for (int i = theirs.Count - 1; i >= 0; i--) { var s = theirs[i]; s.X += s.Vx * dt; s.Y += s.Vy * dt; if (s.Y > H + 8 || s.X < -8 || s.X > W + 8) { theirs.RemoveAt(i); continue; } theirs[i] = s; if (safe <= 0 && Math.Abs(s.X - px) < 9 && Math.Abs(s.Y - py) < 11) { Hurt(); if (Dead) return; break; } }
        for (int i = drops.Count - 1; i >= 0; i--) { var d = drops[i]; d.Y += 85 * dt; if (d.Y > H + 10) { drops.RemoveAt(i); continue; } drops[i] = d; if (Math.Abs(d.X - px) < 22 && Math.Abs(d.Y - py) < 22) { drops.RemoveAt(i); Score += 30; Boom(d.X, d.Y, gold, 14); if (d.Kind == 0) gun = Math.Min(8, gun + 1); else lives = Math.Min(5, lives + 1); } }
    }
    void Hurt() { if (safe > 0 || Dead) return; safe = 1.8; lives--; gun = Math.Max(1, gun - 1); Shake = 14; Boom(px, py, fire, 26, 200); theirs.Clear(); if (lives <= 0) Lose(); }
    public override string Status => $"{base.Status}   Жизни: {lives}   Волна: {wave}";
    protected override void Draw(DrawingContext dc)
    {
        foreach (var s in stars) dc.DrawEllipse(star, null, new(s.X, s.Y), s.V / 75, s.V / 75); foreach (var s in mine) dc.DrawRoundedRectangle(beam, null, new(s.X - 1.6, s.Y - 7, 3.2, 14), 1.6, 1.6); foreach (var s in theirs) dc.DrawEllipse(fire, null, new(s.X, s.Y), 4.2, 4.2); foreach (var d in drops) { dc.DrawEllipse(d.Kind == 0 ? gold : Ui.Red, null, new(d.X, d.Y), 10, 10); Say(dc, d.Kind == 0 ? "★" : "♥", 13, Ui.Dark, new(d.X - 10, d.Y - 11, 20, 20)); }
        foreach (var f in foes) { double k = f.Kind == 3 ? 3 : 1; dc.PushTransform(new MatrixTransform(k, 0, 0, k, f.X, f.Y)); dc.DrawEllipse(ink[f.Kind], null, new(0, 1), 13, 8); dc.DrawEllipse(Ui.B("#DDEBFF"), null, new(0, -4), 6.5, 6); foreach (int e in new[] { -8, 0, 8 }) dc.DrawEllipse(gold, null, new(e, 3), 1.6, 1.6); dc.Pop(); if (f.Kind == 3) { dc.DrawRoundedRectangle(Ui.Hover, null, new(60, 10, 280, 6), 3, 3); dc.DrawRoundedRectangle(ink[3], null, new(60, 10, 280 * Math.Max(0, f.Hp / f.Max), 6), 3, 3); } }
        if (Dead || (safe > 0 && (int)(safe * 12) % 2 == 0)) return; dc.PushTransform(new TranslateTransform(px, py)); dc.DrawEllipse(fire, null, new(0, 14), 3.4, 5 + Rnd.NextDouble() * 5); dc.DrawGeometry(Brushes.White, new(Ui.Accent, 2), ship); dc.Pop();
    }
}

class JumpGame : Arcade
{
    public override string Title => "Прыгун"; public override string Help => "Прыгает сам, вы ведёте мышью или стрелками. Голубые платформы ездят, серые ломаются, пружина подбрасывает."; protected override string Key_ => "jump"; Bar goal; double from; protected override double Aim() { if (vy < -400) from = y; if (vy > 0 && goal != null && y > goal.Y) goal = null; if (goal == null || vy < -400) goal = bars.Where(b => b.Kind != 2 && b.Y < from - 5 && b.Y > from - 95).OrderBy(b => Math.Abs(b.X - x) - (from - b.Y)).FirstOrDefault() ?? bars.Where(b => b.Kind != 2 && b.Y > y).OrderBy(b => b.Y + Math.Abs(b.X - x)).FirstOrDefault(); return goal?.X ?? x; }
    class Bar { public double X, Y, V; public int Kind; public bool Spring, Broken; } readonly List<Bar> bars = new(); double x, y, vx, vy, top, cam; int face = 1; static readonly Brush[] ink = new[] { "#5CE07A", "#4DB4FF", "#8A93A8" }.Select(Ui.B).ToArray();
    protected override void Reset() { bars.Clear(); x = W / 2; y = 330; vy = -430; vx = 0; cam = 0; top = 360; bars.Add(new() { X = W / 2, Y = 372 }); Grow(); }
    void Grow() { while (top > cam - 60) { double hard = Math.Min(1, -top / 9000.0); top -= 34 + Rnd.NextDouble() * (26 + 40 * Math.Max(0, hard)); int k = Rnd.NextDouble() < .1 + .3 * Math.Max(0, hard) ? 1 : 0; bars.Add(new() { X = 35 + Rnd.NextDouble() * (W - 70), Y = top, Kind = k, V = k == 1 ? 50 + Rnd.NextDouble() * 70 : 0, Spring = Rnd.Next(14) == 0 }); if (Rnd.Next(7) == 0) bars.Add(new() { X = 35 + Rnd.NextDouble() * (W - 70), Y = top - 17, Kind = 2 }); } bars.RemoveAll(b => b.Y > cam + H + 30); }
    protected override void Step(double dt)
    {
        double want = Mx >= 0 ? Math.Clamp((Mx - x) * 7, -330, 330) : Turn * 290; vx += (want - vx) * Math.Min(1, dt * 11); if (Math.Abs(vx) > 20) face = Math.Sign(vx); x += vx * dt; if (x < -10) x = W + 8; else if (x > W + 10) x = -8; double old = y; vy += 900 * dt; y += vy * dt;
        foreach (var b in bars) { if (b.V != 0) { b.X += b.V * dt; if (b.X < 32 || b.X > W - 32) b.V = -b.V; } if (b.Broken) { b.Y += 320 * dt; continue; } if (vy <= 0 || old + 15 > b.Y + 2 || y + 15 < b.Y || Math.Abs(b.X - x) > 38) continue; if (b.Kind == 2) { b.Broken = true; Boom(b.X, b.Y - cam, ink[2], 6, 60); continue; } y = b.Y - 15; vy = b.Spring ? -830 : -470; if (b.Spring) Boom(b.X, b.Y - cam, Ui.Red, 12); }
        if (y < cam + 165) cam = y - 165; Score = Math.Max(Score, (int)(-cam / 10)); Grow(); if (y > cam + H + 20) Lose();
    }
    public override string Status => $"Высота: {Score} м   Рекорд: {Math.Max(Score, Best(Key_))} м";
    protected override void Draw(DrawingContext dc)
    {
        foreach (var b in bars) { double sy = b.Y - cam; if (sy is < -20 or > H + 10) continue; dc.DrawRoundedRectangle(ink[b.Kind], null, new(b.X - 28, sy, 56, 10), 5, 5); if (b.Kind == 2) dc.DrawLine(new(Ui.Dark, 2), new(b.X - 5, sy), new(b.X + 4, sy + 10)); if (b.Spring) dc.DrawRoundedRectangle(Ui.Red, null, new(b.X - 8, sy - 7, 16, 8), 3, 3); }
        double hy = y - cam; double sq = Math.Clamp(1 - vy / 3500, .85, 1.15); dc.PushTransform(new MatrixTransform(face / sq, 0, 0, sq, x, hy)); var fur = Ui.B("#FFA652"); dc.DrawGeometry(fur, null, Geometry.Parse("M-13,-6 L-11,-18 L-4,-11 L4,-11 L11,-18 L13,-6 Z")); dc.DrawEllipse(fur, null, new(0, 1), 14, 13); dc.DrawEllipse(Brushes.White, null, new(2, 6), 8, 6.5); dc.DrawEllipse(Ui.Dark, null, new(-2, -1), 2, 2.8); dc.DrawEllipse(Ui.Dark, null, new(8, -1), 2, 2.8); dc.DrawEllipse(Ui.Red, null, new(3.5, 3.5), 2, 1.5); foreach (int l in new[] { -7, 7 }) dc.DrawEllipse(fur, null, new(l, 13), 4.5, 3); dc.Pop();
    }
}

/// <summary>Четыре в ряд: 7 столбцов, 6 рядов. Белые больше нуля ходят первыми.</summary>
class FourGame : BoardGame, INetGame
{
    public override string Title => "Четыре в ряд"; public override string Help => "Нажмите на столбец. Побеждает тот, кто первым соберёт четыре фишки в линию."; int[] b = new int[42]; int side = 1, hover = -1; readonly List<int> done = new(); string end; int[] line; const double C = 56, Top = 60, Pad = 4; static readonly Brush one = Ui.B("#FFD23D"), two = Ui.B("#FF5C7A"), hole = Ui.B("#141926"), plate = Ui.B("#3D6BFF");
    public FourGame() => New(); public FourGame(NetMatch m) { Net = m; Me = m.Me; New(); foreach (var s in m.Moves.ToList()) Apply(s); }
    public override void New() { if (Net != null && done.Count > 0) return; Stop(); b = new int[42]; side = 1; done.Clear(); end = null; line = null; Continue(); InvalidateVisual(); } protected override void Restart() => New(); bool Mine => Level == 3 || side == Me; public bool Over => end != null;
    static int Row(int[] b, int c) { for (int r = 5; r >= 0; r--) if (b[r * 7 + c] == 0) return r; return -1; }
    public static int[] Win(int[] b, int c, int r) { int s = b[r * 7 + c]; foreach (var (dx, dy) in new[] { (1, 0), (0, 1), (1, 1), (1, -1) }) { var l = new List<int> { r * 7 + c }; foreach (int k in new[] { 1, -1 }) for (int i = 1; i < 4; i++) { int x = c + dx * i * k, y = r + dy * i * k; if (x is < 0 or > 6 || y is < 0 or > 5 || b[y * 7 + x] != s) break; l.Add(y * 7 + x); } if (l.Count >= 4) return l.ToArray(); } return null; }
    void Play(int c) { int r = Row(b, c); if (r < 0 || end != null) return; b[r * 7 + c] = side; done.Add(c); line = Win(b, c, r); if (line != null) end = Level == 3 ? side > 0 ? "Победили жёлтые" : "Победили красные" : side == Me ? "Вы победили!" : $"Победа: {Rival}"; else if (done.Count == 42) end = "Ничья"; side = -side; InvalidateVisual(); Continue(); }
    public bool Apply(string s) { if (!int.TryParse(s, out int c) || c is < 0 or > 6 || end != null || Row(b, c) < 0) return false; Play(c); return true; }
    protected override void Continue() { if (Net != null || end != null || Mine || Thinking) return; var q = (int[])b.Clone(); int s = side, level = Level; Think(stop => Brain(q, s, level, stop), Play); }
    public static int Brain(int[] b, int me, int level, Func<bool> stop)
    {
        int[] order = [3, 2, 4, 1, 5, 0, 6]; var sw = System.Diagnostics.Stopwatch.StartNew(); bool cut = false; int n = 0, limit = level == 2 ? 2200 : 800; int[][] lines = Lines.Value;
        int Eval(int s) { int v = 0; foreach (var l in lines) { int m = 0, o = 0; foreach (int i in l) if (b[i] == s) m++; else if (b[i] != 0) o++; if (o == 0) v += m * m * m; else if (m == 0) v -= o * o * o; } return v; }
        int Go(int s, int d, int a, int z, int ply) { if ((++n & 1023) == 0 && (sw.ElapsedMilliseconds > limit || stop())) cut = true; if (cut) return 0; if (d == 0) return Eval(s); bool any = false; foreach (int c in order) { int r = Row(b, c); if (r < 0) continue; any = true; b[r * 7 + c] = s; int v = Win(b, c, r) != null ? 100000 - ply : -Go(-s, d - 1, -z, -a, ply + 1); b[r * 7 + c] = 0; if (cut) return 0; if (v > a) a = v; if (a >= z) break; } return any ? a : 0; }
        int best = order.First(c => Row(b, c) >= 0), max = level == 0 ? 2 : level == 1 ? 5 : 30; for (int d = 1; d <= max && !cut; d++) { int a = -999999, top = best; foreach (int c in order.OrderByDescending(c => c == best)) { int r = Row(b, c); if (r < 0) continue; b[r * 7 + c] = me; int v = Win(b, c, r) != null ? 100000 : -Go(-me, d - 1, -999999, level == 0 ? 999999 : -a, 1); b[r * 7 + c] = 0; if (cut) break; if (level == 0) v += Random.Shared.Next(-14, 15); if (v > a) { a = v; top = c; } } if (!cut) best = top; if (Math.Abs(a) > 90000) break; } return best;
    }
    static readonly Lazy<int[][]> Lines = new(() => { var l = new List<int[]>(); for (int r = 0; r < 6; r++) for (int c = 0; c < 7; c++) foreach (var (dx, dy) in new[] { (1, 0), (0, 1), (1, 1), (1, -1) }) if (c + dx * 3 is >= 0 and < 7 && r + dy * 3 is >= 0 and < 6) l.Add(Enumerable.Range(0, 4).Select(i => (r + dy * i) * 7 + c + dx * i).ToArray()); return l.ToArray(); });
    protected override void TakeBack() { if (Net != null) return; Stop(); end = null; line = null; void One() { if (done.Count == 0) return; int c = done[^1]; done.RemoveAt(done.Count - 1); int r = Row(b, c) + 1; b[r * 7 + c] = 0; side = -side; } One(); if (!Mine) One(); Continue(); }
    public override string Status => NetState ?? end ?? (Thinking ? "Островок думает…" : Level == 3 ? side > 0 ? "Ходят жёлтые" : "Ходят красные" : Mine ? "Ваш ход" : $"Ходит {Rival}");
    protected override void Press(Point p) { if (end != null || Thinking || !Mine || !CanPlay) return; int c = Math.Clamp((int)((p.X - Pad) / C), 0, 6); if (Row(b, c) < 0) return; Play(c); Net?.Move(c.ToString()); }
    protected override void OnMouseMove(MouseEventArgs e) { int c = Math.Clamp((int)((e.GetPosition(this).X - Pad) / C), 0, 6); if (c != hover) { hover = c; InvalidateVisual(); } } protected override void OnMouseLeave(MouseEventArgs e) { hover = -1; InvalidateVisual(); }
    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new(0, 0, 400, 400)); if (hover >= 0 && end == null && Mine && !Thinking && CanPlay) dc.DrawEllipse(side > 0 ? one : two, null, new(Pad + hover * C + 28, 28), 23, 23); dc.DrawRoundedRectangle(plate, null, new(0, Top - 2, 400, 340), 14, 14);
        for (int i = 0; i < 42; i++) { var c = new Point(Pad + i % 7 * C + 28, Top + i / 7 * C + 28); bool w = line?.Contains(i) == true; dc.DrawEllipse(b[i] == 0 ? hole : b[i] > 0 ? one : two, w ? new(Brushes.White, 4) : null, c, 23, 23); if (b[i] != 0) dc.DrawEllipse(null, new(Ui.B("#40000000"), 2), c, 15, 15); if (done.Count > 0 && line == null && i == (Row(b, done[^1]) + 1) * 7 + done[^1]) dc.DrawEllipse(Brushes.White, null, c, 4, 4); }
    }
}
