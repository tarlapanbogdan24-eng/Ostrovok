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
    public static Island Island; public static bool Exiting; static F.NotifyIcon tray; static Application app; static int tick; static bool plugged; static bool shots; public static bool Shots_ => shots;

    public static void Log(string s) { try { var f = Path.Combine(Settings.Dir, "log.txt"); if (File.Exists(f) && new FileInfo(f).Length > 200_000) File.Delete(f); File.AppendAllText(f, $"{DateTime.Now:dd.MM HH:mm:ss} {s}\n"); } catch { } }

    [STAThread]
    static void Main(string[] args)
    {
        var test = args.Length > 0 && args[0] is "--shots" or "--test" ? ".Test" : ""; testing = test != ""; // проверочная копия не мешает обычной
        var one = new Mutex(true, "Ostrovok.Single" + test, out var first); for (int i = 0; !first && i < 60 && args.Contains("--restart"); i++) { one.Dispose(); Thread.Sleep(250); one = new Mutex(true, "Ostrovok.Single" + test, out first); } /* при перезапуске ждём, пока закроется прошлая копия */ using var keep = one; using var wake = new EventWaitHandle(false, EventResetMode.AutoReset, "Ostrovok.Wake" + test);
        if (!first) { wake.Set(); return; } // уже запущен: просто откроем меню
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log("fatal: " + e.ExceptionObject);
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher)); // иначе await до запуска окна продолжится в чужом потоке
        foreach (var old in Directory.GetFiles(AppContext.BaseDirectory, "*.old")) try { File.Delete(old); } catch { } // остатки прошлой версии после обновления
        Settings.Load(); app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; app.DispatcherUnhandledException += (_, e) => { Log("ui: " + e.Exception); e.Handled = true; };
        app.Resources.Add(typeof(System.Windows.Controls.Primitives.ScrollBar), XamlReader.Parse(Ui.ScrollStyle)); app.SessionEnding += (_, _) => Settings.SaveNow();
        if (args.Length > 1 && args[0] == "--fire-in") NewYear.Test = DateTime.Now.AddSeconds(int.Parse(args[1])); shots = args.Length > 1 && args[0] == "--shots"; ApplyColors(); Pc.Start(); Media.Start(); Weather.Start(); Fx.Start();
        Island = new Island(); Island.Show(); _ = Apps.Load(); Widgets.OpenSaved(); Walls.Start(); Tray(); plugged = Plugged;
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) }; t.Tick += (_, _) => Tick(); t.Start();
        var tabs = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) }; tabs.Tick += (_, _) => CheckTabs(); tabs.Start();
        ThreadPool.RegisterWaitForSingleObject(wake, (_, _) => app.Dispatcher.BeginInvoke(() => Island.Expand(0)), null, -1, false);
        if (testing && args.Contains("again")) Island.Dispatcher.BeginInvoke(async () => { await Task.Delay(2000); Restart(); });
        testGuard = testing && args.Contains("guard");
        if (testing && args.Contains("ask")) Island.Dispatcher.BeginInvoke(async () => { await Task.Delay(3000); Assistant.Toggle(); });
        if (testing && args.Contains("line")) Island.Dispatcher.BeginInvoke(async () => { await Task.Delay(2000); Pages.DrawLine(); });
        if (shots) _ = Shots(args[1]); else if (Settings.S.City == null) Island.Dispatcher.BeginInvoke(async () => { await Task.Delay(1500); Island.Flash("Привет! Наведите сюда мышь", null, 9); });
        app.Run();
    }

    static bool Plugged => F.SystemInformation.PowerStatus.PowerLineStatus == F.PowerLineStatus.Online;

    /// <summary>Пока помощник слушает или отвечает, остров виден даже поверх вкладок и полного экрана.</summary>
    public static void ShowForAssistant() { if (!Assistant.Testing) Island.UpdateHidden(); if (!Fx.FireOn && !Fx.Drawing) { hideFull = hideTabs = false; Island.SetGone(false); } }
    static bool hideFull, hideTabs, testing, wasInApp, testGuard;
    /// <summary>Уступает место вкладкам браузера, как только на них навели мышь.</summary>
    static void CheckTabs()
    {
        bool v = Settings.S.HideAtTabs && Island.Top < 40 && !Assistant.Busy && !shots && !Island.Expanded && !(!hideTabs && Island.Hovered) && Native.OverBrowserTabs(hideTabs);
        if (v == hideTabs) return; hideTabs = v; if (testing) Log("tabs " + v); Island.SetGone(hideFull || hideTabs);
    }

    // ---------- экран ----------
    static string screen;
    /// <summary>Каждые 15 секунд и сразу после смены экрана сверяет размеры и всё переставляет.</summary>
    public static void CheckScreen(bool force = false)
    {
        var key = Scr.Bounds + " " + Scr.Work; bool moved = key != screen, stale = Fx.Area != Scr.Bounds && !Fx.Area.IsEmpty; if (!force && !moved && !stale) return; if (screen != null) Log($"экран: {key}, эффекты: {Fx.Area}"); screen = key;
        Island.ApplyLook(); if (stale || force) Fx.Rebuild(); Widgets.ScreenChanged(); if (!shots) Walls.Reattach();
    }
    static async void ScreenSoon() { await Task.Delay(900); CheckScreen(); await Task.Delay(3000); CheckScreen(); }
    public static void DisplayChanged() => ScreenSoon();
    /// <summary>Закрывает программу и открывает её снова.</summary>
    public static void Restart() { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath, testing ? "--test --restart" : "--restart") { UseShellExecute = false }); Exit(); } catch (Exception e) { Log("restart: " + e.Message); } }

    static void Tick()
    {
        tick++; if (tick % 75 == 1) CheckScreen(); Media.Guard(Settings.S.PauseForMic && (Pc.Mic || Assistant.Talking || (testGuard && tick is > 60 and < 110))); Assistant.Tick(); if (tick % 5 == 0) Voice.Tick(); Fx.InApp = !shots && Native.InApp(); if (testing && Fx.InApp != wasInApp) { wasInApp = Fx.InApp; Log("in app " + wasInApp); } Fx.Preview = Island.Expanded && Island.Page == 4;
        if (tick % 5 == 0)
        {
            Fx.Fullscreen = !shots && Native.ForegroundIsFullscreen(); bool soon = Settings.S.FireAuto && (NewYear.FireAt - DateTime.Now).TotalSeconds is > 0 and < 60; bool hide = Fx.FireOn || Fx.Drawing || (Fx.Fullscreen && Settings.S.HideFullscreen && !soon && !Assistant.Busy);
            hideFull = hide; Island.SetGone(hideFull || hideTabs); Walls.Tick(); if (tick % 15 == 0) Island.KeepOnTop();
            if (FocusTimer.Check()) Island.Flash("Время вышло!", null, 12);
            bool p = Plugged; if (p != plugged) { plugged = p; Island.Flash($"{(p ? "Зарядка подключена" : "Работа от батареи")}, {F.SystemInformation.PowerStatus.BatteryLifePercent * 100:0}%", null, 4); }
        }
        if (Settings.S.FireAuto)
        {
            var at = NewYear.FireAt; var now = DateTime.Now; var key = at.ToString(NewYear.Test == null ? "yyyyMMddHH" : "HHmmss");
            if (now >= at && now < at.AddMinutes(2) && Settings.S.FireDone != key) { Settings.S.FireDone = key; Settings.Save(); Island.Collapse(); Fx.Fireworks(60, false); }
        }
        if (Island.IsVisible) Island.Tick(); if (tick % 5 == 0 || (tick % 2 == 0 && Widgets.IsOpen("lyrics"))) Widgets.Tick();
    }

    public static void ApplyColors() { try { Ui.Accent.Color = Ui.C(Settings.S.Accent); } catch { } var c = Ui.C("#101218"); c.A = (byte)(255 * Math.Clamp(Settings.S.WidgetOpacity, .05, 1)); Ui.WidgetBg.Color = c; }
    public static void ApplyPerf() { Island.ApplyLook(); Walls.Tick(); }
    public static void ExplorerRestarted() => app.Dispatcher.BeginInvoke(async () => { await Task.Delay(2500); tray.Visible = false; tray.Visible = true; Widgets.Reopen(); Walls.Reattach(); });

    static void Tray()
    {
        var ico = Application.GetResourceStream(new Uri("pack://application:,,,/app.ico")).Stream; tray = new() { Icon = new(ico), Text = "Островок", Visible = true, ContextMenuStrip = new() }; var m = tray.ContextMenuStrip.Items;
        void Ui_(Action a) => app.Dispatcher.BeginInvoke(a);
        m.Add("Говорить с помощником", null, (_, _) => Ui_(Assistant.Toggle)); m.Add("Показать или скрыть остров", null, (_, _) => Ui_(() => Island.SetHidden(!Settings.S.IslandHidden))); m.Add("Открыть остров", null, (_, _) => Ui_(() => Island.Expand(0))); m.Add("Настройки", null, (_, _) => Ui_(() => Island.Expand(7))); m.Add(new F.ToolStripSeparator());
        m.Add("Убрать снег или листья", null, (_, _) => Fx.Tractor()); m.Add("Закончить лепку", null, (_, _) => Fx.SetSculpt(false)); m.Add(new F.ToolStripSeparator()); m.Add("Перезапустить", null, (_, _) => Ui_(Restart)); m.Add("Закрыть Островок", null, (_, _) => Ui_(Exit));
        tray.MouseClick += (_, e) => { if (e.Button == F.MouseButtons.Left) Ui_(() => Island.Expand(0)); };
    }
    public static void Exit() { Exiting = true; Settings.SaveNow(); Voice.Shutdown(); tray.Visible = false; tray.Dispose(); Walls.CloseLive(); app.Shutdown(); }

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
