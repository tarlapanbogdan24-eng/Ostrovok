using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace Ostrovok;

class WidgetState
{
    public string Id { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double Scale { get; set; } = 1;
    public bool Locked { get; set; }
}

class Settings
{
    // Производительность: 0 — без эффектов, 1 — слабый ПК, 2 — обычный, 3 — мощный
    public int Perf { get; set; } = Environment.ProcessorCount <= 4 ? 1 : 2;

    public bool Snow { get; set; } = true;
    public int SnowRate { get; set; } = 1;
    public bool Pile { get; set; } = true;
    public int PileMax { get; set; } = 90;

    // Оформление: 0 — зима, 1 — весна, 2 — лето, 3 — осень
    public int Season { get; set; }
    public double FallSpeed { get; set; } = 1;
    // 0 — ровно, 1 — холмы, 2 — горка, 3 — по краям, 4 — своя линия, 5 — до краёв экрана
    public int PileShape { get; set; }
    public int[] PileLine { get; set; }
    public bool WindAuto { get; set; } = true;
    public bool AutoClean { get; set; } = true;
    public bool HideInApps { get; set; } = true;
    public bool GarInApps { get; set; }
    public bool HideAtTabs { get; set; } = true;
    public double IslandScale { get; set; } = 1;
    /// <summary>Место острова: доля ширины экрана (−1 — по центру) и отступ сверху.</summary>
    public double IslandX { get; set; } = -1;
    public double IslandY { get; set; }
    public bool IslandHidden { get; set; }
    public bool PauseForMic { get; set; } = true;

    public bool GarIsland { get; set; } = true;
    public bool GarTop { get; set; }
    public bool GarSides { get; set; }
    public bool GarBottom { get; set; }
    public int GarMode { get; set; } = 1;

    public bool PetOn { get; set; } = true;
    public string PetKind { get; set; } = "cat";
    public string PetFile { get; set; }
    public int PetPose { get; set; }
    public double PetSize { get; set; } = 1;

    public bool OpenOnHover { get; set; } = true;
    public bool LyricsOn { get; set; } = true;
    public double LyricsShift { get; set; }
    public string Accent { get; set; } = "#6CB8FF";
    public bool HideFullscreen { get; set; } = true;
    public string Player { get; set; }

    public string City { get; set; }
    public double Lat { get; set; }
    public double Lon { get; set; }

    public bool FireAuto { get; set; } = true;
    public bool FireNoon { get; set; }
    public bool FireSound { get; set; } = true;
    public string FireDone { get; set; }

    public double WidgetOpacity { get; set; } = 0.82;
    public List<WidgetState> Widgets { get; set; } = new();

    public List<string> Wallpapers { get; set; } = new();
    public string Live { get; set; }
    public string OriginalWallpaper { get; set; }
    public double WallVolume { get; set; }

    // Помощник. Ear: 0 — сам выберет, 1 — Chrome, 2 — Edge
    public string Face { get; set; } = "cat";
    public List<StarInfo> Stars { get; set; } = new();
    public string AsstLang { get; set; } = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName is var l && Ostrovok.Voice.Langs.Any(x => x.Code == l) ? l : "ru";
    public string Voice { get; set; }
    public bool SpeakOn { get; set; } = true;
    public bool LocalVoice { get; set; }
    public double VoiceRate { get; set; } = 1;
    public int Ear { get; set; }
    public bool FixLayout { get; set; }
    public bool FixSpelling { get; set; }
    public bool FixCommas { get; set; } = true;
    public List<string> TypeKeep { get; set; } = new();
    public List<string> TypeSkip { get; set; } = new();
    public string TypeLast { get; set; }
    public bool ClipsOn { get; set; } = true;
    public bool ClipFlash { get; set; } = true;
    public bool GlassIsland { get; set; }
    public bool GlassWidgets { get; set; }
    public string IslandColor { get; set; }
    public string WidgetColor { get; set; }
    /// <summary>Какая версия последней дополняла настройки.</summary>
    public int Rev { get; set; }
    public bool StartWin { get; set; }
    public bool StartLeft { get; set; }
    public bool StartRecent { get; set; } = true;
    public List<string> StartPins { get; set; }
    public Dictionary<string, int> StartUse { get; set; } = new();
    public bool PhoneOn { get; set; }
    public string PhoneToken { get; set; }
    public bool PhonePower { get; set; } = true;
    public string PhonePin { get; set; }
    public List<PhoneKey> PhoneKeys { get; set; }
    public List<string> PhoneFiles { get; set; } = new();
    public bool ToastsOn { get; set; } = true;
    public List<string> ToastSkip { get; set; } = new();
    public List<TimerItem> Timers { get; set; } = new();
    public string GifFile { get; set; }
    public string ClockFile { get; set; }
    public string AiKey { get; set; }
    public string AiKind { get; set; } = "claude";
    public string AiModel { get; set; }
    // Перевод видео. Режим: 0 — на острове, 1 — поверх экрана
    public bool SubsOn { get; set; }
    public int SubsMode { get; set; }
    public string SubsLang { get; set; } = "en";
    public bool SubsSkipOwn { get; set; } = true;
    public bool LaunchFxOn { get; set; } = true;
    public bool ChatFlash { get; set; } = true;
    // Своя панель. DockOld — как стояла панель Windows до нас, чтобы вернуть; -1 — мы её не трогали
    public bool DockOn { get; set; }
    public bool DockHide { get; set; } = true;
    public int DockMode { get; set; }
    public double DockSize { get; set; } = 48;
    public bool DockZoom { get; set; } = true;
    public bool DockGlass { get; set; } = true;
    public string DockColor { get; set; }
    public List<string> DockPins { get; set; }
    public int DockOld { get; set; } = -1;
    public Dictionary<string, int> GameBest { get; set; } = new();
    public int GameLevel { get; set; } = 1;
    public bool AskGoogle { get; set; } = true;
    public bool? EarReady { get; set; }
    public List<HotkeyInfo> Hotkeys { get; set; }

    public string Notes { get; set; } = "";
    public int FocusMinutes { get; set; } = 25;

    // ---------------------------------------------------------------
    public static Settings S = new();
    public static readonly string Dir = PickDir();
    static string FilePath => Path.Combine(Dir, "settings.json");
    static System.Windows.Threading.DispatcherTimer timer;

    /// <summary>Настройки лежат рядом с программой, а если папка закрыта для записи — в AppData.</summary>
    static string PickDir()
    {
        var near = Path.Combine(AppContext.BaseDirectory, "data");
        try
        {
            Directory.CreateDirectory(near);
            var probe = Path.Combine(near, ".probe");
            File.WriteAllText(probe, ""); File.Delete(probe);
            return near;
        }
        catch
        {
            var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Ostrovok");
            Directory.CreateDirectory(d);
            return d;
        }
    }

    public static void Load()
    {
        try { if (File.Exists(FilePath)) S = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new(); }
        catch { try { File.Copy(FilePath, FilePath + ".bad", true); } catch { } S = new(); }
        S.Hotkeys ??= [new() { Mods = 6, Key = 0x20, Do = "listen" }]; if (S.Rev < 16) { S.Rev = 16; void Key(int k, string d) { if (!S.Hotkeys.Any(h => h.Do == d)) S.Hotkeys.Add(new() { Mods = 6, Key = k, Do = d }); } Key(0x77, "исправь"); Key(0x78, "буфер"); } if (S.Rev < 18 && !S.Hotkeys.Any(h => h.Do == "видео")) S.Hotkeys.Add(new() { Mods = 2, Key = 0x7A, Do = "видео" }); if (S.Rev < 17) { S.Rev = 17; if (!S.Hotkeys.Any(h => h.Do == "экран")) S.Hotkeys.Add(new() { Mods = 2, Key = 0x79, Do = "экран" }); } S.Rev = Math.Max(S.Rev, 18); S.Timers ??= new(); S.ToastSkip ??= new(); S.PhoneFiles ??= new(); if (!Subs.Langs.Any(l => l.Code == S.SubsLang)) S.SubsLang = "en"; S.VoiceRate = Math.Clamp(S.VoiceRate, .7, 1.5); S.Perf = Math.Clamp(S.Perf, 0, 3); S.GameBest ??= new(); S.StartUse ??= new(); S.DockSize = Math.Clamp(S.DockSize, 32, 72); S.GameLevel = Math.Clamp(S.GameLevel, 0, 3); S.IslandScale = Math.Clamp(S.IslandScale, .7, 1.3); S.PileMax = Math.Clamp(S.PileMax, 10, 260);
    }

    /// <summary>Сохраняет с задержкой, чтобы не писать на диск при каждом движении.</summary>
    public static void Save()
    {
        if (timer == null)
        {
            timer = new() { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (_, _) => { timer.Stop(); SaveNow(); };
        }
        timer.Stop(); timer.Start();
    }

    public static void SaveNow()
    {
        try
        {
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(S, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, FilePath, true);
        }
        catch (Exception e) { Program.Log("save: " + e.Message); }
    }

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static bool AutoStart
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue("Ostrovok") != null; }
        set
        {
            using var k = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) k.SetValue("Ostrovok", $"\"{Environment.ProcessPath}\""); else k.DeleteValue("Ostrovok", false);
        }
    }
}
