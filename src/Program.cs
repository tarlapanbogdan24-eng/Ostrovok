using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using F = System.Windows.Forms;

namespace Ostrovok;

static class Program
{
    public static Island Island; public static bool Exiting; static F.NotifyIcon tray; static Application app; static int tick; static bool plugged; static bool shots; public static bool Shots_ => shots; public static bool Testing => testing;

    public static void Log(string s) { try { var f = Path.Combine(Settings.Dir, "log.txt"); if (File.Exists(f) && new FileInfo(f).Length > 200_000) File.Delete(f); File.AppendAllText(f, $"{DateTime.Now:dd.MM HH:mm:ss} {s}\n"); } catch { } }

    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length > 2 && args[0] == "--guard") { Taskbar.Watch(int.Parse(args[1]), int.Parse(args[2])); return; }
        var test = args.Length > 0 && args[0] is "--shots" or "--test" ? ".Test" + args.FirstOrDefault(a => a.StartsWith("id=")) : ""; testing = test != ""; // проверочная копия не мешает обычной
        var one = new Mutex(true, "Ostrovok.Single" + test, out var first); for (int i = 0; !first && i < 60 && args.Contains("--restart"); i++) { one.Dispose(); Thread.Sleep(250); one = new Mutex(true, "Ostrovok.Single" + test, out first); } /* при перезапуске ждём, пока закроется прошлая копия */ using var keep = one; using var wake = new EventWaitHandle(false, EventResetMode.AutoReset, "Ostrovok.Wake" + test);
        if (!first) { wake.Set(); return; } // уже запущен: просто откроем меню
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log("fatal: " + e.ExceptionObject);
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher)); // иначе await до запуска окна продолжится в чужом потоке
        foreach (var old in Directory.GetFiles(AppContext.BaseDirectory, "*.old")) try { File.Delete(old); } catch { } // остатки прошлой версии после обновления
        Settings.Load(); app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; app.DispatcherUnhandledException += (_, e) => { Log("ui: " + e.Exception); e.Handled = true; };
        app.Resources.Add(typeof(System.Windows.Controls.Primitives.ScrollBar), XamlReader.Parse(Ui.ScrollStyle)); app.SessionEnding += (_, _) => { Taskbar.Show(); Settings.SaveNow(); };
        if (args.Length > 1 && args[0] == "--fire-in") NewYear.Test = DateTime.Now.AddSeconds(int.Parse(args[1])); shots = args.Length > 1 && args[0] == "--shots"; ApplyColors(); Pc.Start(); Media.Start(); Weather.Start(); Fx.Start(); Typist.Start(!shots);
        Island = new Island(); Island.Show(); _ = Apps.Load(); Widgets.OpenSaved(); Walls.Start(); Tray(); plugged = Plugged; Friends.Start(); if (!shots) { Phone.Start(); Island.Dispatcher.BeginInvoke(async () => { await Apps.Load(); DockBar.Apply(); }); }
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) }; t.Tick += (_, _) => Tick(); t.Start();
        var tabs = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) }; tabs.Tick += (_, _) => CheckTabs(); tabs.Start();
        ThreadPool.RegisterWaitForSingleObject(wake, (_, _) => app.Dispatcher.BeginInvoke(() => Island.Expand(Pages.Home)), null, -1, false);
        if (testing && args.Contains("again")) Island.Dispatcher.BeginInvoke(async () => { await Task.Delay(2000); Restart(); });
        testGuard = testing && args.Contains("guard");
        if (testing && args.FirstOrDefault(a => a.StartsWith("subs=")) is { } sw) Island.Dispatcher.BeginInvoke(async () => { await Task.Delay(4000); Subs.TestPcm = File.ReadAllBytes(sw[5..])[44..]; Subs.Force(true); string was = ""; while (true) { await Task.Delay(300); var s = Subs.State + " | " + Subs.Translator + " | " + Subs.Text; if (s != was) Log("субтитры: " + (was = s)); } });
        if (testing && args.FirstOrDefault(a => a.StartsWith("pip=")) is { } pv) Island.Dispatcher.BeginInvoke(async () => { await Task.Delay(3000); var q = pv[4..].Split(','); if (q.Length < 5) Pip.Start(); else Pip.Open((IntPtr)long.Parse(q[0]), new(int.Parse(q[1]), int.Parse(q[2]), int.Parse(q[3]), int.Parse(q[4]))); string was = ""; while (true) { await Task.Delay(300); var s = Pip.TestState; if (s != was) Log("окошко: " + (was = s)); } });
        if (testing && args.Contains("toasts")) Island.Dispatcher.BeginInvoke(async () => { Toasts.Note was = null; while (true) { await Task.Delay(100); if (Toasts.Now != was) { was = Toasts.Now; Log(was == null ? "сообщение убрано" : $"на острове: [{was.App}] длиной {was.From.Length}+{was.Text.Length}, длинное {was.Long}, значок {was.Icon != null}"); } } });
        if (testing && args.Contains("ask")) Island.Dispatcher.BeginInvoke(async () => { await Task.Delay(3000); Assistant.Toggle(); });
        if (testing && args.Contains("line")) Island.Dispatcher.BeginInvoke(async () => { await Task.Delay(2000); Pages.DrawLine(); });
        if (shots) _ = Shots(args[1]); else if (Settings.S.City == null) Island.Dispatcher.BeginInvoke(async () => { await Task.Delay(1500); Island.Flash("Привет! Наведите сюда мышь", null, 9); });
        app.Run();
    }

    static bool Plugged => F.SystemInformation.PowerStatus.PowerLineStatus == F.PowerLineStatus.Online;

    /// <summary>Пока помощник слушает или отвечает, остров виден даже поверх вкладок и полного экрана.</summary>
    public static void ShowForAssistant() { if (!Assistant.Testing) Island.UpdateHidden(); if (!Fx.FireOn && !Fx.Drawing) { hideFull = hideTabs = false; Island.SetGone(false); } }
    static bool hideFull, hideTabs, testing, wasInApp, testGuard, skinApp;
    /// <summary>Уступает место вкладкам браузера, как только на них навели мышь.</summary>
    static void CheckTabs()
    {
        bool v = Settings.S.HideAtTabs && Island.Top < 40 && !Assistant.Busy && !shots && !Island.Expanded && !(!hideTabs && Island.Hovered) && Native.OverBrowserTabs(hideTabs);
        if (v == hideTabs) return; hideTabs = v; if (testing) Log("tabs " + v); Island.SetGone(hideFull || hideTabs);
    }

    // ---------- экран ----------
    static string screen; static System.Drawing.Rectangle dockScreen = Scr.Bounds;
    /// <summary>Каждые 15 секунд и сразу после смены экрана сверяет размеры и всё переставляет.</summary>
    public static void CheckScreen(bool force = false)
    {
        var key = Scr.Bounds + " " + Scr.Work; bool moved = key != screen, stale = Fx.Area != Scr.Bounds && !Fx.Area.IsEmpty; if (!force && !moved && !stale) return; if (screen != null) Log($"экран: {key}, эффекты: {Fx.Area}"); screen = key;
        Island.ApplyLook(); if (stale || force) Fx.Rebuild(); Widgets.ScreenChanged(); if (Fx.Area != default && Scr.Bounds != dockScreen) { dockScreen = Scr.Bounds; DockBar.Moved(); } if (!shots) Walls.Reattach();
    }
    static async void ScreenSoon() { await Task.Delay(900); CheckScreen(); await Task.Delay(3000); CheckScreen(); }
    public static void DisplayChanged() => ScreenSoon();
    /// <summary>Закрывает программу и открывает её снова.</summary>
    public static void Restart() { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath, testing ? "--test --restart" : "--restart") { UseShellExecute = false }); Exit(); } catch (Exception e) { Log("restart: " + e.Message); } }

    static void Tick()
    {
        DockBar.Quick(); if (!shots) Toasts.Tick();
        tick++; if (tick % 75 == 1) CheckScreen(); Media.Guard(Settings.S.PauseForMic && (Pc.Mic || Assistant.Talking || (testGuard && tick is > 60 and < 110))); Assistant.Tick(); if (tick % 5 == 0) Voice.Tick(); Fx.InApp = !shots && Native.InApp(); if (testing && Fx.InApp != wasInApp) { wasInApp = Fx.InApp; Log("in app " + wasInApp); } Fx.Preview = Island.Expanded && Island.Page == 4;
        if (tick % 5 == 0)
        {
            Fx.Fullscreen = !shots && Native.ForegroundIsFullscreen(); bool soon = Settings.S.FireAuto && (NewYear.FireAt - DateTime.Now).TotalSeconds is > 0 and < 60; bool hide = Fx.FireOn || Fx.Drawing || (Fx.Fullscreen && Settings.S.HideFullscreen && !soon && !Assistant.Busy);
            hideFull = hide; Island.SetGone(hideFull || hideTabs); Walls.Tick(); Glass.Tick(); DockBar.Tick(); if (Fx.InApp != skinApp) { skinApp = Fx.InApp; Island.Skin(); DockBar.Skin(); } if (tick % 15 == 0) Island.KeepOnTop();
            if (FocusTimer.Check()) { Timers.Ring(); Island.Flash("Время вышло!", null, 12); } Timers.Check(); if (!shots) Subs.Tick();
            bool p = Plugged; if (p != plugged) { plugged = p; Island.Flash($"{(p ? "Зарядка подключена" : "Работа от батареи")}, {F.SystemInformation.PowerStatus.BatteryLifePercent * 100:0}%", null, 4); }
        }
        if (Settings.S.FireAuto)
        {
            var at = NewYear.FireAt; var now = DateTime.Now; var key = at.ToString(NewYear.Test == null ? "yyyyMMddHH" : "HHmmss");
            if (now >= at && now < at.AddMinutes(2) && Settings.S.FireDone != key) { Settings.S.FireDone = key; Settings.Save(); Island.Collapse(); Fx.Fireworks(60, false); }
        }
        if (Island.IsVisible) Island.Tick(); if (tick % 5 == 0 || (tick % 2 == 0 && Widgets.IsOpen("lyrics"))) Widgets.Tick();
    }

    public static void ApplyColors() { try { Ui.Accent.Color = Ui.C(Settings.S.Accent); } catch { } var c = Ui.C("#101218"); c.A = (byte)(255 * Math.Clamp(Settings.S.WidgetOpacity, .05, 1)); Ui.WidgetBg.Color = c; Glass.Apply(); }
    public static void ApplyPerf() { Island.ApplyLook(); Walls.Tick(); }
    public static void ExplorerRestarted() => app.Dispatcher.BeginInvoke(async () => { await Task.Delay(2500); tray.Visible = false; tray.Visible = true; DockBar.Apply(); Widgets.Reopen(); Walls.Reattach(); });

    static void Tray()
    {
        var ico = Application.GetResourceStream(new Uri("pack://application:,,,/app.ico")).Stream; tray = new() { Icon = new(ico), Text = "Островок", Visible = true, ContextMenuStrip = new() }; var m = tray.ContextMenuStrip.Items;
        void Ui_(Action a) => app.Dispatcher.BeginInvoke(a);
        m.Add("Говорить с помощником", null, (_, _) => Ui_(Assistant.Toggle)); m.Add("Показать или скрыть остров", null, (_, _) => Ui_(() => Island.SetHidden(!Settings.S.IslandHidden))); m.Add("Открыть остров", null, (_, _) => Ui_(() => Island.Expand(Pages.Home))); m.Add("Настройки", null, (_, _) => Ui_(() => Island.Expand(7))); m.Add(new F.ToolStripSeparator());
        m.Add("Убрать снег или листья", null, (_, _) => Fx.Tractor()); m.Add("Закончить лепку", null, (_, _) => Fx.SetSculpt(false)); m.Add(new F.ToolStripSeparator()); m.Add("Перезапустить", null, (_, _) => Ui_(Restart)); m.Add("Закрыть Островок", null, (_, _) => Ui_(Exit));
        tray.MouseClick += (_, e) => { if (e.Button == F.MouseButtons.Left) Ui_(() => Island.Expand(Pages.Home)); };
    }
    public static void Exit() { Exiting = true; try { Pip.Shut(); } catch (Exception e) { Log("видео: " + e.Message); } try { DockBar.Shut(); } catch (Exception e) { Log("dock: " + e.Message); } Friends.Stop(); Phone.Stop(); Settings.SaveNow(); Voice.Shutdown(); tray.Visible = false; tray.Dispose(); Walls.CloseLive(); app.Shutdown(); }

    // ---------- проверочные снимки собственных окон: Ostrovok.exe --shots папка ----------
    static void Snap(FrameworkElement e, string file, double w, double h)
    {
        var v = new DrawingVisual(); using (var dc = v.RenderOpen()) { dc.DrawRectangle(Ui.B("#4A6A8A"), null, new(0, 0, w, h)); dc.DrawRectangle(new VisualBrush(e) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, new(0, 0, w, h)); }
        var b = new RenderTargetBitmap((int)w, (int)h, 96, 96, PixelFormats.Pbgra32); b.Render(v); var p = new PngBitmapEncoder(); p.Frames.Add(BitmapFrame.Create(b)); using var f = File.Create(file); p.Save(f);
    }
    /// <summary>Проверка помощника: команды без выполнения, распознавание из wav-файлов вместо микрофона, портреты.</summary>
    static async Task HelperTest(string dir)
    {
        Commands.Dry = true; await Apps.Load(); var a = Environment.GetCommandLineArgs();
        async Task Say(string lang, string text) { Settings.S.AsstLang = lang; Settings.S.SpeakOn = false; Log($"[{lang}] {text}"); var r = await Commands.Do([text]); Log("  ответ: " + (r == null ? "(нет)" : r.Text + (r.Lang != null ? " <" + r.Lang + ">" : ""))); }
        foreach (var f in a.Where(x => x.EndsWith(".txt"))) foreach (var l in File.ReadAllLines(f).Where(x => x.Contains((char)124))) { var p = l.Split((char)124, 2); await Say(p[0], p[1]); }
        foreach (var f in a.Where(x => x.EndsWith(".wav")))
        {
            Voice.TestWav = f; var lang = Path.GetFileName(f)[..2]; var sw = System.Diagnostics.Stopwatch.StartNew(); var h = await Voice.Listen(lang, r => Log($"  {(r ? "слушает" : "запуск")} {sw.ElapsedMilliseconds} мс"), _ => { }, _ => { });
            Log($"WAV {Path.GetFileName(f)}: {string.Join(" / ", h.Texts)} {h.Error} {sw.ElapsedMilliseconds} мс"); if (h.Texts.Length > 0) { Settings.S.AsstLang = lang; var r = await Commands.Do(h.Texts); Log("  ответ: " + r?.Text); }
        }
        foreach (var n in a.Where(x => x.StartsWith("star="))) { var (s, err) = await Stars.Make(n[5..]); Log($"STAR {n[5..]}: {s?.Name} {err}"); await Task.Delay(6000); if (s != null) Settings.S.Stars.Add(s); }
        if (a.Contains("speak")) { Settings.S.VoiceRate = 1; foreach (var l in new[] { "ru", "ro" }) { var sw = System.Diagnostics.Stopwatch.StartNew(); await Voice.Speak(l == "ru" ? "Привет! Я ваш помощник." : "Bună! Sunt asistentul tău.", l, () => Log($"  голос {l} начал через {sw.ElapsedMilliseconds} мс")); Log($"SPEAK {l} {sw.ElapsedMilliseconds} мс"); } }
        Settings.S.AsstLang = "ru"; Settings.S.Face = Settings.S.Stars.Count > 0 ? "star:" + Settings.S.Stars[0].Id : "cat"; Island.ShotState(true, Pages.Helper); await Task.Delay(1200); Snap(Island.ShellForShot, Path.Combine(dir, "helper.png"), 880, 560);
        var tall = (System.Windows.Controls.ScrollViewer)Pages.Build(Pages.Helper).Item1; var body = (FrameworkElement)tall.Content; tall.Content = null; body.Width = 610; body.Measure(new(610, 4000)); body.Arrange(new(0, 0, 610, body.DesiredSize.Height)); body.UpdateLayout(); Snap(body, Path.Combine(dir, "helper-all.png"), 610, body.DesiredSize.Height);
        Island.ShotState(false, 0); Settings.S.Face = "cat"; await Task.Delay(500); await Assistant.Run("переведи на английский: где находится ближайшая аптека? Мне нужны таблетки от головной боли, и ещё подскажите, до скольки она работает"); await Task.Delay(900); Snap(Island.ShellForShot, Path.Combine(dir, "helper-mini.png"), 880, 170);
    }
    static async Task Shots(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            if (Environment.GetCommandLineArgs().Contains("helper")) { await HelperTest(dir); Exit(); return; }
            if (Environment.GetCommandLineArgs().Contains("friend"))
            {
                var av = Environment.GetCommandLineArgs(); bool A = av.Contains("id=A"); string mine = Path.Combine(dir, A ? "A.txt" : "B.txt"), his = Path.Combine(dir, A ? "B.txt" : "A.txt"); if (!Friends.Ready) Friends.Create(A ? "Аня" : "Боря", A ? "cat" : "panda"); File.WriteAllText(mine, Friends.Pretty(Friends.Id)); Log("код " + Friends.Pretty(Friends.Id));
                async Task<bool> Till(string what, Func<bool> f, int sec = 60) { var sw = System.Diagnostics.Stopwatch.StartNew(); while (!f() && sw.Elapsed.TotalSeconds < sec) await Task.Delay(100); Log($"{(f() ? "ok" : "НЕТ")} {what} {sw.ElapsedMilliseconds} мс"); return f(); }
                await Till("связь", () => Friends.Connected); await Till("код друга", () => File.Exists(his)); Friend F() => Friends.All.FirstOrDefault(); bool second = av.Contains("again");
                if (A) { Log("добавить: " + Friends.Add(File.ReadAllText(his).ToLower())); await Till("дружба", () => F()?.State == "ok"); Friends.Say(F(), "Привет, Боря! Как дела?"); await Till("ответ", () => F().Chat.Any(c => !c.Me)); await Till("доставлено", () => F().Chat[0].Got); Pages.OpenChat(F()); await Task.Delay(1500); Snap(Island.ShellForShot, Path.Combine(dir, "chat.png"), 1170, 760); var m = Friends.Invite(F(), 0); m.Me = 1; Friends.SendMatch(m); await Till("игра принята", () => m.State == "on"); Pages.OpenMatch(m); var b = (ChessGame)Pages.BoardOf(m); foreach (var mv in new[] { "52,36,0", "57,42,0", "62,45,0" }) { Log("ход " + b.Apply(mv)); m.Move(mv); int n = m.Moves.Count; await Till("ход друга", () => m.Moves.Count > n); } await Task.Delay(800); Snap(Island.ShellForShot, Path.Combine(dir, "match.png"), 1170, 760); Log(b.Status); await Till("друг ушёл", () => !F().Online, 30); Friends.Say(F(), "Письмо, пока тебя нет"); Log("отправлено без друга"); await Till("доставлено позже", () => F().Chat[^1].Got, 100); }
                else if (!second) { await Till("запрос", () => F()?.State == "incoming"); Log("от " + F().Name + " " + F().Face); Friends.Accept(F()); await Till("письмо", () => F().Chat.Count > 0); Log("текст: " + F().Chat[0].Text); Friends.Say(F(), "Привет! Всё отлично 👍"); await Till("зовут", () => F().Games.Any(x => x.State == "ask")); await Task.Delay(1500); var m = F().Games[0]; Friends.Answer(m, true); var b = Pages.BoardOf(m); int k = 0; foreach (var mv in new[] { "12,28,0", "1,18,0", "6,21,0" }) { await Till("ход друга", () => m.Moves.Count == k * 2 + 1); Log("цвет " + m.Me + " ход " + b.Apply(mv)); m.Move(mv); k++; } await Task.Delay(5000); Log("ухожу"); }
                else { await Till("письмо после входа", () => F().Chat.Any(c => c.Text.Contains("пока тебя нет"))); Log($"друг {F().Name} сообщений {F().Chat.Count} партий {F().Games.Count} ходов {F().Games.FirstOrDefault()?.Moves.Count}"); await Task.Delay(3000); }
                Exit(); return;
            }
            if (Environment.GetCommandLineArgs().Contains("winrt"))
            {
                await Task.Delay(4000); Log($"музыка: есть {Media.Has}, плееров {Media.Players.Count}, обложка {Media.Cover != null}, длина {Media.Duration > 0}"); Log(await Voice.TestLocal()); var img = Environment.GetCommandLineArgs().FirstOrDefault(a => a.EndsWith(".png") || a.EndsWith(".jpg")); if (img != null) Log("лицо: " + (await Stars.FindFaceAt(File.ReadAllBytes(img)))); Log("калькулятор: " + (2 * 3)); Log("текст: " + await Typist.Dry("превет как дила", "ru")); var (t, n) = await Typist.Grammar("Он пошли домой"); Log($"проверка сайтом: {n}"); Log("ошибок нет"); Exit(); return;
            }
            if (Environment.GetCommandLineArgs().Contains("start"))
            {
                await Apps.Load(); Log("программ " + Apps.List.Count); async Task S_(string n, string pg, string tx = "", int ms = 1500) { var e = Launch.ForShot(pg, tx); await Task.Delay(ms); Snap(e, Path.Combine(dir, n + ".png"), 670, 720); if (pg == "find") Log($"[{tx}] " + Launch.HitsForTest); } await S_("s-home", "home", "", 14000); await S_("s-home", "home", "", 3000); await S_("s-all", "all", "", 16000); await S_("s-letters", "letters"); foreach (var (t, n) in new[] { ("хром", "s-f1"), ("блютуз", "s-f2"), ("12*7+15%", "s-f3"), ("калк", "s-f4"), ("телега", "s-f5"), ("загрузки", "s-fa"), ("телеграм", "s-fb"), ("отчет", "s-f6"), ("снег", "s-f7"), ("2026", "s-f8"), ("(2+3)*4", "s-f9") }) await S_(n, "find", t, 4500); Exit(); return;
            }
            if (Environment.GetCommandLineArgs().Contains("v23"))
            {
                await Apps.Load(); var S = Settings.S; void One(FrameworkElement e, string n, double w, double h) { var b = new System.Windows.Controls.Border { Child = e, Background = Ui.B("#35506E"), Padding = new(12) }; b.Measure(new(w, h)); b.Arrange(new(0, 0, w, h)); b.UpdateLayout(); Snap(b, Path.Combine(dir, n + ".png"), w, h); } void Shot(string n) => Snap(Island.ShellForShot, Path.Combine(dir, n + ".png"), 1170, 760);
                foreach (var u in new[] { "https://www.youtube.com/watch?list=PL1&v=aqz-KE-bpKQ&t=5s", "youtu.be/aqz-KE-bpKQ?si=1", "youtube.com/shorts/aqz-KE-bpKQ", "tiktok.com/@scout2015/video/6718335390845095173?lang=ru", "tiktok.com/foryou", "vk.com/video-123_456", "vkvideo.ru/video-123_456?pl=1", "vk.com/video?z=video12_34%2Fpl", "vk.com/clip-5_6", "rutube.ru/video/0123456789abcdef0123456789abcdef/?r=1", "ok.ru/video/123456", "twitch.tv/videos/99", "www.twitch.tv/somebody", "twitch.tv/directory", "vimeo.com/76979871", "netflix.com/watch/1" }) Log("адрес " + u + " → " + (Pip.Embed(u, 65) ?? "нельзя"));
                string D(DateTime? d) => d?.ToString("dd.MM.yyyy HH:mm") ?? "нет"; Log($"даты: 25.12→{D(Timers.When("25.12", "18:30"))}; 1.1→{D(Timers.When("1.1", ""))}; 29.02→{D(Timers.When("29.02", ""))}; 25.12.2027→{D(Timers.When("25.12.2027", ""))}; 1.1.2020→{D(Timers.When("1.1.2020", ""))}; время 7:05→{D(Timers.When("", "7:05"))}; чушь→{D(Timers.When("завтра", ""))}");
                S.Timers.Clear(); S.Timers.Add(new() { Name = "День рождения", ToDate = true, End = DateTime.Now.AddDays(44.3) }); S.Timers.Add(new() { Name = "Пицца", End = DateTime.Now.AddSeconds(754), Total = 754 }); S.Timers.Add(new() { Name = "Секунда", End = DateTime.Now.AddSeconds(-1), Total = 1 }); Timers.Check(); Log("сработал: " + S.Timers[2].Done);
                var (tv, tu) = Timers.Widget(); tu(); One(tv, "timer", 300, 420); var plus = ((System.Windows.Controls.StackPanel)tv).Children.OfType<System.Windows.Controls.Border>().Last(); plus.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.InputManager.Current.PrimaryMouseDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent }); ((System.Windows.Controls.Border)System.Windows.Media.VisualTreeHelper.GetParent(tv)).Child = null; One(tv, "timer2", 300, 560);
                var (fv, fu) = WidgetsPlus.Face(); fu(); One(fv, "face", 240, 240); var (cv, cu) = WidgetsPlus.ClockVideo(); cu(); One(cv, "clock", 380, 230); var (gv, _) = WidgetsPlus.Gif(); One(gv, "gif", 270, 190); foreach (var t in new[] { .2, 1.3 }) One(LaunchFx.ForShot(t), "fx" + t.ToString(CultureInfo.InvariantCulture), 324, 324);
                var n1 = Toasts.Parse("38833FF26BA1D.UnigramPreview_g9c9v27vpyspw!App", "<toast launch=\"chat_id=1&amp;session=0\"><visual><binding template=\"ToastGeneric\"><text>Канал</text><text>Новый   пост\nв канале</text><text placement=\"attribution\">сайт</text></binding></visual></toast>"); Log($"сообщение: {n1.App} | {n1.From} | {n1.Text} | {n1.Launch} | длинное {n1.Long}"); Log("служебное: " + (Toasts.Parse("Windows.Defender.SecurityCenter", "<toast/>") == null)); Log("кто отвечает за веб-телеграм: " + (Apps.List.FirstOrDefault(a => a.Id.StartsWith("Chrome._crx")) is { } crx ? Toasts.Clsid(crx.Id)?.ToString() ?? "нет" : "программы нет"));
                foreach (var (what, txt) in new[] { ("англ", "The quick brown fox jumps over the lazy dog. It was not in the house with you."), ("рус", "Съешь ещё этих мягких французских булок, да выпей чаю") }) { using var bm = new System.Drawing.Bitmap(620, 60); using (var g = System.Drawing.Graphics.FromImage(bm)) { g.Clear(System.Drawing.Color.FromArgb(30, 32, 44)); g.DrawString(txt, new System.Drawing.Font("Segoe UI", 11), System.Drawing.Brushes.White, 6, 18); } Log($"чтение {what}: {await ScreenText.Read(bm)}"); }
                Log("перевод: " + await Commands.Translate("Good morning, how are you?", "Autodetect", "ru")); Log("ответ Claude: " + Ai.Parse("claude", "{\"stop_reason\":\"end_turn\",\"content\":[{\"type\":\"thinking\",\"thinking\":\"\"},{\"type\":\"text\",\"text\":\"Привет\"}]}", out _) + ", отказ: " + (Ai.Parse("claude", "{\"stop_reason\":\"refusal\",\"content\":[]}", out var rf) == null && rf) + ", другие: " + Ai.Parse("openai", "{\"choices\":[{\"message\":{\"content\":\"Ок\"}}]}", out _));
                Ai.Key = "sk-ant-test-not-real"; Log($"ключ: сервис {S.AiKind}, в файле открыто {S.AiKey.Contains("test")}, читается {Ai.Key == "sk-ant-test-not-real"}"); var (at, ae) = await Ai.Ask("проверка", false); Log($"чужой ключ: {at ?? ae}");
                Island.ShotState(true, Pages.Helper); await Task.Delay(900); Shot("helper"); Ai.Key = ""; Island.ShotState(true, 7); await Task.Delay(900); Shot("settings"); Island.ShotState(true, 3); await Task.Delay(700); Shot("widgets"); S.PhoneOn = true; Phone.Start(); Phone.Share([Environment.ProcessPath]); Island.ShotState(true, Pages.Remote); await Task.Delay(1500); Shot("phone"); Log("ошибок нет"); Exit(); return;
            }
            if (Environment.GetCommandLineArgs().Contains("v20"))
            {
                await Apps.Load(); var S = Settings.S; void Shot(string n) => Snap(Island.ShellForShot, Path.Combine(dir, n + ".png"), 1170, 760); void One(FrameworkElement e, string n, double w, double h) { e.Measure(new(w, h)); e.Arrange(new(0, 0, w, h)); e.UpdateLayout(); Snap(e, Path.Combine(dir, n + ".png"), w, h); }
                Island.ShotState(true, Pages.Home); await Task.Delay(3500); Shot("home"); Island.ShotState(true, Pages.People); await Task.Delay(700); Shot("people0"); S.PhoneOn = true; Phone.Start(); Island.ShotState(true, Pages.Remote); await Task.Delay(2500); Shot("phone"); Log("PHONE " + Phone.Url("127.0.0.1")); Log("ADDR " + Phone.Address()); var q = new QrView(400); q.Set("http://192.168.100.64:47620/0123456789abcdef01234567/"); One(q, "qr", 400, 400); var q2 = new QrView(400); q2.Set("Привет!"); One(q2, "qr2", 400, 400); var q3 = new QrView(500); q3.Set("https://example.com/" + new string((char)120, 70)); One(q3, "qr3", 500, 500);
                Island.ShotState(true, Pages.Bar_); await Task.Delay(600); Shot("bar"); var sw = System.Diagnostics.Stopwatch.StartNew(); var dv = await DockBar.ForShot(); Log("панель собрана " + sw.ElapsedMilliseconds + " мс"); One(dv, "dock", 1300, 160); Pages.OpenGame(-1); Island.ShotState(true, Pages.Play); await Task.Delay(700); Shot("hub");
                foreach (int g in new[] { 5, 6, 7, 8, 9 }) { Pages.OpenGame(g); await Task.Delay(500); var game = Pages.GameForTest(g); if (game is Arcade a) { var rnd = new Random(3); try { sw.Restart(); a.Simulate(g == 5 ? 60 : 45, t => a.Bot(t, rnd)); Log($"{a.Title}: {a.Status} за {sw.ElapsedMilliseconds} мс"); } catch (Exception e) { Log(a.Title + " ОШИБКА " + e); } } await Task.Delay(400); Shot("g" + g); }
                var fb = new int[42]; int Fight(int l1, int l2) { fb = new int[42]; int s = 1; for (int n = 0; n < 42; n++) { int c = FourGame.Brain(fb, s, s > 0 ? l1 : l2, () => false), row = 5; while (fb[row * 7 + c] != 0) row--; fb[row * 7 + c] = s; if (FourGame.Win(fb, c, row) != null) return s; s = -s; } return 0; } Log("4 в ряд средний первым против лёгкого: " + await Task.Run(() => Fight(1, 0)) + ", вторым: " + await Task.Run(() => Fight(0, 1)));
                await Task.Delay(TimeSpan.FromSeconds(int.TryParse(Environment.GetCommandLineArgs().Last(), out var w8) ? w8 : 1)); Exit(); return;
            }
            if (Environment.GetCommandLineArgs().Contains("words"))
            {
                await Task.Delay(4000); int ok = 0, miss = 0, wrong = 0; var file = Environment.GetCommandLineArgs().First(a => a.EndsWith(".txt")); foreach (var l in File.ReadAllLines(file).Where(l => l.Contains('=')))
                { var p = l.Split('='); var res = await Typist.Dry(p[0], p[0].Any(c => c is >= 'a' and <= 'z') ? "en" : "ru"); var got = res[..res.LastIndexOf("  (")]; string N(string s) => s.Replace('ё', 'е'); if (N(got) == N(p[1])) ok++; else if (got == p[0]) { miss++; Log($"ПРОПУСК {p[0]} (надо {p[1]}) {await Typist.Why(p[0])}"); } else { wrong++; Log($"НЕ ТО {p[0]} => {got} (надо {p[1]}) {await Typist.Why(p[0])}"); } }
                Log($"верно {ok}, пропущено {miss}, неверно {wrong}"); Exit(); return;
            }            if (Environment.GetCommandLineArgs().Contains("box"))
            {
                [System.Runtime.InteropServices.DllImport("user32.dll")] static extern void keybd_event(byte k, byte s, uint f, IntPtr e); [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr ActivateKeyboardLayout(IntPtr h, uint f);
                Typist.Start(true); await Task.Delay(9000); Island.ShotState(true, Pages.Text); await Task.Delay(900); Island.Activate(); IEnumerable<System.Windows.Controls.TextBox> All(DependencyObject d) { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) { var c = VisualTreeHelper.GetChild(d, i); if (c is System.Windows.Controls.TextBox t) yield return t; else foreach (var x in All(c)) yield return x; } } var box = All(Island.ShellForShot).First(x => x.AcceptsReturn); System.Windows.Input.Keyboard.Focus(box); await Task.Delay(300);
                foreach (var s in new[] { "GHBDTN", "GHBDTN RFR LTKF " }) { box.Text = ""; ActivateKeyboardLayout(0x4090409, 0); await Task.Delay(300); foreach (var c in s) { if (!box.IsKeyboardFocused) { Log("фокус ушёл"); break; } keybd_event((byte)c, 0, 0, 0); keybd_event((byte)c, 0, 2, 0); await Task.Delay(50); } await Task.Delay(1800); Log($"свой ящик <{s}> => [{box.Text}] {Typist.State}"); }
                Pages.OpenGame(0); await Task.Delay(900); IEnumerable<Game> Find(DependencyObject d) { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) { var c = VisualTreeHelper.GetChild(d, i); if (c is Game g) yield return g; else foreach (var x in Find(c)) yield return x; } } var game = Find(Island.ShellForShot).First(); var press = typeof(Game).GetMethod("Press", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance); void Tap(int sq) => press.Invoke(game, [new Point(sq % 8 * 50 + 25, sq / 8 * 50 + 25)]);
                Tap(52); Tap(36); Log("шахматы: " + game.Status); await Task.Delay(3500); Log("шахматы: " + game.Status); Snap(Island.ShellForShot, Path.Combine(dir, "chess.png"), 1170, 760); Pages.OpenGame(1); await Task.Delay(500); game = Find(Island.ShellForShot).First(); Tap(40); Tap(33); await Task.Delay(3500); Log("шашки: " + game.Status); Snap(Island.ShellForShot, Path.Combine(dir, "checkers.png"), 1170, 760);
                Pages.OpenGame(3); await Task.Delay(400); game = Find(Island.ShellForShot).First(); press.Invoke(game, [new Point(200, 200)]); game.InvalidateVisual(); await Task.Delay(400); Snap(Island.ShellForShot, Path.Combine(dir, "mines.png"), 1170, 760);
                foreach (var (g, keys) in new[] { (2, new byte[] { 0x25, 0x26, 0x27, 0x28, 0x25, 0x26 }), (4, new byte[] { 0x20, 0x26 }) }) { Pages.OpenGame(g); await Task.Delay(500); Island.Activate(); game = Find(Island.ShellForShot).First(); System.Windows.Input.Keyboard.Focus(game); foreach (var k in keys) { if (!game.IsKeyboardFocused) { Log("фокус ушёл"); break; } keybd_event(k, 0, 1, 0); keybd_event(k, 0, 3, 0); await Task.Delay(260); } await Task.Delay(400); Log($"{game.Title}: {game.Status}, торопится {Pages.GameHurry}"); Snap(Island.ShellForShot, Path.Combine(dir, $"live{g}.png"), 1170, 760); }
                Exit(); return;
            }
            if (Environment.GetCommandLineArgs().Contains("games"))
            {
                foreach (var (fen, want) in new (string, long[])[] { ("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq -", [20, 400, 8902, 197281]), ("r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq -", [48, 2039, 97862]), ("8/2p5/3p4/KP5r/1R3p1k/8/4P1P1/8 w - -", [14, 191, 2812, 43238]), ("r3k2r/Pppp1ppp/1b3nbN/nP6/BBP1P3/q4N2/Pp1P2PP/R2Q1RK1 w kq -", [6, 264, 9467]) }) Log("perft " + string.Join(" ", want.Select((w, i) => new ChessPos(fen).Perft(i + 1) is var n && n == w ? "ok" : $"ПЛОХО {n}/{w}")));
                foreach (var (fen, name) in new[] { ("6k1/5ppp/8/8/8/8/8/R5K1 w - -", "мат a1a8"), ("r1bqkb1r/pppp1ppp/2n2n2/4p2Q/2B1P3/8/PPPP1PPP/RNB1K1NR w KQkq -", "мат h5f7"), ("4k3/8/8/3q4/8/2N5/8/4K3 w - -", "взять c3d5") }) { var p = new ChessPos(fen); var br = new ChessBrain(p, () => false); var m = br.Best(2, _ => 0); Log($"{name}: {(char)(97 + m.From % 8)}{8 - m.From / 8}{(char)(97 + m.To % 8)}{8 - m.To / 8} глубина {br.Depth}"); }
                string Match(int a, int b) { var p = new ChessPos(); int n = 0; for (; n < 90; n++) { var l = p.Legal(); if (l.Count == 0) return (p.Check ? p.Side < 0 ? "белые" : "чёрные" : "пат") + $" за {n}"; if (p.Bare) return "ничья"; p.Make(new ChessBrain(p.Copy(), () => false).Best(p.Side > 0 ? a : b, _ => 0)); } return $"не закончили, перевес {p.Eval() * p.Side}"; } Log("шахматы средний против лёгкого: " + await Task.Run(() => Match(1, 0)));
                var dp = new DraughtPos(); long DP(DraughtPos p, int d) => d == 0 ? 1 : p.Moves().Sum(m => DP(p.After(m), d - 1)); Log("шашки счёт " + string.Join(" ", Enumerable.Range(1, 7).Select(d => DP(dp, d)))); int turn = 0; for (; turn < 160 && dp.Moves().Count > 0 && dp.Quiet < 30; turn++) dp = dp.After(await Task.Run(() => dp.Best(dp.Side > 0 ? 1 : 0, () => false))); Log($"шашки: ходов {turn}, белых {dp.B.Count(x => x > 0)}, чёрных {dp.B.Count(x => x < 0)}");
                for (int g = -1; g < 5; g++) { Pages.OpenGame(g); Island.ShotState(true, Pages.Play); await Task.Delay(1200); Snap(Island.ShellForShot, Path.Combine(dir, $"game{g + 1}.png"), 1170, 760); } Island.ShotState(true, Pages.Text); await Task.Delay(900); Snap(Island.ShellForShot, Path.Combine(dir, "text.png"), 1170, 760); Log("готово"); Exit(); return;
            }
            if (Environment.GetCommandLineArgs().Contains("v16"))
            {
                var S = Settings.S; S.TypeKeep.Clear(); await Task.Delay(3000); foreach (var f in Environment.GetCommandLineArgs().Where(x => x.EndsWith(".txt"))) foreach (var l in File.ReadAllLines(f).Where(x => x.Contains((char)124))) { var p = l.Split((char)124, 2); Log($"[{p[0]}] {p[1]}  =>  {await Typist.Dry(p[1], p[0])}"); }
                var (gt, gn) = await Typist.Grammar("Я думаю что завтра будет хорошая погода и мы пойдем гулять потомучто выходной"); Log($"грамматика {gn}: {gt}");
                var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(Glass.Render(300, 300, 400, 260, 20, Ui.C("#6CB8FF")) ?? new RenderTargetBitmap(400, 260, 96, 96, PixelFormats.Pbgra32))); var ms = new MemoryStream(); enc.Save(ms);
                Clips.Add(new() { Text = "Купить хлеб, молоко и мандарины", Hash = "1", From = "Telegram" }); Clips.Add(new() { Kind = ClipKind.Link, Text = "https://ru.wikipedia.org/wiki/Новый_год", Hash = "2", From = "chrome" }); Clips.Add(new() { Kind = ClipKind.Files, Text = "Отчёт.docx", Files = [@"C:\Отчёт.docx"], Hash = "3", From = "explorer", Pin = true }); var pic = Clips.Picture(ms.ToArray()); pic.From = "mspaint"; Clips.Add(pic);
                void Save(string n, BitmapSource b) { if (b == null) { Log("стекло: нет картинки " + n); return; } var e2 = new PngBitmapEncoder(); e2.Frames.Add(BitmapFrame.Create(b)); using var f2 = File.Create(Path.Combine(dir, n)); e2.Save(f2); }
                var sw = System.Diagnostics.Stopwatch.StartNew(); foreach (var (n, c) in new[] { ("dark", null), ("blue", "#3D7BFF"), ("pink", "#FF5CA8"), ("green", "#5CE07A") }) Save($"glass-{n}.png", Glass.Render(200, 200, 320, 180, 22, Glass.Tint(c))); Log($"стекло 4 шт: {sw.ElapsedMilliseconds} мс");
                foreach (var i in new[] { 4, 9, 10 }) { if (i == 4) { S.GlassIsland = S.GlassWidgets = true; S.IslandColor = "#8E6CFF"; S.WidgetColor = "#2EDDC8"; Glass.Apply(); } Island.ShotState(true, i); await Task.Delay(2500); Snap(Island.ShellForShot, Path.Combine(dir, $"page{i}.png"), 880, 600); }
                Island.ShotState(false, 0); await Task.Delay(700); Snap(Island.ShellForShot, Path.Combine(dir, "mini.png"), 880, 130); await Task.Delay(TimeSpan.FromSeconds(int.Parse(Environment.GetCommandLineArgs().Last()))); Exit(); return;
            }
            if (Environment.GetCommandLineArgs().Contains("v15ui"))
            {
                await Task.Delay(4000); Log(await Island.MouseTest()); foreach (var i in new[] { 0, 8 }) { Island.ShotState(true, i); await Task.Delay(3500); Snap(Island.ShellForShot, Path.Combine(dir, $"page{i}.png"), 880, 560); }
                Exit(); return;
            }
            if (Environment.GetCommandLineArgs().Contains("v15"))
            {
                var S = Settings.S; S.PileMax = 90; S.FallSpeed = 1; S.GarTop = S.GarSides = true; S.Perf = 3; await Task.Delay(3000); foreach (var d in AudioOut.All()) Log("звук: " + d);
                foreach (var (rate, line) in new[] { (2, false), (1, false), (2, true) })
                {
                    S.SnowRate = rate; S.PileShape = line ? 4 : 0; if (line) S.PileLine = Enumerable.Range(0, LineForm.Parts + 1).Select(i => (int)(230 + 130 * Math.Sin(i * .05))).ToArray(); Fx.Melt();
                    for (int k = 0; k < 2; k++) { await Task.Delay(k == 0 ? 15000 : 30000); Fx.Shot(dir); File.Move(Path.Combine(dir, "fx-snow.png"), Path.Combine(dir, $"snow{rate}{(line ? "L" : "")}-{k}.png"), true); }
                }
                foreach (var r in new[] { new System.Drawing.Rectangle(0, 0, 1366, 768), new(0, 0, 2560, 1440), Scr.Bounds }) { Scr.Fake = r; CheckScreen(); await Task.Delay(1500); Log($"экран {r.Width}: эффекты {Fx.Area}; {Island.Where}"); Fx.Shot(dir); File.Move(Path.Combine(dir, "fx-snow.png"), Path.Combine(dir, $"screen{r.Width}.png"), true); }
                Scr.Fake = null; Island.ShotState(false, 0); Log("центр: " + Island.Where); S.IslandX = .95; S.IslandY = 600; Island.ApplyLook(); await Task.Delay(400); Log("сдвинут: " + Island.Where); Island.ShotState(true, 0); await Task.Delay(900); Log("раскрыт: " + Island.Where); Island.ShotState(false, 0); await Task.Delay(700); Island.MoveHome();
                Island.SetHidden(true); await Task.Delay(700); Log("скрыт: " + Island.Where); Snap(Island.ShellForShot, Path.Combine(dir, "notch.png"), 880, 40); Island.SetHidden(false); await Task.Delay(700); Log("показан: " + Island.Where);
                var mn = Island.MenuForShot; await Task.Delay(500); Snap(mn, Path.Combine(dir, "menu.png"), 210, 210); Island.CloseForShot();
                foreach (var i in new[] { 0, 8 }) { Island.ShotState(true, i); await Task.Delay(1200); Snap(Island.ShellForShot, Path.Combine(dir, $"page{i}.png"), 880, 560); }
                Exit(); return;
            }
            if (Environment.GetCommandLineArgs().Contains("grow"))
            {
                // Как куча сама растёт до линии и до краёв экрана
                Settings.S.PileLine = Enumerable.Range(0, LineForm.Parts + 1).Select(i => i is < 40 or > 220 ? 0 : (int)(330 + 220 * Math.Sin(i * .055))).ToArray(); Settings.S.SnowRate = 2; Settings.S.FallSpeed = 3; Settings.S.AutoClean = Settings.S.WindAuto = false;
                foreach (var (n, sh) in new[] { (3, 4), (0, 5) })
                {
                    Settings.S.Season = n; Settings.S.PileShape = sh; Fx.Melt();
                    for (int k = 0; k < 3; k++) { await Task.Delay(k == 0 ? 12000 : 25000); Fx.Shot(dir); File.Move(Path.Combine(dir, "fx-snow.png"), Path.Combine(dir, $"grow{sh}-{k}.png"), true); }
                }
                Exit(); return;
            }
            if (Environment.GetCommandLineArgs().Contains("seasons"))
            {
                await Task.Delay(5000); foreach (var i in new[] { 3, 4, 7 }) { Settings.S.Season = i == 4 ? 3 : 0; Island.ShotState(true, i); await Task.Delay(700); if (i == 3) { Island.Preview(Widgets.Catalog[7]); await Task.Delay(900); } Snap(Island.ShellForShot, Path.Combine(dir, $"page{i}.png"), 880, 768); }
                Island.ShotState(false, 0);
                foreach (var (n, sh) in new[] { (1, 1), (2, 3), (3, 2), (0, 1) })
                {
                    Settings.S.Season = n; Settings.S.PileShape = sh; Settings.S.PileMax = 150; Settings.S.GarTop = n == 0; await Task.Delay(700); for (int k = 0; k < 6; k++) Fx.Pour(); await Task.Delay(1500);
                    void Shot(string name) { Fx.Shot(dir); File.Move(Path.Combine(dir, "fx-snow.png"), Path.Combine(dir, name + n + ".png"), true); }
                    Shot("pile"); Fx.Tractor(); await Task.Delay(5000); Shot("clean"); if (n > 0) { Fx.Wind(); await Task.Delay(1900); Shot("wind"); }
                }
                Exit(); return;
            }
            await Task.Delay(7000); Snap(Island.ShellForShot, Path.Combine(dir, "mini.png"), 880, 130);
            for (int i = 0; i < 8; i++) { Island.ShotState(true, i); await Task.Delay(900); Snap(Island.ShellForShot, Path.Combine(dir, $"page{i}.png"), 880, 560); }
            Island.ShotState(false, 0); foreach (var c in Widgets.Catalog) Widgets.Open(c.Id); await Task.Delay(2500);
            var sheet = new System.Windows.Controls.WrapPanel { Width = 1300 }; foreach (var w in Widgets.All) { var r = new RenderTargetBitmap((int)Math.Max(1, w.ActualWidth), (int)Math.Max(1, w.ActualHeight), 96, 96, PixelFormats.Pbgra32); r.Render(w.Box); sheet.Children.Add(new System.Windows.Controls.Image { Source = r, Stretch = Stretch.None, Margin = new(8) }); }
            sheet.Measure(new(1300, 1400)); sheet.Arrange(new(0, 0, 1300, 1000)); sheet.UpdateLayout(); Snap(sheet, Path.Combine(dir, "widgets.png"), 1300, 1000);
            foreach (var (id, _) in LiveScene.Names) { var s = new LiveScene(id) { Width = 640, Height = 360 }; s.Measure(new(640, 360)); s.Arrange(new(0, 0, 640, 360)); s.UpdateLayout(); Snap(s, Path.Combine(dir, $"scene-{id}.png"), 640, 360); }
            Fx.Pour(); Fx.Snowman(); Fx.Snowman(); Fx.Snowman(); await Task.Delay(2500); Fx.Tractor(); await Task.Delay(3500); Fx.Shot(dir); File.Move(Path.Combine(dir, "fx-snow.png"), Path.Combine(dir, "fx-tractor.png"), true); await Task.Delay(7000); Settings.S.GarTop = Settings.S.GarSides = Settings.S.GarBottom = true; Fx.SculptTest(); await Task.Delay(1500); Fx.Shot(dir); Fx.SetSculpt(false); Settings.S.GarTop = Settings.S.GarSides = Settings.S.GarBottom = false; File.Copy(Path.Combine(dir, "fx-snow.png"), Path.Combine(dir, "fx-sculpt.png"), true); Settings.S.FireSound = false; Fx.Fireworks(9, false, false); await Task.Delay(5500); Fx.Shot(dir); await Task.Delay(4500); Settings.S.FireSound = true; foreach (var c in Widgets.Catalog) Widgets.Close(c.Id); await Task.Delay(300);
        }
        catch (Exception e) { Log("shots: " + e); }
        Exit();
    }
}
