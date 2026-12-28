using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Ostrovok;

/// <summary>Остров наверху экрана: время и строка песни, а при наведении — полное меню.</summary>
class Island : Window
{
    const double WinW = 880, FullW = 820, FullH = 452, MiniH = 38;
    readonly Canvas root = new(); readonly Border shell; readonly Grid inner = new(); readonly StackPanel mini; Grid full; ContentControl host; TextBlock railTime, railDate;
    readonly TextBlock time = Ui.Text("", 14.5, null, true), line = Ui.Text("", 13.5), temp = Ui.Text("", 13, Ui.Dim), focus = Ui.Text("", 13, Ui.Accent, true); readonly CoverBox cover = new(24, 6); readonly Eq eq = new(); readonly WeatherIcon wIcon = new(22);
    readonly Border mic = new() { Width = 8, Height = 8, CornerRadius = new(4), Background = Ui.Red, Margin = new(10, 0, 0, 0) };
    readonly PetView pet = new(); readonly IslandGarland garland = new();
    readonly DispatcherTimer openT = new() { Interval = TimeSpan.FromMilliseconds(160) }, closeT = new() { Interval = TimeSpan.FromMilliseconds(450) }, animT = new();
    readonly Dictionary<int, (FrameworkElement View, Action Update)> pages = new(); readonly Border[] tabs = new Border[9]; int page; double miniW = 200; string flash; string flashIcon; DateTime flashEnd; DateTime animLast = DateTime.Now; int garTick, previewStep;
    public bool Expanded { get; private set; } public bool Pinned; IntPtr hwnd;

    static readonly (string Name, string Icon)[] Tabs = [("Музыка", "\uE8D6"), ("Погода", "\uE706"), ("Компьютер", "\uE7F4"), ("Виджеты", "\uECA5"), ("Оформление", "\uE790"), ("Обои", "\uEB9F"), ("Питомец", "\uEB52"), ("Настройки", "\uE713"), ("Помощник", "\uE720")];
    static readonly int[] order = [Pages.Helper, 0, 1, 2, 3, 4, 5, 6, 7];
    readonly PixelFace face = new(27), bigFace = new(52); readonly Border bubble = new() { CornerRadius = new(18), Padding = new(16, 11, 16, 12), IsHitTestVisible = false, Visibility = Visibility.Collapsed, Background = Ui.B("#F50A0B10"), BorderBrush = Ui.B("#26FFFFFF"), BorderThickness = new(1) }; readonly TextBlock bubbleText = Ui.Text("", 14, null, false, true);

    public Island()
    {
        Title = "Островок"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ShowInTaskbar = false; ShowActivated = false; Topmost = true; ResizeMode = ResizeMode.NoResize; UseLayoutRounding = true;
        Top = 0; root.LayoutTransform = zoom; preview.IsHitTestVisible = false; preview.Opacity = 0; previewT.Tick += (_, _) => { previewT.Stop(); ShowPreview(); };
        line.MaxWidth = 430; cover.Margin = new(12, 0, 0, 0); line.Margin = new(10, 0, 0, 0); eq.Margin = new(12, 0, 0, 0); wIcon.Margin = new(12, 0, 0, 0); temp.Margin = new(5, 0, 0, 0); focus.Margin = new(12, 0, 0, 0);
        face.Margin = new(0, 0, 11, 0); bubble.Child = bubbleText; bubbleText.MaxWidth = 470; foreach (var f in new[] { face, bigFace }) { f.Cursor = Cursors.Hand; f.ToolTip = "Нажмите и говорите"; f.MouseLeftButtonUp += (_, e) => { e.Handled = true; openT.Stop(); Assistant.Toggle(); }; }
        face.MouseEnter += (_, _) => openT.Stop(); face.MouseLeave += (_, _) => { if (!Expanded && shell.IsMouseOver && Settings.S.OpenOnHover) openT.Start(); }; // на лице меню не раскрывается, чтобы успеть нажать
        mini = Ui.H(face, time, cover, line, eq, wIcon, temp, focus, mic); mini.HorizontalAlignment = HorizontalAlignment.Center; mini.VerticalAlignment = VerticalAlignment.Top; mini.Height = MiniH;
        inner.Children.Add(mini);
        shell = new Border { Background = Ui.B("#F50A0B10"), BorderBrush = Ui.B("#26FFFFFF"), BorderThickness = new(1), CornerRadius = new(19), Child = inner, ClipToBounds = true, Width = miniW, Height = MiniH };
        root.Children.Add(garland); root.Children.Add(preview); root.Children.Add(bubble); root.Children.Add(shell); root.Children.Add(pet); Content = root;
        shell.SizeChanged += (_, _) => Arrange(); openT.Tick += (_, _) => { openT.Stop(); if (!Assistant.Busy) Expand(); }; closeT.Tick += (_, _) => { closeT.Stop(); if (!Pinned && !shell.IsMouseOver && !pet.IsMouseOver) Collapse(); };
        shell.MouseEnter += (_, _) => { closeT.Stop(); if (!Expanded && Settings.S.OpenOnHover) openT.Start(); };
        shell.MouseLeave += (_, _) => { openT.Stop(); if (Expanded) closeT.Start(); };
        shell.MouseLeftButtonUp += (_, _) => { if (!Expanded) { openT.Stop(); Expand(); } };
        animT.Tick += (_, _) => AnimStep(); Media.TrackChanged += () => { if (Media.Has) Flash(Media.Title + (Media.Artist != "" ? " · " + Media.Artist : ""), null, 4); };
        SourceInitialized += (_, _) =>
        {
            hwnd = new WindowInteropHelper(this).Handle; Native.AddEx(hwnd, Native.EX_TOOL); uint created = Native.RegisterWindowMessage("TaskbarCreated");
            HwndSource.FromHwnd(hwnd).AddHook((IntPtr h, int m, IntPtr w, IntPtr l, ref bool done) => { if (m == 0x312) { done = true; Hotkeys.Fire((int)w); } else if (m == created) Program.ExplorerRestarted(); else if (m == 0x7E) Dispatcher.BeginInvoke(() => { Place(); Fx.Rebuild(); }); return IntPtr.Zero; }); Hotkeys.Attach(hwnd);
        };
        Closing += (_, e) => { if (!Program.Exiting) e.Cancel = true; };
        ApplyLook();
    }

    void Place() { zoom.ScaleX = zoom.ScaleY = Settings.S.IslandScale; Width = WinW * zoom.ScaleX; Left = (SystemParameters.PrimaryScreenWidth - Width) / 2; }
    double TopGap => Settings.S.PetOn && Settings.S.PetPose == 1 ? PetView.BaseH * Settings.S.PetSize - 6 : 6;

    public void ApplyLook()
    {
        var s = Settings.S; pet.Visibility = s.PetOn ? Visibility.Visible : Visibility.Collapsed; garland.Visibility = s.GarIsland ? Visibility.Visible : Visibility.Collapsed; pet.Reload(); pet.Step(0);
        animT.Interval = TimeSpan.FromMilliseconds(new[] { 500, 90, 55, 33 }[s.Perf]); animT.Start(); Place(); FitWindow(); Arrange(); garland.InvalidateVisual();
    }

    /// <summary>В свёрнутом виде окно маленькое: так перерисовка почти бесплатна.</summary>
    void FitWindow() => Height = Expanded ? (page == 3 ? SystemParameters.PrimaryScreenHeight : Math.Min(SystemParameters.PrimaryScreenHeight, 640 * zoom.ScaleX)) : (TopGap + MiniH + Math.Max(PetView.BaseH * Settings.S.PetSize + 24, bubble.Visibility == Visibility.Visible ? bubble.DesiredSize.Height + BubbleGap + 6 : 0)) * zoom.ScaleX;

    double BubbleGap => Settings.S.PetOn && Settings.S.PetPose == 0 ? PetView.BaseH * Settings.S.PetSize - 2 : 28;
    /// <summary>Помощник что-то сказал или начал слушать.</summary>
    public void AssistantChanged()
    {
        bool show = Assistant.Bubble != null && !Expanded; if (show) { bubbleText.Text = Assistant.Bubble; bubble.Measure(new(504, double.PositiveInfinity)); }
        var v = show ? Visibility.Visible : Visibility.Collapsed; if (bubble.Visibility != v) { bubble.Visibility = v; if (show) { bubble.Opacity = 0; bubble.Anim(OpacityProperty, 1, 200); } }
        if (show) bubble.Measure(new(504, double.PositiveInfinity)); FitWindow(); Arrange(); if (Assistant.Busy) Program.ShowForAssistant(); face.InvalidateVisual(); bigFace.InvalidateVisual(); Tick();
    }

    // ---------- прятаться и показываться ----------
    bool gone;
    /// <summary>Мышь на самом острове: тогда полоса вкладок под ним не считается.</summary>
    public bool Hovered => shell.IsMouseOver || pet.IsMouseOver;
    public int Page => page;
    public void SetGone(bool v)
    {
        if (v == gone) return; gone = v; openT.Stop();
        if (v) root.Anim(OpacityProperty, 0, 110, () => { if (gone) Hide(); }); else { Show(); root.Anim(OpacityProperty, 1, 160); }
    }

    // ---------- просмотр виджета под островом ----------
    readonly ScaleTransform zoom = new(1, 1); readonly Border preview = new(); readonly DispatcherTimer previewT = new() { Interval = TimeSpan.FromMilliseconds(130) }; Widgets.Info wanted; Action previewTick; int previewN;
    public void Preview(Widgets.Info w) { wanted = w; previewT.Stop(); previewT.Start(); }
    public void EndPreview(Widgets.Info w = null)
    {
        if (w != null && w != wanted) return; wanted = null; previewT.Stop(); previewTick = null; int n = ++previewN;
        preview.Anim(OpacityProperty, 0, 130, () => { if (n == previewN) preview.Child = null; });
    }
    void ShowPreview()
    {
        if (wanted == null || !Expanded) return; var w = wanted; previewN++;
        try
        {
            var (v, u) = w.Make(); previewTick = u; u?.Invoke(); double top = TopGap + FullH + 32, room = Math.Max(70, SystemParameters.WorkArea.Bottom / zoom.ScaleY - top - 8);
            preview.Child = new Viewbox { StretchDirection = StretchDirection.DownOnly, MaxHeight = room, MaxWidth = 520, Child = new Border { Child = v, CornerRadius = new(20), Padding = new(w.Bare ? 4 : 16), Background = w.Bare ? Brushes.Transparent : Ui.WidgetBg } };
            preview.Measure(new(double.PositiveInfinity, double.PositiveInfinity)); Canvas.SetLeft(preview, (WinW - preview.DesiredSize.Width) / 2); Canvas.SetTop(preview, top); preview.Anim(OpacityProperty, 1, 180);
        }
        catch (Exception e) { Program.Log("preview: " + e.Message); }
    }

    void Arrange()
    {
        double w = shell.ActualWidth > 0 ? shell.ActualWidth : miniW, h = shell.ActualHeight > 0 ? shell.ActualHeight : MiniH, x = (WinW - w) / 2, y = TopGap;
        Canvas.SetLeft(shell, x); Canvas.SetTop(shell, y); Canvas.SetLeft(garland, x); Canvas.SetTop(garland, y + h - 1); if (Math.Abs(garland.W - w) > .5) { garland.W = w; garland.InvalidateVisual(); }
        Canvas.SetLeft(pet, x + w - pet.Width - 18); Canvas.SetTop(pet, Settings.S.PetPose == 1 ? y - pet.Height + 2 : y + h - 6); Canvas.SetLeft(bubble, (WinW - bubble.DesiredSize.Width) / 2); Canvas.SetTop(bubble, y + h + BubbleGap);
    }

    void AnimStep()
    {
        var now = DateTime.Now; double dt = Math.Min(.2, (now - animLast).TotalSeconds); animLast = now; if (!IsVisible) return;
        if (Settings.S.PetOn) pet.Step(dt); if (Expanded) bigFace.Step(dt); else face.Step(dt); if (!Expanded && Media.Playing && Settings.S.Perf > 0) eq.Step();
        if (Settings.S.GarIsland && Settings.S.GarMode > 0 && Settings.S.Perf > 0 && ++garTick * animT.Interval.TotalMilliseconds > 280) { garTick = 0; garland.InvalidateVisual(); }
    }

    // ---------- раскрытие ----------
    public void Expand(int? p = null)
    {
        if (p is { } n) page = n; if (full == null) BuildFull(); Select(page); if (Expanded) return; Expanded = true; bubble.Visibility = Visibility.Collapsed; FitWindow();
        full.Visibility = Visibility.Visible; full.IsHitTestVisible = true; full.Anim(OpacityProperty, 1, 260); mini.Anim(OpacityProperty, 0, 120); mini.IsHitTestVisible = false;
        shell.CornerRadius = new(26); shell.Anim(WidthProperty, FullW, 300); shell.Anim(HeightProperty, FullH, 300); Tick();
    }
    public void Collapse()
    {
        if (!Expanded) return; Expanded = false; EndPreview(); Keyboard.ClearFocus();
        full.IsHitTestVisible = false; full.Anim(OpacityProperty, 0, 160, () => { if (!Expanded) { full.Visibility = Visibility.Collapsed; shell.CornerRadius = new(19); } }); mini.IsHitTestVisible = true; mini.Anim(OpacityProperty, 1, 260);
        shell.Anim(WidthProperty, miniW, 260); shell.Anim(HeightProperty, MiniH, 260, () => { if (!Expanded) FitWindow(); });
    }
    public void Flash(string text, string icon, double sec) { flash = text; flashIcon = icon; flashEnd = DateTime.Now.AddSeconds(sec); Tick(); }

    // ---------- обновление 5 раз в секунду ----------
    public void Tick()
    {
        var n = DateTime.Now; string clock = n.ToString("HH:mm"); if (time.Text != clock) time.Text = clock;
        if (Expanded) { railTime.Text = clock; railDate.Text = n.ToString("ddd, d MMMM", Ui.Ru); if (pages.TryGetValue(page, out var pg)) pg.Update?.Invoke(); if (++previewStep % 5 == 0) previewTick?.Invoke(); return; }
        cover.Update(); string text; bool showWeather = false, big = false; var left = NewYear.FireAt - n;
        if (Settings.S.FireAuto && left > TimeSpan.Zero && left.TotalSeconds <= 60) { int sec = (int)Math.Ceiling(left.TotalSeconds); big = sec <= 10; text = big ? sec.ToString() : (Settings.S.FireNoon ? "До салюта: " : "До Нового года: ") + sec; }
        else if (Assistant.Line != null) text = Assistant.Line;
        else if (flash != null && n < flashEnd) text = flash;
        else if (Fx.Sculpt) text = "Лепим снеговика";
        else if (Media.Has && Media.Playing) { var l = Settings.S.LyricsOn ? Lyrics.Current : ""; text = l is "" or "♪" ? Media.Title + (Media.Artist != "" ? " · " + Media.Artist : "") : l; }
        else { text = n.ToString("dddd, d MMMM", Ui.Ru); showWeather = Weather.Ok; }
        if (n >= flashEnd) flash = null;
        bool song = Media.Has && Media.Playing && Assistant.Line == null; void Vis(UIElement e, bool v) { var x = v ? Visibility.Visible : Visibility.Collapsed; if (e.Visibility != x) e.Visibility = x; }
        Vis(cover, song); Vis(eq, song); Vis(wIcon, showWeather); Vis(temp, showWeather); Vis(focus, FocusTimer.Started); Vis(mic, Pc.Mic); mic.ToolTip = "Микрофон включён: " + Pc.MicApp;
        if (showWeather) { wIcon.Set(Weather.Code, Weather.IsDay); temp.Text = Weather.T(Weather.Temp); }
        if (FocusTimer.Started) focus.Text = FocusTimer.Text;
        line.FontSize = big ? 22 : 13.5; line.FontWeight = big ? FontWeights.Bold : FontWeights.Normal; line.Foreground = big ? Ui.Accent : Ui.Fg;
        if (line.Text != text) { line.Text = text; line.BeginAnimation(OpacityProperty, null); line.Opacity = .15; line.Anim(OpacityProperty, 1, 260); }
        mini.Measure(new(double.PositiveInfinity, MiniH)); double w = Math.Clamp(mini.DesiredSize.Width + 34, 150, 680);
        if (Math.Abs(w - miniW) > 3) { miniW = w; shell.Anim(WidthProperty, w, 260); }
    }

    public void KeepOnTop() { if (IsVisible) Native.SetWindowPos(hwnd, (IntPtr)(-1), 0, 0, 0, 0, 0x13); }

    // ---------- меню ----------
    void BuildFull()
    {
        railTime = Ui.Text("", 30, null, true); railDate = Ui.Text("", 12, Ui.Dim); var rail = Ui.V(Ui.Cols("60 *", bigFace, Ui.V(railTime, railDate)).At(2, 0, 0, 12)); railTime.FontSize = 25; rail.Width = 150;
        foreach (int i in order)
        {
            int n = i; var ic = Ui.Icon(Tabs[i].Icon, 15); ic.Width = 17; ic.Height = 18; ic.LineHeight = 18; ic.LineStackingStrategy = LineStackingStrategy.BlockLineHeight; var b = new Border { CornerRadius = new(10), Padding = new(12, 7.5, 8, 7.5), Cursor = Cursors.Hand, Margin = new(0, 0, 0, 2), Child = Ui.H(ic.At(0, 0, 10), Ui.Text(Tabs[i].Name, 13.5)) };
            b.MouseLeftButtonUp += (_, e) => { e.Handled = true; Select(n); Tick(); }; b.MouseEnter += (_, _) => { if (n != page) b.Background = Ui.Card; }; b.MouseLeave += (_, _) => { if (n != page) b.Background = Brushes.Transparent; };
            tabs[n] = b; rail.Children.Add(b);
        }
        host = new ContentControl { Focusable = false }; full = Ui.Cols("162 *", rail, host); full.Width = FullW - 36; full.Height = FullH - 34; full.VerticalAlignment = VerticalAlignment.Top; full.HorizontalAlignment = HorizontalAlignment.Center; full.Margin = new(0, 16, 0, 0); full.Opacity = 0;
        inner.Children.Add(full);
    }
    void Select(int n)
    {
        EndPreview(); page = n; if (Expanded) FitWindow(); for (int i = 0; i < tabs.Length; i++) { bool s = i == n; tabs[i].Background = s ? Ui.Accent : Brushes.Transparent; foreach (TextBlock t in ((StackPanel)tabs[i].Child).Children) t.Foreground = s ? Ui.Dark : Ui.Fg; }
        if (!pages.TryGetValue(n, out var p)) pages[n] = p = Pages.Build(n); host.Content = p.View;
    }
    /// <summary>Пересобрать страницу, если изменился её состав.</summary>
    public void Refresh(int n) { pages.Remove(n); if (full != null && page == n) Select(n); }

    public FrameworkElement ShellForShot => root;
    public void ShotState(bool expand, int p) { Pinned = true; if (expand) Expand(p); else Collapse(); }
}
