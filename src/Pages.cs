using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace Ostrovok;

/// <summary>Страницы раскрытого острова.</summary>
static partial class Pages
{
    static Settings S => Settings.S;

    public static (FrameworkElement, Action) Build(int n) => n switch
    { 0 => Music(), 1 => WeatherPage(), 2 => PcPage(), 3 => WidgetsPage(), 4 => SeasonPage(), 5 => WallPage(), 6 => PetPage(), Helper => AssistantPage(), Clip => ClipPage(), Text => TextPage(), Play => GamePage(), Home => HomePage(), People => FriendsPage(), Remote => PhonePage(), Bar_ => DockPage(), _ => SettingsPage() };

    static ScrollViewer Scroll(UIElement c) => new() { Content = c, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Padding = new(0, 0, 10, 0) };
    /// <summary>Ползунок с подписью текущего значения.</summary>
    static FrameworkElement Slide(string title, string sub, double min, double max, Func<double> get, Action<double> set, Func<double, string> show, bool live = true)
    {
        var t = Ui.Text(show(get()), 13, null, true); t.Width = 62; t.TextAlignment = TextAlignment.Right; Bar b = null;
        b = new Bar(v => { var x = min + v * (max - min); set(x); t.Text = show(x); Settings.Save(); }, live) { Value = (get() - min) / (max - min), Width = 190 }; return Ui.Row(title, sub, Ui.H(b, t));
    }
    static TextBlock Head(string s) => Ui.Text(s, 15, null, true).At(0, 0, 0, 8);

    static string Pick(string title, string filter)
    {
        var d = new OpenFileDialog { Title = title, Filter = filter }; var isl = Program.Island; isl.Pinned = true;
        try { return d.ShowDialog() == true ? d.FileName : null; } finally { isl.Pinned = false; }
    }

    // ---------- музыка ----------
    static (FrameworkElement, Action) Music()
    {
        var cover = new CoverBox(118, 14); var title = Ui.Text("", 17, null, true); var artist = Ui.Text("", 13, Ui.Dim); var a = Ui.Text("", 11.5, Ui.Dim); var b = Ui.Text("", 11.5, Ui.Dim); b.HorizontalAlignment = HorizontalAlignment.Right;
        var bar = new Bar(v => Media.Seek(v * Media.Duration)); var play = Ui.IconBtn("\uE768", 19, Media.Toggle, Ui.Accent, Ui.Dark); var icon = (TextBlock)play.Child;
        var ctl = Ui.H(Ui.IconBtn("\uE892", 17, Media.Prev).Tip("Предыдущая"), play.At(14, 0, 14), Ui.IconBtn("\uE893", 17, Media.Next).Tip("Следующая")); ctl.HorizontalAlignment = HorizontalAlignment.Center;
        var vol = new Bar(v => Volume.Value = v, true) { Value = Volume.Value }; var volRow = Ui.Cols("26 *", Ui.Icon("\uE767", 14, Ui.Dim), vol);
        var players = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center }; string pkey = null; int tick = 0;
        title.HorizontalAlignment = artist.HorizontalAlignment = HorizontalAlignment.Center; cover.HorizontalAlignment = HorizontalAlignment.Center;
        var left = Ui.V(cover, title.At(0, 12), artist.At(0, 1, 0, 6), bar, Ui.Cols("* *", a, b), ctl.At(0, 4, 0, 8), volRow, players.At(0, 8, 0, 6)); var outText = Ui.Text("", 12.5); outText.MaxWidth = 188; bool outs = false; Action flip = null; var outBtn = Ui.Btn(Ui.H(Ui.Icon("\uE7F5", 13, Ui.Accent).At(0, 0, 8), outText), () => flip()); outBtn.ToolTip = "Где играет музыка"; left.Children.Add(outBtn);
        var headL = Ui.Text("Слова", 15, null, true); var outList = new StackPanel(); var outPane = Scroll(outList); outPane.Margin = new(0, 10, 0, 0); outPane.Visibility = Visibility.Collapsed; string okey = null; var ly = new LyricsView(16);
        void ShowOuts(bool v) { outs = v; okey = null; headL.Text = v ? "Где играет музыка" : "Слова"; outPane.Visibility = v ? Visibility.Visible : Visibility.Collapsed; ly.Visibility = v ? Visibility.Collapsed : Visibility.Visible; Outs(); }
        flip = () => ShowOuts(!outs);
        void Outs()
        {
            var all = AudioOut.All(); outText.Text = all.FirstOrDefault(d => d.Current)?.Name ?? "Нет звуковых устройств"; if (!outs) return;
            var k = string.Join("|", all); if (k == okey) return; okey = k; outList.Children.Clear();
            foreach (var d in all) { var t = Ui.Text(d.Name, 13.5, d.Current ? Ui.Dark : Ui.Fg, d.Current); var b = Ui.Btn(Ui.V(t, Ui.Text(d.Via, 11.5, d.Current ? Ui.Dark : Ui.Dim)), () => { if (!d.Current) AudioOut.Use(d.Id); Outs(); }, d.Current ? Ui.Accent : null, 14, 12); b.Margin = new(0, 0, 0, 8); outList.Children.Add(b); }
            outList.Children.Add(Ui.Wrap(Ui.TextBtn("Подключить по Bluetooth", () => Commands.Shell("ms-settings:bluetooth"), true, "\uE702"), Ui.TextBtn("Звук Windows", () => Commands.Shell("ms-settings:sound")), Ui.TextBtn("Назад к словам", () => ShowOuts(false))).At(0, 6));
            outList.Children.Add(Ui.Text("Сюда переключается весь звук Windows. Bluetooth-колонка появится в списке, когда подключится.", 12, Ui.Dim, false, true));
        } var w = Ui.Text("", 12.5, Ui.Dim); w.HorizontalAlignment = HorizontalAlignment.Right; var wi = new WeatherIcon(22);
        var headR = Ui.H(wi, w.At(6)); headR.HorizontalAlignment = HorizontalAlignment.Right; var lh = Ui.Cols("* auto", headL, headR);
        var right = new DockPanel(); DockPanel.SetDock(lh, Dock.Top); right.Children.Add(lh); ly.Margin = new(0, 10, 0, 0); var stack = new Grid(); stack.Children.Add(ly); stack.Children.Add(outPane); right.Children.Add(stack); var box = Ui.Box(right, 16); box.Margin = new(18, 0, 0, 0);
        return (Ui.Cols("236 *", left, box), () =>
        {
            cover.Update(); title.Text = Media.Has ? Media.Title : "Ничего не играет"; artist.Text = Media.Has ? Media.Artist : "Включите песню в Spotify, браузере или плеере"; artist.TextWrapping = Media.Has ? TextWrapping.NoWrap : TextWrapping.Wrap; artist.TextAlignment = TextAlignment.Center;
            bar.Value = Media.Duration > 0 ? Media.Position / Media.Duration : 0; a.Text = Ui.Time(Media.Position); b.Text = Ui.Time(Media.Duration); if (!Media.Has) a.Text = b.Text = "";
            icon.Text = Media.Playing ? "\uE769" : "\uE768"; if (tick++ % 10 == 0) { vol.Value = Volume.Value; Outs(); } ly.Update();
            wi.Visibility = Weather.Ok ? Visibility.Visible : Visibility.Collapsed; wi.Set(Weather.Code, Weather.IsDay); w.Text = Weather.Ok ? $"{Weather.T(Weather.Temp)}, {Weather.Name(Weather.Code).ToLower()}" : "";
            var k = string.Join("|", Media.Players.Select(p => p.Id)) + "#" + S.Player; if (k == pkey) return; pkey = k; players.Children.Clear(); if (Media.Players.Count < 2 && S.Player == null) return;
            void Chip(string name, string id) { bool on = S.Player == id; var c = Ui.Btn(Ui.Text(name, 11.5, on ? Ui.Dark : Ui.Fg), () => { S.Player = id; Settings.Save(); }, on ? Ui.Accent : null, 9, 8); c.Margin = new(2); players.Children.Add(c); }
            Chip("Авто", null); foreach (var p in Media.Players) Chip(p.Name, p.Id);
        });
    }

    // ---------- погода ----------
    static (FrameworkElement, Action) WeatherPage()
    {
        var icon = new WeatherIcon(76); var temp = Ui.Text("", 46, null, true); var name = Ui.Text("", 16); var sub = Ui.Text("", 12.5, Ui.Dim, false, true); var city = Ui.Text("", 14, Ui.Dim); var hours = new UniformGridRow(); var days = new StackPanel(); int ver = -1;
        var box = Ui.Input("", 170); var res = Ui.Text("", 12, Ui.Dim);
        async void Set() { var t = box.Text.Trim(); if (t == "") return; res.Text = "Ищу…"; res.Text = await Weather.SetCity(t) ? "" : "Такой город не найден"; if (res.Text == "") box.Text = ""; }
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Set(); }; box.ToolTip = "Введите город";
        var top = Ui.Cols("auto * auto", Ui.H(icon, temp.At(14)), Ui.V(city, name, sub).At(20, 8), Ui.V(Ui.Text("Другой город", 12, Ui.Dim), Ui.H(box.At(0, 4, 6), Ui.Btn(Ui.Icon("\uE73E", 13), Set).At(0, 4)), res));
        return (Scroll(Ui.V(Ui.Box(top), Ui.Box(hours), Ui.Box(days))), () =>
        {
            if (ver == Weather.Version) return; ver = Weather.Version; city.Text = S.City ?? ""; if (!Weather.Ok) { name.Text = Weather.Status; return; }
            icon.Set(Weather.Code, Weather.IsDay); temp.Text = Weather.T(Weather.Temp); name.Text = Weather.Name(Weather.Code); sub.Text = $"Ощущается {Weather.T(Weather.Feels)}, ветер {Weather.Wind:0} м/с, влажность {Weather.Humidity:0}%";
            hours.Set(Weather.Hours.Select(h => { var i = new WeatherIcon(28, h.Code, h.Time.Hour is > 6 and < 20); i.HorizontalAlignment = HorizontalAlignment.Center; var t = Ui.Text(h.Time.ToString("HH:mm"), 11.5, Ui.Dim); var v = Ui.Text(Weather.T(h.Temp), 13.5, null, true); t.HorizontalAlignment = v.HorizontalAlignment = HorizontalAlignment.Center; return (UIElement)Ui.V(t, i.At(0, 5, 0, 5), v); }));
            days.Children.Clear(); foreach (var d in Weather.Days) { var nm = d.Date.Date == DateTime.Today ? "Сегодня" : d.Date.ToString("dddd", Ui.Ru); nm = char.ToUpper(nm[0]) + nm[1..]; var hi = Ui.Text(Weather.T(d.Max), 13.5, null, true); var lo = Ui.Text(Weather.T(d.Min), 13.5, Ui.Dim); days.Children.Add(Ui.Cols("140 40 * 50 50", Ui.Text(nm, 13.5), new WeatherIcon(24, d.Code), Ui.Text(Weather.Name(d.Code), 12.5, Ui.Dim), hi, lo).At(0, 3, 0, 3)); }
        });
    }

    // ---------- компьютер ----------
    static (FrameworkElement, Action) PcPage()
    {
        (FrameworkElement, Action<double, string>) Meter(string n) { var v = Ui.Text("", 13, null, true); var bar = new Bar { Thick = 7 }; return (Ui.V(Ui.Cols("* auto", Ui.Text(n, 13, Ui.Dim), v), bar.At(0, 3, 0, 8)), (x, s) => { bar.Value = x; bar.Fill = x > .9 ? Ui.Red : Ui.Accent; v.Text = s; }); }
        var (c, cs) = Meter("Процессор"); var (r, rs) = Meter("Память"); var (d, ds) = Meter("Системный диск"); var graph = new Spark { Height = 92 };
        var net = Ui.Text("", 13); var up = Ui.Text("", 13); var bat = Ui.Text("", 13);
        FrameworkElement Spec(string k, string v) => Ui.Cols("150 *", Ui.Text(k, 13, Ui.Dim), Ui.Text(v, 13, null, false, true)).At(0, 3, 0, 3);
        FrameworkElement Live(string k, TextBlock v) => Ui.Cols("150 *", Ui.Text(k, 13, Ui.Dim), v).At(0, 3, 0, 3);
        var top = Ui.Cols("* 14 *", Ui.Box(Ui.V(c, r, d)), null, Ui.Box(Ui.V(Ui.Text("Нагрузка процессора, 90 секунд", 12, Ui.Dim).At(0, 0, 0, 10), graph)));
        var b = Scr.Bounds;
        var spec = Ui.Box(Ui.V(Head("Характеристики"), Spec("Процессор", Pc.CpuName), Spec("Видеокарта", Pc.GpuName), Spec("Память", $"{Math.Ceiling(Pc.RamTotal):0} ГБ"), Spec("Экран", $"{b.Width} × {b.Height}"), Spec("Система", Pc.Os), Live("Сеть", net), Live("Батарея", bat), Live("Время работы", up)));
        return (Scroll(Ui.V(top, spec)), () =>
        {
            cs(Pc.Cpu, $"{Pc.Cpu * 100:0}%"); rs(Pc.RamTotal > 0 ? Pc.RamUsed / Pc.RamTotal : 0, $"{Pc.RamUsed:0.0} из {Pc.RamTotal:0.0} ГБ"); ds(Pc.DiskTotal > 0 ? 1 - Pc.DiskFree / Pc.DiskTotal : 0, $"свободно {Pc.DiskFree:0.0} ГБ"); graph.InvalidateVisual();
            net.Text = $"↓ {Pc.Speed(Pc.Down)}   ↑ {Pc.Speed(Pc.Up)}"; var u = TimeSpan.FromMilliseconds(Environment.TickCount64); up.Text = (u.Days > 0 ? u.Days + " д " : "") + $"{u.Hours} ч {u.Minutes} мин";
            var p = System.Windows.Forms.SystemInformation.PowerStatus; bat.Text = p.BatteryChargeStatus.HasFlag(System.Windows.Forms.BatteryChargeStatus.NoSystemBattery) ? "нет" : $"{p.BatteryLifePercent * 100:0}%" + (p.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online ? ", от сети" : "");
        });
    }

    // ---------- виджеты ----------
    static (FrameworkElement, Action) WidgetsPage()
    {
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 }; var isl = Program.Island;
        foreach (var w in Widgets.Catalog)
        {
            var row = Ui.Cols("34 * auto", Ui.Icon(w.Icon, 17, Ui.Accent), Ui.Text(w.Name, 13.5), new Toggle(Widgets.IsOpen(w.Id), v => { if (v) Widgets.Open(w.Id); else Widgets.Close(w.Id); }));
            var card = new Border { Background = Ui.Card, CornerRadius = new(12), Padding = new(12, 10, 12, 10), Margin = new(0, 0, 8, 8), Child = row }; var info = w;
            card.MouseEnter += (_, _) => { card.Background = Ui.Hover; isl.Preview(info); }; card.MouseLeave += (_, _) => { card.Background = Ui.Card; isl.EndPreview(info); }; grid.Children.Add(card);
        }
        var op = new Bar(v => { S.WidgetOpacity = v; Program.ApplyColors(); Settings.Save(); }, true) { Value = S.WidgetOpacity, Width = 170 };
        return (Scroll(Ui.V(Ui.Text("Наведите на виджет, и он покажется под островом. Включённый появится на рабочем столе: перетаскивайте его мышью, размер меняйте колёсиком с зажатым Ctrl, остальное — по правой кнопке.", 12.5, Ui.Dim, false, true).At(0, 0, 0, 10), grid,
            Ui.Box(Ui.V(Ui.Row("Плотность фона", null, op), Ui.Row("Потерялся виджет?", "Расставит все включённые виджеты заново", Ui.TextBtn("Расставить", Widgets.ResetPositions)))))), null);
    }

    public static void DrawLine()
    {
        Program.Island.Collapse(); Program.Island.SetGone(true);
        Fx.DrawLine(line => { if (line != null) { S.PileLine = line; S.PileShape = 4; Settings.Save(); } Program.Island.Refresh(4); });
    }

    // ---------- оформление ----------
    static (FrameworkElement, Action) SeasonPage()
    {
        bool leafy = S.Season > 0; string what = S.Season switch { 0 => "снег", 1 => "лепестки", _ => "листья" }, many = S.Season switch { 0 => "снега", 1 => "лепестков", _ => "листьев" };
        TextBlock sc = null; var sculpt = Ui.TextBtn("Лепить снеговика", () => Fx.SetSculpt(!Fx.Sculpt), true, "\uE76E"); sc = (TextBlock)((StackPanel)sculpt.Child).Children[1];
        var warn = Ui.Text("Сейчас выбран режим «Без эффектов»: ничего не падает и гирлянды не мигают. Поменять можно в настройках.", 12.5, Ui.Accent, false, true).At(0, 0, 0, 10);
        var pick = Ui.Box(Ui.V(Head("Время года"), Ui.Seg(["Зима", "Весна", "Лето", "Осень"], S.Season, v => { if (v == S.Season) return; S.Season = v; Program.Island.ApplyLook(); Program.Island.Dispatcher.BeginInvoke(() => Program.Island.Refresh(4)); })));
        var clean = Ui.TextBtn(leafy ? "Позвать дворника" : "Позвать трактор", () => { Program.Island.Collapse(); Fx.Tractor(); }, true, leafy ? "\uE77B" : "\uE804"); var pour = Ui.TextBtn("Насыпать " + many, Fx.Pour); var wind = Ui.TextBtn("Подуть ветром", Fx.Wind);
        var acts = leafy ? Ui.Wrap(clean, wind, pour, Ui.TextBtn("Убрать всё сразу", Fx.Melt)) : Ui.Wrap(sculpt, clean, Ui.TextBtn("Готовый снеговик", Fx.Snowman), pour, wind, Ui.TextBtn("Растопить", Fx.Melt));
        var fall = Ui.V(Head(char.ToUpper(what[0]) + what[1..]), Ui.Switch(S.Season == 0 ? "Падает снег" : "Падают " + what, null, () => S.Snow, v => S.Snow = v),
            Slide("Скорость падения", null, .3, 3, () => S.FallSpeed, v => S.FallSpeed = Math.Round(v, 1), v => $"×{v:0.0}"),
            Ui.Switch(S.Season == 0 ? "Копится внизу экрана" : "Копятся внизу экрана", null, () => S.Pile, v => S.Pile = v),
            Ui.Row("Как быстро растёт куча", null, Ui.Seg(["Медленно", "Обычно", leafy ? "Быстро" : "Метель"], S.SnowRate, v => S.SnowRate = v)),
            Slide("Предел по высоте", "Кроме форм «Своя линия» и «До краёв»", 10, 260, () => S.PileMax, v => S.PileMax = (int)Math.Round(v / 5) * 5, v => $"{Math.Round(v / 5) * 5:0} пикс."),
            Ui.Row("Форма", null, Ui.Seg(["Ровно", "Холмы", "Горка", "По краям", "Своя линия", "До краёв"], S.PileShape, v => { if (v == 4 && S.PileLine == null) DrawLine(); else S.PileShape = v; })),
            Ui.Row("Нарисовать свою линию", "Проведите мышью по экрану, и насыплет ровно до неё", Ui.TextBtn("Нарисовать", DrawLine, false, "\uE70F")));
        if (leafy) { fall.Children.Add(Ui.Switch("Ветер сам сдувает " + what, "Лёгкий порыв примерно раз в минуту", () => S.WindAuto, v => S.WindAuto = v)); fall.Children.Add(Ui.Switch("Дворник приходит сам", "Когда куча почти доросла до предела", () => S.AutoClean, v => S.AutoClean = v)); }
        fall.Children.Add(acts.At(0, 10)); var snow = Ui.Box(fall);
        var apps = Ui.Box(Ui.V(Head("Когда открыта программа"), Ui.Switch("Убирать " + what, "На рабочем столе всё продолжится с того же места", () => S.HideInApps, v => S.HideInApps = v), Ui.Switch("Оставлять гирлянды по краям экрана", null, () => S.GarInApps, v => S.GarInApps = v)));
        var gar = Ui.Box(Ui.V(Head("Гирлянды"), Ui.Switch("На острове", null, () => S.GarIsland, v => { S.GarIsland = v; Program.Island.ApplyLook(); }), Ui.Switch("Сверху экрана", null, () => S.GarTop, v => S.GarTop = v), Ui.Switch("По бокам", null, () => S.GarSides, v => S.GarSides = v), Ui.Switch("Над панелью задач", null, () => S.GarBottom, v => S.GarBottom = v),
            Ui.Row("Огоньки", null, Ui.Seg(["Горят", "Мигают", "Бегут", "Мерцают"], S.GarMode, v => S.GarMode = v))));
        var fire = Ui.Box(Ui.V(Head("Новогодний салют"), Ui.Switch("Запустить автоматически", "Все окна свернутся, начнётся салют. Компьютер должен быть включён", () => S.FireAuto, v => S.FireAuto = v),
            Ui.Row("Когда", null, Ui.Seg(["В полночь, 31 декабря → 1 января", "В полдень 31 декабря"], S.FireNoon ? 1 : 0, v => S.FireNoon = v == 1)), Ui.Switch("Звук", null, () => S.FireSound, v => S.FireSound = v),
            Ui.Wrap(Ui.TextBtn("Посмотреть салют сейчас", () => { Program.Island.Collapse(); Fx.Fireworks(25, true); }, true, "\uE768")).At(0, 8)));
        return (Scroll(Ui.V(warn, pick, Glass.Settings_(), snow, apps, gar, fire)), () => { sc.Text = Fx.Sculpt ? "Закончить лепку" : "Лепить снеговика"; warn.Visibility = S.Perf == 0 ? Visibility.Visible : Visibility.Collapsed; });
    }

    // ---------- обои ----------
    static (FrameworkElement, Action) WallPage()
    {
        var wrap = new WrapPanel(); var res = Ui.Text("", 12.5, Ui.Accent, false, true);
        void Card(UIElement pic, string name, bool on, Action use, Action del)
        {
            var g = new Grid { Width = 178, Height = 100, Clip = new RectangleGeometry(new(0, 0, 178, 100), 10, 10) }; g.Children.Add(pic);
            if (del != null) { var x = Ui.IconBtn("\uE711", 10, del, Ui.B("#B0000000")); x.HorizontalAlignment = HorizontalAlignment.Right; x.VerticalAlignment = VerticalAlignment.Top; x.Margin = new(5); g.Children.Add(x.Tip("Убрать из списка (сам файл останется)")); }
            var t = Ui.Text(name, 12, on ? Ui.Accent : Ui.Fg, on); t.MaxWidth = 170; var b = new Border { BorderBrush = on ? Ui.Accent : Brushes.Transparent, BorderThickness = new(2), CornerRadius = new(12), Child = g };
            var v = Ui.V(b, t.At(4, 4)); v.Cursor = Cursors.Hand; v.Margin = new(0, 0, 10, 10); v.MouseLeftButtonUp += (_, _) => use(); wrap.Children.Add(v);
        }
        foreach (var (id, name) in LiveScene.Names) Card(new LiveScene(id) { Width = 178, Height = 100 }, name, S.Live == "scene:" + id, () => Walls.Use("scene:" + id), null);
        foreach (var f in S.Wallpapers.ToList())
        {
            UIElement pic; if (!File.Exists(f)) continue;
            if (Walls.IsVideo(f)) { var g = new Grid { Background = Ui.B("#232838") }; g.Children.Add(Ui.Icon("\uE714", 30, Ui.Dim)); pic = g; }
            else try { pic = new Image { Source = Ui.LoadImage(f, 178), Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center }; } catch { pic = Ui.Icon("\uEB9F", 30, Ui.Dim); }
            Card(pic, Path.GetFileName(f), S.Live == f || (S.Live == null && string.Equals(Native.GetWallpaper(), f, StringComparison.OrdinalIgnoreCase)), () => Walls.Use(f), () => { S.Wallpapers.Remove(f); if (S.Live == f) Walls.StopLive(); Settings.Save(); Program.Island.Refresh(5); });
        }
        void Add()
        {
            var f = Pick("Выберите обои", "Обои|*.jpg;*.jpeg;*.jfif;*.png;*.bmp;*.gif;*.mp4;*.wmv;*.m4v;*.mov;*.avi|Картинки|*.jpg;*.jpeg;*.jfif;*.png;*.bmp|Живые обои|*.gif;*.mp4;*.wmv;*.m4v;*.mov;*.avi"); if (f == null) return;
            S.Wallpapers.Remove(f); S.Wallpapers.Insert(0, f); Settings.Save(); Walls.Use(f);
        }
        var vol = new Bar(v => { S.WallVolume = v; Walls.SetVolume(); Settings.Save(); }, true) { Value = S.WallVolume, Width = 170 };
        return (Scroll(Ui.V(Ui.Wrap(Ui.TextBtn("Добавить свои обои", Add, true, "\uE710"), Ui.TextBtn("Выключить живые", Walls.StopLive), Ui.TextBtn("Вернуть прежние обои", Walls.Restore)),
            Ui.Text("Подойдут картинки, GIF и видео MP4. Живые обои замирают, пока открыто окно на весь экран.", 12.5, Ui.Dim, false, true).At(0, 0, 0, 10), res, wrap, Ui.Box(Ui.Row("Громкость видеообоев", null, vol)))), () => res.Text = Walls.Error ?? "");
    }

    // ---------- питомец ----------
    static (FrameworkElement, Action) PetPage()
    {
        var wrap = new WrapPanel(); void Look() { Settings.Save(); Program.Island.ApplyLook(); }
        void Kind(UIElement pic, string name, string id, Action act) { bool on = S.PetKind == id; var t = Ui.Text(name, 12.5, on ? Ui.Dark : Ui.Fg); t.HorizontalAlignment = HorizontalAlignment.Center; var b = Ui.Btn(Ui.V(pic, t.At(0, 5)), act, on ? Ui.Accent : null, 12, 14); b.Width = 96; b.Margin = new(0, 0, 8, 8); wrap.Children.Add(b); }
        foreach (var (id, name) in PetView.Kinds) Kind(new PetArt { Kind = id, Width = 64, Height = 72, Lie = true, T = 1 }, name, id, () => { S.PetKind = id; S.PetOn = true; Look(); Program.Island.Refresh(6); });
        if (S.PetFile != null && File.Exists(S.PetFile)) try { Kind(new Image { Source = Ui.LoadImage(S.PetFile, 96), Width = 64, Height = 72 }, "Свой", "custom", () => { S.PetKind = "custom"; S.PetOn = true; Look(); Program.Island.Refresh(6); }); } catch { }
        void Add() { var f = Pick("Выберите питомца", "Картинка или GIF|*.png;*.gif;*.jpg;*.jpeg;*.jfif"); if (f == null) return; S.PetFile = f; S.PetKind = "custom"; S.PetOn = true; Look(); Program.Island.Refresh(6); }
        return (Scroll(Ui.V(wrap, Ui.Wrap(Ui.TextBtn("Добавить своего питомца", Add, true, "\uE710")), Ui.Text("Лучше всего смотрится PNG или GIF с прозрачным фоном. Под музыку питомец танцует, а в тишине засыпает. Нажмите на него, и он подпрыгнет.", 12.5, Ui.Dim, false, true).At(0, 0, 0, 10),
            Ui.Box(Ui.V(Ui.Switch("Показывать питомца", null, () => S.PetOn, v => { S.PetOn = v; Program.Island.ApplyLook(); }), Ui.Row("Место", null, Ui.Seg(["Висит под островом", "Лежит на острове"], S.PetPose, v => { S.PetPose = v; Look(); })),
                Ui.Row("Размер", null, Ui.Seg(["Маленький", "Обычный", "Большой"], S.PetSize < 1 ? 0 : S.PetSize > 1 ? 2 : 1, v => { S.PetSize = new[] { .75, 1, 1.4 }[v]; Look(); })))))), null);
    }

    // ---------- настройки ----------
    static FrameworkElement MessagesBox()
    {
        var who = new StackPanel(); lock (Toasts.Seen) foreach (var (id, name) in Toasts.Seen) { var k = id; who.Children.Add(Ui.Switch(name, null, () => !S.ToastSkip.Contains(k), v => { if (v) S.ToastSkip.Remove(k); else S.ToastSkip.Add(k); })); }
        foreach (var k in S.ToastSkip.Where(k => !Toasts.Seen.ContainsKey(k)).ToList()) who.Children.Add(Ui.Switch(Apps.NameOf(k) ?? k, null, () => false, v => { S.ToastSkip.Remove(k); }));
        return Ui.Box(Ui.V(Head("Сообщения"), Ui.Switch("Показывать на острове", "Имя, значок программы и текст. Нажмите на остров, и откроется чат. Работает для программ, которым в Windows разрешены уведомления", () => S.ToastsOn, v => S.ToastsOn = v), who, Ui.Wrap(Ui.TextBtn("Проверить", () => Toasts.Add(new("38833FF26BA1D.UnigramPreview_g9c9v27vpyspw!App", "Telegram", "", "Островок", "Так выглядит сообщение"))), Ui.TextBtn("Уведомления Windows", () => Commands.Shell("ms-settings:notifications"))).At(0, 6)));
    }
    static FrameworkElement SubsBox()
    {
        var st = Ui.Text("", 12, Ui.Accent, false, true); var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; t.Tick += (_, _) => { var tr = Subs.Translator switch { "ready" or "available" => "Переводчик Chrome готов. ", "downloadable" or "downloading" => "Скачайте переводчик, иначе хватит на несколько минут в день. ", "unavailable" => "Этот Chrome не умеет переводить сам, работает сайт-переводчик с дневным лимитом. ", var x => x == "" ? "" : x + ". " }; st.Text = tr + (S.SubsOn ? Subs.State : ""); }; st.Loaded += (_, _) => t.Start(); st.Unloaded += (_, _) => t.Stop();
        return Ui.Box(Ui.V(Head("Перевод видео"), Ui.Switch("Переводить речь из видео", Voice.HasChrome ? "Включается сам, когда в браузере или плеере идёт видео на другом языке. Звук компьютера в это время уходит на распознавание в Google" : "Нужен Google Chrome", () => S.SubsOn, v => { S.SubsOn = v; Subs.Restart(); }), Ui.Row("Где показывать", null, Ui.Seg(["На острове", "Поверх экрана"], S.SubsMode, v => S.SubsMode = v)),
            Ui.Text("На каком языке видео", 12.5, Ui.Dim).At(0, 8, 0, 6), Chips(Subs.Langs.Select(l => (l.Code, l.Name)), c => c == S.SubsLang, c => { S.SubsLang = c; Settings.Save(); Subs.Restart(); Program.Island.Dispatcher.BeginInvoke(() => Program.Island.Refresh(7)); }), Ui.Switch("Не переводить видео с русским названием", null, () => S.SubsSkipOwn, v => { S.SubsSkipOwn = v; Subs.Restart(); }), Ui.Wrap(Ui.TextBtn("Скачать переводчик", Subs.GetTranslator)).At(0, 6), st));
    }
    static (FrameworkElement, Action) SettingsPage()
    {
        string[] about = ["Без снега, анимаций и живых обоев. Для игр и слабых компьютеров", "Немного снега, спокойные анимации. Для слабых компьютеров", "Больше снега и плавные анимации", "Густой снег, самая плавная картинка и большой салют"];
        var desc = Ui.Text(about[S.Perf], 12, Ui.Dim, false, true); var shift = Ui.Text("", 13); void Sh(double d) { S.LyricsShift = Math.Round(S.LyricsShift + d, 1); Settings.Save(); ShowShift(); } void ShowShift() => shift.Text = $"{S.LyricsShift:+0.0;-0.0;0} с"; ShowShift(); shift.Width = 52; shift.TextAlignment = TextAlignment.Center;
        var colors = new StackPanel { Orientation = Orientation.Horizontal }; foreach (var c in new[] { "#6CB8FF", "#63D98B", "#FFB454", "#FF7D8F", "#C39BFF", "#F2F4F8" }) { var b = Ui.Btn(null, () => { S.Accent = c; Settings.Save(); Program.ApplyColors(); }, Ui.B(c), 0, 12); b.Width = b.Height = 24; b.Margin = new(6, 0, 0, 0); b.Padding = new(0); colors.Children.Add(b); }
        return (Scroll(Ui.V(
            Ui.Box(Ui.V(Head("Производительность"), Ui.Seg(["Без эффектов", "Экономно", "Обычно", "Красиво"], S.Perf, v => { S.Perf = v; desc.Text = about[v]; Program.ApplyPerf(); }), desc.At(0, 8), Ui.Switch("Прятаться в играх и полноэкранном видео", null, () => S.HideFullscreen, v => S.HideFullscreen = v).At(0, 8))),
            Ui.Box(Ui.V(Head("Остров"), Ui.Switch("Открывать при наведении", "Если выключить, остров откроется по щелчку", () => S.OpenOnHover, v => S.OpenOnHover = v), Slide("Размер острова", null, .7, 1.3, () => S.IslandScale, v => { S.IslandScale = Math.Round(v * 20) / 20; Program.Island.ApplyLook(); }, v => $"{Math.Round(v * 20) * 5:0}%", false), Ui.Switch("Прятаться у вкладок браузера", "Наведите мышь на вкладки, и остров их освободит", () => S.HideAtTabs, v => S.HideAtTabs = v), Ui.Row("Цвет", null, colors), Ui.Switch("Запускать вместе с Windows", null, () => Settings.AutoStart, v => Settings.AutoStart = v))),
            MessagesBox(), Ui.Box(Ui.V(Head("Видео поверх экрана"), Ui.Text("Нажмите Ctrl + F11 и обведите видео мышью: оно будет играть в маленьком окошке, даже если свернуть браузер. Если закрыть вкладку, видео с YouTube, TikTok, VK Видео, RUTUBE, OK, Twitch и Vimeo продолжится само.", 12, Ui.Dim, false, true).At(0, 0, 0, 10), Ui.Wrap(Ui.TextBtn("Обвести видео", () => { Program.Island.Collapse(); Pip.Start(); }, true)))), SubsBox(), Ui.Box(Ui.V(Head("Открытие программ"), Ui.Switch("Красивое открытие", "Значок вылетает в центр экрана и светится, пока программа открывается. Из панели, «Пуска» и помощника", () => S.LaunchFxOn, v => S.LaunchFxOn = v), Ui.Wrap(Ui.TextBtn("Показать", () => LaunchFx.Play(null, "Островок"))).At(0, 6))),
            Ui.Box(Ui.V(Head("Слова песен"), Ui.Switch("Показывать слова", "Название песни и исполнитель отправляются на сайт lrclib.net, чтобы найти текст", () => S.LyricsOn, v => { S.LyricsOn = v; Lyrics.Load(); }),
                Ui.Row("Сдвиг слов", "Плюс, если слова опаздывают, минус, если спешат", Ui.H(Ui.IconBtn("\uE738", 11, () => Sh(-.2)), shift, Ui.IconBtn("\uE710", 11, () => Sh(.2)))))),
            Ui.Wrap(Ui.TextBtn("Закрыть Островок", Program.Exit, false, "\uE7E8")), Ui.Text("Островок 2.4.0. Бесплатно, без подписки. Погода: Open-Meteo. Слова: LRCLIB.", 11.5, Ui.Dim))), null);
    }
}

/// <summary>Ряд одинаковых по ширине ячеек.</summary>
class UniformGridRow : System.Windows.Controls.Primitives.UniformGrid { public UniformGridRow() { Rows = 1; } public void Set(IEnumerable<UIElement> e) { Children.Clear(); foreach (var x in e) Children.Add(x); } }

/// <summary>График нагрузки процессора.</summary>
class Spark : FrameworkElement
{
    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight; if (w < 10) return; for (int i = 0; i <= 2; i++) dc.DrawLine(new(Ui.Card, 1), new(0, h * i / 2), new(w, h * i / 2));
        var g = new StreamGeometry(); var a = new StreamGeometry(); Point P(int i) => new(w * i / 59, h - 2 - Pc.History[i] * (h - 4));
        using (var c = g.Open()) { c.BeginFigure(P(0), false, false); for (int i = 1; i < 60; i++) c.LineTo(P(i), true, true); }
        using (var c = a.Open()) { c.BeginFigure(new(0, h), true, true); for (int i = 0; i < 60; i++) c.LineTo(P(i), false, false); c.LineTo(new(w, h), false, false); }
        dc.PushOpacity(.18); dc.DrawGeometry(Ui.Accent, null, a); dc.Pop(); dc.DrawGeometry(null, new(Ui.Accent, 2), g);
    }
}
