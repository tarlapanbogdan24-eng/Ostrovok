using System.IO;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Ostrovok;

/// <summary>Связь с открытым почтовым сервером MQTT. Он видит только зашифрованные письма и передаёт их получателю.</summary>
sealed class Broker(string host, int port, string client, Func<string[]> topics, Action<string, byte[]> got, Action<Broker> up)
{
    public readonly string Host = host; public volatile bool Online; readonly SemaphoreSlim gate = new(1, 1); Stream io; int packet; readonly CancellationTokenSource stop = new();
    public void Start() => _ = Task.Run(Loop); public void Stop() { stop.Cancel(); try { io?.Dispose(); } catch { } }
    static byte[] Str(string s) { var b = Encoding.UTF8.GetBytes(s); return [(byte)(b.Length >> 8), (byte)b.Length, .. b]; }
    async Task Write(byte head, byte[] body)
    {
        var l = new List<byte> { head }; int n = body.Length; do { int d = n % 128; n /= 128; l.Add((byte)(n > 0 ? d | 128 : d)); } while (n > 0); l.AddRange(body); var s = io; if (s == null) throw new IOException("нет связи"); await gate.WaitAsync(); try { await s.WriteAsync(l.ToArray(), stop.Token); await s.FlushAsync(stop.Token); } finally { gate.Release(); }
    }
    byte[] Next() { int p = Interlocked.Increment(ref packet) % 65000 + 1; return [(byte)(p >> 8), (byte)p]; }
    public async Task Listen(params string[] t) { if (Online) try { await Write(0x82, [.. Next(), .. t.SelectMany(x => (byte[])[.. Str(x), 1])]); } catch { } }
    public async Task<bool> Send(string topic, byte[] data, bool keep = false) { if (!Online) return false; try { await Write((byte)(keep ? 0x33 : 0x32), [.. Str(topic), .. Next(), .. data]); return true; } catch { return false; } }
    async Task Loop()
    {
        int wait = 3; while (!stop.IsCancellationRequested)
        {
            try
            {
                using var tcp = new TcpClient { NoDelay = true }; using (var t = CancellationTokenSource.CreateLinkedTokenSource(stop.Token)) { t.CancelAfter(12000); await tcp.ConnectAsync(Host, port, t.Token); var ssl = new SslStream(tcp.GetStream()); await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = Host }, t.Token); io = ssl; }
                await Write(0x10, [.. Str("MQTT"), 4, 0, 0, 60, .. Str(client)]); var (h, b) = await Read(20); if (h >> 4 != 2 || b.Length < 2 || b[1] != 0) throw new IOException("отказ " + (b.Length > 1 ? b[1] : -1));
                Online = true; wait = 3; await Listen(topics()); up(this); using var ping = new Timer(async _ => { try { await Write(0xC0, []); } catch { } }, null, 25000, 25000);
                while (true)
                {
                    (h, b) = await Read(75); if (h >> 4 != 3 || b.Length < 2) continue; int tl = b[0] << 8 | b[1], q = h >> 1 & 3, at = 2 + tl + (q > 0 ? 2 : 0); if (b.Length < at) continue; if (q == 1) await Write(0x40, [b[2 + tl], b[3 + tl]]); try { got(Encoding.UTF8.GetString(b, 2, tl), b[at..]); } catch (Exception e) { Program.Log("friends msg: " + e.Message); }
                }
            }
            catch (Exception e) when (!stop.IsCancellationRequested) { if (Online || wait == 3) Program.Log($"friends {Host}: {e.Message}"); }
            catch { } Online = false; io = null; try { await Task.Delay(wait * 1000, stop.Token); } catch { return; } wait = Math.Min(90, wait * 2);
        }
    }
    async Task<(int Head, byte[] Body)> Read(int sec)
    {
        using var t = CancellationTokenSource.CreateLinkedTokenSource(stop.Token); t.CancelAfter(sec * 1000); var one = new byte[1]; await io.ReadExactlyAsync(one, t.Token); int h = one[0], n = 0, m = 1; for (int i = 0; ; i++) { await io.ReadExactlyAsync(one, t.Token); n += (one[0] & 127) * m; m *= 128; if ((one[0] & 128) == 0) break; if (i > 2) throw new IOException("длина"); } if (n > 100_000) throw new IOException("слишком длинное письмо"); var b = new byte[n]; await io.ReadExactlyAsync(b, t.Token); return (h, b);
    }
}

class ChatMsg { public string Id { get; set; } public bool Me { get; set; } public string Text { get; set; } public DateTime At { get; set; } public bool Got { get; set; } }
class OutMsg { public string Id { get; set; } public string Json { get; set; } public string NetMatch { get; set; } [JsonIgnore] public DateTime Sent; }
/// <summary>Партия с другом. State: ask — нас зовут, wait — ждём ответа, on — играем, no — отказ, quit — сдались.</summary>
class NetMatch
{
    public string Id { get; set; } public int Game { get; set; } public int Me { get; set; } public string State { get; set; } public bool IQuit { get; set; } public List<string> Moves { get; set; } = new(); [JsonIgnore] public Friend With; [JsonIgnore] public INetGame Board;
    public void Move(string m) { Moves.Add(m); Friends.SendMatch(this); }
}
/// <summary>Игра, в которую можно играть с другом.</summary>
interface INetGame { bool Apply(string move); bool Over { get; } }
class Friend
{
    public string Id { get; set; } public string Name { get; set; } public string Face { get; set; } = "cat"; public string Pk { get; set; }
    /// <summary>asking — ждём согласия друга, incoming — просится к нам, ok — друзья.</summary>
    public string State { get; set; }
    public List<ChatMsg> Chat { get; set; } = new(); public List<OutMsg> Out { get; set; } = new(); public List<string> Seen { get; set; } = new(); public List<NetMatch> Games { get; set; } = new(); public int Unread { get; set; } [JsonIgnore] public DateTime Last;
    [JsonIgnore] public bool Online => State == "ok" && (DateTime.Now - Last).TotalSeconds < 125;
}

/// <summary>Аккаунт, друзья и переписка. Ключ аккаунта лежит только на этом компьютере, письма читает только друг.</summary>
static class Friends
{
    class Me_ { public string Name { get; set; } public string Face { get; set; } public string Key { get; set; } public string Client { get; set; } }
    static Me_ me; static ECDiffieHellman key; static byte[] pk; static readonly List<Broker> brokers = new(); static DispatcherTimer timer; static int tick; static bool dirty;
    public static List<Friend> All = new(); public static string Id; public static int Version; public static bool Ready => me != null; public static string Name => me?.Name; public static string Face => me?.Face ?? "cat"; public static bool Connected => brokers.Any(b => b.Online); public static int Unread => All.Sum(f => f.Unread + (f.State == "incoming" ? 1 : 0) + f.Games.Count(g => g.State == "ask"));
    static string MeFile => Path.Combine(Settings.Dir, "account.json"); static string File_ => Path.Combine(Settings.Dir, "friends.json"); static readonly byte[] salt = Encoding.UTF8.GetBytes("ostrovok-friends-1"); const string abc = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    static Dispatcher Ui_ => Program.Island.Dispatcher;

    // ---------- аккаунт ----------
    public static string IdOf(byte[] spki) { var h = SHA256.HashData(spki); ulong v = 0; for (int i = 0; i < 8; i++) v = v << 8 | h[i]; var s = ""; for (int i = 0; i < 12; i++) s += abc[(int)(v >> (59 - i * 5) & 31)]; return s; }
    public static string Pretty(string id) => id == null ? "" : $"{id[..4]}-{id[4..8]}-{id[8..]}";
    static string Clean(string s) => new(s.ToUpperInvariant().Replace('O', '0').Replace('О', '0').Replace('I', '1').Replace('L', '1').Replace('А', 'A').Replace('В', 'B').Replace('С', 'C').Replace('Е', 'E').Replace('Н', 'H').Replace('К', 'K').Replace('М', 'M').Replace('Р', 'P').Replace('Т', 'T').Replace('Х', 'X').Where(abc.Contains).ToArray());
    static string Topic(string kind, string id) => "ostrovok/1/" + kind + "/" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(kind + id)))[..24].ToLowerInvariant();
    public static void Start()
    {
        try
        {
            if (!File.Exists(MeFile)) return; me = JsonSerializer.Deserialize<Me_>(File.ReadAllText(MeFile)); key = ECDiffieHellman.Create(); key.ImportPkcs8PrivateKey(ProtectedData.Unprotect(Convert.FromBase64String(me.Key), salt, DataProtectionScope.CurrentUser), out _); if (File.Exists(File_)) All = JsonSerializer.Deserialize<List<Friend>>(File.ReadAllText(File_)) ?? new();
            foreach (var f in All) foreach (var g in f.Games) g.With = f; Connect();
        }
        catch (Exception e) { Program.Log("friends: " + e.Message); me = null; }
    }
    public static void Create(string name, string face)
    {
        if (me != null) return; key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256); me = new() { Name = name, Face = face, Client = "os" + Convert.ToHexString(RandomNumberGenerator.GetBytes(9)), Key = Convert.ToBase64String(ProtectedData.Protect(key.ExportPkcs8PrivateKey(), salt, DataProtectionScope.CurrentUser)) }; SaveMe(); Connect(); Version++;
    }
    public static void Rename(string name, string face) { me.Name = name; me.Face = face; SaveMe(); foreach (var f in All.Where(f => f.State == "ok")) Reliable(f, new() { ["t"] = "who", ["n"] = me.Name, ["f"] = me.Face }); Version++; }
    static void SaveMe() => File.WriteAllText(MeFile, JsonSerializer.Serialize(me)); static void Save() { dirty = true; Version++; }
    public static void SaveNow() { if (!dirty || me == null) return; dirty = false; try { var t = File_ + ".tmp"; File.WriteAllText(t, JsonSerializer.Serialize(All)); File.Move(t, File_, true); } catch (Exception e) { Program.Log("friends save: " + e.Message); } }
    static void Connect()
    {
        pk = key.ExportSubjectPublicKeyInfo(); Id = IdOf(pk); string[] Topics() => Ui_.Invoke(() => new[] { Topic("in", Id) }.Concat(All.Where(f => f.Pk == null).Select(f => Topic("key", f.Id))).ToArray());
        foreach (var h in new[] { "broker.emqx.io", "broker.hivemq.com" }) { var b = new Broker(h, 8883, me.Client, Topics, (t, d) => Ui_.BeginInvoke(() => Got(t, d)), async x => { await x.Send(Topic("key", Id), pk, true); _ = Ui_.BeginInvoke(() => { Version++; Hello(true); }); }); brokers.Add(b); b.Start(); }
        timer = new() { Interval = TimeSpan.FromSeconds(1) }; timer.Tick += (_, _) => { tick++; if (tick % 50 == 0) Hello(false); if (tick % 5 == 0) { Flush(); SaveNow(); } }; timer.Start();
    }
    public static void Stop() { SaveNow(); foreach (var f in All.Where(f => f.Online)) Raw(f, new() { ["t"] = "off" }); if (All.Any(f => f.Online)) Thread.Sleep(150); foreach (var b in brokers) b.Stop(); }

    // ---------- письма ----------
    static byte[] Secret(byte[] other, string from, string to) { using var o = ECDiffieHellman.Create(); o.ImportSubjectPublicKeyInfo(other, out _); return HKDF.DeriveKey(HashAlgorithmName.SHA256, key.DeriveRawSecretAgreement(o.PublicKey), 32, salt, Encoding.UTF8.GetBytes(from + ">" + to)); }
    static byte[] Seal(Friend f, string json)
    {
        var text = Encoding.UTF8.GetBytes(json); var nonce = RandomNumberGenerator.GetBytes(12); var tag = new byte[16]; var ct = new byte[text.Length]; using var a = new AesGcm(Secret(Convert.FromBase64String(f.Pk), Id, f.Id), 16); a.Encrypt(nonce, text, ct, tag, pk); return [1, (byte)pk.Length, .. pk, .. nonce, .. tag, .. ct];
    }
    static (string From, byte[] Pk, JsonElement Body)? Open(byte[] d)
    {
        try { if (d.Length < 32 || d[0] != 1) return null; int n = d[1]; var from = d[2..(2 + n)]; var id = IdOf(from); int p = 2 + n; var text = new byte[d.Length - p - 28]; using var a = new AesGcm(Secret(from, id, Id), 16); a.Decrypt(d.AsSpan(p, 12), d.AsSpan(p + 28), d.AsSpan(p + 12, 16), text, from); using var j = JsonDocument.Parse(text); return (id, from, j.RootElement.Clone()); } catch { return null; }
    }
    static void Raw(Friend f, Dictionary<string, object> m) { if (f.Pk != null) Post(f, JsonSerializer.Serialize(m)); }
    static void Post(Friend f, string json) { try { var d = Seal(f, json); foreach (var b in brokers) _ = b.Send(Topic("in", f.Id), d); } catch (Exception e) { Program.Log("friends send: " + e.Message); } }
    /// <summary>Письмо повторяется, пока друг не подтвердит, что получил.</summary>
    static string Reliable(Friend f, Dictionary<string, object> m, string match = null)
    {
        var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(8)); m["id"] = id; if (match != null) f.Out.RemoveAll(o => o.NetMatch == match); var o = new OutMsg { Id = id, Json = JsonSerializer.Serialize(m), NetMatch = match }; f.Out.Add(o); if (f.Pk != null && Connected) { o.Sent = DateTime.Now; Post(f, o.Json); } Save(); return id;
    }
    static void Flush(Friend only = null) { if (!Connected) return; foreach (var f in only != null ? [only] : All) if (f.Pk != null && (f.Online || f.State == "asking" || only != null)) foreach (var o in f.Out.Where(o => (DateTime.Now - o.Sent).TotalSeconds > (f.Online ? 8 : 60)).Take(12)) { o.Sent = DateTime.Now; Post(f, o.Json); } }
    static void Hello(bool first) { foreach (var f in All.Where(f => f.State == "ok")) Raw(f, new() { ["t"] = "on", ["hi"] = first }); }

    static string S(JsonElement e, string n, int max = 60) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() is var s && s.Length > max ? s[..max] : v.GetString() : null;
    static string GoodFace(string f) => PixelFace.Kinds.Any(k => k.Id == f) ? f : "cat";
    static void Got(string topic, byte[] data)
    {
        if (All.FirstOrDefault(f => f.Pk == null && Topic("key", f.Id) == topic) is { } ask) { if (data.Length < 200 && IdOf(data) == ask.Id) { ask.Pk = Convert.ToBase64String(data); foreach (var o in ask.Out) o.Sent = default; Save(); Flush(ask); } return; }
        if (topic != Topic("in", Id) || Open(data) is not { } m) return; var b = m.Body; string t = S(b, "t"), id = S(b, "id"); var f = All.FirstOrDefault(x => x.Id == m.From);
        if (f == null) { if (t != "req" || All.Count(x => x.State == "incoming") >= 20) return; f = new() { Id = m.From, State = "incoming", Name = Nice(S(b, "n")), Face = GoodFace(S(b, "f")) }; All.Add(f); Tell($"{f.Name} хочет дружить", f); }
        f.Pk ??= Convert.ToBase64String(m.Pk); if (t == "ack") { f.Last = DateTime.Now; f.Out.RemoveAll(o => o.Id == id); foreach (var c in f.Chat.Where(c => c.Id == id)) c.Got = true; Save(); return; }
        if (t == "bye") { All.Remove(f); Save(); return; } if (t == "off") { f.Last = default; Version++; return; }
        if (id != null) { Raw(f, new() { ["t"] = "ack", ["id"] = id }); if (f.Seen.Contains(id)) return; f.Seen.Add(id); if (f.Seen.Count > 300) f.Seen.RemoveRange(0, 100); }
        switch (t)
        {
            case "req": if (f.State != "incoming") { f.State = "ok"; f.Name = Nice(S(b, "n")); f.Face = GoodFace(S(b, "f")); f.Out.RemoveAll(o => o.Json.Contains("\"req\"")); Reliable(f, new() { ["t"] = "ok", ["n"] = me.Name, ["f"] = me.Face }); } break;
            case "ok": if (f.State == "asking") { f.State = "ok"; Tell($"{f.Name = Nice(S(b, "n"))} теперь ваш друг", f); f.Face = GoodFace(S(b, "f")); } break;
            case "who" when f.State == "ok": f.Name = Nice(S(b, "n")); f.Face = GoodFace(S(b, "f")); break;
            case "on" when f.State == "ok": { bool was = f.Online; f.Last = DateTime.Now; if (b.TryGetProperty("hi", out var hi) && hi.ValueKind == JsonValueKind.True) Raw(f, new() { ["t"] = "on" }); if (!was) foreach (var o in f.Out) o.Sent = default; Flush(f); Version++; return; }
            case "msg" when f.State == "ok" && S(b, "x", 2000) is { Length: > 0 } x: f.Last = DateTime.Now; f.Chat.Add(new() { Id = id, Text = x, At = DateTime.Now, Got = true }); if (f.Chat.Count > 500) f.Chat.RemoveAt(0); if (!Pages.Chatting(f)) { f.Unread++; Tell($"{f.Name}: {x.Replace('\n', ' ')}", f); } break;
            case "game" when f.State == "ok": GotMatch(f, b); break;
        }
        Save();
    }
    static string Nice(string s) { s = new string((s ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim(); return s == "" ? "Без имени" : s.Length > 24 ? s[..24] : s; }
    static void Tell(string s, Friend f) { if (Settings.S.ChatFlash) Program.Island.Flash(s, null, 6); }

    // ---------- действия ----------
    /// <summary>Возвращает текст ошибки или null.</summary>
    public static string Add(string code)
    {
        var id = Clean(code); if (id.Length != 12) return "В коде должно быть 12 букв и цифр"; if (id == Id) return "Это ваш собственный код"; var f = All.FirstOrDefault(x => x.Id == id); if (f != null) { if (f.State != "incoming") return f.State == "ok" ? "Вы уже друзья" : "Запрос уже отправлен"; Accept(f); return null; }
        f = new() { Id = id, State = "asking", Name = Pretty(id) }; All.Add(f); Reliable(f, new() { ["t"] = "req", ["n"] = me.Name, ["f"] = me.Face }); foreach (var b in brokers) _ = b.Listen(Topic("key", id)); return null;
    }
    public static void Accept(Friend f) { f.State = "ok"; f.Last = DateTime.Now; Reliable(f, new() { ["t"] = "ok", ["n"] = me.Name, ["f"] = me.Face }); }
    public static void Remove(Friend f) { Raw(f, new() { ["t"] = "bye" }); All.Remove(f); Save(); }
    public static void Say(Friend f, string text) { text = text.Trim(); if (text == "") return; if (text.Length > 2000) text = text[..2000]; var id = Reliable(f, new() { ["t"] = "msg", ["x"] = text }); f.Chat.Add(new() { Id = id, Me = true, Text = text, At = DateTime.Now }); Save(); }
    public static void Read(Friend f) { if (f.Unread == 0) return; f.Unread = 0; Save(); }

    // ---------- игры ----------
    public static readonly Dictionary<int, string> Games = new() { [0] = "Шахматы", [1] = "Шашки", [9] = "Четыре в ряд" };
    public static NetMatch Invite(Friend f, int game) { f.Games.RemoveAll(g => g.Game == game); var m = new NetMatch { Id = Convert.ToHexString(RandomNumberGenerator.GetBytes(6)), Game = game, Me = Random.Shared.Next(2) == 0 ? 1 : -1, State = "wait", With = f }; f.Games.Add(m); SendMatch(m); return m; }
    public static void Answer(NetMatch m, bool yes) { m.State = yes ? "on" : "no"; SendMatch(m); if (!yes) m.With.Games.Remove(m); Save(); }
    public static void Quit(NetMatch m) { if (m.State is "on" or "wait") { m.State = "quit"; m.IQuit = true; SendMatch(m); } }
    public static void SendMatch(NetMatch m) => Reliable(m.With, new() { ["t"] = "game", ["g"] = m.Id, ["k"] = m.Game, ["side"] = -m.Me, ["m"] = m.Moves, ["s"] = m.State == "wait" ? "ask" : m.State }, m.Id);
    static void GotMatch(Friend f, JsonElement b)
    {
        string g = S(b, "g"), s = S(b, "s"); int k = b.GetProperty("k").GetInt32(), side = b.GetProperty("side").GetInt32(); if (g == null || !Games.ContainsKey(k) || side is not (1 or -1)) return; var moves = b.GetProperty("m").EnumerateArray().Take(1000).Select(x => x.GetString()).ToList(); var m = f.Games.FirstOrDefault(x => x.Id == g);
        if (m == null) { if (s != "ask") return; f.Games.RemoveAll(x => x.Game == k); m = new() { Id = g, Game = k, Me = side, State = "ask", With = f }; f.Games.Add(m); Tell($"{f.Name} зовёт играть: {Games[k]}", f); return; }
        if (s == "no") { m.State = "no"; Tell($"{f.Name} не может сейчас играть", f); return; } if (s == "quit") { if (m.State != "quit") { m.State = "quit"; Tell($"{f.Name} больше не играет", f); } return; } if (s != "on") return;
        if (m.State == "wait") { m.State = "on"; Tell($"{f.Name} играет с вами: {Games[k]}", f); } var board = Pages.BoardOf(m); if (moves.Count <= m.Moves.Count || !m.Moves.SequenceEqual(moves.Take(m.Moves.Count))) return;
        foreach (var x in moves.Skip(m.Moves.Count)) { if (x == null || !board.Apply(x)) { Program.Log("friends: недопустимый ход"); return; } m.Moves.Add(x); } if (!Pages.Playing(m)) Tell($"{f.Name} сделал ход. Ваша очередь".Replace("сделал ход", "ходит: " + Games[k]), f);
    }
}

static partial class Pages
{
    public const int People = 14; static Friend chat; static NetMatch match;
    public static bool Chatting(Friend f) => Program.Island.Expanded && Program.Island.Page == People && chat == f; public static bool Playing(NetMatch m) => Program.Island.Expanded && Program.Island.Page == Play && match == m;
    public static INetGame BoardOf(NetMatch m) => m.Board ??= m.Game switch { 0 => new ChessGame(m), 1 => new DraughtGame(m), _ => new FourGame(m) };
    public static void OpenMatch(NetMatch m) { match = m; Program.Island.Refresh(Play); Program.Island.Expand(Play); }

    static (FrameworkElement, Action) FriendsPage()
    {
        if (!Friends.Ready) return NewAccount(); int ver = -1; var list = new StackPanel(); var right = new Grid(); var err = Ui.Text("", 11.5, Ui.Dim, false, true); var code = Ui.Input("", 138); code.ToolTip = "Код друга"; if (chat != null && !Friends.All.Contains(chat)) chat = null; Action chatTick = null; Friend shown = null; string key = null;
        void Add() { if (code.Text.Trim() == "") return; err.Text = Friends.Add(code.Text) ?? "Запрос отправлен. Друг увидит его в своём Островке"; if (err.Text.StartsWith("Запрос отпр")) code.Text = ""; } code.KeyDown += (_, e) => { if (e.Key == Key.Enter) Add(); };
        var state = Ui.Text("", 11, Ui.Dim); var copy = Ui.IconBtn("\uE8C8", 12, () => { try { Clipboard.SetText(Friends.Pretty(Friends.Id)); err.Text = "Код скопирован, отправьте его другу"; } catch { } }).Tip("Скопировать код"); var my = Ui.Text(Friends.Pretty(Friends.Id), 13, Ui.Accent, true);
        var face = new PixelFace(34, Friends.Face) { Cursor = Cursors.Hand, ToolTip = "Сменить лицо" }; face.MouseLeftButtonUp += (_, e) => { e.Handled = true; int i = Array.FindIndex(PixelFace.Kinds, k => k.Id == Friends.Face); Friends.Rename(Friends.Name, PixelFace.Kinds[(i + 1) % PixelFace.Kinds.Length].Id); Program.Island.Refresh(People); };
        var card = Ui.Box(Ui.V(Ui.Cols("44 *", face, Ui.V(Ui.Text(Friends.Name, 14, null, true), state)), Ui.Text("Ваш код для друзей", 11, Ui.Dim).At(0, 8), Ui.Cols("* auto", my, copy), Ui.Text("Добавить друга", 11, Ui.Dim).At(0, 6, 0, 3), Ui.Cols("* auto", code, Ui.Btn(Ui.Icon("\uE710", 12), Add).At(6)), err.At(0, 4)), 11);
        void Fill()
        {
            list.Children.Clear(); foreach (var f in Friends.All.OrderBy(f => f.State != "incoming").ThenByDescending(f => f.Online).ThenByDescending(f => f.Chat.LastOrDefault()?.At ?? default))
            {
                var dot = new Border { Width = 9, Height = 9, CornerRadius = new(5), Background = f.Online ? Ui.Green : Ui.Hover, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom }; var pic = new Grid { Width = 32, Height = 32 }; pic.Children.Add(new PixelFace(32, f.Face)); pic.Children.Add(dot); int n = f.Unread + f.Games.Count(g => g.State == "ask");
                var info = Ui.V(Ui.Text(f.Name, 13, null, true), Ui.Text(f.State == "asking" ? "Ждём согласия" : f.State == "incoming" ? "Хочет дружить" : f.Online ? "В сети" : f.Chat.LastOrDefault()?.Text.Replace('\n', ' ') ?? "Не в сети", 11, Ui.Dim)); FrameworkElement end = n > 0 ? new Border { Background = Ui.Accent, CornerRadius = new(9), Padding = new(6, 1, 6, 1), VerticalAlignment = VerticalAlignment.Center, Child = Ui.Text(n.ToString(), 11, Ui.Dark, true) } : new Border();
                FrameworkElement body = Ui.Cols("42 * auto", pic, info, end); if (f.State == "incoming") body = Ui.V(body, Ui.H(Ui.TextBtn("Дружить", () => { Friends.Accept(f); chat = f; }, true), Ui.TextBtn("Нет", () => Friends.Remove(f))).At(0, 8)); var b = new Border { CornerRadius = new(11), Padding = new(8, 7, 8, 7), Margin = new(0, 0, 0, 4), Background = f == chat ? Ui.Hover : Ui.Card, Cursor = Cursors.Hand, Child = body }; b.MouseLeftButtonUp += (_, e) => { e.Handled = true; if (f.State == "incoming") return; chat = f; Friends.Version++; }; list.Children.Add(b);
            }
            if (Friends.All.Count == 0) list.Children.Add(Ui.Text("Здесь появятся друзья. У друга тоже должен стоять Островок с этим разделом.", 12, Ui.Dim, false, true).At(2, 4));
        }
        var left = new DockPanel(); DockPanel.SetDock(card, Dock.Top); left.Children.Add(card); left.Children.Add(Scroll(list));
        return (Ui.Cols("212 *", left, right.At(12)), () =>
        {
            state.Text = Friends.Connected ? "В сети" : "Подключаюсь…"; if (chat != null && !Friends.All.Contains(chat)) { chat = null; ver = -1; } if (ver != Friends.Version) { ver = Friends.Version; Fill(); }
            var k = chat?.Id + chat?.State; if (key != k || shown != chat) { key = k; shown = chat; right.Children.Clear(); chatTick = null; if (chat == null) right.Children.Add(Ui.Box(Ui.V(Head("Друзья"), Ui.Text("Отправьте свой код другу или впишите его код слева. Потом можно переписываться и играть вместе в шахматы, шашки и четыре в ряд.", 13, Ui.Dim, false, true), Ui.Text("Сообщения идут через бесплатные открытые серверы, но зашифрованы: прочитать их можете только вы и друг. Если друг не в сети, письмо подождёт и дойдёт, когда вы оба будете в Островке.", 12, Ui.Dim, false, true).At(0, 10)))); else { var (v, u) = ChatView(chat); right.Children.Add(v); chatTick = u; } } chatTick?.Invoke();
        });
    }
    static (FrameworkElement, Action) NewAccount()
    {
        string face = PixelFace.Kinds.Any(k => k.Id == S.Face) ? S.Face : "cat"; var name = Ui.Input("", 260); name.MaxLength = 24; name.HorizontalAlignment = HorizontalAlignment.Left; var err = Ui.Text("", 12, Ui.Red); var row = new WrapPanel(); void Faces() { row.Children.Clear(); foreach (var (id, _) in PixelFace.Kinds) { var k = id; var b = Ui.Btn(new PixelFace(52, k), () => { face = k; Faces(); }, face == k ? Ui.Accent : Ui.Card, 10, 14); b.Margin = new(0, 0, 8, 0); row.Children.Add(b); } } Faces();
        void Go() { var n = name.Text.Trim(); if (n == "") { err.Text = "Напишите имя"; return; } Friends.Create(n, face); Program.Island.Refresh(People); } name.KeyDown += (_, e) => { if (e.Key == Key.Enter) Go(); };
        return (Scroll(Ui.V(Ui.Box(Ui.V(Head("Аккаунт для друзей"), Ui.Text("Почта, телефон и пароль не нужны. Островок даст вам код: отправьте его другу, и вы сможете переписываться и играть вместе.", 13, Ui.Dim, false, true), Ui.Text("Как вас зовут", 12, Ui.Dim).At(0, 14, 0, 4), name.At(), err, Ui.Text("Лицо", 12, Ui.Dim).At(0, 12, 0, 6), row, Ui.Wrap(Ui.TextBtn("Создать аккаунт", Go, true)).At(0, 16))), Ui.Box(Ui.Text("Имя увидят только те, с кем вы дружите. Сообщения шифруются на вашем компьютере и идут через бесплатные открытые серверы. Аккаунт живёт в папке «data» рядом с Островком: если её удалить, код будет новый.", 12, Ui.Dim, false, true)))), null);
    }
    static (FrameworkElement, Action) ChatView(Friend f)
    {
        var msgs = new StackPanel(); var sc = Scroll(msgs); int ver = -1; bool pinned = true; sc.ScrollChanged += (_, e) => { if (e.ExtentHeightChange == 0) pinned = sc.VerticalOffset > sc.ScrollableHeight - 30; else if (pinned) sc.ScrollToBottom(); };
        var box = Ui.Input("", double.NaN); box.MaxLength = 2000; box.TextWrapping = TextWrapping.Wrap; box.MaxHeight = 70; void Send() { if (f.State != "ok") return; pinned = true; Friends.Say(f, box.Text); box.Text = ""; } box.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None) { e.Handled = true; Send(); } };
        var title = Ui.Text(f.Name, 15, null, true); var sub = Ui.Text("", 11, Ui.Dim); var bar = new StackPanel(); bool sure = false; Border del = null; del = Ui.IconBtn("\uE74D", 12, () => { if (sure) { Friends.Remove(f); return; } sure = true; sub.Text = "Нажмите ещё раз, чтобы удалить друга"; }); del.ToolTip = "Удалить друга";
        var play = Ui.H(Friends.Games.Select(g => { var b = Ui.Btn(Ui.Text(g.Value, 11.5), () => { if (f.State != "ok") return; var m = f.Games.FirstOrDefault(x => x.Game == g.Key && x.State == "on" && !BoardOf(x).Over); OpenMatch(m ?? Friends.Invite(f, g.Key)); }, null, 9, 9); b.ToolTip = "Играть вместе"; b.Margin = new(0, 0, 5, 0); return (UIElement)b; }).ToArray());
        void Fill()
        {
            bar.Children.Clear(); foreach (var m in f.Games.Where(g => g.State == "ask")) bar.Children.Add(new Border { Background = Ui.Accent, CornerRadius = new(11), Padding = new(12, 7, 6, 0), Margin = new(0, 6, 0, 0), Child = Ui.Cols("* auto", Ui.Text($"Зовёт играть: {Friends.Games[m.Game]}", 13, Ui.Dark, true).At(0, 0, 0, 7), Ui.H(Ui.Btn(Ui.Text("Играть", 12.5), () => { Friends.Answer(m, true); OpenMatch(m); }, Ui.B("#E0101218")).At(0, 0, 6, 7), Ui.Btn(Ui.Text("Не сейчас", 12.5), () => Friends.Answer(m, false), Ui.B("#90101218")).At(0, 0, 0, 7))) });
            msgs.Children.Clear(); DateTime day = default; foreach (var c in f.Chat.TakeLast(150))
            {
                if (c.At.Date != day) { day = c.At.Date; var d = Ui.Text(day == DateTime.Today ? "Сегодня" : day.ToString("d MMMM", Ui.Ru), 11, Ui.Dim); d.HorizontalAlignment = HorizontalAlignment.Center; msgs.Children.Add(d.At(0, 6, 0, 6)); }
                var t = Ui.Text(c.Text, 13.5, c.Me ? Ui.Dark : Ui.Fg, false, true); t.TextTrimming = TextTrimming.None; var at = Ui.Text(c.At.ToString("HH:mm") + (c.Me ? c.Got ? "  ✓" : "  …" : ""), 10, c.Me ? Ui.B("#90000000") : Ui.Dim); at.HorizontalAlignment = HorizontalAlignment.Right; var b = new Border { Background = c.Me ? Ui.Accent : Ui.Hover, CornerRadius = new(13), Padding = new(11, 6, 11, 5), Margin = new(c.Me ? 50 : 0, 0, c.Me ? 0 : 50, 5), HorizontalAlignment = c.Me ? HorizontalAlignment.Right : HorizontalAlignment.Left, Child = Ui.V(t, at), ToolTip = "Двойной щелчок копирует" }; b.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) try { Clipboard.SetText(c.Text); } catch { } }; msgs.Children.Add(b);
            }
            if (f.Chat.Count == 0) msgs.Children.Add(Ui.Text(f.State == "asking" ? f.Pk == null ? "Ищу друга по коду. Он найдётся, когда включит свой Островок." : "Запрос отправлен. Как только друг согласится, здесь можно будет писать." : "Напишите первое сообщение.", 13, Ui.Dim, false, true).At(0, 8)); if (pinned) sc.Dispatcher.BeginInvoke(sc.ScrollToBottom, DispatcherPriority.Background);
        }
        var song = Ui.IconBtn("\uE8D6", 13, () => { if (Media.Has) box.Text = $"Слушаю: {Media.Title}{(Media.Artist != "" ? " — " + Media.Artist : "")}"; }).Tip("Вставить песню, которая играет"); var head = Ui.V(Ui.Cols("* auto", Ui.V(title, sub), Ui.H(play, del)), bar); var foot = Ui.Cols("auto * auto", song, box.At(4, 0, 6), Ui.Btn(Ui.Icon("\uE724", 14, Ui.Dark), Send, Ui.Accent, 13, 11)); var dock = new DockPanel(); DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(foot, Dock.Bottom); dock.Children.Add(head); dock.Children.Add(foot); dock.Children.Add(sc.At(0, 10, 0, 8)); var p = Ui.Box(dock, 13); p.Margin = new();
        return (p, () => { if (Program.Island.Expanded) Friends.Read(f); title.Text = f.Name; if (!sure) sub.Text = f.State == "asking" ? "Ждём согласия" : f.Online ? "В сети" : "Не в сети"; if (ver != Friends.Version) { ver = Friends.Version; Fill(); } });
    }
}
