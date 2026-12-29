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
        S.Hotkeys ??= [new() { Mods = 6, Key = 0x20, Do = "listen" }]; S.VoiceRate = Math.Clamp(S.VoiceRate, .7, 1.5); S.Perf = Math.Clamp(S.Perf, 0, 3); S.IslandScale = Math.Clamp(S.IslandScale, .7, 1.3); S.PileMax = Math.Clamp(S.PileMax, 10, 260);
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
