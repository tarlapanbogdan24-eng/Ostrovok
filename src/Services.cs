using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Windows.Media.Control;
using Manager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace Ostrovok;

static class Net
{
    public static readonly HttpClient Http = Make();
    static HttpClient Make()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("Ostrovok/1.0");
        return h;
    }
    /// <summary>Если сайт просит не спешить, ждёт столько, сколько он сказал, и пробует снова.</summary>
    public static async Task<HttpResponseMessage> Get(string url)
    {
        for (int i = 0; ; i++)
        {
            var r = await Http.GetAsync(url); if (r.StatusCode != System.Net.HttpStatusCode.TooManyRequests || i == 2) return r;
            var wait = r.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(3 + i * 4); r.Dispose(); await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(wait.TotalSeconds, 1, 12)));
        }
    }
    public static async Task<byte[]> Bytes(string url) { using var r = await Get(url); r.EnsureSuccessStatusCode(); return await r.Content.ReadAsByteArrayAsync(); }
    public static async Task<JsonElement?> Json(string url)
    {
        using var r = await Get(url);
        if (r.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        r.EnsureSuccessStatusCode();
        using var d = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
        return d.RootElement.Clone();
    }
}

/// <summary>Управление любым плеером, который виден Windows: Spotify, браузеры, Яндекс Музыка, VLC и т. д.</summary>
static class Media
{
    static Manager mgr; static Session cur;
    static volatile bool dirty = true; static bool busy; static int sinceProps;
    static TimeSpan basePos; static DateTimeOffset baseAt; static string lastKey;
    static DateTime seekHold, retryAt; static int lastError;

    // ---------- пауза, пока включён микрофон или говорит помощник ----------
    static bool held, armed; static DateTime heldAt, freeAt;
    public static void Guard(bool need)
    {
        var now = DateTime.Now;
        if (need)
        {
            freeAt = now.AddSeconds(1.3); if (armed && Playing) { held = true; heldAt = now; Do(async s => { await s.TryPauseAsync(); }); }
            else if (held && Playing && (now - heldAt).TotalSeconds > 2.5) held = false; // пользователь сам включил музыку обратно
            armed = false; return;
        }
        if (now < freeAt) return; armed = true; if (!held) return; held = false; if (!Playing) Do(async s => { await s.TryPlayAsync(); });
    }
    /// <summary>Пользователь сам попросил паузу: после разговора музыку не включать.</summary>
    public static void Release() => held = false;

    public static bool Has => cur != null && Title != "";
    public static string Title = "", Artist = "", Album = "", App = "";
    public static bool Playing; public static double Duration; public static BitmapSource Cover;
    public static List<(string Id, string Name)> Players = new();
    public static event Action TrackChanged;

    public static double Position
    {
        get
        {
            var p = basePos.TotalSeconds + (Playing ? (DateTimeOffset.Now - baseAt).TotalSeconds : 0);
            return Math.Clamp(p, 0, Duration > 0 ? Duration : 1e6);
        }
    }

    public static async void Start()
    {
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        t.Tick += async (_, _) => await Poll();
        t.Start(); await Poll();
    }

    static string NiceName(string id)
    {
        var l = id.ToLowerInvariant();
        foreach (var (k, n) in new[] { ("spotify", "Spotify"), ("chrome", "Chrome"), ("opera", "Opera"), ("msedge", "Edge"), ("firefox", "Firefox"),
            ("yandex", "Яндекс"), ("telegram", "Telegram"), ("unigram", "Unigram"), ("vlc", "VLC"), ("zune", "Медиаплеер"), ("aimp", "AIMP"), ("discord", "Discord"), ("apple", "Apple Music") })
            if (l.Contains(k)) return n;
        return Path.GetFileNameWithoutExtension(id.Split('!')[0]);
    }

    static bool IsPlaying(Session s)
    {
        try { return s.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing; } catch { return false; }
    }

    static void OnProps(Session s, MediaPropertiesChangedEventArgs e) => dirty = true;

    static async Task Poll()
    {
        if (busy) return; busy = true;
        try
        {
            // После подключения монитора или сна Windows перезапускает службу плееров, и старое соединение умирает. Тогда берём новое
            if (mgr == null) { if (DateTime.Now < retryAt) return; retryAt = DateTime.Now.AddSeconds(3); mgr = await Manager.RequestAsync(); }
            var all = mgr.GetSessions().ToList();
            Players = all.Select(s => (s.SourceAppUserModelId, NiceName(s.SourceAppUserModelId))).DistinctBy(p => p.Item1).ToList();
            var pick = all.FirstOrDefault(s => s.SourceAppUserModelId == Settings.S.Player)
                ?? all.Where(IsPlaying).OrderByDescending(s => s.SourceAppUserModelId.Contains("spotify", StringComparison.OrdinalIgnoreCase)).FirstOrDefault()
                ?? all.FirstOrDefault(s => s.SourceAppUserModelId == cur?.SourceAppUserModelId)
                ?? mgr.GetCurrentSession() ?? all.FirstOrDefault();
            if (pick == null) { if (cur != null) Clear(); return; }
            if (cur == null || pick.SourceAppUserModelId != cur.SourceAppUserModelId)
            {
                if (cur != null) try { cur.MediaPropertiesChanged -= OnProps; } catch { }
                cur = pick; cur.MediaPropertiesChanged += OnProps; dirty = true; App = NiceName(pick.SourceAppUserModelId);
            }
            Playing = IsPlaying(cur);
            var tl = cur.GetTimelineProperties();
            if (tl != null && DateTime.Now > seekHold)
            {
                Duration = (tl.EndTime - tl.StartTime).TotalSeconds;
                basePos = tl.Position - tl.StartTime; baseAt = tl.LastUpdatedTime;
                if (baseAt.Year < 2000) baseAt = DateTimeOffset.Now;
            }
            if (dirty || ++sinceProps > 5) await Props();
        }
        catch (Exception e) { if (e.HResult != lastError) { lastError = e.HResult; Program.Log($"media poll: {e.GetType().Name} 0x{e.HResult:X8} {e.Message}"); } mgr = null; try { if (cur != null) Clear(); } catch { cur = null; } }
        finally { busy = false; }
    }

    static async Task Props()
    {
        dirty = false; sinceProps = 0;
        var p = await cur.TryGetMediaPropertiesAsync();
        if (p == null) return;
        var key = p.Title + "|" + p.Artist;
        if (key == lastKey && Cover != null) return;
        BitmapSource cover = null;
        if (p.Thumbnail != null)
            try
            {
                using var s = await p.Thumbnail.OpenReadAsync();
                var ms = new MemoryStream(); await s.AsStreamForRead().CopyToAsync(ms); ms.Position = 0;
                var bi = new BitmapImage(); bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.DecodePixelWidth = 260; bi.StreamSource = ms; bi.EndInit(); bi.Freeze();
                cover = bi;
            }
            catch { }
        Cover = cover; Title = p.Title ?? ""; Artist = p.Artist ?? ""; Album = p.AlbumTitle ?? "";
        if (key != lastKey) { lastKey = key; TrackChanged?.Invoke(); Lyrics.Load(); }
    }

    static void Clear()
    {
        cur = null; lastKey = null; Title = Artist = Album = App = ""; Cover = null; Playing = false; Duration = 0; Lyrics.Load(); TrackChanged?.Invoke();
    }

    static async void Do(Func<Session, Task> f) { if (cur == null) return; try { await f(cur); await Task.Delay(200); dirty = true; await Poll(); } catch { } }
    public static void Toggle() => Do(async s => { await s.TryTogglePlayPauseAsync(); });
    public static void Next() => Do(async s => { await s.TrySkipNextAsync(); });
    public static void Prev() => Do(async s => { await s.TrySkipPreviousAsync(); });
    public static void Seek(double sec)
    {
        basePos = TimeSpan.FromSeconds(sec); baseAt = DateTimeOffset.Now; seekHold = DateTime.Now.AddSeconds(1.5);
        Do(async s => { await s.TryChangePlaybackPositionAsync(TimeSpan.FromSeconds(sec).Ticks); });
    }
}

/// <summary>Тексты песен из открытой базы lrclib.net. Хранятся на диске, чтобы не скачивать повторно.</summary>
static partial class Lyrics
{
    public record Line(double Time, string Text);
    public static List<Line> Lines = new();
    public static bool Synced; public static string Status = "Включите песню";
    public static int Version;
    static int job;

    [GeneratedRegex(@"\s*[\(\[][^\)\]]*(official|video|audio|lyric|remaster|feat|ft\.|prod|клип|премьера|текст|hd|4k|mv|visuali)[^\)\]]*[\)\]]", RegexOptions.IgnoreCase)] private static partial Regex Junk();
    [GeneratedRegex(@"\[(\d+):(\d+(?:[.,]\d+)?)\]")] private static partial Regex Stamp();

    public static int Index
    {
        get
        {
            if (!Synced) return -1;
            double t = Media.Position + 0.15 + Settings.S.LyricsShift; int r = -1;
            for (int i = 0; i < Lines.Count && Lines[i].Time <= t; i++) r = i;
            return r;
        }
    }
    public static string Current { get { int i = Index; return i >= 0 ? Lines[i].Text : ""; } }

    static void Set(List<Line> l, bool synced, string status) { Lines = l; Synced = synced; Status = status; Version++; }

    public static async void Load()
    {
        int my = ++job;
        if (!Media.Has) { Set(new(), false, "Включите песню"); return; }
        if (!Settings.S.LyricsOn) { Set(new(), false, "Слова выключены в настройках"); return; }
        string title = Junk().Replace(Media.Title, "").Trim(), artist = Media.Artist.Replace(" - Topic", "").Trim();
        if (title.Contains(" - ") && (artist == "" || Media.App is not "Spotify"))
        {
            var p = title.Split(" - ", 2); artist = p[0].Trim(); title = p[1].Trim();
        }
        Set(new(), false, "Ищу слова…");
        try
        {
            var dir = Path.Combine(Settings.Dir, "lyrics"); Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(artist + "|" + title)))[..20] + ".txt");
            string text = File.Exists(file) ? await File.ReadAllTextAsync(file) : null;
            if (text == null)
            {
                // Плеер сообщает длительность чуть позже названия
                await Task.Delay(700); if (my != job) return;
                text = await Fetch(artist, title, Media.Duration);
                if (my != job) return;
                if (text != null) await File.WriteAllTextAsync(file, text);
            }
            if (my != job) return;
            if (string.IsNullOrWhiteSpace(text)) { Set(new(), false, "Слов для этой песни нет"); return; }
            var lines = Parse(text);
            if (lines.Count > 0) Set(lines, true, "");
            else Set(text.Split('\n').Select(s => new Line(0, s.Trim())).ToList(), false, "");
        }
        catch (Exception e) { Program.Log("lyrics: " + e.Message); if (my == job) Set(new(), false, "Не удалось загрузить слова. Проверьте интернет"); }
    }

    public static List<Line> Parse(string text)
    {
        var res = new List<Line>();
        foreach (var raw in text.Split('\n'))
        {
            var ms = Stamp().Matches(raw); if (ms.Count == 0) continue;
            var words = Stamp().Replace(raw, "").Trim();
            foreach (Match m in ms)
                res.Add(new(int.Parse(m.Groups[1].Value) * 60 + double.Parse(m.Groups[2].Value.Replace(',', '.'), CultureInfo.InvariantCulture), words == "" ? "♪" : words));
        }
        return res.OrderBy(l => l.Time).ToList();
    }

    static string Str(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    static async Task<string> Fetch(string artist, string title, double dur)
    {
        string a = Uri.EscapeDataString(artist), t = Uri.EscapeDataString(title); string plain = null;
        if (artist != "" && dur > 10)
        {
            var e = await Net.Json($"https://lrclib.net/api/get?artist_name={a}&track_name={t}&duration={(int)Math.Round(dur)}");
            if (e is { } x) { if (Str(x, "syncedLyrics") is { Length: > 0 } s) return s; plain = Str(x, "plainLyrics"); }
        }
        foreach (var url in new[] { $"https://lrclib.net/api/search?track_name={t}&artist_name={a}", $"https://lrclib.net/api/search?q={Uri.EscapeDataString(artist + " " + title)}" })
        {
            var e = await Net.Json(url);
            if (e is not { ValueKind: JsonValueKind.Array } arr) continue;
            var list = arr.EnumerateArray().Select(x => (Synced: Str(x, "syncedLyrics"), Plain: Str(x, "plainLyrics"),
                Diff: dur > 10 && x.TryGetProperty("duration", out var d) && d.ValueKind == JsonValueKind.Number ? Math.Abs(d.GetDouble() - dur) : 0)).OrderBy(x => x.Diff).ToList();
            var best = list.FirstOrDefault(x => !string.IsNullOrEmpty(x.Synced) && x.Diff < 12);
            if (best.Synced != null) return best.Synced;
            plain ??= list.Select(x => x.Plain).FirstOrDefault(x => !string.IsNullOrEmpty(x));
        }
        return plain;
    }
}

/// <summary>Погода с open-meteo.com: бесплатно и без регистрации.</summary>
static class Weather
{
    public record Day(DateTime Date, int Code, double Min, double Max);
    public record Hour(DateTime Time, int Code, double Temp);
    public static bool Ok; public static double Temp, Feels, Wind, Humidity; public static int Code; public static bool IsDay = true;
    public static List<Day> Days = new(); public static List<Hour> Hours = new(); public static string Status = "Загружаю погоду…";
    public static int Version;

    public static void Start()
    {
        var t = new DispatcherTimer { Interval = TimeSpan.FromMinutes(15) };
        t.Tick += async (_, _) => await Refresh(); t.Start();
        _ = First();
    }
    static async Task First() { for (int i = 0; i < 6 && !Ok; i++) { await Refresh(); if (!Ok) await Task.Delay(20000); } }

    static async Task<bool> Locate(string name)
    {
        var e = await Net.Json("https://geocoding-api.open-meteo.com/v1/search?count=1&language=ru&name=" + Uri.EscapeDataString(name));
        if (e is not { } x || !x.TryGetProperty("results", out var r) || r.GetArrayLength() == 0) return false;
        var c = r[0]; var s = Settings.S;
        s.City = c.GetProperty("name").GetString(); s.Lat = c.GetProperty("latitude").GetDouble(); s.Lon = c.GetProperty("longitude").GetDouble();
        Settings.Save(); return true;
    }

    public static async Task<bool> SetCity(string name)
    {
        try { if (!await Locate(name)) return false; await Refresh(); return true; } catch { return false; }
    }

    public static async Task Refresh()
    {
        var s = Settings.S;
        try
        {
            if (string.IsNullOrEmpty(s.City))
            {
                // Первый запуск: город угадываем по часовому поясу Windows, без определения по IP
                var id = TimeZoneInfo.Local.Id;
                if (TimeZoneInfo.TryConvertWindowsIdToIanaId(id, RegionInfo.CurrentRegion.TwoLetterISORegionName, out var iana) || TimeZoneInfo.TryConvertWindowsIdToIanaId(id, out iana)) id = iana;
                if (!await Locate(id.Split('/')[^1].Replace('_', ' '))) { Status = "Укажите город в настройках"; Version++; return; }
            }
            var url = FormattableString.Invariant($"https://api.open-meteo.com/v1/forecast?latitude={s.Lat:0.###}&longitude={s.Lon:0.###}&current=temperature_2m,apparent_temperature,relative_humidity_2m,weather_code,wind_speed_10m,is_day&hourly=temperature_2m,weather_code&daily=weather_code,temperature_2m_max,temperature_2m_min&timezone=auto&forecast_days=6&wind_speed_unit=ms");
            var root = (await Net.Json(url)).Value; var c = root.GetProperty("current");
            Temp = c.GetProperty("temperature_2m").GetDouble(); Feels = c.GetProperty("apparent_temperature").GetDouble();
            Humidity = c.GetProperty("relative_humidity_2m").GetDouble(); Wind = c.GetProperty("wind_speed_10m").GetDouble();
            Code = c.GetProperty("weather_code").GetInt32(); IsDay = c.GetProperty("is_day").GetInt32() == 1;
            var now = DateTime.Parse(c.GetProperty("time").GetString(), CultureInfo.InvariantCulture);
            var d = root.GetProperty("daily"); var h = root.GetProperty("hourly");
            var days = new List<Day>(); var hours = new List<Hour>();
            for (int i = 0; i < d.GetProperty("time").GetArrayLength(); i++)
                days.Add(new(DateTime.Parse(d.GetProperty("time")[i].GetString(), CultureInfo.InvariantCulture), d.GetProperty("weather_code")[i].GetInt32(), d.GetProperty("temperature_2m_min")[i].GetDouble(), d.GetProperty("temperature_2m_max")[i].GetDouble()));
            for (int i = 0; i < h.GetProperty("time").GetArrayLength() && hours.Count < 8; i++)
            {
                var t = DateTime.Parse(h.GetProperty("time")[i].GetString(), CultureInfo.InvariantCulture);
                if (t > now && (t.Hour % 2 == 0)) hours.Add(new(t, h.GetProperty("weather_code")[i].GetInt32(), h.GetProperty("temperature_2m")[i].GetDouble()));
            }
            Days = days; Hours = hours; Ok = true; Status = "";
        }
        catch (Exception e) { Program.Log("weather: " + e.Message); if (!Ok) Status = "Нет связи с сервисом погоды"; }
        Version++;
    }

    public static string T(double t) { var r = (int)Math.Round(t); return (r > 0 ? "+" : "") + r + "°"; }
    public static string Name(int c) => c switch
    {
        0 => "Ясно", 1 => "Почти ясно", 2 => "Переменная облачность", 3 => "Пасмурно", 45 or 48 => "Туман",
        >= 51 and <= 57 => "Морось", 66 or 67 => "Ледяной дождь", >= 61 and <= 65 => "Дождь", >= 71 and <= 77 => "Снег",
        >= 80 and <= 82 => "Ливень", 85 or 86 => "Снегопад", >= 95 => "Гроза", _ => "Облачно"
    };
}

/// <summary>Нагрузка и характеристики компьютера.</summary>
static class Pc
{
    public static double Cpu, RamUsed, RamTotal, DiskFree, DiskTotal, Down, Up;
    public static readonly double[] History = new double[60];
    public static string CpuName = "", GpuName = "", Os = ""; public static bool Mic; public static string MicApp;
    static long pi, pk, pu, rx, tx; static DateTime netAt; static int n; static System.Threading.Timer timer;

    public static void Start()
    {
        using (var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0")) CpuName = Regex.Replace(k?.GetValue("ProcessorNameString") as string ?? "", @"\s+|\(R\)|\(TM\)", " ").Replace("  ", " ").Trim();
        var gpus = new List<string>();
        for (uint i = 0; ; i++)
        {
            var d = new Native.DISPLAY_DEVICE { cb = System.Runtime.InteropServices.Marshal.SizeOf<Native.DISPLAY_DEVICE>() };
            if (!Native.EnumDisplayDevices(null, i, ref d, 0)) break;
            if ((d.Flags & 8) == 0 && !gpus.Contains(d.Desc)) gpus.Add(d.Desc);
        }
        GpuName = string.Join(", ", gpus);
        using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
            Os = (Environment.OSVersion.Version.Build >= 22000 ? "Windows 11 " : "Windows 10 ") + k?.GetValue("DisplayVersion") + ", сборка " + Environment.OSVersion.Version.Build;
        timer = new(_ => { try { Read(); } catch { } }, null, 0, 1500);
    }

    static void Read()
    {
        if (Native.GetSystemTimes(out var i, out var k, out var u))
        {
            long total = k - pk + u - pu; if (pk != 0 && total > 0) Cpu = Math.Clamp(1 - (i - pi) / (double)total, 0, 1);
            pi = i; pk = k; pu = u; Array.Copy(History, 1, History, 0, 59); History[59] = Cpu;
        }
        var m = new Native.MEMORYSTATUSEX { Length = 64 };
        if (Native.GlobalMemoryStatusEx(ref m)) { RamTotal = m.TotalPhys / 1073741824.0; RamUsed = (m.TotalPhys - m.AvailPhys) / 1073741824.0; }
        if (n++ % 2 != 0) return;
        long r = 0, t = 0;
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            if (ni.OperationalStatus == OperationalStatus.Up && ni.NetworkInterfaceType != NetworkInterfaceType.Loopback) { var s = ni.GetIPStatistics(); r += s.BytesReceived; t += s.BytesSent; }
        var dt = (DateTime.Now - netAt).TotalSeconds;
        if (rx > 0 && dt > 0) { Down = Math.Max(0, r - rx) / dt; Up = Math.Max(0, t - tx) / dt; }
        rx = r; tx = t; netAt = DateTime.Now;
        var di = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)); DiskFree = di.AvailableFreeSpace / 1073741824.0; DiskTotal = di.TotalSize / 1073741824.0;
        ReadMic();
    }

    static void ReadMic()
    {
        const string root = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone";
        string app = null;
        foreach (var path in new[] { root, root + @"\NonPackaged" })
        {
            using var k = Registry.CurrentUser.OpenSubKey(path); if (k == null) continue;
            foreach (var name in k.GetSubKeyNames())
            {
                using var a = k.OpenSubKey(name);
                if (a?.GetValue("LastUsedTimeStart") is long st && st > 0 && a.GetValue("LastUsedTimeStop") is long sp && sp == 0)
                    app = Path.GetFileNameWithoutExtension(name.Split('#')[^1].Split('_')[0]);
            }
        }
        MicApp = app; Mic = app != null;
    }

    public static string Speed(double b) => b > 1048576 ? $"{b / 1048576:0.0} МБ/с" : $"{b / 1024:0} КБ/с";
}

/// <summary>Таймер концентрации.</summary>
static class FocusTimer
{
    static DateTime end; static TimeSpan left = TimeSpan.FromMinutes(Settings.S.FocusMinutes);
    public static bool Running;
    public static TimeSpan Left => Running ? end - DateTime.Now : left;
    public static bool Started => Running || left < TimeSpan.FromMinutes(Settings.S.FocusMinutes);
    public static void Toggle() { if (Running) { left = Left; Running = false; } else { end = DateTime.Now + left; Running = true; } }
    public static void Reset(int? min = null) { if (min is { } m) { Settings.S.FocusMinutes = m; Settings.Save(); } Running = false; left = TimeSpan.FromMinutes(Settings.S.FocusMinutes); }
    public static bool Check()
    {
        if (!Running || Left > TimeSpan.Zero) return false;
        Reset(); System.Media.SystemSounds.Exclamation.Play(); return true;
    }
    public static string Text { get { var l = Left; return $"{(int)l.TotalMinutes:00}:{l.Seconds:00}"; } }
}

static class NewYear
{
    public static DateTime Next => new(DateTime.Now.Year + 1, 1, 1);
    /// <summary>Для проверки: Ostrovok.exe --fire-in 30 запустит обратный отсчёт до салюта на 30 секунд.</summary>
    public static DateTime? Test;
    /// <summary>Ближайший момент автоматического салюта.</summary>
    public static DateTime FireAt
    {
        get
        {
            if (Test is { } t) return t; var n = DateTime.Now;
            if (Settings.S.FireNoon) return new DateTime(n.Year, 12, 31, 12, 0, 0);
            return n is { Month: 1, Day: 1 } ? new DateTime(n.Year, 1, 1) : Next;
        }
    }
}
