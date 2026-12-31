using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Ostrovok;

/// <summary>Меню «Пуск» Островка: закреплённые, все приложения, недавние файлы, поиск и питание.</summary>
class Launch : Window
{
    static Settings S => Settings.S; static Launch one; static DateTime hidAt; public static bool Open => one is { IsVisible: true };
    const double W = 648, H = 700, Side = 30; readonly Border shell; readonly TextBox find; readonly TextBlock hint; readonly ContentControl body = new() { Focusable = false }; readonly TranslateTransform slide = new(); readonly Popup menu = new() { AllowsTransparency = true, StaysOpen = false, Placement = PlacementMode.MousePoint, PopupAnimation = PopupAnimation.Fade };
    static readonly Dictionary<string, BitmapSource> icons = new(); int job; bool all; readonly List<Hit> hits = new(); int sel; string mode = ""; IntPtr hwnd;

    public static void Toggle() { if (Open) { Hide_(); return; } if ((DateTime.Now - hidAt).TotalMilliseconds < 300) return; one ??= new(); one.Go(); }
    public static void Hide_() { if (!Open) return; hidAt = DateTime.Now; one.menu.IsOpen = false; one.job++; one.Hide(); }
    /// <summary>Настоящий «Пуск» Windows.</summary>
    public static void Real() { Hide_(); Typist.RealWin = DateTime.Now.AddSeconds(1); Native.MediaKey(0x5B); }

    Launch()
    {
        Title = "Пуск Островка"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ShowInTaskbar = false; Topmost = true; ResizeMode = ResizeMode.NoResize; UseLayoutRounding = true; Width = W + 20;
        find = new TextBox { FontSize = 15, Background = Brushes.Transparent, BorderThickness = new(0), Foreground = Ui.Fg, CaretBrush = Ui.Fg, FontFamily = Ui.Font, VerticalContentAlignment = VerticalAlignment.Center, Padding = new(0, 9, 0, 9) }; hint = Ui.Text("Поиск приложений, файлов и настроек", 14.5, Ui.Dim); hint.IsHitTestVisible = false; hint.Margin = new(3, 0, 0, 0); var line = new Grid(); line.Children.Add(hint); line.Children.Add(find);
        var search = new Border { Background = Ui.B("#30000000"), BorderBrush = Ui.B("#30FFFFFF"), BorderThickness = new(1), CornerRadius = new(20), Padding = new(16, 0, 14, 0), Margin = new(Side, 26, Side, 0), Child = Ui.Cols("28 *", Ui.Icon("\uE721", 15, Ui.Dim).At(0, 0, 8), line) };
        var foot = new Border { Background = Ui.B("#28000000"), CornerRadius = new(0, 0, 22, 22), Padding = new(Side - 10, 11, Side - 10, 11), Child = Foot() }; var dock = new DockPanel(); DockPanel.SetDock(search, Dock.Top); DockPanel.SetDock(foot, Dock.Bottom); dock.Children.Add(search); dock.Children.Add(foot); dock.Children.Add(body);
        shell = new Border { CornerRadius = new(22), BorderThickness = new(1), Margin = new(10, 10, 10, 0), Child = dock, RenderTransform = slide }; Content = shell; find.TextChanged += (_, _) => { hint.Visibility = find.Text == "" ? Visibility.Visible : Visibility.Hidden; all = false; Fill(); }; Deactivated += (_, _) => Hide_(); PreviewKeyDown += Keys; PreviewTextInput += (_, _) => { if (!find.IsKeyboardFocused) { Keyboard.Focus(find); } };
        SourceInitialized += (_, _) => { hwnd = new WindowInteropHelper(this).Handle; Native.AddEx(hwnd, Native.EX_TOOL); };
    }
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool on); [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    void Front()
    {
        Activate(); Native.SetForegroundWindow(hwnd); var f = Native.GetForegroundWindow(); if (f != hwnd && f != IntPtr.Zero) { uint t = Native.GetWindowThreadProcessId(f, out _), me = GetCurrentThreadId(); if (AttachThreadInput(me, t, true)) { Native.SetForegroundWindow(hwnd); AttachThreadInput(me, t, false); } } Keyboard.Focus(find);
    }
    async void Go()
    {
        double low = S.DockOn ? S.DockSize + 22 + 14 : Scr.H - Scr.WorkBottom + 10; Height = Math.Min(H + 10, Scr.H - low - 14); Top = Scr.H - low - Height; Left = S.StartLeft ? 2 : (Scr.W - Width) / 2; var tint = Glass.Tint(S.DockColor); shell.Background = S.DockGlass ? Glass.Plain(tint, .965) : new SolidColorBrush(Glass.Solid(S.DockColor, .985)); shell.BorderBrush = S.DockGlass ? Glass.Rim : Ui.B("#35FFFFFF");
        mode = ""; all = false; find.Text = ""; Fill(); Opacity = 0; Show(); Front(); this.Anim(OpacityProperty, 1, 130); slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(26, 0, TimeSpan.FromMilliseconds(S.Perf == 0 ? 0 : 190)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }); int n = Apps.List.Count; await Apps.Load(); if (IsVisible && Apps.List.Count != n) Fill();
    }
    void Keys(object s, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { e.Handled = true; if (find.Text != "") find.Text = ""; else if (all) { all = false; Fill(); } else Hide_(); return; } if (mode != "find" || hits.Count == 0) return;
        if (e.Key is Key.Down or Key.Up) { e.Handled = true; sel = Math.Clamp(sel + (e.Key == Key.Down ? 1 : -1), 0, hits.Count - 1); Paint(); } else if (e.Key == Key.Enter) { e.Handled = true; hits[sel].Run(); }
    }

    // ---------- запуск, закрепление, меню ----------
    static void Start(Apps.App a) { Hide_(); S.StartUse[a.Id] = S.StartUse.GetValueOrDefault(a.Id) + 1; Settings.Save(); Apps.Start(a); } static void Run(string file, string args = "") { Hide_(); Commands.Shell(file, args); }
    static readonly string[] favourite = ["Google Chrome", "Microsoft Edge", "Проводник", "Telegram", "Telegram Desktop", "Viber", "Spotify", "Discord", "Steam", "WhatsApp", "Visual Studio Code", "Arduino IDE", "Параметры", "Калькулятор", "Блокнот", "Paint", "Фотографии", "Камера", "Календарь", "Microsoft Store", "Word", "Excel", "PowerPoint", "Почта", "Карты", "Погода", "Часы", "Ножницы"];
    static List<Apps.App> Pins()
    {
        if (Apps.List.Count == 0) return []; if (S.StartPins == null) { S.StartPins = favourite.Select(n => Apps.List.FirstOrDefault(a => string.Equals(a.Name, n, StringComparison.CurrentCultureIgnoreCase))?.Id).Where(i => i != null).Take(18).ToList(); Settings.Save(); } return S.StartPins.Select(i => Apps.List.FirstOrDefault(a => a.Id == i)).Where(a => a != null).ToList();
    }
    static void PinHere(string id, bool on) { Pins(); S.StartPins ??= new(); S.StartPins.Remove(id); if (on) S.StartPins.Add(id); Settings.Save(); }
    void Menu(params (string Icon, string Name, Action Do)?[] items)
    {
        var l = new StackPanel { MinWidth = 200 }; foreach (var x in items) { if (x is not { } i) { l.Children.Add(new Border { Height = 1, Background = Ui.Hover, Margin = new(8, 4, 8, 4) }); continue; } var b = Soft(Ui.Cols("28 *", Ui.Icon(i.Icon, 13), Ui.Text(i.Name, 13)), () => { menu.IsOpen = false; i.Do(); }); b.CornerRadius = new(9); b.Padding = new(8, 7, 14, 7); l.Children.Add(b); }
        menu.IsOpen = false; menu.Child = new Border { Background = Ui.B("#FC14161D"), BorderBrush = Ui.B("#30FFFFFF"), BorderThickness = new(1), CornerRadius = new(14), Padding = new(6), Child = l }; menu.IsOpen = true;
    }
    void AppMenu(Apps.App a)
    {
        bool pin = Pins().Any(p => p.Id == a.Id); Menu(("\uE8A7", "Открыть", () => Start(a)), ("\uE7EF", "Запустить от имени администратора", () => { Hide_(); try { Process.Start(new ProcessStartInfo("shell:AppsFolder\\" + a.Id) { UseShellExecute = true, Verb = "runas" }); } catch (Exception e) { Program.Log("runas: " + e.Message); } }), null,
            pin ? ("\uE77A", "Открепить от Пуска", () => { PinHere(a.Id, false); Fill(); }) : ("\uE718", "Закрепить в Пуске", () => { PinHere(a.Id, true); Fill(); }), pin ? ("\uE74A", "Переместить в начало", () => { PinHere(a.Id, true); S.StartPins.Remove(a.Id); S.StartPins.Insert(0, a.Id); Settings.Save(); Fill(); }) : null, S.DockOn ? ("\uE90E", "Закрепить на панели", () => { DockBar.PinApp(a.Id); }) : null, null, ("\uE74D", "Удалить программу…", () => Run("ms-settings:appsfeatures")));
    }
    static Border Soft(UIElement c, Action act) { var b = new Border { Background = Brushes.Transparent, CornerRadius = new(12), Child = c, Cursor = Cursors.Hand }; b.MouseEnter += (_, _) => b.Background = Ui.B("#22FFFFFF"); b.MouseLeave += (_, _) => b.Background = Brushes.Transparent; b.MouseLeftButtonUp += (_, e) => { e.Handled = true; act(); }; return b; }

    // ---------- значки ----------
    Image Pic(string id, double size)
    {
        var img = new Image { Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality); if (icons.TryGetValue(id, out var ic)) { img.Source = ic; return img; } int my = job; Shell.Later(() => { if (my != job && !Dispatcher.Invoke(() => img.IsVisible)) return; if (!icons.TryGetValue(id, out var s)) s = id.StartsWith("file:") ? Shell.Icon(id[5..], 48) : AppIcon(id); if (s != null) Dispatcher.BeginInvoke(() => { icons[id] = s; img.Source = s; }, DispatcherPriority.Background); }); return img;
    }
    /// <summary>У приложений из магазина значок маленький на большой цветной плитке: обрезаем плитку, чтобы рисунок был крупнее.</summary>
    public static BitmapSource AppIcon(string id)
    {
        var s = Shell.Cached("shell:AppsFolder\\" + id); if (s == null || !id.Contains('!') || s.PixelWidth < 64) return s;
        try
        {
            int n = s.PixelWidth; var px = new int[n * n]; new FormatConvertedBitmap(s, PixelFormats.Bgra32, null, 0).CopyPixels(px, n * 4, 0); int bg = px[n * 2 + 2]; if ((bg >> 24 & 255) < 200) return s; bool Same(int c) => Math.Abs((c >> 16 & 255) - (bg >> 16 & 255)) + Math.Abs((c >> 8 & 255) - (bg >> 8 & 255)) + Math.Abs((c & 255) - (bg & 255)) < 24; int l = n, r = 0; for (int y = 2; y < n - 2; y++) for (int x = 2; x < n - 2; x++) if (!Same(px[y * n + x])) { l = Math.Min(l, Math.Min(x, y)); r = Math.Max(r, Math.Max(x, y)); }
            int half = Math.Max(n / 2 - l, r - n / 2); if (r <= l || half <= 0) return s; half = Math.Min(n / 2, (int)(half * 1.55)); var c = new CroppedBitmap(s, new(n / 2 - half, n / 2 - half, half * 2, half * 2)); var v = new DrawingVisual(); using (var dc = v.RenderOpen()) { dc.PushClip(new RectangleGeometry(new(0, 0, 96, 96), 20, 20)); dc.DrawImage(c, new(0, 0, 96, 96)); } RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality); var t = new RenderTargetBitmap(96, 96, 96, 96, PixelFormats.Pbgra32); t.Render(v); t.Freeze(); return t;
        }
        catch { return s; }
    }

    // ---------- страницы ----------
    void Fill() { job++; menu.IsOpen = false; if (find.Text.Trim() != "") Search(find.Text.Trim()); else if (all) All(); else Home(); }
    static ScrollViewer Scroll(UIElement c) => new() { Content = c, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
    static FrameworkElement Title_(string s, FrameworkElement right) { var t = Ui.Text(s, 14.5, null, true); return Ui.Cols("* auto", t, right).At(Side + 6, 0, Side, 6); }
    FrameworkElement Chip(string s, Action a) => Ui.Btn(Ui.Text(s, 12), a, null, 11, 9);
    FrameworkElement Tile(Apps.App a)
    {
        var t = Ui.Text(a.Name, 11.5, null, false, true); t.TextAlignment = TextAlignment.Center; t.MaxHeight = 31; t.HorizontalAlignment = HorizontalAlignment.Center; var b = Soft(Ui.V(Pic(a.Id, 38), t.At(0, 7)), () => Start(a)); b.Width = 97; b.Height = 88; b.Padding = new(4, 9, 4, 2); b.ToolTip = a.Name; b.MouseRightButtonUp += (_, e) => { e.Handled = true; AppMenu(a); }; return b;
    }
    void Home()
    {
        mode = "home"; var pins = Pins(); var grid = new WrapPanel { Margin = new(Side - 3, 0, 0, 0) }; foreach (var a in pins) grid.Children.Add(Tile(a)); if (pins.Count == 0) grid.Children.Add(Ui.Text(Apps.List.Count == 0 ? "Собираю список программ…" : "Закрепите программы: правая кнопка по значку в списке всех приложений", 13, Ui.Dim, false, true).At(9, 10)); var top = Scroll(grid); top.Height = 270;
        var recent = new UniformRows(2) { Height = 156, Margin = new(Side, 0, Side, 0) }; var page = Ui.V(Title_("Закреплённые", Chip("Все приложения   ›", () => { all = true; Fill(); })).At(Side + 6, 22, Side, 8), top); if (S.StartRecent) { page.Children.Add(Title_("Недавнее", new Border()).At(Side + 6, 14, Side, 8)); page.Children.Add(recent); } else top.Height = 470; body.Content = page; if (!S.StartRecent) return; int my = job;
        Task.Run(Recent).ContinueWith(t => Dispatcher.BeginInvoke(() =>
        {
            if (my != job) return; if (t.Status != TaskStatus.RanToCompletion || t.Result.Count == 0) { recent.Children.Add(Ui.Text("Здесь появятся новые файлы из «Загрузок», «Документов» и с рабочего стола", 12.5, Ui.Dim, false, true)); return; }
            foreach (var f in t.Result) { var x = Soft(Ui.Cols("44 *", Pic("file:" + f.FullName, 28), Ui.V(Ui.Text(f.Name, 12.5), Ui.Text(Ago(f.CreationTime > f.LastWriteTime ? f.CreationTime : f.LastWriteTime), 11, Ui.Dim))), () => Run(f.FullName)); x.Padding = new(4, 5, 8, 5); x.Margin = new(1); x.ToolTip = f.FullName; x.MouseRightButtonUp += (_, e) => { e.Handled = true; FileMenu(f.FullName); }; ((FrameworkElement)x.Child).VerticalAlignment = VerticalAlignment.Center; recent.Children.Add(x); }
        }));
    }
    void FileMenu(string p) => Menu(("\uE8A7", "Открыть", () => Run(p)), ("\uE8B7", "Показать в папке", () => Run("explorer.exe", $"/select,\"{p}\"")), ("\uE8C8", "Скопировать путь", () => { try { Clipboard.SetText(p); } catch { } }));
    static string Ago(DateTime t) { var d = DateTime.Now - t; return d.TotalMinutes < 2 ? "Только что" : d.TotalMinutes < 60 ? $"{(int)d.TotalMinutes} мин назад" : t.Date == DateTime.Today ? "Сегодня, " + t.ToString("HH:mm") : t.Date == DateTime.Today.AddDays(-1) ? "Вчера, " + t.ToString("HH:mm") : t.ToString("d MMMM", Ui.Ru); }
    static string Dir(Environment.SpecialFolder f) => Environment.GetFolderPath(f); static string Down => Path.Combine(Dir(Environment.SpecialFolder.UserProfile), "Downloads");
    static readonly HashSet<string> docs = new(StringComparer.OrdinalIgnoreCase) { ".txt", ".doc", ".docx", ".pdf", ".xls", ".xlsx", ".ppt", ".pptx", ".odt", ".rtf", ".md", ".csv", ".jpg", ".jpeg", ".png", ".gif", ".webp", ".bmp", ".mp3", ".wav", ".flac", ".m4a", ".mp4", ".mkv", ".avi", ".mov", ".zip", ".rar", ".7z", ".epub", ".fb2", ".psd", ".ino" };
    static List<FileInfo> Recent()
    {
        var l = new List<FileInfo>(); foreach (var d in new[] { Down, Dir(Environment.SpecialFolder.DesktopDirectory), Dir(Environment.SpecialFolder.MyDocuments), Dir(Environment.SpecialFolder.MyPictures) }.Distinct()) try { l.AddRange(new DirectoryInfo(d).EnumerateFiles().Where(f => docs.Contains(f.Extension) && (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0)); } catch { } return l.OrderByDescending(f => f.CreationTime > f.LastWriteTime ? f.CreationTime : f.LastWriteTime).Take(6).ToList();
    }
    static string Letter(string n) { var c = char.ToUpper(n.TrimStart().FirstOrDefault('#')); return c == 'Ё' ? "Е" : char.IsLetter(c) ? c.ToString() : "#"; }
    void All(string jump = null)
    {
        mode = "all"; var list = new StackPanel { Margin = new(Side - 4, 0, 14, 10) }; var heads = new Dictionary<string, FrameworkElement>(); var groups = Apps.List.GroupBy(a => Letter(a.Name)).OrderBy(g => g.Key == "#" ? 0 : g.Key[0] < 128 ? 2 : 1).ThenBy(g => g.Key, StringComparer.CurrentCulture).ToList();
        foreach (var g in groups)
        {
            var head = Soft(Ui.Text(g.Key, 14, Ui.Accent, true), () => Letters(groups.Select(x => x.Key).ToList())); head.Padding = new(13, 7, 13, 7); head.Margin = new(0, 4, 0, 0); head.ToolTip = "Выбрать букву"; heads[g.Key] = head; list.Children.Add(head);
            foreach (var a in g.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)) { var r = Soft(Ui.Cols("44 *", Pic(a.Id, 26), Ui.Text(a.Name, 13.5)), () => Start(a)); r.Height = 42; r.Padding = new(4, 0, 10, 0); r.MouseRightButtonUp += (_, e) => { e.Handled = true; AppMenu(a); }; list.Children.Add(r); }
        }
        if (groups.Count == 0) list.Children.Add(Ui.Text("Собираю список программ…", 13, Ui.Dim).At(12, 8)); var dock = new DockPanel(); var top = Title_("Все приложения", Chip("‹   Назад", () => { all = false; Fill(); })).At(Side + 6, 22, Side, 6); DockPanel.SetDock(top, Dock.Top); dock.Children.Add(top); dock.Children.Add(Scroll(list)); body.Content = dock; if (jump != null && heads.TryGetValue(jump, out var h)) { UpdateLayout(); var sc = (ScrollViewer)dock.Children[1]; sc.ScrollToVerticalOffset(h.TranslatePoint(new(0, 0), list).Y); }
    }
    void Letters(List<string> l)
    {
        mode = "letters"; job++; var w = new WrapPanel { Width = 432, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; foreach (var s in l) { var t = Ui.Text(s, 17, null, true); t.HorizontalAlignment = HorizontalAlignment.Center; var b = Soft(t, () => { job++; All(s); }); b.Width = b.Height = 54; w.Children.Add(b); } body.Content = w;
    }

    // ---------- поиск ----------
    class Hit { public string Id, Name, Kind, Glyph; public Action Run, More; public Border Row; public (string, string, Action)[] Acts = []; }
    static readonly (string Name, string Words, string Uri, string Glyph)[] settings =
    [
        ("Bluetooth и устройства", "блютуз bluetooth наушники колонка мышь", "ms-settings:bluetooth", "\uE702"), ("Wi-Fi", "вайфай wifi wi-fi интернет сеть", "ms-settings:network-wifi", "\uE701"), ("Сеть и интернет", "сеть интернет network vpn прокси", "ms-settings:network", "\uE774"), ("Экран", "экран яркость разрешение масштаб монитор display", "ms-settings:display", "\uE7F4"), ("Ночной свет", "ночной свет синий", "ms-settings:nightlight", "\uE708"), ("Звук", "звук громкость микрофон динамики sound", "ms-settings:sound", "\uE767"), ("Уведомления", "уведомления тихий режим фокусировка", "ms-settings:notifications", "\uE7E7"), ("Питание и сон", "питание сон электропитание", "ms-settings:powersleep", "\uE7E8"), ("Батарея", "батарея аккумулятор заряд battery", "ms-settings:batterysaver", "\uE83F"), ("Память устройства", "память диск место хранилище storage", "ms-settings:storagesense", "\uEDA2"),
        ("Обои", "обои фон рабочий стол", "ms-settings:personalization-background", "\uEB9F"), ("Цвета Windows", "цвета темная светлая тема", "ms-settings:colors", "\uE790"), ("Экран блокировки", "блокировка заставка", "ms-settings:lockscreen", "\uE72E"), ("Приложения и удаление", "удалить программу приложения установленные", "ms-settings:appsfeatures", "\uE71D"), ("Приложения по умолчанию", "по умолчанию браузер", "ms-settings:defaultapps", "\uE8FD"), ("Автозагрузка", "автозагрузка запуск startup", "ms-settings:startupapps", "\uE7FC"), ("Учётная запись", "учетная запись аккаунт имя аватар", "ms-settings:yourinfo", "\uE77B"), ("Варианты входа", "пароль пин вход", "ms-settings:signinoptions", "\uE8D7"), ("Дата и время", "дата время часовой пояс часы", "ms-settings:dateandtime", "\uE787"), ("Язык и клавиатура", "язык раскладка клавиатура language", "ms-settings:regionlanguage", "\uE774"), ("Мышь", "мышь мышка указатель курсор", "ms-settings:mousetouchpad", "\uE962"), ("Принтеры и сканеры", "принтер сканер печать", "ms-settings:printers", "\uE749"), ("Игровой режим", "игровой игры game", "ms-settings:gaming-gamemode", "\uE7FC"), ("Специальные возможности", "лупа крупный текст", "ms-settings:easeofaccess-display", "\uE776"), ("Камера и доступ к ней", "камера доступ конфиденциальность", "ms-settings:privacy-webcam", "\uE722"), ("Доступ к микрофону", "микрофон доступ конфиденциальность", "ms-settings:privacy-microphone", "\uE720"), ("Центр обновления", "обновление обновления update", "ms-settings:windowsupdate", "\uE895"), ("О компьютере", "о системе характеристики память процессор", "ms-settings:about", "\uE946"), ("Диспетчер задач", "диспетчер задач процессы", "taskmgr.exe", "\uE9D9"), ("Панель управления", "панель управления control", "control.exe", "\uE713")
    ];
    static string Calc(string q)
    {
        var s = q.Replace(" ", "").Replace(',', '.').Replace('×', '*').Replace('х', '*').Replace('x', '*').Replace(':', '/').TrimEnd('='); if (s.Length > 60 || !Regex.IsMatch(s, @"^[\d.+\-*/()%]+$") || !Regex.IsMatch(s, @"\d[+\-*/%]\(*-?\d|\d[)][+\-*/]|[(]")) return null; s = Regex.Replace(s, @"(\d+(?:\.\d+)?)%", "($1/100)"); s = Regex.Replace(s, @"(?<![\d.])(\d+)(?![\d.])", "$1.0"); try { var v = Convert.ToDouble(new System.Data.DataTable().Compute(s, ""), CultureInfo.InvariantCulture); return double.IsFinite(v) ? Math.Round(v, 10).ToString("#,0.##########", Ui.Ru) : null; } catch { return null; }
    }
    StackPanel left; ContentControl side; string shownFor;
    void Search(string text)
    {
        int my = job; if (mode != "find") { left = new StackPanel(); side = new ContentControl { Focusable = false }; body.Content = Ui.Cols("1.25* 1*", Scroll(left).At(Side - 6, 16, 6, 8), side.At(6, 20, Side, 14)); mode = "find"; } hits.Clear(); sel = 0; shownFor = text; var q = Commands.Fold(text).Trim(); var sum = Calc(text);
        if (sum != null) hits.Add(new() { Id = "calc", Name = sum, Kind = "Ответ", Glyph = "\uE8EF", Run = () => { try { Clipboard.SetText(sum); } catch { } Program.Island.Flash("Скопировано: " + sum, null, 3); Hide_(); } });
        var found = q == "" ? [] : Apps.List.Select(a => (a, s: (a.Fold == q ? 300 : a.Fold.StartsWith(q) ? 200 : a.Fold.Contains(" " + q) ? 170 : a.Fold.Contains(q) ? 140 : Apps.Score(q, a.Fold, a.Lat)) + Math.Min(20, S.StartUse.GetValueOrDefault(a.Id) * 2))).Where(x => x.s > (q.Length < 3 ? 100 : 66)).OrderByDescending(x => x.s).Take(6).ToList(); if (q.Length > 1 && Apps.Find(text) is { Score: > 80 } alias && !alias.App.Id.StartsWith("run:") && found.All(x => x.a.Id != alias.App.Id)) found.Insert(0, (alias.App, 100)); if (q.Length > 1 && Places.Known(q) is { } place) hits.Add(new() { Id = "place", Name = char.ToUpper(text[0]) + text[1..], Kind = "Папки", Glyph = "\uE8B7", Run = () => Run(place.Path) }); foreach (var (a, _) in found) { bool pin = S.StartPins?.Contains(a.Id) == true; hits.Add(new() { Id = a.Id, Name = a.Name, Kind = "Приложения", Run = () => Start(a), More = () => AppMenu(a), Acts = [("\uE8A7", "Открыть", () => Start(a)), pin ? ("\uE77A", "Открепить от Пуска", () => { PinHere(a.Id, false); Fill(); }) : ("\uE718", "Закрепить в Пуске", () => { PinHere(a.Id, true); Fill(); }), ("\uE90E", "Закрепить на панели", () => DockBar.PinApp(a.Id))] }); }
        if (q.Length > 1) foreach (var s in settings.Where(s => Commands.Fold(s.Name).Contains(q) || s.Words.Split(' ').Any(w => Commands.Fold(w).Trim().StartsWith(q))).Take(3)) hits.Add(new() { Id = s.Uri, Name = s.Name, Kind = "Параметры", Glyph = s.Glyph, Run = () => Run(s.Uri) });
        hits.Add(new() { Id = "web", Name = text, Kind = "Интернет", Glyph = "\uE774", Run = () => Run("https://www.google.com/search?q=" + Uri.EscapeDataString(text)) }); Rows(); if (q.Length < 2) return;
        Task.Delay(180).ContinueWith(_ => my == job ? Files(q, () => my != job) : []).ContinueWith(t => Dispatcher.BeginInvoke(() =>
        {
            if (my != job || t.Status != TaskStatus.RanToCompletion || t.Result.Count == 0) return; int at = hits.FindIndex(h => h.Kind == "Интернет"); bool web = sel == at; foreach (var p in t.Result) { bool dir = Directory.Exists(p); hits.Insert(at++, new() { Id = "file:" + p, Name = Path.GetFileName(p), Kind = "Файлы и папки", Run = () => Run(p), More = () => FileMenu(p), Acts = [("\uE8A7", "Открыть", () => Run(p)), ("\uE8B7", "Показать в папке", () => Run("explorer.exe", $"/select,\"{p}\"")), ("\uE8C8", "Скопировать путь", () => { try { Clipboard.SetText(p); } catch { } })] }); } if (web) sel = at - t.Result.Count; Rows();
        }));
    }
    /// <summary>Файлы и папки по имени в личных папках.</summary>
    static List<string> Files(string q, Func<bool> stop)
    {
        var res = new List<(string P, double S)>(); var sw = Stopwatch.StartNew(); var queue = new Queue<(string, int)>(); foreach (var d in new[] { Dir(Environment.SpecialFolder.DesktopDirectory), Down, Dir(Environment.SpecialFolder.MyDocuments), Dir(Environment.SpecialFolder.MyPictures), Dir(Environment.SpecialFolder.MyMusic), Dir(Environment.SpecialFolder.MyVideos) }.Distinct()) queue.Enqueue((d, 0)); int left = 25000;
        while (queue.Count > 0 && left > 0 && sw.ElapsedMilliseconds < 2500 && !stop())
        {
            var (dir, depth) = queue.Dequeue(); List<FileSystemInfo> items; try { items = new DirectoryInfo(dir).EnumerateFileSystemInfos().ToList(); } catch { continue; }
            foreach (var i in items) { if (left-- <= 0) break; if (i.Name.StartsWith('.') || (i.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue; bool isDir = i is DirectoryInfo; if (isDir && depth < 3 && i.Name is not ("node_modules" or "AppData")) queue.Enqueue((i.FullName, depth + 1)); if (!isDir && !docs.Contains(i.Extension)) continue; var n = Commands.Fold(isDir ? i.Name : Path.GetFileNameWithoutExtension(i.Name)).Trim(); int at = n.IndexOf(q, StringComparison.Ordinal); if (at < 0) continue; res.Add((i.FullName, (n == q ? 60 : at == 0 ? 40 : n[at - 1] == ' ' ? 25 : 10) - depth * 4 + Math.Max(0, 20 - (DateTime.Now - i.LastWriteTime).TotalDays / 10))); }
        }
        return res.OrderByDescending(x => x.S).Select(x => x.P).Distinct(StringComparer.OrdinalIgnoreCase).Take(5).ToList();
    }
    void Rows()
    {
        left.Children.Clear(); string kind = null; for (int i = 0; i < hits.Count; i++)
        {
            var h = hits[i]; int n = i; if (h.Kind != kind) { kind = h.Kind; left.Children.Add(Ui.Text(kind, 12, Ui.Dim, true).At(12, i == 0 ? 2 : 11, 0, 4)); } FrameworkElement pic = h.Glyph != null ? Ui.Icon(h.Glyph, 17, Ui.Accent) : Pic(h.Id, 26); var row = new Border { CornerRadius = new(11), Height = 42, Padding = new(4, 0, 10, 0), Cursor = Cursors.Hand, Child = Ui.Cols("42 *", pic, Ui.Text(h.Id == "web" ? $"Искать «{h.Name}»" : h.Name, 13.5)) };
            row.MouseLeftButtonUp += (_, e) => { e.Handled = true; h.Run(); }; row.MouseRightButtonUp += (_, e) => { e.Handled = true; h.More?.Invoke(); }; row.MouseEnter += (_, _) => { if (sel != n) { sel = n; Paint(); } }; h.Row = row; left.Children.Add(row);
        }
        Paint();
    }
    void Paint()
    {
        for (int i = 0; i < hits.Count; i++) if (hits[i].Row != null) hits[i].Row.Background = i == sel ? Ui.B("#2CFFFFFF") : Brushes.Transparent; if (hits.Count == 0) return; var h = hits[sel]; h.Row?.BringIntoView(); FrameworkElement pic = h.Glyph != null ? new Border { Width = 70, Height = 70, CornerRadius = new(20), Background = Ui.B("#22FFFFFF"), HorizontalAlignment = HorizontalAlignment.Center, Child = Ui.Icon(h.Glyph, 32, Ui.Accent) } : Pic(h.Id, 70);
        var name = Ui.Text(h.Name, 17, null, true, true); name.TextAlignment = TextAlignment.Center; name.HorizontalAlignment = HorizontalAlignment.Center; name.MaxHeight = 70; var what = Ui.Text(h.Id == "web" ? "Поиск в Google" : h.Id == "calc" ? "Enter — скопировать" : h.Kind switch { "Приложения" => "Приложение", "Параметры" => "Параметры Windows", _ => "Файл" }, 12, Ui.Dim); what.HorizontalAlignment = HorizontalAlignment.Center; var p = Ui.V(pic.At(0, 26, 0, 14), name, what.At(0, 4, 0, 16)); if (h.Id.StartsWith("file:")) { var w = Ui.Text(Path.GetDirectoryName(h.Id[5..]), 11, Ui.Dim, false, true); w.TextAlignment = TextAlignment.Center; w.MaxHeight = 44; p.Children.Insert(3, w.At(0, -10, 0, 14)); }
        var acts = h.Acts.Length > 0 ? h.Acts : [("\uE8A7", h.Id == "calc" ? "Скопировать" : h.Id == "web" ? "Искать" : "Открыть", h.Run)]; foreach (var (g, s, a) in acts) { if (s == "Закрепить на панели" && !S.DockOn) continue; var b = Soft(Ui.Cols("34 *", Ui.Icon(g, 14), Ui.Text(s, 13)), a); b.Padding = new(8, 8, 8, 8); p.Children.Add(b); } side.Content = new Border { Background = Ui.B("#16FFFFFF"), CornerRadius = new(18), Padding = new(14, 0, 14, 12), Child = p };
    }

    // ---------- низ: имя и питание ----------
    FrameworkElement Foot()
    {
        FrameworkElement face = null; try { using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\AccountPicture\Users\" + System.Security.Principal.WindowsIdentity.GetCurrent().User.Value); if ((k?.GetValue("Image96") ?? k?.GetValue("Image64")) is string f && File.Exists(f)) face = new Border { Width = 32, Height = 32, CornerRadius = new(16), Background = new ImageBrush(Ui.LoadImage(f, 64)) }; } catch { } face ??= new Border { Width = 32, Height = 32, CornerRadius = new(16), Background = Ui.Accent, Child = Ui.Icon("\uE77B", 15, Ui.Dark) };
        var who = Soft(Ui.H(face, Ui.Text(Environment.UserName, 13).At(11)), () => Menu(("\uE77B", "Учётная запись", () => Run("ms-settings:yourinfo")), ("\uE72E", "Заблокировать", () => { Hide_(); Native.LockWorkStation(); }), ("\uF3B1", "Выйти из Windows", () => Ask("Выйти из Windows? Программы закроются", "/l")))); who.Padding = new(8, 5, 16, 5);
        Border Btn(string g, string tip, Action a) { var b = Soft(Ui.Icon(g, 16), a); b.Width = b.Height = 40; b.ToolTip = tip; return b; } var right = Ui.H(Btn("\uE896", "Загрузки", () => Run("shell:Downloads")), Btn("\uE8B7", "Проводник", () => Run("explorer.exe")), Btn("\uE713", "Параметры", () => Run("ms-settings:")), Btn("\uE7E8", "Питание", () => Menu(("\uE708", "Спящий режим", () => { Hide_(); System.Windows.Forms.Application.SetSuspendState(System.Windows.Forms.PowerState.Suspend, false, false); }), ("\uE7E8", "Завершение работы", () => Ask("Выключить компьютер?", "/s /t 0")), ("\uE72C", "Перезагрузка", () => Ask("Перезагрузить компьютер?", "/r /t 0")), null, ("\uE782", "Пуск Windows", Real)))); return Ui.Cols("auto * auto", who, null, right);
    }
    void Ask(string text, string args) { menu.StaysOpen = false; var l = Ui.V(Ui.Text(text, 13.5, null, true).At(8, 6, 8, 12), Ui.H(Ui.TextBtn("Да", () => { Hide_(); Settings.SaveNow(); Commands.Shell("shutdown.exe", args); }, true), Ui.TextBtn("Нет", () => menu.IsOpen = false)).At(8)); menu.Child = new Border { Background = Ui.B("#FC14161D"), BorderBrush = Ui.B("#30FFFFFF"), BorderThickness = new(1), CornerRadius = new(14), Padding = new(8), Child = l }; Dispatcher.BeginInvoke(() => menu.IsOpen = true, DispatcherPriority.Background); }

    /// <summary>Для самопроверки: показать страницу и вернуть содержимое.</summary>
    public static FrameworkElement ForShot(string page, string text = "") { one ??= new(); if (!one.IsVisible) one.Go(); if (page == "all") { one.all = true; one.Fill(); } else if (page == "find") one.find.Text = text; else if (page == "letters") one.Letters(Apps.List.Select(a => Letter(a.Name)).Distinct().Order().ToList()); else { one.all = false; one.find.Text = ""; one.Fill(); } return one.shell; }
    public static string HitsForTest => string.Join(" | ", one.hits.Select(h => $"{h.Kind}: {h.Name}"));
}
