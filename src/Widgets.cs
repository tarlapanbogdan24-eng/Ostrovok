using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Ostrovok;

/// <summary>Окно виджета на рабочем столе. Лежит под обычными окнами и не пропадает по Win+D.</summary>
class WidgetWindow : Window
{
    public readonly WidgetState St; readonly Action update; readonly ScaleTransform scale; readonly bool typing; bool ready; public readonly Border Box;
    public WidgetWindow(WidgetState st, FrameworkElement view, Action update, bool bare, bool typing)
    {
        St = st; this.update = update; this.typing = typing; Title = "Островок: виджет"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight; UseLayoutRounding = true;
        scale = new(st.Scale, st.Scale); Box = new Border { Child = view, CornerRadius = new(20), Padding = new(bare ? 4 : 16), Background = bare ? Brushes.Transparent : Ui.WidgetBg, LayoutTransform = scale }; Content = Box; Left = st.X; Top = st.Y;
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle; Native.AddEx(h, Native.EX_TOOL | (typing ? 0 : Native.EX_NOACTIVATE));
            hwnd = h; HwndSource.FromHwnd(h).AddHook(Hook); ready = true; Anchor(Native.DesktopHost());
        };
        MouseLeftButtonDown += (_, e) => { if (St.Locked || e.ButtonState != MouseButtonState.Pressed) return; try { DragMove(); } catch { } St.X = Left; St.Y = Top; KeepVisible(); St.X = Left; St.Y = Top; Settings.Save(); };
        PreviewMouseWheel += (_, e) => { if (Keyboard.Modifiers == ModifierKeys.Control) { Resize(e.Delta > 0 ? 1.08 : 1 / 1.08); e.Handled = true; } };
        ContextMenu = new ContextMenu(); ContextMenuOpening += (_, _) => FillMenu(); FillMenu(); Loaded += (_, _) => { KeepVisible(); Dress(); }; this.bare = bare; Glass.Changed += Dress; Closed += (_, _) => Glass.Changed -= Dress; SizeChanged += (_, _) => Dress(); LocationChanged += (_, _) => { if (Settings.S.GlassWidgets && (DateTime.Now - dressed).TotalMilliseconds > 35) Dress(); };
    }
    bool bare; DateTime dressed;
    /// <summary>Стекло: под виджетом рисуется размытый кусок обоев.</summary>
    void Dress()
    {
        if (bare || !IsLoaded) return; dressed = DateTime.Now; if (!Settings.S.GlassWidgets) { Box.Background = Ui.WidgetBg; Box.BorderThickness = new(0); return; }
        double k = Scr.Scale, sc = St.Scale; var tint = Glass.Tint(Settings.S.WidgetColor); var img = Glass.Render(Left * k - Scr.Bounds.X, Top * k - Scr.Bounds.Y, (int)(ActualWidth * k), (int)(ActualHeight * k), 20 * sc * k, tint); Box.Background = img != null ? new ImageBrush(img) { Stretch = Stretch.Fill } : Glass.Plain(tint, .72); Box.BorderBrush = Glass.Rim; Box.BorderThickness = new(img != null ? 0 : 1);
    }
    IntPtr hwnd, desk;
    /// <summary>Держит виджет сразу над рабочим столом: выше значков, ниже всех окон.</summary>
    public void Anchor(IntPtr host)
    {
        if (host == IntPtr.Zero || hwnd == IntPtr.Zero) return; bool changed = host != desk; if (changed) { desk = host; Native.SetWindowLong(hwnd, Native.GWL_OWNER, host); }
        bool under = false; int n = 0; for (var h = Native.GetWindow(host, 2); h != IntPtr.Zero && n++ < 5000; h = Native.GetWindow(h, 2)) if (h == hwnd) { under = true; break; }
        if (changed || under) Native.SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, 0x213);
    }
    unsafe IntPtr Hook(IntPtr h, int m, IntPtr w, IntPtr l, ref bool done)
    {
        // Щелчок по виджету не должен поднимать его над окнами
        if (m == 0x46 && ready) { var p = (Native.WINDOWPOS*)l; if ((p->Flags & 4) == 0 && desk != IntPtr.Zero) { var prev = Native.GetWindow(desk, 3); p->Flags |= 0x200; if (prev == hwnd) p->Flags |= 4; else p->After = prev; } }
        if (m == 0x21 && !typing) { done = true; return (IntPtr)3; } // щелчок не отбирает фокус у текущей программы
        return IntPtr.Zero;
    }
    /// <summary>Не даёт виджету остаться за краем, когда экран стал меньше. Сохранённое место не меняется, поэтому на большом экране он вернётся.</summary>
    public void KeepVisible()
    {
        double w = Math.Max(60, ActualWidth), h = Math.Max(60, ActualHeight), vl = SystemParameters.VirtualScreenLeft, vt = SystemParameters.VirtualScreenTop, vr = Math.Max(Scr.W, vl + SystemParameters.VirtualScreenWidth), vb = Math.Max(Scr.H, vt + SystemParameters.VirtualScreenHeight); bool onPrimary = St.X >= 0 && St.X < Scr.W;
        bool fits = onPrimary ? St.X + w <= Scr.W + 20 && St.Y >= 0 && St.Y + h <= Scr.H + 20 : St.X >= vl && St.X + w <= vr && St.Y >= vt && St.Y + h <= vb;
        double x = fits ? St.X : Math.Clamp(St.X, 0, Math.Max(0, Scr.W - w)), y = fits ? St.Y : Math.Clamp(St.Y, 0, Math.Max(0, Scr.WorkBottom - h)); if (Math.Abs(Left - x) > .5) Left = x; if (Math.Abs(Top - y) > .5) Top = y;
    }
    void Resize(double k) { St.Scale = Math.Clamp(St.Scale * k, .5, 2.6); scale.ScaleX = scale.ScaleY = St.Scale; Settings.Save(); }
    void FillMenu()
    {
        ContextMenu.Items.Clear(); void Add(string s, Action a, bool check = false) { var i = new MenuItem { Header = s, IsChecked = check }; i.Click += (_, _) => a(); ContextMenu.Items.Add(i); }
        Add("Увеличить", () => Resize(1.15)); Add("Уменьшить", () => Resize(1 / 1.15)); Add("Закрепить на месте", () => { St.Locked = !St.Locked; Settings.Save(); }, St.Locked); ContextMenu.Items.Add(new Separator()); Add("Убрать виджет", () => { Widgets.Close(St.Id); Program.Island.Refresh(3); });
    }
    public void Tick() { try { update?.Invoke(); } catch (Exception e) { Program.Log("widget " + St.Id + ": " + e.Message); } }
}

static class Widgets
{
    public record Info(string Id, string Name, string Icon, Func<(FrameworkElement View, Action Update)> Make, bool Bare = false, bool Typing = false);
    public static readonly Info[] Catalog =
    [
        new("analog", "Круглые часы", "\uE823", Analog, true), new("digital", "Часы 14:02", "\uE121", Digital, true), new("newyear", "До Нового года", "\uE787", NewYearW), new("music", "Песня", "\uE8D6", MusicW), new("lyrics", "Слова песни", "\uE8BD", LyricsW),
        new("weather", "Погода", "\uE706", WeatherW), new("pc", "Нагрузка ПК", "\uE7F4", PcW), new("calendar", "Календарь", "\uE787", CalendarW), new("notes", "Заметка", "\uE70B", NotesW, false, true), new("focus", "Таймер", "\uE916", FocusW),
        new("coin", "Монетка", "\u25C9", CoinW), new("dice", "Кубики", "\uF158", DiceW), new("ttt", "Крестики-нолики", "\uE80A", TttW), new("rps", "Камень, ножницы, бумага", "\u270C", RpsW), new("ball", "Шар предсказаний", "\uE734", BallW), new("flake", "Поймай снежинку", "\u2744", FlakeW)
    ];
    static readonly Dictionary<string, WidgetWindow> open = new(); static readonly Random rnd = new();
    public static bool IsOpen(string id) => open.ContainsKey(id);
    public static IEnumerable<WidgetWindow> All => open.Values;

    public static void OpenSaved() { foreach (var s in Settings.S.Widgets.ToList()) Show(s); }
    public static void Open(string id)
    {
        if (open.ContainsKey(id)) return; var s = new WidgetState { Id = id }; (s.X, s.Y) = FreeSpot(); Settings.S.Widgets.Add(s); Settings.Save(); Show(s);
    }
    static void Show(WidgetState s)
    {
        var i = Catalog.FirstOrDefault(c => c.Id == s.Id); if (i == null || open.ContainsKey(s.Id)) return;
        try { var (v, u) = i.Make(); var w = new WidgetWindow(s, v, u, i.Bare, i.Typing); open[s.Id] = w; w.Tick(); w.Show(); } catch (Exception e) { Program.Log("widget: " + e); open.Remove(s.Id); }
    }
    public static void Close(string id) { if (open.Remove(id, out var w)) w.Close(); Settings.S.Widgets.RemoveAll(s => s.Id == id); Settings.Save(); }
    public static void ScreenChanged() { foreach (var w in open.Values) w.KeepVisible(); }
    public static void Reopen() { foreach (var w in open.Values.ToList()) try { w.Close(); } catch { } open.Clear(); OpenSaved(); }
    public static void Tick() { if (open.Count > 0) { var host = Native.DesktopHost(); foreach (var w in open.Values) w.Anchor(host); } foreach (var w in open.Values.ToList()) w.Tick(); }
    /// <summary>Свободное место: справа налево, сверху вниз, чтобы не закрывать значки слева.</summary>
    static (double, double) FreeSpot()
    {
        double W = Scr.W, H = Scr.WorkBottom; const double w = 285, h = 215; var used = open.Values.Select(o => new Rect(o.Left, o.Top, Math.Max(60, o.ActualWidth), Math.Max(60, o.ActualHeight))).ToList();
        for (double x = W - w; x >= 0; x -= w) for (double y = 60; y + h <= H; y += h) if (!used.Any(r => r.IntersectsWith(new(x, y, w - 20, h - 20)))) return (x, y);
        return (W / 2 - 100 + rnd.Next(-150, 150), H / 2 - 100 + rnd.Next(-80, 80));
    }
    public static void ResetPositions() { foreach (var w in open.Values) { w.Left = -9999; w.Top = -9999; } foreach (var w in open.Values) { (w.Left, w.Top) = FreeSpot(); w.St.X = w.Left; w.St.Y = w.Top; } Settings.Save(); }

    // ---------- время ----------
    static (FrameworkElement, Action) Analog() { var c = new ClockFace { Width = 190, Height = 190 }; return (c, c.InvalidateVisual); }
    static (FrameworkElement, Action) Digital()
    {
        var t = Ui.Text("", 76, null, true); var d = Ui.Text("", 17); d.HorizontalAlignment = t.HorizontalAlignment = HorizontalAlignment.Center; t.LineHeight = 80; t.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        var v = Ui.V(t, d); v.Background = Ui.B("#01000000"); foreach (var x in new[] { t, d }) x.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 10, ShadowDepth = 1, Opacity = .65 };
        return (v, () => { var n = DateTime.Now; var s = n.ToString("HH:mm"); if (t.Text == s) return; t.Text = s; d.Text = n.ToString("dddd, d MMMM", Ui.Ru); });
    }
    static string Plural(int n, string a, string b, string c) => n % 100 is >= 11 and <= 14 ? c : (n % 10) switch { 1 => a, 2 or 3 or 4 => b, _ => c };
    static (FrameworkElement, Action) NewYearW()
    {
        var cells = Enumerable.Range(0, 4).Select(_ => (N: Ui.Text("", 30, null, true), L: Ui.Text("", 11, Ui.Dim))).ToArray(); var row = new UniformGridRow { Width = 250 };
        row.Set(cells.Select(c => { c.N.HorizontalAlignment = c.L.HorizontalAlignment = HorizontalAlignment.Center; return (UIElement)Ui.V(c.N, c.L); })); var h = Ui.Text("", 14, Ui.Accent, true);
        return (Ui.V(h.At(4, 0, 0, 8), row), () =>
        {
            var n = DateTime.Now; if (n is { Month: 1, Day: 1 }) { h.Text = $"С Новым {n.Year} годом!"; } else h.Text = $"До {n.Year + 1} года осталось";
            var l = NewYear.Next - n; int[] v = [l.Days, l.Hours, l.Minutes, l.Seconds]; string[] nm = [Plural(v[0], "день", "дня", "дней"), Plural(v[1], "час", "часа", "часов"), "мин", "сек"]; for (int i = 0; i < 4; i++) { cells[i].N.Text = i == 0 ? v[0].ToString() : v[i].ToString("00"); cells[i].L.Text = nm[i]; }
        });
    }
    static (FrameworkElement, Action) CalendarW()
    {
        var head = Ui.Text("", 15, null, true); var g = new System.Windows.Controls.Primitives.UniformGrid { Columns = 7, Width = 224 }; int shift = 0; DateTime shown = default;
        void Draw()
        {
            var today = DateTime.Today; shown = today; var m = new DateTime(today.Year, today.Month, 1).AddMonths(shift); var s = m.ToString("LLLL yyyy".Replace("LLLL", "MMMM"), Ui.Ru); head.Text = char.ToUpper(s[0]) + s[1..]; g.Children.Clear();
            foreach (var d in new[] { "Пн", "Вт", "Ср", "Чт", "Пт", "Сб", "Вс" }) { var t = Ui.Text(d, 11, Ui.Dim); t.HorizontalAlignment = HorizontalAlignment.Center; g.Children.Add(t); }
            for (int i = 0; i < ((int)m.DayOfWeek + 6) % 7; i++) g.Children.Add(new Border());
            for (int d = 1; d <= DateTime.DaysInMonth(m.Year, m.Month); d++) { var day = m.AddDays(d - 1); bool now = day == today, we = day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday; var t = Ui.Text(d.ToString(), 13, now ? Ui.Dark : we ? Ui.B("#FF9AA5") : Ui.Fg, now); t.HorizontalAlignment = HorizontalAlignment.Center; g.Children.Add(new Border { Width = 28, Height = 28, CornerRadius = new(14), Background = now ? Ui.Accent : null, Child = t }); }
        }
        Draw(); return (Ui.V(Ui.Cols("* auto auto", head, Ui.IconBtn("\uE76B", 11, () => { shift--; Draw(); }), Ui.IconBtn("\uE76C", 11, () => { shift++; Draw(); })).At(4, 0, 0, 8), g), () => { if (shown != DateTime.Today) { shift = 0; Draw(); } });
    }
    static (FrameworkElement, Action) FocusW()
    {
        var t = Ui.Text("", 44, null, true); t.HorizontalAlignment = HorizontalAlignment.Center; var btn = Ui.IconBtn("\uE768", 17, FocusTimer.Toggle, Ui.Accent, Ui.Dark); var ic = (TextBlock)btn.Child; var ctl = Ui.H(btn, Ui.IconBtn("\uE72C", 14, () => FocusTimer.Reset()).At(8)); ctl.HorizontalAlignment = HorizontalAlignment.Center; int[] m = [5, 15, 25, 45];
        var seg = Ui.Seg(["5", "15", "25", "45"], Array.IndexOf(m, Settings.S.FocusMinutes), i => FocusTimer.Reset(m[i])); seg.HorizontalAlignment = HorizontalAlignment.Center;
        return (Ui.V(Ui.Text("Таймер, минут", 13, Ui.Dim), seg.At(0, 6), t, ctl), () => { t.Text = FocusTimer.Text; ic.Text = FocusTimer.Running ? "\uE769" : "\uE768"; });
    }

    // ---------- музыка ----------
    static (FrameworkElement, Action) MusicW()
    {
        var c = new CoverBox(84, 12); var t = Ui.Text("", 15, null, true); var a = Ui.Text("", 12.5, Ui.Dim); var l = Ui.Text("", 11, Ui.Dim); var r = Ui.Text("", 11, Ui.Dim); r.HorizontalAlignment = HorizontalAlignment.Right; var bar = new Bar(v => Media.Seek(v * Media.Duration)); var play = Ui.IconBtn("\uE768", 15, Media.Toggle, Ui.Accent, Ui.Dark); var ic = (TextBlock)play.Child;
        var ctl = Ui.H(Ui.IconBtn("\uE892", 14, Media.Prev), play.At(6, 0, 6), Ui.IconBtn("\uE893", 14, Media.Next)); var g = Ui.V(Ui.Cols("84 14 *", c, null, Ui.V(t, a, ctl.At(-6, 5))), bar.At(0, 8), Ui.Cols("* *", l, r)); g.Width = 290;
        return (g, () => { c.Update(); t.Text = Media.Has ? Media.Title : "Ничего не играет"; a.Text = Media.Has ? Media.Artist : "Включите песню"; bar.Value = Media.Duration > 0 ? Media.Position / Media.Duration : 0; l.Text = Ui.Time(Media.Position); r.Text = Ui.Time(Media.Duration); ic.Text = Media.Playing ? "\uE769" : "\uE768"; });
    }
    static (FrameworkElement, Action) LyricsW() { var v = new LyricsView(17) { Width = 320, Height = 190, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden }; return (v, v.Update); }

    // ---------- погода и ПК ----------
    static (FrameworkElement, Action) WeatherW()
    {
        var i = new WeatherIcon(62); var t = Ui.Text("", 38, null, true); var n = Ui.Text("", 13); var c = Ui.Text("", 12, Ui.Dim); var d = new UniformGridRow { Width = 232 }; int ver = -1;
        return (Ui.V(Ui.H(i, t.At(10), Ui.V(c, n).At(14, 10)), d.At(0, 10)), () =>
        {
            if (ver == Weather.Version) return; ver = Weather.Version; c.Text = Settings.S.City ?? ""; if (!Weather.Ok) { n.Text = Weather.Status; return; } i.Set(Weather.Code, Weather.IsDay); t.Text = Weather.T(Weather.Temp); n.Text = Weather.Name(Weather.Code); n.MaxWidth = 130; n.TextWrapping = TextWrapping.Wrap;
            d.Set(Weather.Days.Skip(1).Take(4).Select(x => { var a = Ui.Text(x.Date.ToString("ddd", Ui.Ru), 11.5, Ui.Dim); var w = new WeatherIcon(24, x.Code) { HorizontalAlignment = HorizontalAlignment.Center }; var b = Ui.Text(Weather.T(x.Max), 13, null, true); var e = Ui.Text(Weather.T(x.Min), 11.5, Ui.Dim); a.HorizontalAlignment = b.HorizontalAlignment = e.HorizontalAlignment = HorizontalAlignment.Center; return (UIElement)Ui.V(a, w.At(0, 3, 0, 3), b, e); }));
        });
    }
    static (FrameworkElement, Action) PcW()
    {
        var p = new StackPanel { Width = 210 }; Action<double, string> Row(string s) { var v = Ui.Text("", 12.5, null, true); var b = new Bar { Thick = 6 }; p.Children.Add(Ui.Cols("* auto", Ui.Text(s, 12.5, Ui.Dim), v)); p.Children.Add(b.At(0, 0, 0, 5)); return (x, y) => { b.Value = x; v.Text = y; }; }
        var c = Row("Процессор"); var r = Row("Память"); var d = Row("Диск"); var n = Ui.Text("", 12, Ui.Dim); p.Children.Add(n);
        return (p, () => { c(Pc.Cpu, $"{Pc.Cpu * 100:0}%"); r(Pc.RamUsed / Math.Max(1, Pc.RamTotal), $"{Pc.RamUsed:0.0} / {Pc.RamTotal:0.0} ГБ"); d(1 - Pc.DiskFree / Math.Max(1, Pc.DiskTotal), $"{Pc.DiskFree:0.0} ГБ свободно"); n.Text = $"↓ {Pc.Speed(Pc.Down)}   ↑ {Pc.Speed(Pc.Up)}"; });
    }
    static (FrameworkElement, Action) NotesW()
    {
        var b = new TextBox { Text = Settings.S.Notes, Width = 230, Height = 150, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Background = Brushes.Transparent, BorderThickness = new(0), Foreground = Ui.Fg, CaretBrush = Ui.Fg, FontSize = 14, FontFamily = Ui.Font, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; b.TextChanged += (_, _) => { Settings.S.Notes = b.Text; Settings.Save(); };
        return (Ui.V(Ui.Text("Заметка", 13, Ui.Dim).At(2, 0, 0, 6), b), null);
    }

    // ---------- мини-игры ----------
    static void Spin(int steps, int ms, Action<int> step, Action end) { int i = 0; var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += (_, _) => { if (i < steps) step(i++); else { t.Stop(); end(); } }; t.Start(); }
    static TextBlock Center(TextBlock t) { t.HorizontalAlignment = HorizontalAlignment.Center; t.TextAlignment = TextAlignment.Center; return t; }

    static (FrameworkElement, Action) CoinW()
    {
        var face = Ui.Text("О", 44, Ui.B("#8A5A12"), true); Center(face); var sq = new ScaleTransform(1, 1, 50, 50); var coin = new Border { Width = 100, Height = 100, CornerRadius = new(50), Background = new LinearGradientBrush(Ui.C("#FFE08A"), Ui.C("#E8A62E"), 45), BorderBrush = Ui.B("#C98A1C"), BorderThickness = new(5), Child = face, RenderTransform = sq, Cursor = Cursors.Hand };
        var res = Center(Ui.Text("Нажмите на монету", 14)); int o = 0, r = 0; bool busy = false; var stat = Center(Ui.Text("Орёл 0, решка 0", 12, Ui.Dim)); coin.MouseLeftButtonDown += (_, e) => e.Handled = true;
        coin.MouseLeftButtonUp += (_, _) =>
        {
            if (busy) return; busy = true; bool eagle = rnd.Next(2) == 0; res.Text = "…";
            Spin(18, 45, i => { sq.ScaleX = Math.Abs(Math.Cos(i * Math.PI / 4)) * .97 + .03; if (i % 4 == 2) face.Text = face.Text == "О" ? "Р" : "О"; }, () => { sq.ScaleX = 1; face.Text = eagle ? "О" : "Р"; res.Text = eagle ? "Орёл!" : "Решка!"; if (eagle) o++; else r++; stat.Text = $"Орёл {o}, решка {r}"; busy = false; });
        };
        return (Ui.V(coin, res.At(0, 10), stat.At(0, 2)), null);
    }
    static (FrameworkElement, Action) DiceW()
    {
        var a = new Die(); var b = new Die { V = 3 }; var res = Center(Ui.Text("Нажмите, чтобы бросить", 14)); bool busy = false; var p = Ui.H(a, b.At(14)); p.HorizontalAlignment = HorizontalAlignment.Center; p.Background = Brushes.Transparent; p.Cursor = Cursors.Hand; p.MouseLeftButtonDown += (_, e) => e.Handled = true;
        p.MouseLeftButtonUp += (_, _) => { if (busy) return; busy = true; Spin(12, 60, i => { a.Roll(rnd, i); b.Roll(rnd, -i); }, () => { a.Rest(); b.Rest(); res.Text = a.V == b.V ? $"Дубль! {a.V} и {b.V}" : $"Выпало {a.V + b.V}"; busy = false; }); };
        return (Ui.V(p, res.At(0, 12)), null);
    }
    static (FrameworkElement, Action) TttW()
    {
        var cells = new int[9]; var ui = new Border[9]; var res = Center(Ui.Text("Ваш ход, вы за крестики", 13)); var g = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Width = 168, Height = 168 }; bool over = false; int[][] L = [[0, 1, 2], [3, 4, 5], [6, 7, 8], [0, 3, 6], [1, 4, 7], [2, 5, 8], [0, 4, 8], [2, 4, 6]];
        int Win() { foreach (var l in L) if (cells[l[0]] != 0 && cells[l[0]] == cells[l[1]] && cells[l[1]] == cells[l[2]]) return cells[l[0]]; return cells.All(c => c != 0) ? 3 : 0; }
        void Draw() { for (int i = 0; i < 9; i++) ui[i].Child = cells[i] == 0 ? null : Center(Ui.Text(cells[i] == 1 ? "×" : "○", 32, cells[i] == 1 ? Ui.Accent : Ui.B("#FF9AA5"), true)); int w = Win(); over = w != 0; if (over) res.Text = (w switch { 1 => "Вы победили!", 2 => "Компьютер победил", _ => "Ничья" }) + " Нажмите на поле"; }
        int Think()
        {
            foreach (int who in new[] { 2, 1 }) for (int i = 0; i < 9; i++) if (cells[i] == 0) { cells[i] = who; bool w = Win() == who; cells[i] = 0; if (w) return i; }
            if (cells[4] == 0 && rnd.Next(4) > 0) return 4; var f = Enumerable.Range(0, 9).Where(i => cells[i] == 0).ToList(); return f[rnd.Next(f.Count)];
        }
        for (int i = 0; i < 9; i++) { int n = i; ui[i] = Ui.Btn(null, () => { if (over) { Array.Clear(cells); Draw(); res.Text = "Ваш ход, вы за крестики"; return; } if (cells[n] != 0) return; cells[n] = 1; if (Win() == 0) cells[Think()] = 2; Draw(); }, null, 0, 10); ui[i].Margin = new(3); g.Children.Add(ui[i]); }
        return (Ui.V(g, res.At(0, 8)), null);
    }
    static (FrameworkElement, Action) RpsW()
    {
        string[] n = ["Камень", "Ножницы", "Бумага"]; var res = Center(Ui.Text("Выберите ход", 15, null, true)); var sub = Center(Ui.Text(" ", 12.5, Ui.Dim)); int me = 0, pc = 0; var sc = Center(Ui.Text("0 : 0", 26, Ui.Accent, true));
        var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center }; for (int i = 0; i < 3; i++) { int k = i; row.Children.Add(Ui.Btn(Ui.Text(n[i], 13), () => { int c = rnd.Next(3); sub.Text = $"{n[k]} против: {n[c].ToLower()}"; if (c == k) res.Text = "Ничья"; else if ((k + 1) % 3 == c) { me++; res.Text = "Вы выиграли!"; } else { pc++; res.Text = "Компьютер выиграл"; } sc.Text = $"{me} : {pc}"; }).At(3, 0, 3)); }
        return (Ui.V(sc, res, sub.At(0, 2, 0, 10), row), null);
    }
    static (FrameworkElement, Action) BallW()
    {
        string[] ans = ["Да", "Точно да", "Скорее да", "Похоже на то", "Спроси позже", "Пока неясно", "Скорее нет", "Нет", "Даже не думай", "В новом году — да", "Звёзды говорят «да»", "Попробуй и узнаешь"]; var t = Center(Ui.Text("Задай вопрос и нажми", 13, null, true, true)); t.MaxWidth = 78;
        var ball = new Border { Width = 160, Height = 160, CornerRadius = new(80), Cursor = Cursors.Hand, Background = new RadialGradientBrush(Ui.C("#4A5270"), Ui.C("#0D0F18")) { GradientOrigin = new(.35, .28), Center = new(.45, .4), RadiusX = .7, RadiusY = .7 }, Child = new Border { Width = 96, Height = 96, CornerRadius = new(48), Background = Ui.B("#26357E"), Child = t } }; bool busy = false; var mv = new TranslateTransform(); ball.RenderTransform = mv; ball.MouseLeftButtonDown += (_, e) => e.Handled = true;
        ball.MouseLeftButtonUp += (_, _) => { if (busy) return; busy = true; t.Text = "…"; Spin(14, 40, i => mv.X = Math.Sin(i * 2) * 4, () => { mv.X = 0; t.Text = ans[rnd.Next(ans.Length)]; busy = false; }); };
        return (ball, null);
    }
    static (FrameworkElement, Action) FlakeW()
    {
        var c = new Canvas { Width = 230, Height = 150, Background = Ui.Card, ClipToBounds = true }; var res = Ui.Text("Нажмите «Старт»: 20 секунд", 13); int score = 0, best = 0; DateTime end = default; bool on = false; var f = Ui.Icon("\u2744", 26, Ui.Accent); f.Width = f.Height = 40; f.TextAlignment = TextAlignment.Center; f.Padding = new(0, 6, 0, 0); f.Background = Brushes.Transparent; f.Cursor = Cursors.Hand; f.Visibility = Visibility.Hidden; c.Children.Add(f);
        void Jump() { Canvas.SetLeft(f, rnd.Next(190)); Canvas.SetTop(f, rnd.Next(110)); } f.MouseLeftButtonDown += (_, e) => { e.Handled = true; if (!on) return; score++; Jump(); };
        var b = Ui.TextBtn("Старт", () => { score = 0; on = true; end = DateTime.Now.AddSeconds(20); f.Visibility = Visibility.Visible; Jump(); }, true); b.Margin = new(0);
        return (Ui.V(c, Ui.Cols("* auto", res, b).At(0, 10)), () => { if (!on) return; double l = (end - DateTime.Now).TotalSeconds; if (l <= 0) { on = false; best = Math.Max(best, score); f.Visibility = Visibility.Hidden; res.Text = $"Поймано {score}, рекорд {best}"; } else res.Text = $"Поймано {score}, осталось {Math.Ceiling(l)}"; });
    }
}

class ClockFace : FrameworkElement
{
    protected override void OnRender(DrawingContext dc)
    {
        double r = ActualWidth / 2; var c = new Point(r, r); dc.DrawEllipse(Ui.WidgetBg, new(Ui.Hover, 2), c, r - 2, r - 2); var n = DateTime.Now;
        Point P(double turn, double len) { double a = turn * Math.Tau - Math.PI / 2; return new(r + Math.Cos(a) * len, r + Math.Sin(a) * len); }
        Pen Hand(Brush b, double w) => new(b, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        for (int i = 0; i < 60; i++) if (i % 5 != 0) dc.DrawEllipse(Ui.Hover, null, P(i / 60.0, r - 11), 1, 1);
        for (int i = 1; i <= 12; i++) { var t = Ui.Ft(i.ToString(), 15, i % 3 == 0 ? Ui.Fg : Ui.Dim, i % 3 == 0); var p = P(i / 12.0, r - 23); dc.DrawText(t, new(p.X - t.Width / 2, p.Y - t.Height / 2)); }
        dc.DrawLine(Hand(Ui.Fg, 5.5), c, P((n.Hour % 12 + n.Minute / 60.0) / 12, r * .45)); dc.DrawLine(Hand(Ui.Fg, 3.5), c, P((n.Minute + n.Second / 60.0) / 60, r * .66)); dc.DrawLine(Hand(Ui.Accent, 1.8), P(n.Second / 60.0 + .5, 14), P(n.Second / 60.0, r * .74)); dc.DrawEllipse(Ui.Accent, null, c, 4.5, 4.5);
    }
}

class Die : FrameworkElement
{
    public int V = 5; readonly RotateTransform rot = new(0, 36, 36); public Die() { Width = Height = 72; RenderTransform = rot; }
    public void Roll(Random r, int i) { V = r.Next(1, 7); rot.Angle = i * 33; InvalidateVisual(); }
    public void Rest() { rot.Angle = 0; InvalidateVisual(); }
    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRoundedRectangle(Ui.B("#F6F7FB"), null, new(0, 0, 72, 72), 15, 15); var b = Ui.B("#1C2030"); void Dot(int x, int y) => dc.DrawEllipse(b, null, new(36 + x * 19, 36 + y * 19), 6.2, 6.2);
        if (V % 2 == 1) Dot(0, 0); if (V > 1) { Dot(-1, -1); Dot(1, 1); } if (V > 3) { Dot(1, -1); Dot(-1, 1); } if (V == 6) { Dot(-1, 0); Dot(1, 0); }
    }
}
