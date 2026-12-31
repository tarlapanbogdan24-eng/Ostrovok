using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Ostrovok;

/// <summary>Мини-игра: сама рисует поле и помнит партию, пока Островок запущен.</summary>
abstract class Game : FrameworkElement
{
    protected static readonly Brush LightSq = Ui.B("#D9DEEA"), DarkSq = Ui.B("#6F86A8"), Mark = Ui.B("#80FFD23D"), Dot = Ui.B("#9038C172"), Panel = Ui.B("#30000000"), Cell = Ui.B("#1CFFFFFF");
    protected Game(double w, double h) { Width = w; Height = h; Focusable = true; FocusVisualStyle = null; ClipToBounds = true; HorizontalAlignment = HorizontalAlignment.Left; VerticalAlignment = VerticalAlignment.Top; }
    public abstract string Title { get; } public abstract string Status { get; } public abstract string Help { get; }
    /// <summary>Идёт игра на скорость: остров не сворачивается, если мышь случайно ушла.</summary>
    public virtual bool Hurry => false;
    public abstract void New(); public virtual FrameworkElement Tools() => null;
    protected static int Best(string k) => Settings.S.GameBest.GetValueOrDefault(k); protected static void Record(string k, int v, bool less = false) { int o = Best(k); if (o != 0 && (less ? v >= o : v <= o)) return; Settings.S.GameBest[k] = v; Settings.Save(); }
    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) => Typist.Playing = true; protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) => Typist.Playing = false;
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { e.Handled = true; Window.GetWindow(this)?.Activate(); Keyboard.Focus(this); Press(e.GetPosition(this)); InvalidateVisual(); }
    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e) { e.Handled = true; Second(e.GetPosition(this)); InvalidateVisual(); }
    protected virtual void Press(Point p) { } protected virtual void Second(Point p) { }
    protected static void Say(DrawingContext dc, string s, double size, Brush b, Rect r, bool bold = true) { var t = Ui.Ft(s, size, b, bold); dc.DrawText(t, new(r.X + (r.Width - t.Width) / 2, r.Y + (r.Height - t.Height) / 2)); }
    protected void Curtain(DrawingContext dc, string big, string small) { dc.DrawRoundedRectangle(Ui.B("#C0101218"), null, new(0, 0, Width, Height), 12, 12); Say(dc, big, 26, Ui.Fg, new(0, Height / 2 - 44, Width, 40)); Say(dc, small, 13.5, Ui.Dim, new(0, Height / 2 + 2, Width, 24), false); }
    /// <summary>Клавиша стрелки или WASD, в любой раскладке. -1 — не она.</summary>
    protected static int Way(Key k) => k switch { Key.Up or Key.W => 0, Key.Right or Key.D => 1, Key.Down or Key.S => 2, Key.Left or Key.A => 3, _ => -1 };
}

/// <summary>Общее для шахмат и шашек: соперник думает в стороне, поэтому остров не подвисает.</summary>
abstract class BoardGame : Game
{
    protected const double Q = 50; protected bool Flip, Thinking; int job; protected NetMatch Net; protected string Rival => Net?.With.Name ?? "Островок"; protected string NetState => Net == null ? null : Net.State switch { "wait" => $"Ждём, когда {Rival} согласится", "no" => $"{Rival} не может сейчас играть", "quit" => Net.IQuit ? "Вы сдались" : $"Победа: {Rival} больше не играет", _ => null }; protected bool CanPlay => Net == null || Net.State == "on"; protected int Level { get => Net != null ? 4 : Settings.S.GameLevel; set => Settings.S.GameLevel = value; } protected int Me = 1;
    protected BoardGame() : base(400, 400) { }
    protected Rect Sq(int s) { int r = s / 8, c = s % 8; if (Flip) { r = 7 - r; c = 7 - c; } return new(c * Q, r * Q, Q, Q); }
    protected int Hit(Point p) { int c = Math.Clamp((int)(p.X / Q), 0, 7), r = Math.Clamp((int)(p.Y / Q), 0, 7); return Flip ? 63 - (r * 8 + c) : r * 8 + c; }
    protected void Board(DrawingContext dc) { dc.PushClip(new RectangleGeometry(new(0, 0, Width, Height), 10, 10)); for (int s = 0; s < 64; s++) dc.DrawRectangle((s / 8 + s % 8) % 2 == 0 ? LightSq : DarkSq, null, Sq(s)); for (int i = 0; i < 8; i++) { int f = Flip ? 7 - i : i; dc.DrawText(Ui.Ft("abcdefgh"[f].ToString(), 9.5, (i + 7) % 2 == 0 ? DarkSq : LightSq), new(i * Q + Q - 8, 400 - 14)); dc.DrawText(Ui.Ft((8 - f).ToString(), 9.5, i % 2 == 0 ? DarkSq : LightSq), new(2.5, i * Q + 1)); } dc.Pop(); }
    protected void Stop() { job++; Thinking = false; }
    protected async void Think<T>(Func<Func<bool>, T> f, Action<T> play)
    {
        int my = ++job; Thinking = true; InvalidateVisual(); var pause = Task.Delay(350); T m; try { m = await Task.Factory.StartNew(() => { Thread.CurrentThread.Priority = ThreadPriority.BelowNormal; return f(() => job != my); }, TaskCreationOptions.LongRunning); } catch (Exception e) { Program.Log("game: " + e); if (job == my) Thinking = false; return; }
        await pause; if (job != my) return; Thinking = false; play(m); InvalidateVisual();
    }
    protected abstract void TakeBack(); protected abstract void Restart();
    public override FrameworkElement Tools() => Net != null ? Ui.V(Ui.Text("Играете с другом", 12, Ui.Dim).At(0, 0, 0, 2), Ui.Text(Rival, 14, null, true).At(0, 0, 0, 10), Ui.TextBtn("Написать", () => Pages.OpenChat(Net.With)), Ui.TextBtn("Сдаться", () => { Friends.Quit(Net); InvalidateVisual(); }), Ui.TextBtn("Новая партия", () => Pages.OpenMatch(Friends.Invite(Net.With, Net.Game)))) : Ui.V(Ui.Text("Соперник", 12, Ui.Dim).At(0, 0, 0, 4), Levels(), Ui.TextBtn("Ход назад", () => { TakeBack(); InvalidateVisual(); }).At(0, 12, 0, 8), Ui.TextBtn("Поменяться цветом", () => { if (Level < 3) Me = -Me; Flip = !Flip; Restart(); InvalidateVisual(); }));
    FrameworkElement Levels()
    {
        var p = new StackPanel(); string[] n = ["Лёгкий", "Средний", "Сложный", "Играем вдвоём"]; void Fill() { p.Children.Clear(); for (int i = 0; i < 4; i++) { int k = i; var b = Ui.Btn(Ui.Text(n[i], 12.5, Level == i ? Ui.Dark : Ui.Fg), () => { Level = k; Settings.Save(); Fill(); Stop(); Continue(); InvalidateVisual(); }, Level == i ? Ui.Accent : Ui.Card, 11, 9); b.Margin = new(0, 0, 0, 4); p.Children.Add(b); } } Fill(); return p;
    }
    protected abstract void Continue();
}

class ChessGame : BoardGame, INetGame
{
    public override string Title => "Шахматы"; public override string Help => "Нажмите на фигуру, потом на клетку с точкой.";
    ChessPos pos = new(); readonly List<(Mv M, ChessPos.Undo U)> done = new(); readonly List<string> keys = new(); int sel = -1; List<Mv> legal = new(), asking; string end; static readonly Dictionary<int, Geometry> art = new();
    public ChessGame() => New(); public ChessGame(NetMatch m) { Net = m; Me = m.Me; New(); foreach (var s in m.Moves.ToList()) Apply(s); } public bool Over => end != null;
    public bool Apply(string s) { var p = s.Split(new[] { (char)44 }); if (p.Length != 3 || end != null) return false; foreach (var m in legal) if (m.From.ToString() == p[0] && m.To.ToString() == p[1] && m.Promo.ToString() == p[2]) { Play(m); InvalidateVisual(); return true; } return false; }
    void Mine_(Mv m) { Play(m); Net?.Move($"{m.From},{m.To},{m.Promo}"); }
    public override void New() { if (Net != null && done.Count > 0) return; Stop(); pos = new(); done.Clear(); keys.Clear(); keys.Add(pos.Key); sel = -1; asking = null; end = null; legal = pos.Legal(); Flip = Me < 0; Continue(); InvalidateVisual(); }
    protected override void Restart() { bool f = Flip; New(); Flip = f; InvalidateVisual(); }
    bool Mine => Level == 3 || pos.Side == Me;
    protected override void Continue()
    {
        if (Net != null || end != null || Mine || Thinking) return; var p = pos.Copy(); int level = Level; var seen = keys.GroupBy(k => k).ToDictionary(g => g.Key, g => g.Count()); Think(stop => new ChessBrain(p, stop).Best(level, k => seen.GetValueOrDefault(k)), Play);
    }
    void Play(Mv m)
    {
        done.Add((m, pos.Make(m))); keys.Add(pos.Key); sel = -1; asking = null; legal = pos.Legal(); string Win() => Level == 3 ? pos.Side > 0 ? "Мат. Победили чёрные" : "Мат. Победили белые" : pos.Side == Me ? $"Мат. Победа: {Rival}" : "Мат. Вы победили!";
        end = legal.Count == 0 ? pos.Check ? Win() : "Пат, ничья" : keys.Count(k => k == pos.Key) >= 3 ? "Ничья: позиция повторилась трижды" : pos.Half >= 100 ? "Ничья: 50 ходов без взятий" : pos.Bare ? "Ничья: фигур для мата не хватает" : null; Continue();
    }
    protected override void TakeBack()
    {
        if (Net != null) return; Stop(); end = null; asking = null; sel = -1; void One() { if (done.Count == 0) return; var (m, u) = done[^1]; done.RemoveAt(done.Count - 1); keys.RemoveAt(keys.Count - 1); pos.Back(m, u); } One(); if (!Mine) One(); legal = pos.Legal(); Continue();
    }
    public override string Status => NetState ?? end ?? (Net != null && !Mine ? $"Ходит {Rival}" : Thinking ? "Островок думает…" : (Level == 3 ? pos.Side > 0 ? "Ход белых" : "Ход чёрных" : "Ваш ход") + (pos.Check ? ". Шах!" : ""));
    protected override void Press(Point p)
    {
        if (end != null || Thinking || !Mine || !CanPlay) return; if (asking != null) { int i = (int)((p.X - 100) / 50); if (p.Y is > 170 and < 230 && i is >= 0 and < 4) Mine_(asking[i]); else { asking = null; sel = -1; } return; }
        int s = Hit(p); var go = legal.Where(m => m.From == sel && m.To == s).ToList(); if (go.Count > 1) asking = go; else if (go.Count == 1) Mine_(go[0]); else sel = pos.B[s] * pos.Side > 0 ? s : -1;
    }
    protected override void OnRender(DrawingContext dc)
    {
        Board(dc); if (done.Count > 0) { dc.DrawRectangle(Mark, null, Sq(done[^1].M.From)); dc.DrawRectangle(Mark, null, Sq(done[^1].M.To)); } if (sel >= 0) dc.DrawRectangle(Ui.B("#9038C172"), null, Sq(sel)); if (pos.Check) dc.DrawRectangle(Ui.B("#A0FF5C5C"), null, Sq(pos.King(pos.Side)));
        for (int s = 0; s < 64; s++) if (pos.B[s] != 0) Piece(dc, pos.B[s], Sq(s)); foreach (var m in legal.Where(m => m.From == sel)) { var r = Sq(m.To); if (pos.B[m.To] != 0) dc.DrawEllipse(null, new(Dot, 4), new(r.X + 25, r.Y + 25), 21, 21); else dc.DrawEllipse(Dot, null, new(r.X + 25, r.Y + 25), 8, 8); }
        if (asking != null) { dc.DrawRoundedRectangle(Ui.B("#F01A1D26"), null, new(92, 162, 216, 76), 12, 12); for (int i = 0; i < 4; i++) { dc.DrawRoundedRectangle(LightSq, null, new(102 + i * 50, 177, 46, 46), 8, 8); Piece(dc, asking[i].Promo * pos.Side, new(100 + i * 50, 175, 50, 50)); } }
    }
    public static void Piece(DrawingContext dc, int p, Rect r)
    {
        int a = Math.Abs(p); if (!art.TryGetValue(a, out var g)) { g = Ui.Ft("♟♞♝♜♛♚"[a - 1].ToString(), 40, Brushes.Black, false, Ui.Sym).BuildGeometry(new(0, 0)); g.Freeze(); art[a] = g; } var b = g.Bounds;
        dc.PushTransform(new TranslateTransform(r.X + (r.Width - b.Width) / 2 - b.X, r.Y + (r.Height - b.Height) / 2 - b.Y)); dc.DrawGeometry(null, new(p > 0 ? Ui.B("#1C1F29") : Ui.B("#E4E8F2"), p > 0 ? 2.4 : 1.8) { LineJoin = PenLineJoin.Round }, g); dc.DrawGeometry(p > 0 ? Brushes.White : Ui.B("#1C1F29"), null, g); dc.Pop();
    }
}

class DraughtGame : BoardGame, INetGame
{
    public override string Title => "Шашки"; public override string Help => "Русские шашки. Бить обязательно, в том числе назад.";
    DraughtPos pos = new(); readonly Stack<(DraughtPos P, DraughtMove M)> done = new(); List<DraughtMove> moves = new(); readonly List<int> path = new(); string end;
    public DraughtGame() => New(); public DraughtGame(NetMatch m) { Net = m; Me = m.Me; New(); foreach (var s in m.Moves.ToList()) Apply(s); } public bool Over => end != null;
    public bool Apply(string s) { if (end != null || moves.FirstOrDefault(m => string.Join("-", m.Path) == s) is not { } m) return false; Play(m); InvalidateVisual(); return true; }
    void Mine_(DraughtMove m) { Play(m); Net?.Move(string.Join("-", m.Path)); }
    public override void New() { if (Net != null && done.Count > 0) return; Stop(); pos = new(); done.Clear(); path.Clear(); end = null; moves = pos.Moves(); Flip = Me < 0; Continue(); InvalidateVisual(); }
    protected override void Restart() { bool f = Flip; New(); Flip = f; InvalidateVisual(); }
    bool Mine => Level == 3 || pos.Side == Me;
    protected override void Continue() { if (Net != null || end != null || Mine || Thinking) return; var p = pos; int level = Level; Think(stop => p.Best(level, stop), Play); }
    void Play(DraughtMove m) { done.Push((pos, m)); pos = pos.After(m); path.Clear(); moves = pos.Moves(); end = moves.Count == 0 ? Level == 3 ? pos.Side > 0 ? "Победили чёрные" : "Победили белые" : pos.Side == Me ? $"Победа: {Rival}" : "Вы победили!" : pos.Quiet >= 30 ? "Ничья: 15 ходов только дамками" : null; Continue(); }
    protected override void TakeBack() { if (Net != null) return; Stop(); end = null; path.Clear(); void One() { if (done.Count > 0) pos = done.Pop().P; } One(); if (!Mine) One(); moves = pos.Moves(); Continue(); }
    public override string Status => NetState ?? end ?? (Net != null && !Mine ? $"Ходит {Rival}" : Thinking ? "Островок думает…" : (Level == 3 ? pos.Side > 0 ? "Ход белых" : "Ход чёрных" : "Ваш ход") + (moves.Count > 0 && moves[0].Caps.Count > 0 ? ". Надо бить" : ""));
    IEnumerable<DraughtMove> Fit => path.Count == 0 ? [] : moves.Where(m => m.Path.Count > path.Count && m.Path.Take(path.Count).SequenceEqual(path));
    protected override void Press(Point p)
    {
        if (end != null || Thinking || !Mine || !CanPlay) return; int s = Hit(p); var fit = Fit.ToList(); var step = fit.Where(m => m.Path[path.Count] == s).ToList();
        if (step.Count > 0) { path.Add(s); var full = step.FirstOrDefault(m => m.Path.Count == path.Count); if (full != null) Mine_(full); return; }
        var last = fit.Where(m => m.Path[^1] == s).ToList(); if (last.Count == 1) { Mine_(last[0]); return; } if (path.Count > 1) return; path.Clear(); if (pos.B[s] * pos.Side > 0 && moves.Any(m => m.Path[0] == s)) path.Add(s);
    }
    protected override void OnRender(DrawingContext dc)
    {
        Board(dc); if (done.Count > 0) foreach (int s in done.Peek().M.Path) dc.DrawRectangle(Mark, null, Sq(s)); bool pick = Mine && !Thinking && end == null; if (pick && moves.Count > 0 && moves[0].Caps.Count > 0 && path.Count == 0) foreach (int s in moves.Select(m => m.Path[0]).Distinct()) dc.DrawRectangle(Ui.B("#5038C172"), null, Sq(s)); if (path.Count > 0) dc.DrawRectangle(Dot, null, Sq(path[^1]));
        for (int s = 0; s < 64; s++) { int at = path.Count > 1 && s == path[0] ? 0 : path.Count > 1 && s == path[^1] ? pos.B[path[0]] : pos.B[s]; if (at != 0) Man(dc, at, Sq(s)); } foreach (int s in Fit.Select(m => m.Path[path.Count]).Distinct()) { var r = Sq(s); dc.DrawEllipse(Dot, null, new(r.X + 25, r.Y + 25), 8, 8); }
    }
    public static void Man(DrawingContext dc, int p, Rect r)
    {
        var c = new Point(r.X + r.Width / 2, r.Y + r.Height / 2); double k = r.Width / 50; Brush a = p > 0 ? Ui.B("#F7F8FC") : Ui.B("#232733"), b = p > 0 ? Ui.B("#AEB7C9") : Ui.B("#4C5468"); dc.DrawEllipse(Ui.B("#40000000"), null, new(c.X, c.Y + 2 * k), 20 * k, 20 * k); dc.DrawEllipse(a, new(b, 2 * k), c, 19 * k, 19 * k); dc.DrawEllipse(null, new(b, 1.5 * k), c, 12.5 * k, 12.5 * k);
        if (Math.Abs(p) == 2) { var t = Ui.Ft("♛", 21 * k, Ui.B("#F0A62B"), false, Ui.Sym); dc.DrawText(t, new(c.X - t.Width / 2, c.Y - t.Height / 2)); }
    }
}

class Merge2048 : Game
{
    public override string Title => "2048"; public override string Help => "Стрелки или WASD двигают плитки. Можно мышью: зажмите и потяните.";
    int[] b = new int[16]; int score; bool over, won; readonly Random rnd = new(); Point start; bool drag; const double S = 100;
    public Merge2048() : base(400, 400) => New();
    public override void New() { b = new int[16]; score = 0; over = won = false; Spawn(); Spawn(); InvalidateVisual(); }
    void Spawn() { var f = Enumerable.Range(0, 16).Where(i => b[i] == 0).ToList(); if (f.Count > 0) b[f[rnd.Next(f.Count)]] = rnd.Next(10) == 0 ? 4 : 2; }
    public override string Status => $"Очки: {score}   Рекорд: {Math.Max(Best("2048"), score)}{(over ? "   Ходов нет" : won ? "   Есть 2048!" : "")}";
    /// <summary>Сдвигает ряды и складывает одинаковые. Возвращает, изменилось ли поле.</summary>
    public static bool Slide(int[] b, int way, ref int score)
    {
        bool any = false; for (int l = 0; l < 4; l++)
        {
            int At(int i) => way switch { 0 => i * 4 + l, 2 => (3 - i) * 4 + l, 3 => l * 4 + i, _ => l * 4 + 3 - i }; var v = Enumerable.Range(0, 4).Select(i => b[At(i)]).Where(x => x != 0).ToList(); for (int i = 0; i + 1 < v.Count; i++) if (v[i] == v[i + 1]) { v[i] *= 2; score += v[i]; v.RemoveAt(i + 1); }
            for (int i = 0; i < 4; i++) { int n = i < v.Count ? v[i] : 0; if (b[At(i)] != n) { b[At(i)] = n; any = true; } }
        }
        return any;
    }
    void Go(int w)
    {
        if (over || w < 0 || !Slide(b, w, ref score)) return; if (b.Max() >= 2048) won = true; Spawn(); int t = 0; over = Enumerable.Range(0, 4).All(k => !Slide((int[])b.Clone(), k, ref t)); Record("2048", score); InvalidateVisual();
    }
    protected override void OnKeyDown(KeyEventArgs e) { int w = Way(e.Key); if (w < 0) return; e.Handled = true; Go(w); }
    protected override void Press(Point p) { start = p; drag = true; CaptureMouse(); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { e.Handled = true; if (!drag) return; drag = false; ReleaseMouseCapture(); var d = e.GetPosition(this) - start; if (d.Length < 25) return; Go(Math.Abs(d.X) > Math.Abs(d.Y) ? d.X > 0 ? 1 : 3 : d.Y > 0 ? 2 : 0); }
    static readonly string[] colors = ["#3A4358", "#48577A", "#5B6FA8", "#6C8CE0", "#7A6CE8", "#A05CE0", "#D65CC0", "#F0608A", "#FF7A5C", "#FFA03D", "#FFC93D"];
    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRoundedRectangle(Panel, null, new(0, 0, 400, 400), 14, 14); for (int i = 0; i < 16; i++) { var r = new Rect(i % 4 * S + 5, i / 4 * S + 5, S - 10, S - 10); int v = b[i]; dc.DrawRoundedRectangle(v == 0 ? Cell : Ui.B(colors[Math.Min(10, (int)Math.Log2(v) - 1)]), null, r, 10, 10); if (v > 0) Say(dc, v.ToString(), v > 999 ? 27 : 33, Brushes.White, r); }
        if (over) Curtain(dc, "Ходов больше нет", "Кнопка «Заново» начнёт новую игру");
    }
}

class MinesGame : Game
{
    public override string Title => "Сапёр"; public override string Help => "Левая кнопка открывает клетку, правая ставит флажок.";
    const int N = 10, M = 14; const double Q = 40; readonly bool[] mine = new bool[N * N], open = new bool[N * N], flag = new bool[N * N]; bool laid, dead, win; DateTime from; int secs;
    public MinesGame() : base(400, 400) => New();
    public override void New() { Array.Clear(mine); Array.Clear(open); Array.Clear(flag); laid = dead = win = false; secs = 0; InvalidateVisual(); }
    static IEnumerable<int> Near(int s) { for (int r = s / N - 1; r <= s / N + 1; r++) for (int c = s % N - 1; c <= s % N + 1; c++) if (r is >= 0 and < N && c is >= 0 and < N && r * N + c != s) yield return r * N + c; }
    int Count(int s) => Near(s).Count(i => mine[i]);
    public override string Status { get { if (laid && !dead && !win) secs = (int)(DateTime.Now - from).TotalSeconds; int b = Best("mines"); return $"Мин: {M - flag.Count(f => f)}   Время: {Ui.Time(secs)}{(b > 0 ? "   Рекорд: " + Ui.Time(b) : "")}"; } }
    static int Hit(Point p) => Math.Clamp((int)(p.Y / Q), 0, N - 1) * N + Math.Clamp((int)(p.X / Q), 0, N - 1);
    protected override void Press(Point p)
    {
        int s = Hit(p); if (dead || win || flag[s]) return; if (!laid) { laid = true; from = DateTime.Now; var safe = Near(s).Append(s).ToHashSet(); foreach (int i in Enumerable.Range(0, N * N).Where(i => !safe.Contains(i)).OrderBy(_ => Random.Shared.Next()).Take(M)) mine[i] = true; }
        // Нажатие на открытую цифру открывает соседей, если все флажки расставлены
        if (open[s]) { if (Count(s) > 0 && Near(s).Count(i => flag[i]) == Count(s)) foreach (int i in Near(s).Where(i => !flag[i])) Open(i); } else Open(s); if (!dead && Enumerable.Range(0, N * N).All(i => open[i] || mine[i])) { win = true; Record("mines", Math.Max(1, secs = (int)(DateTime.Now - from).TotalSeconds), true); }
    }
    void Open(int s) { var q = new Stack<int>([s]); while (q.Count > 0) { int x = q.Pop(); if (open[x] || flag[x]) continue; open[x] = true; if (mine[x]) { dead = true; return; } if (Count(x) == 0) foreach (int i in Near(x)) q.Push(i); } }
    protected override void Second(Point p) { int s = Hit(p); if (!dead && !win && !open[s]) flag[s] = !flag[s]; }
    static readonly string[] ink = ["", "#6CB8FF", "#5CE07A", "#FF7A7A", "#B48CFF", "#FFA03D", "#2EDDC8", "#FFFFFF", "#A3ACBE"];
    protected override void OnRender(DrawingContext dc)
    {
        for (int s = 0; s < N * N; s++)
        {
            var r = new Rect(s % N * Q + 1.5, s / N * Q + 1.5, Q - 3, Q - 3); bool show = open[s] || ((dead || win) && mine[s]); dc.DrawRoundedRectangle(open[s] ? mine[s] ? Ui.Red : Panel : Ui.Hover, null, r, 7, 7); if (show && mine[s]) { var c = new Point(r.X + r.Width / 2, r.Y + r.Height / 2); dc.DrawEllipse(Ui.Dark, null, c, 8, 8); dc.DrawEllipse(Brushes.White, null, new(c.X - 3, c.Y - 3), 2, 2); }
            else if (open[s]) { int n = Count(s); if (n > 0) Say(dc, n.ToString(), 18, Ui.B(ink[n]), r); } else if (flag[s]) { double x = r.X + 15, y = r.Y + 9; dc.DrawLine(new(Ui.Fg, 2), new(x, y), new(x, y + 19)); dc.DrawGeometry(Ui.Red, null, Geometry.Parse(FormattableString.Invariant($"M{x + 1},{y} l11,5 l-11,5 z"))); }
        }
        if (dead) Curtain(dc, "Бум!", "Кнопка «Заново» начнёт новую игру"); else if (win) Curtain(dc, "Поле чистое!", "Время: " + Ui.Time(secs));
    }
}

class SnakeGame : Game
{
    public override string Title => "Змейка"; public override string Help => "Стрелки или WASD поворачивают, пробел ставит паузу.";
    const int W = 20, H = 20; const double Q = 20; readonly List<(int X, int Y)> body = new(); (int X, int Y) food; int way; readonly Queue<int> turns = new(); bool run, dead; readonly DispatcherTimer tm = new(DispatcherPriority.Render);
    public SnakeGame() : base(400, 400) { tm.Tick += (_, _) => Step(); IsVisibleChanged += (_, _) => { if (!IsVisible) Pause(); }; New(); }
    public override bool Hurry => run;
    void Pause() { run = false; tm.Stop(); InvalidateVisual(); }
    public override void New() { Pause(); dead = false; way = 1; turns.Clear(); body.Clear(); body.AddRange([(7, 10), (6, 10), (5, 10)]); Feed(); InvalidateVisual(); }
    void Feed() { do food = (Random.Shared.Next(W), Random.Shared.Next(H)); while (body.Contains(food)); }
    int Score => body.Count - 3; public override string Status => $"Съедено: {Score}   Рекорд: {Math.Max(Score, Best("snake"))}";
    void Go() { if (dead) New(); run = true; tm.Interval = TimeSpan.FromMilliseconds(Math.Max(75, 165 - Score * 3)); tm.Start(); InvalidateVisual(); }
    void Step()
    {
        if (turns.Count > 0) way = turns.Dequeue(); var (x, y) = body[0]; var n = way switch { 0 => (X: x, Y: y - 1), 1 => (X: x + 1, Y: y), 2 => (X: x, Y: y + 1), _ => (X: x - 1, Y: y) }; bool eat = n == food;
        if (n.X < 0 || n.Y < 0 || n.X >= W || n.Y >= H || body.Take(body.Count - (eat ? 0 : 1)).Contains(n)) { dead = true; if (Score > 0) Record("snake", Score); Pause(); return; }
        body.Insert(0, n); if (eat) { Feed(); tm.Interval = TimeSpan.FromMilliseconds(Math.Max(75, 165 - Score * 3)); } else body.RemoveAt(body.Count - 1); InvalidateVisual();
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Space) { e.Handled = true; if (run) Pause(); else Go(); return; } int w = Way(e.Key); if (w < 0) return; e.Handled = true; if (!run) { Go(); if (Score > 0 || w == 3) return; } int from = turns.Count > 0 ? turns.Last() : way; if (w != from && (w + 2) % 4 != from && turns.Count < 3) turns.Enqueue(w);
    }
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnLostKeyboardFocus(e); Pause(); }
    protected override void Press(Point p) { if (run) Pause(); else Go(); }
    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRoundedRectangle(Panel, new(Ui.Hover, 1), new(.5, .5, 399, 399), 12, 12); dc.DrawEllipse(Ui.Red, null, new(food.X * Q + 10, food.Y * Q + 10), 7.5, 7.5); Brush g = Ui.B("#5CE07A"), g2 = Ui.B("#3FBF62"); for (int i = body.Count - 1; i >= 0; i--) dc.DrawRoundedRectangle(i % 2 == 0 ? g : g2, null, new(body[i].X * Q + 1, body[i].Y * Q + 1, Q - 2, Q - 2), 6, 6);
        var h = body[0]; double cx = h.X * Q + 10, cy = h.Y * Q + 10; foreach (int k in new[] { -1, 1 }) dc.DrawEllipse(Ui.Dark, null, way % 2 == 0 ? new(cx + 4 * k, cy + (way == 0 ? -3 : 3)) : new(cx + (way == 1 ? 3 : -3), cy + 4 * k), 2, 2);
        if (!run) Curtain(dc, dead ? "Врезались!" : Score > 0 || way != 1 ? "Пауза" : "Змейка", "Нажмите на поле или пробел");
    }
}

static partial class Pages
{
    public const int Play = 12; static readonly Game[] games = new Game[10]; static int gameOpen = -1;
    static readonly string[] gameNames = ["Шахматы", "Шашки", "2048", "Сапёр", "Змейка", "Блоки", "Арканоид", "Космос", "Прыгун", "Четыре в ряд"], gameAbout = ["Против Островка или вдвоём", "Русские, с дамками", "Складывайте одинаковые", "Найдите все мины", "Ешьте и растите", "Собирайте ряды", "Кирпичи и подарки", "Волны врагов и боссы", "Всё выше и выше", "Против Островка"];
    /// <summary>Пока змейка ползёт, остров не сворачивается.</summary>
    public static bool GameHurry => Program.Island?.Page == Play && match == null && gameOpen >= 0 && games[gameOpen]?.Hurry == true;
    public static Game GameForTest(int i) => Load(i);
    public static void OpenChat(Friend f) { chat = f; Program.Island.Refresh(People); Program.Island.Expand(People); }
    static readonly int[] gameOrder = [7, 5, 6, 8, 4, 0, 1, 9, 2, 3];
    public static void OpenGame(int n) { match = null; gameOpen = n; Program.Island.Refresh(Play); Program.Island.Expand(Play); }
    static Game Load(int i) => games[i] ??= i switch { 0 => new ChessGame(), 1 => new DraughtGame(), 2 => new Merge2048(), 3 => new MinesGame(), 4 => new SnakeGame(), 5 => new BlocksGame(), 6 => new BricksGame(), 7 => new SpaceGame(), 8 => new JumpGame(), _ => new FourGame() };

    static (FrameworkElement, Action) GamePage()
    {
        if (match != null && !match.With.Games.Contains(match)) match = null; if (gameOpen < 0 && match == null)
        {
            var wrap = new WrapPanel(); foreach (int i in gameOrder) { int n = i; var b = new Border { Width = 189, Height = 146, CornerRadius = new(16), Background = Ui.Card, Margin = new(0, 0, 10, 10), Cursor = Cursors.Hand, Padding = new(14), Child = Ui.V(new GameArt(i), Ui.Text(gameNames[i], 14.5, null, true).At(0, 8), Ui.Text(gameAbout[i], 11.5, Ui.Dim)) }; b.MouseEnter += (_, _) => b.Background = Ui.Hover; b.MouseLeave += (_, _) => b.Background = Ui.Card; b.MouseLeftButtonUp += (_, e) => { e.Handled = true; Program.Island.Activate(); OpenGame(n); }; wrap.Children.Add(b); }
            var any = new Border { Width = 189, Height = 146, CornerRadius = new(16), Background = Ui.Card, Margin = new(0, 0, 10, 10), Cursor = Cursors.Hand, Padding = new(14), Child = Ui.V(new GameArt(-1), Ui.Text("Выбери за меня", 14.5, null, true).At(0, 8), Ui.Text("Любая из этих игр", 11.5, Ui.Dim)) }; any.MouseEnter += (_, _) => any.Background = Ui.Hover; any.MouseLeave += (_, _) => any.Background = Ui.Card; any.MouseLeftButtonUp += (_, e) => { e.Handled = true; Program.Island.Activate(); OpenGame(Random.Shared.Next(games.Length)); }; wrap.Children.Add(any);
            return (Scroll(Ui.V(Ui.Text("Нечем заняться?", 17, null, true).At(0, 4, 0, 4), Ui.Text("В шахматы, шашки и четыре в ряд можно играть с другом: откройте раздел «Друзья».", 12, Ui.Dim, false, true).At(0, 0, 0, 12), wrap)), null);
        }
        var g = match != null ? (Game)BoardOf(match) : Load(gameOpen); if (g is Arcade or SnakeGame) g.Dispatcher.BeginInvoke(() => Program.Island.Activate()); if (g.Parent is Grid old) old.Children.Remove(g); var stat = Ui.Text("", 13, Ui.Accent, true); stat.HorizontalAlignment = HorizontalAlignment.Left; var help = Ui.Text(g.Help, 12, Ui.Dim, false, true); var side = Ui.V(Ui.TextBtn("Все игры", () => { gameOpen = -1; match = null; Program.Island.Refresh(Play); }, false, "\uE72B"), Ui.Text(g.Title, 17, null, true).At(0, 4, 0, 4), help.At(0, 0, 0, 12)); if (match == null) side.Children.Add(Ui.TextBtn("Заново", () => { g.New(); Keyboard.Focus(g); }, true)); if (g.Tools() is { } t) side.Children.Add(t.At(0, 6));
        g.Dispatcher.BeginInvoke(() => Keyboard.Focus(g), DispatcherPriority.Input); return (Ui.V(stat.At(2, 2, 0, 9), Ui.Cols("400 *", g, side.At(16))), () => { if (stat.Text != g.Status) stat.Text = g.Status; });
    }
}

/// <summary>Картинка игры в списке.</summary>
class GameArt : FrameworkElement
{
    readonly int n; public GameArt(int n) { this.n = n; Width = Height = 62; HorizontalAlignment = HorizontalAlignment.Left; }
    protected override void OnRender(DrawingContext dc)
    {
        void Tile(string c, Rect r, string s = null) { dc.DrawRoundedRectangle(Ui.B(c), null, r, 7, 7); if (s != null) { var t = Ui.Ft(s, 17, Brushes.White, true); dc.DrawText(t, new(r.X + (r.Width - t.Width) / 2, r.Y + (r.Height - t.Height) / 2)); } }
        switch (n)
        {
            case 0: Tile("#6F86A8", new(0, 0, 62, 62)); ChessGame.Piece(dc, 2, new(0, 0, 62, 62)); break;
            case 1: Tile("#6F86A8", new(0, 0, 62, 62)); DraughtGame.Man(dc, -1, new(20, 18, 40, 40)); DraughtGame.Man(dc, 2, new(2, 3, 42, 42)); break;
            case 2: Tile("#5B6FA8", new(0, 0, 29, 29), "2"); Tile("#A05CE0", new(33, 0, 29, 29), "0"); Tile("#F0608A", new(0, 33, 29, 29), "4"); Tile("#FFA03D", new(33, 33, 29, 29), "8"); break;
            case 3: Tile("#3A4358", new(0, 0, 62, 62)); for (int i = 0; i < 4; i++) { double a = i * Math.PI / 4; dc.DrawLine(new(Ui.Fg, 4), new(31 - 22 * Math.Cos(a), 31 - 22 * Math.Sin(a)), new(31 + 22 * Math.Cos(a), 31 + 22 * Math.Sin(a))); } dc.DrawEllipse(Ui.Dark, new(Ui.Fg, 2), new(31, 31), 15, 15); dc.DrawEllipse(Ui.Red, null, new(26, 26), 4, 4); break;
            case 4: Tile("#2C3547", new(0, 0, 62, 62)); dc.DrawGeometry(null, new(Ui.B("#5CE07A"), 9) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, Geometry.Parse("M12,48 L12,34 L32,34 L32,16 L42,16")); dc.DrawEllipse(Ui.Red, null, new(51, 44), 5, 5); dc.DrawEllipse(Ui.Dark, null, new(42, 14), 1.8, 1.8); break;
            case 5: Tile("#2A3150", new(0, 0, 62, 62)); foreach (var (x, y, c) in new[] { (0, 2, "#C77DFF"), (1, 2, "#C77DFF"), (2, 2, "#C77DFF"), (1, 1, "#C77DFF"), (3, 2, "#FFA03D"), (3, 1, "#FFA03D"), (3, 0, "#FFA03D"), (2, 0, "#FFA03D") }) dc.DrawRoundedRectangle(Ui.B(c), null, new(7 + x * 12, 14 + y * 12, 11, 11), 2.5, 2.5); break;
            case 6: Tile("#26304A", new(0, 0, 62, 62)); foreach (var (x, y, c) in new[] { (0, 0, "#FF5C7A"), (1, 0, "#FF5C7A"), (2, 0, "#FF5C7A"), (0, 1, "#FFD23D"), (2, 1, "#FFD23D") }) dc.DrawRoundedRectangle(Ui.B(c), null, new(7 + x * 16.5, 10 + y * 9, 15, 7.5), 2, 2); dc.DrawEllipse(Brushes.White, null, new(35, 36), 4, 4); dc.DrawRoundedRectangle(Ui.B("#4DB4FF"), null, new(17, 48, 28, 6), 3, 3); break;
            case 7: Tile("#171C33", new(0, 0, 62, 62)); foreach (var (x, y) in new[] { (12, 14), (50, 22), (44, 50), (10, 40) }) dc.DrawEllipse(Brushes.White, null, new(x, y), 1.2, 1.2); dc.PushTransform(new MatrixTransform(1.35, 0, 0, 1.35, 31, 32)); dc.DrawEllipse(Ui.B("#FF8A5C"), null, new(0, 14), 3, 6); dc.DrawGeometry(Brushes.White, new(Ui.B("#4DB4FF"), 2), Geometry.Parse("M0,-15 L5,-3 L15,8 L5,7 L3,12 L-3,12 L-5,7 L-15,8 L-5,-3 Z")); dc.Pop(); break;
            case 8: Tile("#2B4560", new(0, 0, 62, 62)); dc.DrawRoundedRectangle(Ui.B("#5CE07A"), null, new(8, 48, 30, 6), 3, 3); dc.DrawRoundedRectangle(Ui.B("#4DB4FF"), null, new(34, 28, 22, 6), 3, 3); dc.DrawEllipse(Ui.B("#FFA652"), null, new(24, 28), 10, 9); dc.DrawGeometry(Ui.B("#FFA652"), null, Geometry.Parse("M15,24 L16,13 L22,19 L26,19 L32,13 L33,24 Z")); dc.DrawEllipse(Ui.Dark, null, new(21, 26), 1.6, 2.2); dc.DrawEllipse(Ui.Dark, null, new(28, 26), 1.6, 2.2); break;
            case 9: Tile("#3D6BFF", new(0, 0, 62, 62)); for (int i = 0; i < 9; i++) dc.DrawEllipse(i is 6 or 4 or 2 ? Ui.B("#FFD23D") : i is 7 or 8 ? Ui.B("#FF5C7A") : Ui.B("#141926"), null, new(13 + i % 3 * 18, 13 + i / 3 * 18), 7, 7); break;
            default: Tile("#8E6CFF", new(0, 0, 62, 62)); foreach (var (x, y) in new[] { (17, 17), (45, 17), (31, 31), (17, 45), (45, 45) }) dc.DrawEllipse(Brushes.White, null, new(x, y), 5.5, 5.5); break;
        }
    }
}
