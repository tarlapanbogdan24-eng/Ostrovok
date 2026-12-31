using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Ostrovok;

/// <summary>QR-код для короткой ссылки: уровень M, версии с 1 по 6.</summary>
static class Qr
{
    static readonly int[] ecc = [0, 10, 16, 26, 18, 24, 16], blocks = [0, 1, 1, 1, 2, 2, 4];
    static int Raw(int v) { int r = (16 * v + 128) * v + 64; if (v > 1) r -= 25 * 2 * 2 - 10 * 2 - 55; return r / 8; }
    static int Mul(int x, int y) { int z = 0; for (int i = 7; i >= 0; i--) { z = z << 1 ^ (z >> 7) * 0x11D; z ^= (y >> i & 1) * x; } return z; }
    public static bool[,] Make(string text)
    {
        var d = Encoding.UTF8.GetBytes(text); int v = 1; while (v <= 6 && d.Length + 2 > Raw(v) - ecc[v] * blocks[v]) v++; if (v > 6) throw new ArgumentException("длинная ссылка"); int cap = Raw(v) - ecc[v] * blocks[v], n = v * 4 + 17;
        // Данные: режим «байты», длина, сам текст и заполнение
        var bits = new List<int>(); void Put(int x, int c) { for (int i = c - 1; i >= 0; i--) bits.Add(x >> i & 1); } Put(4, 4); Put(d.Length, 8); foreach (var b in d) Put(b, 8); Put(0, Math.Min(4, cap * 8 - bits.Count)); while (bits.Count % 8 != 0) bits.Add(0); var data = new List<int>(); for (int i = 0; i < bits.Count; i += 8) data.Add(bits.Skip(i).Take(8).Aggregate(0, (a, b) => a << 1 | b)); for (int p = 0xEC; data.Count < cap; p ^= 0xEC ^ 0x11) data.Add(p);
        // Проверочные байты по Риду — Соломону
        int e = ecc[v], nb = blocks[v]; var gen = new int[e]; gen[^1] = 1; for (int i = 0, root = 1; i < e; i++, root = Mul(root, 2)) for (int j = 0; j < e; j++) { gen[j] = Mul(gen[j], root); if (j + 1 < e) gen[j] ^= gen[j + 1]; }
        int shorts = nb - cap % nb, len = cap / nb, at = 0; var parts = new List<int[]>(); var checks = new List<int[]>(); for (int i = 0; i < nb; i++) { var part = data.Skip(at).Take(len + (i >= shorts ? 1 : 0)).ToArray(); at += part.Length; var r = new int[e]; foreach (var b in part) { int f = b ^ r[0]; Array.Copy(r, 1, r, 0, e - 1); r[^1] = 0; for (int j = 0; j < e; j++) r[j] ^= Mul(gen[j], f); } parts.Add(part); checks.Add(r); }
        var all = new List<int>(); for (int i = 0; i <= len; i++) foreach (var p in parts) if (i < p.Length) all.Add(p[i]); for (int i = 0; i < e; i++) foreach (var c in checks) all.Add(c[i]);
        var m = new bool[n, n]; var fix = new bool[n, n]; void Set(int x, int y, bool b) { m[x, y] = b; fix[x, y] = true; }
        for (int i = 0; i < n; i++) { Set(6, i, i % 2 == 0); Set(i, 6, i % 2 == 0); } foreach (var (cx, cy) in new[] { (3, 3), (n - 4, 3), (3, n - 4) }) for (int y = -4; y <= 4; y++) for (int x = -4; x <= 4; x++) if (cx + x >= 0 && cx + x < n && cy + y >= 0 && cy + y < n) { int k = Math.Max(Math.Abs(x), Math.Abs(y)); Set(cx + x, cy + y, k is not (2 or 4)); }
        if (v > 1) for (int y = -2; y <= 2; y++) for (int x = -2; x <= 2; x++) Set(n - 7 + x, n - 7 + y, Math.Max(Math.Abs(x), Math.Abs(y)) != 1);
        void Format(int mask) { int r = mask; for (int i = 0; i < 10; i++) r = r << 1 ^ (r >> 9) * 0x537; int b = (mask << 10 | r) ^ 0x5412; bool B(int i) => (b >> i & 1) != 0; for (int i = 0; i < 6; i++) Set(8, i, B(i)); Set(8, 7, B(6)); Set(8, 8, B(7)); Set(7, 8, B(8)); for (int i = 9; i < 15; i++) Set(14 - i, 8, B(i)); for (int i = 0; i < 8; i++) Set(n - 1 - i, 8, B(i)); for (int i = 8; i < 15; i++) Set(8, n - 15 + i, B(i)); Set(8, n - 8, true); }
        Format(0); int q = 0; for (int right = n - 1; right >= 1; right -= 2) { if (right == 6) right = 5; for (int s = 0; s < n; s++) for (int j = 0; j < 2; j++) { int x = right - j, y = (right + 1 & 2) == 0 ? n - 1 - s : s; if (!fix[x, y] && q < all.Count * 8) { m[x, y] = (all[q >> 3] >> 7 - (q & 7) & 1) != 0; q++; } } }
        bool Mask(int k, int x, int y) => k switch { 0 => (x + y) % 2 == 0, 1 => y % 2 == 0, 2 => x % 3 == 0, 3 => (x + y) % 3 == 0, 4 => (x / 3 + y / 2) % 2 == 0, 5 => x * y % 2 + x * y % 3 == 0, 6 => (x * y % 2 + x * y % 3) % 2 == 0, _ => ((x + y) % 2 + x * y % 3) % 2 == 0 };
        void Flip(int k) { for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) if (!fix[x, y] && Mask(k, x, y)) m[x, y] ^= true; }
        int Bad() { int s = 0, dark = 0; for (int i = 0; i < n; i++) foreach (bool h in new[] { false, true }) { int run = 0; bool last = false; for (int j = 0; j < n; j++) { bool c = h ? m[j, i] : m[i, j]; if (h && c) dark++; if (j > 0 && c == last) { run++; if (run == 5) s += 3; else if (run > 5) s++; } else { run = 1; last = c; } } } for (int y = 0; y + 1 < n; y++) for (int x = 0; x + 1 < n; x++) if (m[x, y] == m[x + 1, y] && m[x, y] == m[x, y + 1] && m[x, y] == m[x + 1, y + 1]) s += 3; return s + Math.Abs(dark * 20 / (n * n) - 10) * 10; }
        int best = 0, low = int.MaxValue; for (int k = 0; k < 8; k++) { Flip(k); Format(k); int s = Bad(); if (s < low) { low = s; best = k; } Flip(k); } Flip(best); Format(best); return m;
    }
}
/// <summary>Рисует код готовой картинкой: каждый квадратик ровно 12 точек, поэтому между ними нет щелей и камера читает его сразу.</summary>
class QrView : FrameworkElement
{
    BitmapSource pic; string text; public QrView(double size) { Width = Height = size; RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality); }
    public string Text => text;
    public void Set(string s)
    {
        if (s == text) return; text = s; pic = null; try { if (s != null) pic = Draw(Qr.Make(s)); } catch (Exception e) { Program.Log("qr: " + e.Message); } InvalidateVisual();
    }
    static BitmapSource Draw(bool[,] m)
    {
        const int k = 12; int n = m.GetLength(0), w = n * k; var px = new byte[w * w]; for (int y = 0; y < w; y++) for (int x = 0; x < w; x++) px[y * w + x] = (byte)(m[x / k, y / k] ? 0 : 255); var b = BitmapSource.Create(w, w, 96, 96, PixelFormats.Gray8, null, px, w); b.Freeze(); return b;
    }
    protected override void OnRender(DrawingContext dc) { dc.DrawRoundedRectangle(Brushes.White, null, new(0, 0, Width, Height), 14, 14); if (pic == null) return; double q = Width / (pic.PixelWidth / 12 + 8) * 4; dc.DrawImage(pic, new(q, q, Width - q * 2, Height - q * 2)); }
    /// <summary>Код во весь экран: старым камерам так проще. Любой щелчок закрывает.</summary>
    public static void Big(string url)
    {
        if (url == null) return; double s = Math.Min(Scr.W, Scr.H) * .72; var v = new QrView(s); v.Set(url); var w = new Window { Title = "Код для телефона", WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true, AllowsTransparency = true, Background = Ui.B("#D8000000"), Left = 0, Top = 0, Width = Scr.W, Height = Scr.H, Content = Ui.V(v, Ui.Text("Наведите камеру телефона. Щелчок закроет", 17).At(0, 18)) };
        ((StackPanel)w.Content).VerticalAlignment = VerticalAlignment.Center; ((StackPanel)w.Content).HorizontalAlignment = HorizontalAlignment.Center; ((FrameworkElement)((StackPanel)w.Content).Children[1]).HorizontalAlignment = HorizontalAlignment.Center; w.MouseLeftButtonUp += (_, _) => w.Close(); w.KeyDown += (_, _) => w.Close(); w.Show(); w.Activate();
    }
}
/// <summary>Пульт для телефона: маленький сайт внутри домашней сети. Открыть его можно только по ссылке из QR-кода.</summary>
static class Phone
{
    static TcpListener server; static int port; public static DateTime Seen; static readonly Lazy<byte[]> page = new(() => { using var s = typeof(Phone).Assembly.GetManifestResourceStream("phone.html"); var m = new MemoryStream(); s.CopyTo(m); return m.ToArray(); });
    public static string Error; public static bool On => server != null;
    [DllImport("user32.dll")] static extern void mouse_event(uint f, int x, int y, int d, IntPtr e); [DllImport("user32.dll")] static extern void keybd_event(byte k, byte s, uint f, IntPtr e);
    public static void NewToken() { Settings.S.PhoneToken = RandomNumberGenerator.GetString("abcdefghjkmnpqrstuvwxyz23456789", 11); Settings.Save(); Seen = default; }
    /// <summary>Адрес компьютера в домашней сети.</summary>
    public static string Address()
    {
        try { return NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback).Select(n => n.GetIPProperties()).Where(p => p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any))).SelectMany(p => p.UnicastAddresses).Select(a => a.Address).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && Home(a))?.ToString(); } catch { return null; }
    }
    static bool Home(IPAddress a) { if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4(); if (IPAddress.IsLoopback(a)) return true; var b = a.GetAddressBytes(); return b.Length == 4 && (b[0] == 10 || (b[0] == 192 && b[1] == 168) || (b[0] == 172 && b[1] is >= 16 and < 32)); }
    public static string Url(string ip = null) => server == null || (ip ??= Address()) == null ? null : $"http://{ip}:{port}/{Settings.S.PhoneToken}/";
    public static void Start()
    {
        if (server != null || !Settings.S.PhoneOn) return; if (Settings.S.PhoneToken is not { Length: 11 }) NewToken(); /* короткая ссылка — крупнее квадратики */ Check(); Error = null;
        for (port = Program.Testing ? 47640 : 47620; port < 47660; port++) try { var l = new TcpListener(IPAddress.Any, port); l.Start(); server = l; _ = Accept(l); return; } catch (SocketException) { } Error = "Не получилось открыть порт";
    }
    public static void Stop() { var l = server; server = null; try { l?.Stop(); } catch { } }
    static async Task Accept(TcpListener l) { while (server == l) { try { var c = await l.AcceptTcpClientAsync().ConfigureAwait(false); _ = Task.Run(() => Talk(c)); } catch { if (server != l) return; await Task.Delay(300).ConfigureAwait(false); } } }

    static async Task Talk(TcpClient c)
    {
        try
        {
            using (c)
            {
                if (c.Client.RemoteEndPoint is not IPEndPoint ep || !Home(ep.Address)) return; c.NoDelay = true; using var s = new BufferedStream(c.GetStream(), 16384);
                while (server != null)
                {
                    using var wait = new CancellationTokenSource(60000); using var reg = wait.Token.Register(c.Dispose); var head = new List<byte>(); while (true) { int b = s.ReadByte(); if (b < 0) return; head.Add((byte)b); int n = head.Count; if (n > 16000) return; if (n >= 4 && head[n - 1] == 10 && head[n - 2] == 13 && head[n - 3] == 10) break; }
                    var lines = Encoding.UTF8.GetString(head.ToArray()).Split("\r\n"); var first = lines[0].Split(' '); if (first.Length < 2) return; long len = 0; bool json = false; foreach (var h in lines.Skip(1)) { if (h.StartsWith("content-length:", StringComparison.OrdinalIgnoreCase)) long.TryParse(h[15..].Trim(), out len); if (h.StartsWith("content-type:", StringComparison.OrdinalIgnoreCase)) json = h.Contains("application/json", StringComparison.OrdinalIgnoreCase); }
                    var url = first[1].Split('?', 2); var p = url[0].Split('/'); var want = Encoding.ASCII.GetBytes(Settings.S.PhoneToken ?? ""); if (p.Length < 3 || want.Length == 0 || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(p[1]), want)) { await Task.Delay(800); await Reply(s, "404 Not Found", "text/plain", "нет"u8.ToArray()); return; } Seen = DateTime.Now;
                    if (first[0] == "GET") { if (p[2] == "") await Reply(s, "200 OK", "text/html; charset=utf-8", page.Value); else if (p[2] == "state") await Reply(s, "200 OK", "application/json", await State()); else if (p[2] == "cover") await Reply(s, "200 OK", "image/jpeg", Cover()); else await Reply(s, "404 Not Found", "text/plain", []); continue; }
                    if (first[0] != "POST") return; if (p[2] == "file") { wait.CancelAfter(TimeSpan.FromMinutes(20)); var name = await Take(s, url.Length > 1 ? Uri.UnescapeDataString(url[1]) : "файл", len); await Reply(s, "200 OK", "application/json", JsonSerializer.SerializeToUtf8Bytes(new { ok = name != null, name })); if (name == null) return; continue; }
                    if (p[2] != "do" || !json || len is <= 0 or > 20000) return; var body = new byte[len]; await s.ReadExactlyAsync(body); using var d = JsonDocument.Parse(body); await Program.Island.Dispatcher.InvokeAsync(() => Do(d.RootElement)); await Reply(s, "200 OK", "application/json", "{}"u8.ToArray());
                }
            }
        }
        catch (Exception e) { if (Program.Testing) Program.Log("phone: " + e.Message); }
    }
    static async Task Reply(Stream s, string code, string type, byte[] b) { await s.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {code}\r\nContent-Type: {type}\r\nContent-Length: {b.Length}\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nX-Content-Type-Options: nosniff\r\nX-Frame-Options: DENY\r\nConnection: keep-alive\r\n\r\n")); await s.WriteAsync(b); await s.FlushAsync(); }
    static async Task<byte[]> State() => await Program.Island.Dispatcher.InvokeAsync(() => JsonSerializer.SerializeToUtf8Bytes(new { title = Media.Has ? Media.Title : "", artist = Media.Artist, playing = Media.Playing, pos = Media.Position, dur = Media.Duration, vol = Math.Round(Volume.Value * 100), line = Lyrics.Current, cover = Media.Cover == null ? 0 : (Media.Title + Media.Artist).GetHashCode(), power = Settings.S.PhonePower, cpu = Math.Round(Pc.Cpu * 100), pc = Environment.MachineName }));
    static byte[] Cover() { var c = Media.Cover; if (c == null) return []; var e = new JpegBitmapEncoder { QualityLevel = 88 }; e.Frames.Add(BitmapFrame.Create(c)); var m = new MemoryStream(); e.Save(m); return m.ToArray(); }
    /// <summary>Файл с телефона кладётся в «Загрузки» и сам не открывается.</summary>
    static async Task<string> Take(Stream s, string name, long len)
    {
        if (len is <= 0 or > 2_000_000_000) return null; name = string.Concat(Path.GetFileName(name.Replace('/', '_').Replace('\\', '_')).Split(Path.GetInvalidFileNameChars())).Trim(' ', '.'); if (name == "") name = "файл"; if (name.Length > 120) name = name[^120..];
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"); Directory.CreateDirectory(dir); var to = Path.Combine(dir, name); for (int i = 2; File.Exists(to); i++) to = Path.Combine(dir, $"{Path.GetFileNameWithoutExtension(name)} ({i}){Path.GetExtension(name)}"); if (new DriveInfo(Path.GetPathRoot(dir)).AvailableFreeSpace < len + 200_000_000) return null;
        try { using (var f = File.Create(to)) { var b = new byte[81920]; while (len > 0) { int n = await s.ReadAsync(b.AsMemory(0, (int)Math.Min(b.Length, len))); if (n == 0) throw new IOException("обрыв"); await f.WriteAsync(b.AsMemory(0, n)); len -= n; } } } catch { try { File.Delete(to); } catch { } throw; }
        _ = Program.Island.Dispatcher.BeginInvoke(() => Program.Island.Flash("С телефона: " + Path.GetFileName(to), null, 6)); return Path.GetFileName(to);
    }

    static void Key_(byte k) { keybd_event(k, 0, 1, 0); keybd_event(k, 0, 3, 0); }
    static void Do(JsonElement e)
    {
        string a = e.GetProperty("a").GetString(); double V(string n = "v") => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? Math.Clamp(v.GetDouble(), -100000, 100000) : 0; string T() => e.TryGetProperty("v", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : "";
        switch (a)
        {
            case "play": if (Media.Has) Media.Toggle(); else Native.MediaKey(0xB3); break; case "next": Media.Next(); break; case "prev": Media.Prev(); break; case "seek": if (Media.Duration > 0) Media.Seek(Math.Clamp(V(), 0, 1) * Media.Duration); break;
            case "vol": Volume.Value = Math.Clamp(V() / 100, 0, 1); break; case "mute": Native.MediaKey(0xAD); break;
            case "move": mouse_event(1, (int)V("x"), (int)V("y"), 0, 0); break; case "click": { uint f = V() == 2 ? 8u : 2u; mouse_event(f, 0, 0, 0, 0); mouse_event(f * 2, 0, 0, 0, 0); break; } case "down": mouse_event(2, 0, 0, 0, 0); break; case "up": mouse_event(4, 0, 0, 0, 0); break; case "wheel": mouse_event(0x800, 0, 0, (int)V(), 0); break;
            case "text": Native.TypeText(T()); break; case "key": if (new Dictionary<string, byte> { ["enter"] = 13, ["back"] = 8, ["esc"] = 27, ["left"] = 37, ["up"] = 38, ["right"] = 39, ["down"] = 40, ["space"] = 32, ["tab"] = 9, ["f"] = 0x46, ["f5"] = 0x74, ["win"] = 0x5B }.TryGetValue(T(), out var k)) Key_(k); break;
            case "copy": if (T() != "") try { Clipboard.SetText(T()); Program.Island.Flash("Текст с телефона в буфере", null, 4); } catch { } break; case "desk": Native.MinimizeAll(); break;
            case "off" or "restart" or "sleep" or "lock" or "cancel" when Settings.S.PhonePower:
                if (a == "lock") Native.LockWorkStation(); else if (a == "sleep") System.Windows.Forms.Application.SetSuspendState(System.Windows.Forms.PowerState.Suspend, false, false); else if (a == "cancel") { Commands.Shell("shutdown.exe", "/a"); Program.Island.Flash("Выключение отменено", null, 4); } else { Commands.Shell("shutdown.exe", (a == "off" ? "/s" : "/r") + " /t 20"); Program.Island.Flash(a == "off" ? "Выключаюсь через 20 секунд: команда с телефона" : "Перезагружаюсь через 20 секунд: команда с телефона", null, 20); } break;
        }
    }
    /// <summary>Пропустит ли Windows телефон: null — ещё не знаем.</summary>
    public static bool? Allowed; static bool checking;
    public static void Check()
    {
        if (checking) return; checking = true; var t = new Thread(() =>
        {
            try
            {
                dynamic fw = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2")); int prof = fw.CurrentProfileTypes; bool on = false, ok = false, no = false; foreach (int p in new[] { 1, 2, 4 }) if ((prof & p) != 0) on |= (bool)fw.FirewallEnabled[p];
                foreach (dynamic x in fw.Rules) { string app = x.ApplicationName; if (app == null || !string.Equals(Environment.ExpandEnvironmentVariables(app), Environment.ProcessPath, StringComparison.OrdinalIgnoreCase) || !(bool)x.Enabled || (int)x.Direction != 1 || ((int)x.Profiles & prof) == 0) continue; if ((int)x.Action == 1) ok = true; else no = true; } Allowed = !on || (ok && !no); if (Program.Testing) Program.Log($"брандмауэр: включён {on}, разрешение {ok}, запрет {no}");
            }
            catch (Exception e) { Program.Log("firewall check: " + e.Message); Allowed = null; } finally { checking = false; }
        }) { IsBackground = true }; t.SetApartmentState(ApartmentState.STA); t.Start();
    }
    /// <summary>Просит Windows пропускать телефон из этой же сети. Windows сама спросит разрешения администратора.</summary>
    public static void Firewall()
    {
        var exe = Environment.ProcessPath; var cmd = $"/c netsh advfirewall firewall delete rule name=all dir=in program=\"{exe}\" & netsh advfirewall firewall add rule name=\"Ostrovok phone\" dir=in action=allow protocol=TCP localport={port} remoteip=localsubnet profile=any program=\"{exe}\"";
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", cmd) { UseShellExecute = true, Verb = "runas", WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden }); } catch (Exception e) { Program.Log("firewall: " + e.Message); } _ = Task.Delay(5000).ContinueWith(_ => Check());
    }
}

static partial class Pages
{
    public const int Remote = 15;
    static (FrameworkElement, Action) PhonePage()
    {
        var qr = new QrView(216) { Visibility = Visibility.Hidden }; var stat = Ui.Text("", 13, Ui.Accent, true, true); var link = Ui.Text("", 11.5, Ui.Dim, false, true); int t = 0; qr.Cursor = System.Windows.Input.Cursors.Hand; qr.ToolTip = "Нажмите, чтобы показать крупно"; qr.MouseLeftButtonUp += (_, _) => QrView.Big(qr.Text); var open = Ui.TextBtn("Открыть доступ телефону", Phone.Firewall, true, "\uE83D"); open.Visibility = Visibility.Collapsed; var off = Ui.Text("Включите пульт справа, и здесь появится код", 13, Ui.Dim, false, true); off.TextAlignment = TextAlignment.Center; off.Width = 180; var spot = new Grid { Width = 216, Height = 216 }; spot.Children.Add(new Border { Background = Ui.Card, CornerRadius = new(14), Child = off }); spot.Children.Add(qr);
        var left = Ui.V(spot, stat.At(0, 12, 0, 6), open, link.At(0, 4)); left.Width = 216; var sw = Ui.Switch("Пульт включён", "Телефон должен быть в той же сети Wi-Fi", () => S.PhoneOn, v => { S.PhoneOn = v; if (v) Phone.Start(); else Phone.Stop(); t = 0; });
        var how = Ui.Box(Ui.V(Head("Пульт с телефона"), sw, Ui.Switch("Разрешить выключать ПК", "Выключение, перезагрузка, сон и блокировка", () => S.PhonePower, v => S.PhonePower = v), Ui.Text("Наведите камеру телефона на код и откройте ссылку. Можно переключать песни, менять громкость, водить мышкой, печатать, отправлять файлы и выключать компьютер. Приложение на телефон не нужно.", 12.5, Ui.Dim, false, true).At(0, 8)));
        var help = Ui.Box(Ui.V(Head("Если страница не открывается"), Ui.Text("При первом включении Windows может спросить про доступ к сети: нажмите «Разрешить». Если не спросила или вы отказались, нажмите кнопку ниже: телефонам из вашей сети откроется доступ только к этому пульту.", 12, Ui.Dim, false, true).At(0, 0, 0, 10), Ui.Wrap(Ui.TextBtn("Разрешить в брандмауэре", Phone.Firewall, false, "\uE83D"), Ui.TextBtn("Новый код", () => { Phone.NewToken(); t = 0; }).Tip("Старые телефоны потеряют доступ"))));
        return (Ui.Cols("auto *", left, Scroll(Ui.V(how, help)).At(18)), () => { if (t % 50 == 0 && Phone.On) Phone.Check(); if (t++ % 10 == 0) { var u = Phone.Url(); qr.Set(u); qr.Visibility = u == null ? Visibility.Hidden : Visibility.Visible; link.Text = u == null ? "" : "Нажмите на код, чтобы показать его крупно. Или наберите в телефоне:\n" + u.Replace("http://", "") + "\n\nНе показывайте код чужим: по нему можно управлять этим ПК"; off.Text = Phone.Error ?? (Phone.On && u == null ? "Компьютер не подключён к домашней сети" : "Включите пульт справа, и здесь появится код"); } stat.Text = !Phone.On ? "" : (DateTime.Now - Phone.Seen).TotalSeconds < 6 ? "Телефон подключён" : Phone.Allowed == false ? "Windows не пускает телефон к этому ПК" : "Жду телефон"; open.Visibility = Phone.On && Phone.Allowed == false && (DateTime.Now - Phone.Seen).TotalSeconds > 6 ? Visibility.Visible : Visibility.Collapsed; });
    }
}
