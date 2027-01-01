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
    const double WinW = 880, FullW = 820, FullH = 518, MiniH = 38;
    readonly Canvas root = new(); readonly Border shell; readonly Grid inner = new(); readonly StackPanel mini; Grid full; ContentControl host; TextBlock railTime, railDate;
    readonly TextBlock time = Ui.Text("", 14.5, null, true), line = Ui.Text("", 13.5), temp = Ui.Text("", 13, Ui.Dim), focus = Ui.Text("", 13, Ui.Accent, true); readonly CoverBox cover = new(24, 6); readonly Image noteIcon = new() { Width = 23, Height = 23, Margin = new(12, 0, 0, 0), Visibility = Visibility.Collapsed }; readonly TextBlock noteName = Ui.Text("", 13.5, Ui.Accent, true).At(9); readonly Eq eq = new(); readonly WeatherIcon wIcon = new(22);
    readonly Border mic = new() { Width = 8, Height = 8, CornerRadius = new(4), Background = Ui.Red, Margin = new(10, 0, 0, 0) };
    readonly PetView pet = new(); readonly IslandGarland garland = new();
    readonly DispatcherTimer openT = new() { Interval = TimeSpan.FromMilliseconds(160) }, closeT = new() { Interval = TimeSpan.FromMilliseconds(450) }, animT = new();
    readonly Dictionary<int, (FrameworkElement View, Action Update)> pages = new(); readonly Border[] tabs = new Border[17]; int page = Pages.Home; DateTime shutAt; ScrollViewer railBox; TextBlock railBadge; double miniW = 200; string flash; string flashIcon; DateTime flashEnd; DateTime animLast = DateTime.Now; int garTick, previewStep;
    public bool Expanded { get; private set; } public bool Pinned; IntPtr hwnd;

    static readonly (string Name, string Icon)[] Tabs = [("Музыка", "\uE8D6"), ("Погода", "\uE706"), ("Компьютер", "\uE7F4"), ("Виджеты", "\uECA5"), ("Оформление", "\uE790"), ("Обои", "\uEB9F"), ("Питомец", "\uEB52"), ("Настройки", "\uE713"), ("Помощник", "\uE720"), ("Буфер", "\uE8C8"), ("Текст", "\uE8D2"), ("", ""), ("Игры", "\uE7FC"), ("Главная", "\uE80F"), ("Друзья", "\uE716"), ("Телефон", "\uE8EA"), ("Панель", "\uE90E")]; public static int[] Order => order; public static (string Name, string Icon) TabOf(int i) => Tabs[i];
    static readonly int[] order = [Pages.Home, 0, Pages.Helper, Pages.People, Pages.Play, Pages.Remote, Pages.Clip, Pages.Text, 1, 2, 3, Pages.Bar_, 4, 5, 6, 7];
    readonly PixelFace face = new(27), bigFace = new(52); readonly Border bubble = new() { CornerRadius = new(18), Padding = new(16, 11, 16, 12), IsHitTestVisible = false, Visibility = Visibility.Collapsed, Background = Ui.B("#F50A0B10"), BorderBrush = Ui.B("#26FFFFFF"), BorderThickness = new(1) }; readonly TextBlock bubbleText = Ui.Text("", 14, null, false, true);

    public Island()
    {
        Title = "Островок"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ShowInTaskbar = false; ShowActivated = false; Topmost = true; ResizeMode = ResizeMode.NoResize; UseLayoutRounding = true;
        Top = 0; root.LayoutTransform = zoom; preview.IsHitTestVisible = false; preview.Opacity = 0; previewT.Tick += (_, _) => { previewT.Stop(); ShowPreview(); };
        line.MaxWidth = 430; cover.Margin = new(12, 0, 0, 0); line.Margin = new(10, 0, 0, 0); eq.Margin = new(12, 0, 0, 0); wIcon.Margin = new(12, 0, 0, 0); temp.Margin = new(5, 0, 0, 0); focus.Margin = new(12, 0, 0, 0);
        face.Margin = new(0, 0, 11, 0); bubble.Child = bubbleText; bubbleText.MaxWidth = 470; foreach (var f in new[] { face, bigFace }) { f.Cursor = Cursors.Hand; f.ToolTip = "Нажмите и говорите"; f.MouseLeftButtonUp += (_, e) => { e.Handled = true; openT.Stop(); Assistant.Toggle(); }; }
        face.MouseEnter += (_, _) => openT.Stop(); face.MouseLeave += (_, _) => { if (!Expanded && shell.IsMouseOver && Settings.S.OpenOnHover) openT.Start(); }; // на лице меню не раскрывается, чтобы успеть нажать
        RenderOptions.SetBitmapScalingMode(noteIcon, BitmapScalingMode.HighQuality); noteName.MaxWidth = 190; noteName.Visibility = Visibility.Collapsed; mini = Ui.H(face, time, cover, noteIcon, noteName, line, eq, wIcon, temp, focus, mic); mini.HorizontalAlignment = HorizontalAlignment.Center; mini.VerticalAlignment = VerticalAlignment.Top; mini.Height = MiniH;
        inner.Children.Add(mini);
        shell = new Border { Background = Ui.B("#F50A0B10"), BorderBrush = Ui.B("#26FFFFFF"), BorderThickness = new(1), CornerRadius = new(19), Child = inner, ClipToBounds = true, Width = miniW, Height = MiniH };
        root.Children.Add(garland); root.Children.Add(preview); root.Children.Add(bubble); root.Children.Add(shell); root.Children.Add(pet); root.Children.Add(notch); root.RenderTransform = slide; Content = root;
        notch.MouseLeftButtonUp += (_, _) => SetHidden(false); notch.MouseEnter += (_, _) => { notch.Height = 13; notch.Background = Ui.B("#F5262A36"); }; notch.MouseLeave += (_, _) => { notch.Height = 9; Skin(); };
        MouseRightButtonUp += (_, e) => { for (var d = e.OriginalSource as DependencyObject; d is Visual; d = VisualTreeHelper.GetParent(d)) if (d is TextBox) return; e.Handled = true; if (moving) EndMove(); else OpenMenu(); };
        shell.PreviewMouseLeftButtonDown += (_, e) => { if (!moving) return; e.Handled = true; var (mx, my) = Scr.Mouse; grabX = mx - (Left + center * zoom.ScaleX); grabY = my - Top; dragging = true; shell.CaptureMouse(); };
        shell.PreviewMouseMove += (_, _) => { if (dragging) Drag(); };
        shell.PreviewMouseLeftButtonUp += (_, e) => { if (!moving) return; e.Handled = true; if (dragging) EndMove(); };
        shell.SizeChanged += (_, _) => Arrange(); openT.Tick += (_, _) => { openT.Stop(); if (!Assistant.Busy && Toasts.Now == null && !moving && !menu.IsOpen) Expand(); }; closeT.Tick += (_, _) => { closeT.Stop(); if (!Pinned && !Pages.GameHurry && !shell.IsMouseOver && !pet.IsMouseOver) Collapse(); };
        shell.MouseEnter += (_, _) => { closeT.Stop(); if (!Expanded && Settings.S.OpenOnHover) openT.Start(); };
        shell.MouseLeave += (_, _) => { openT.Stop(); if (Expanded) closeT.Start(); };
        shell.MouseLeftButtonUp += (_, _) => { if (Expanded) return; openT.Stop(); if (Toasts.Now != null) { Toasts.Open(); Tick(); } else Expand(); };
        shell.AllowDrop = true; shell.DragOver += (_, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; }; shell.DragEnter += (_, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop) && !Expanded) Flash("Отпустите, и файл появится на телефоне", null, 4); }; shell.Drop += (_, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] l) { e.Handled = true; Phone.Share(l); } };
        animT.Tick += (_, _) => AnimStep(); Media.TrackChanged += () => { if (Media.Has) Flash(Media.Title + (Media.Artist != "" ? " · " + Media.Artist : ""), null, 4); };
        SourceInitialized += (_, _) =>
        {
            hwnd = new WindowInteropHelper(this).Handle; Native.AddEx(hwnd, Native.EX_TOOL); uint created = Native.RegisterWindowMessage("TaskbarCreated");
            HwndSource.FromHwnd(hwnd).AddHook((IntPtr h, int m, IntPtr w, IntPtr l, ref bool done) => { if (m == 0x312) { done = true; Hotkeys.Fire((int)w); } else if (m == created) Program.ExplorerRestarted(); else if (m == 0x7E) Program.DisplayChanged(); else if (m == 0x31D) Clips.Changed(); return IntPtr.Zero; }); Hotkeys.Attach(hwnd); if (!Program.Shots_) Clips.Attach(hwnd);
        };
        Closing += (_, e) => { if (!Program.Exiting) e.Cancel = true; };
        ApplyLook();
    }

    // ---------- цвет и стекло ----------
    /// <summary>Красит остров. Над рабочим столом стекло показывает обои, над программами — просто полупрозрачное.</summary>
    public void Skin()
    {
        var s = Settings.S; var solid = new SolidColorBrush(Glass.Solid(s.IslandColor, s.IslandColor == null ? .96 : .97)); if (s.IslandColor == null) solid.Color = Ui.C("#F50A0B10"); solid.Freeze(); bubble.Background = notch.Background = solid;
        if (!s.GlassIsland) { shell.Background = solid; shell.BorderBrush = Ui.B("#26FFFFFF"); return; }
        var tint = Glass.Tint(s.IslandColor); double k = zoom.ScaleX * Scr.Scale, w = Expanded ? FullW : miniW, h = Expanded ? FullH : MiniH; System.Windows.Media.Imaging.BitmapSource img = null;
        if (!Fx.InApp) img = Glass.Render(Left * Scr.Scale + LeftOf(w) * k - Scr.Bounds.X, (Top + TopGap * zoom.ScaleY) * Scr.Scale - Scr.Bounds.Y, (int)(w * k), (int)(h * k), (Expanded ? 26 : 19) * k, tint);
        shell.Background = img != null ? new ImageBrush(img) { Stretch = Stretch.Fill } : Glass.Plain(tint, Expanded ? .93 : .84); shell.BorderBrush = Glass.Rim;
    }
    /// <summary>Мышь над островом. Во время перетаскивания обычные события мыши не приходят, поэтому считаем сами.</summary>
    public bool MouseInside()
    {
        var (x, y) = Scr.Mouse; double k = zoom.ScaleX, l = Left + Canvas.GetLeft(shell) * k, t = Top + Canvas.GetTop(shell) * k; return x >= l && x <= l + shell.ActualWidth * k && y >= t && y <= t + shell.ActualHeight * k;
    }

    // ---------- место на экране ----------
    double center = WinW / 2;
    void Place()
    {
        double k = zoom.ScaleX = zoom.ScaleY = Settings.S.IslandScale, w = Scr.W, cx = Settings.S.IslandX < 0 ? w / 2 : Settings.S.IslandX * w; Width = WinW * k;
        Left = Math.Clamp(cx - Width / 2, Math.Min(0, w - Width), Math.Max(0, w - Width)); center = (cx - Left) / k;
    }
    /// <summary>Левый край части острова шириной w: она стоит под выбранной точкой, но не вылезает за экран.</summary>
    double LeftOf(double w) => Math.Clamp(center - w / 2, 6, Math.Max(6, WinW - w - 6));
    void PlaceTop(double height) => Top = hidden ? 0 : Math.Max(0, Math.Min(Settings.S.IslandY, Scr.WorkBottom - height));

    bool moving, dragging; double grabX, grabY;
    public void BeginMove() { SetHidden(false); Collapse(); moving = true; shell.Cursor = Cursors.SizeAll; Tick(); }
    void EndMove() { moving = dragging = false; shell.ReleaseMouseCapture(); shell.Cursor = null; Settings.Save(); Skin(); Tick(); }
    public void MoveHome() { Settings.S.IslandX = -1; Settings.S.IslandY = 0; Settings.Save(); moving = false; shell.Cursor = null; ApplyLook(); Tick(); }
    void Drag()
    {
        var (mx, my) = Scr.Mouse; double k = zoom.ScaleX, half = miniW * k / 2; double x = Math.Clamp(mx - grabX, half, Math.Max(half, Scr.W - half)), y = Math.Clamp(my - grabY, 0, Math.Max(0, Scr.WorkBottom - (TopGap + MiniH + 6) * k));
        if (Math.Abs(x - Scr.W / 2) < 14) x = Scr.W / 2; if (y < 10) y = 0; Settings.S.IslandX = Math.Abs(x - Scr.W / 2) < 1 ? -1 : x / Scr.W; Settings.S.IslandY = y; Place(); FitWindow(); Arrange();
    }

    // ---------- скрытый остров и «чёлка» ----------
    readonly Border notch = new() { Height = 9, CornerRadius = new(0, 0, 9, 9), Background = Ui.B("#F50A0B10"), BorderBrush = Ui.B("#45FFFFFF"), BorderThickness = new(1, 0, 1, 1), Cursor = Cursors.Hand, Visibility = Visibility.Collapsed, ToolTip = "Показать остров" };
    readonly TranslateTransform slide = new(); bool hidden;
    public void SetHidden(bool v) { if (Settings.S.IslandHidden != v) { Settings.S.IslandHidden = v; Settings.Save(); } UpdateHidden(); }
    /// <summary>Скрытый остров ненадолго выходит, когда помощник слушает или отвечает.</summary>
    public void UpdateHidden()
    {
        bool v = Settings.S.IslandHidden && !Expanded && !moving && !(Assistant.Busy && !Assistant.Testing); if (v == hidden) return; hidden = v; openT.Stop();
        void Slide(double from, double to, Action done = null) { var a = new System.Windows.Media.Animation.DoubleAnimation(from, to, TimeSpan.FromMilliseconds(Settings.S.Perf == 0 ? 0 : 240)) { EasingFunction = new System.Windows.Media.Animation.CubicEase() }; if (done != null) a.Completed += (_, _) => done(); slide.BeginAnimation(TranslateTransform.YProperty, a); }
        if (v) Slide(0, -(TopGap + MiniH + 80), () => { if (hidden) ShowParts(); }); else { ShowParts(); Slide(-(TopGap + MiniH + 40), 0); }
    }
    void ShowParts()
    {
        var on = hidden ? Visibility.Collapsed : Visibility.Visible; shell.Visibility = on; pet.Visibility = Settings.S.PetOn ? on : Visibility.Collapsed; garland.Visibility = Settings.S.GarIsland ? on : Visibility.Collapsed; notch.Visibility = hidden ? Visibility.Visible : Visibility.Collapsed;
        if (hidden) { slide.BeginAnimation(TranslateTransform.YProperty, null); slide.Y = 0; } FitWindow(); Arrange();
    }

    // ---------- меню по правой кнопке ----------
    readonly System.Windows.Controls.Primitives.Popup menu = new() { StaysOpen = true, AllowsTransparency = true, Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint, PopupAnimation = System.Windows.Controls.Primitives.PopupAnimation.Fade }; DateTime menuAt;
    void OpenMenu()
    {
        openT.Stop(); closeT.Stop(); var list = new StackPanel { Width = 190 };
        void Add(string icon, string name, Action a) { var ic = Ui.Icon(icon, 14); ic.Width = 18; var b = new Border { CornerRadius = new(9), Padding = new(11, 8, 11, 8), Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = Ui.H(ic.At(0, 0, 11), Ui.Text(name, 13.5)) }; b.MouseEnter += (_, _) => b.Background = Ui.Hover; b.MouseLeave += (_, _) => b.Background = Brushes.Transparent; b.MouseLeftButtonUp += (_, e) => { e.Handled = true; CloseMenu(); a(); }; list.Children.Add(b); }
        if (hidden) Add("\uE7B3", "Показать", () => SetHidden(false)); else Add("\uE70E", "Скрыть", () => { Collapse(); SetHidden(true); });
        Add("\u2725", "Двигать", BeginMove); if (Settings.S.IslandX >= 0 || Settings.S.IslandY > 0) Add("\uE80F", "Вернуть на место", MoveHome);
        Add("\uE72C", "Перезапустить", Program.Restart); Add("\uE7E8", "Отключить", Program.Exit);
        menu.Child = new Border { Background = Ui.B("#FA14161D"), BorderBrush = Ui.B("#30FFFFFF"), BorderThickness = new(1), CornerRadius = new(14), Padding = new(6), Child = list }; Pinned = true; menuAt = DateTime.Now; menu.IsOpen = false; menu.IsOpen = true;
    }
    void CloseMenu() { if (!menu.IsOpen) return; menu.IsOpen = false; Pinned = false; if (Expanded) closeT.Start(); }
    /// <summary>Большое лицо на странице помощника: оживает вместе с остальными.</summary>
    public PixelFace TestFace;
    double TopGap => Settings.S.PetOn && Settings.S.PetPose == 1 ? PetView.BaseH * Settings.S.PetSize - 6 : 6;

    public void ApplyLook()
    {
        var s = Settings.S; pet.Visibility = s.PetOn ? Visibility.Visible : Visibility.Collapsed; garland.Visibility = s.GarIsland ? Visibility.Visible : Visibility.Collapsed; pet.Reload(); pet.Step(0);
        animT.Interval = TimeSpan.FromMilliseconds(new[] { 500, 90, 55, 33 }[s.Perf]); animT.Start(); Place(); ShowParts(); garland.InvalidateVisual(); Skin();
    }

    /// <summary>В свёрнутом виде окно маленькое: так перерисовка почти бесплатна.</summary>
    void FitWindow()
    {
        double k = zoom.ScaleX, need = Expanded ? (TopGap + FullH + 34) * k : bubble.Visibility == Visibility.Visible ? (TopGap + MiniH + BubbleGap + bubble.DesiredSize.Height + 6) * k : (TopGap + MiniH + 4) * k;
        PlaceTop(need); Height = hidden ? 14 * k : WantHeight();
    }
    double WantHeight() => Expanded ? (page == 3 ? Scr.H : Math.Min(Scr.H, 672 * zoom.ScaleX)) : (TopGap + MiniH + Math.Max(PetView.BaseH * Settings.S.PetSize + 24, bubble.Visibility == Visibility.Visible ? bubble.DesiredSize.Height + BubbleGap + 6 : 0)) * zoom.ScaleX;

    double BubbleGap => Settings.S.PetOn && Settings.S.PetPose == 0 ? PetView.BaseH * Settings.S.PetSize - 2 : 28;
    /// <summary>Помощник что-то сказал или начал слушать.</summary>
    public void AssistantChanged()
    {
        bool show = Assistant.Bubble != null && !Expanded; if (show) { bubbleText.Text = Assistant.Bubble; bubble.Measure(new(504, double.PositiveInfinity)); }
        var v = show ? Visibility.Visible : Visibility.Collapsed; if (bubble.Visibility != v) { bubble.Visibility = v; if (show) { bubble.Opacity = 0; bubble.Anim(OpacityProperty, 1, 200); } }
        if (show) bubble.Measure(new(504, double.PositiveInfinity)); FitWindow(); Arrange(); if (Assistant.Busy) Program.ShowForAssistant(); face.InvalidateVisual(); bigFace.InvalidateVisual(); TestFace?.InvalidateVisual(); if (!Expanded) UpdateHidden(); Tick();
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
            var (v, u) = w.Make(); previewTick = u; u?.Invoke(); double top = TopGap + FullH + 32, room = Math.Max(70, (Scr.WorkBottom - Top) / zoom.ScaleY - top - 8);
            preview.Child = new Viewbox { StretchDirection = StretchDirection.DownOnly, MaxHeight = room, MaxWidth = 520, Child = new Border { Child = v, CornerRadius = new(20), Padding = new(w.Bare ? 4 : 16), Background = w.Bare ? Brushes.Transparent : Ui.WidgetBg } };
            preview.Measure(new(double.PositiveInfinity, double.PositiveInfinity)); Canvas.SetLeft(preview, LeftOf(preview.DesiredSize.Width)); Canvas.SetTop(preview, top); preview.Anim(OpacityProperty, 1, 180);
        }
        catch (Exception e) { Program.Log("preview: " + e.Message); }
    }

    void Arrange()
    {
        double w = shell.ActualWidth > 0 ? shell.ActualWidth : miniW, h = shell.ActualHeight > 0 ? shell.ActualHeight : MiniH, x = LeftOf(w), y = TopGap; if (hidden && notch.Visibility == Visibility.Visible) { notch.Width = miniW; Canvas.SetLeft(notch, LeftOf(miniW)); Canvas.SetTop(notch, 0); return; }
        Canvas.SetLeft(shell, x); Canvas.SetTop(shell, y); Canvas.SetLeft(garland, x); Canvas.SetTop(garland, y + h - 1); if (Math.Abs(garland.W - w) > .5) { garland.W = w; garland.InvalidateVisual(); }
        Canvas.SetLeft(pet, x + w - pet.Width - 18); Canvas.SetTop(pet, Settings.S.PetPose == 1 ? y - pet.Height + 2 : y + h - 6); Canvas.SetLeft(bubble, LeftOf(bubble.DesiredSize.Width)); Canvas.SetTop(bubble, y + h + BubbleGap);
    }

    void AnimStep()
    {
        var now = DateTime.Now; double dt = Math.Min(.2, (now - animLast).TotalSeconds); animLast = now; if (menu.IsOpen && (now - menuAt).TotalMilliseconds > 350 && Native.MouseDown && !menu.Child.IsMouseOver) CloseMenu(); if (!IsVisible || hidden) return;
        if (Settings.S.PetOn) pet.Step(dt); if (Expanded) { bigFace.Step(dt); if (page == Pages.Helper) TestFace?.Step(dt); } else face.Step(dt); if (!Expanded && Media.Playing && Settings.S.Perf > 0) eq.Step();
        if (Settings.S.GarIsland && Settings.S.GarMode > 0 && Settings.S.Perf > 0 && ++garTick * animT.Interval.TotalMilliseconds > 280) { garTick = 0; garland.InvalidateVisual(); }
    }

    // ---------- раскрытие ----------
    public void Expand(int? p = null)
    {
        if (Settings.S.IslandHidden) SetHidden(false); if (p is { } n) page = n; else if (!Expanded && (DateTime.Now - shutAt).TotalSeconds > 60) page = Pages.Home; if (full == null) BuildFull(); Select(page); if (Expanded) return; Expanded = true; bubble.Visibility = Visibility.Collapsed; FitWindow();
        full.Visibility = Visibility.Visible; full.IsHitTestVisible = true; full.Anim(OpacityProperty, 1, 260); mini.Anim(OpacityProperty, 0, 120); mini.IsHitTestVisible = false;
        shell.CornerRadius = new(26); shell.Anim(WidthProperty, FullW, 300); shell.Anim(HeightProperty, FullH, 300); Skin(); Tick();
    }
    public void Collapse()
    {
        if (!Expanded) return; Expanded = false; shutAt = DateTime.Now; EndPreview(); Keyboard.ClearFocus();
        full.IsHitTestVisible = false; full.Anim(OpacityProperty, 0, 160, () => { if (!Expanded) { full.Visibility = Visibility.Collapsed; shell.CornerRadius = new(19); } }); mini.IsHitTestVisible = true; mini.Anim(OpacityProperty, 1, 260);
        shell.Anim(WidthProperty, miniW, 260); shell.Anim(HeightProperty, MiniH, 260, () => { if (!Expanded) { FitWindow(); Skin(); } });
    }
    public bool Flashing => flash != null && DateTime.Now < flashEnd && flash != "Скопировано в буфер";
    public void Flash(string text, string icon, double sec) { if (Program.Testing) Program.Log("надпись: " + text); flash = text; flashIcon = icon; flashEnd = DateTime.Now.AddSeconds(sec); Tick(); }

    // ---------- обновление 5 раз в секунду ----------
    public void Tick()
    {
        var n = DateTime.Now; string clock = n.ToString("HH:mm"); if (time.Text != clock) time.Text = clock;
        if (Expanded) { railTime.Text = clock; railDate.Text = n.ToString("ddd, d MMMM", Ui.Ru); railBadge.Text = Friends.Unread > 0 ? Friends.Unread.ToString() : ""; if (pages.TryGetValue(page, out var pg)) pg.Update?.Invoke(); if (++previewStep % 5 == 0) previewTick?.Invoke(); return; }
        UpdateHidden(); cover.Update(); string text; bool showWeather = false, big = false, subs = false; Toasts.Note note = null; var left = NewYear.FireAt - n;
        if (Settings.S.FireAuto && left > TimeSpan.Zero && left.TotalSeconds <= 60) { int sec = (int)Math.Ceiling(left.TotalSeconds); big = sec <= 10; text = big ? sec.ToString() : (Settings.S.FireNoon ? "До салюта: " : "До Нового года: ") + sec; }
        else if (moving) text = "Перетащите меня, куда нужно";
        else if (Assistant.Line != null) text = Assistant.Line;
        else if (flash != null && n < flashEnd) text = flash;
        else if (Toasts.Now is { } msg) { text = msg.Short; note = msg; }
        else if (Settings.S.SubsMode == 0 && Subs.Text != "") { text = Subs.Text; subs = true; }
        else if (Fx.Sculpt) text = "Лепим снеговика";
        else if (Media.Has && Media.Playing) { var l = Settings.S.LyricsOn ? Lyrics.Current : ""; text = l is "" or "♪" ? Media.Title + (Media.Artist != "" ? " · " + Media.Artist : "") : l; }
        else { text = n.ToString("dddd, d MMMM", Ui.Ru); showWeather = Weather.Ok; }
        if (n >= flashEnd) flash = null;
        bool song = Media.Has && Media.Playing && Assistant.Line == null && note == null && !subs; void Vis(UIElement e, bool v) { var x = v ? Visibility.Visible : Visibility.Collapsed; if (e.Visibility != x) e.Visibility = x; }
        Vis(cover, song); Vis(eq, song); Vis(noteIcon, note?.Icon != null); Vis(noteName, note is { From: not "" }); if (note != null) { noteIcon.Source = note.Icon; noteIcon.ToolTip = note.App; if (noteName.Text != note.From) noteName.Text = note.From; } Vis(wIcon, showWeather); Vis(temp, showWeather); Vis(focus, FocusTimer.Started); Vis(mic, Pc.Mic); mic.ToolTip = "Микрофон включён: " + Pc.MicApp;
        if (showWeather) { wIcon.Set(Weather.Code, Weather.IsDay); temp.Text = Weather.T(Weather.Temp); }
        if (FocusTimer.Started) focus.Text = FocusTimer.Text;
        line.FontSize = big ? 22 : 13.5; line.FontWeight = big ? FontWeights.Bold : FontWeights.Normal; line.Foreground = big ? Ui.Accent : Ui.Fg; line.MaxWidth = subs ? 560 : 430; shell.Cursor = note != null ? Cursors.Hand : moving ? Cursors.SizeAll : null;
        if (line.Text != text) { line.Text = text; line.BeginAnimation(OpacityProperty, null); line.Opacity = .15; line.Anim(OpacityProperty, 1, 260); }
        mini.Measure(new(double.PositiveInfinity, MiniH)); double w = Math.Clamp(mini.DesiredSize.Width + 34, 150, 680);
        if (Math.Abs(w - miniW) > 3) { miniW = w; if (hidden) { shell.BeginAnimation(WidthProperty, null); shell.Width = w; Arrange(); } else shell.Anim(WidthProperty, w, 260); if (Settings.S.GlassIsland) Skin(); }
    }

    public void KeepOnTop() { if (IsVisible) Native.SetWindowPos(hwnd, (IntPtr)(-1), 0, 0, 0, 0, 0x13); }

    // ---------- меню ----------
    void BuildFull()
    {
        railTime = Ui.Text("", 30, null, true); railDate = Ui.Text("", 12, Ui.Dim); var rail = Ui.V(Ui.Cols("60 *", bigFace, Ui.V(railTime, railDate)).At(2, 0, 0, 12)); railTime.FontSize = 25; rail.Width = 154; var list = new StackPanel();
        foreach (int i in order)
        {
            int n = i; var ic = Ui.Icon(Tabs[i].Icon, 15); ic.Width = 17; ic.Height = 18; ic.LineHeight = 18; ic.LineStackingStrategy = LineStackingStrategy.BlockLineHeight; var b = new Border { CornerRadius = new(10), Padding = new(12, 5.6, 8, 5.6), Cursor = Cursors.Hand, Margin = new(0, 0, 0, 2), Child = Ui.H(ic.At(0, 0, 10), Ui.Text(Tabs[i].Name, 13.5)) };
            b.MouseLeftButtonUp += (_, e) => { e.Handled = true; Select(n); Tick(); }; b.MouseEnter += (_, _) => { if (n != page) b.Background = Ui.Card; }; b.MouseLeave += (_, _) => { if (n != page) b.Background = Brushes.Transparent; };
            tabs[n] = b; list.Children.Add(b); if (n == Pages.People) { railBadge = Ui.Text("", 11, Ui.Accent, true).At(8); ((StackPanel)b.Child).Children.Add(railBadge); }
        }
        host = new ContentControl { Focusable = false }; railBox = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Height = FullH - 34 - 62 }; rail.Children.Add(railBox); full = Ui.Cols("166 *", rail, host); full.Width = FullW - 36; full.Height = FullH - 34; full.VerticalAlignment = VerticalAlignment.Top; full.HorizontalAlignment = HorizontalAlignment.Center; full.Margin = new(0, 16, 0, 0); full.Opacity = 0;
        inner.Children.Add(full);
    }
    void Select(int n)
    {
        EndPreview(); page = n; if (Expanded) FitWindow(); for (int i = 0; i < tabs.Length; i++) { if (tabs[i] == null) continue; bool s = i == n; tabs[i].Background = s ? Ui.Accent : Brushes.Transparent; foreach (TextBlock t in ((StackPanel)tabs[i].Child).Children) t.Foreground = s ? Ui.Dark : Ui.Fg; }
        ((FrameworkElement)railBox.Parent).Visibility = n == Pages.Home ? Visibility.Collapsed : Visibility.Visible; full.ColumnDefinitions[0].Width = new(n == Pages.Home ? 0 : 166); tabs[n]?.BringIntoView(); if (!pages.TryGetValue(n, out var p)) pages[n] = p = Pages.Build(n); host.Content = p.View;
    }
    /// <summary>Пересобрать страницу, если изменился её состав.</summary>
    public void Refresh(int n) { pages.Remove(n); if (full != null && page == n) Select(n); }

    public FrameworkElement ShellForShot => root; public FrameworkElement MenuForShot { get { OpenMenu(); return (FrameworkElement)menu.Child; } } public void CloseForShot() { CloseMenu(); Pinned = true; }
    /// <summary>Самопроверка: те же события, что приходят от настоящей мыши.</summary>
    public async Task<string> MouseTest()
    {
        void Send(UIElement e, RoutedEvent ev, MouseButton b) => e.RaiseEvent(new MouseButtonEventArgs(InputManager.Current.PrimaryMouseDevice, Environment.TickCount, b) { RoutedEvent = ev });
        void Item(int n) => Send(((StackPanel)((Border)menu.Child).Child).Children[n], MouseUpEvent, MouseButton.Left);
        var log = "до: " + Where; Send(shell, MouseUpEvent, MouseButton.Right); log += $"\n  меню открыто {menu.IsOpen}"; Item(1); log += $", двигаем {moving}, меню закрыто {!menu.IsOpen}"; await Task.Delay(400);
        Scr.FakeMouse = (Left + center * zoom.ScaleX, Top + 20); Send(shell, PreviewMouseDownEvent, MouseButton.Left); Scr.FakeMouse = (400, 500); Drag(); Send(shell, PreviewMouseUpEvent, MouseButton.Left); Scr.FakeMouse = null; log += $", закончено {!moving}\n  после: {Where} X={Settings.S.IslandX:0.000} Y={Settings.S.IslandY:0}";
        Send(shell, MouseUpEvent, MouseButton.Right); Item(0); await Task.Delay(600); log += "\n  скрыт: " + Where; Send(notch, MouseUpEvent, MouseButton.Left); await Task.Delay(600); log += "\n  показан: " + Where;
        Send(shell, MouseUpEvent, MouseButton.Right); Item(2); await Task.Delay(300); return log + "\n  вернулся: " + Where;
    }
    public string Where => $"окно {Left:0},{Top:0} {Width:0}x{Height:0}, остров {Canvas.GetLeft(shell):0}+{shell.ActualWidth:0}, скрыт {hidden}, чёлка {Canvas.GetLeft(notch):0}+{notch.ActualWidth:0}";
    public void ShotState(bool expand, int p) { Pinned = true; if (expand) Expand(p); else Collapse(); }
}
