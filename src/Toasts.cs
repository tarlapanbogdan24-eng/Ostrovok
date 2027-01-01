using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media.Imaging;
using System.Xml.Linq;

namespace Ostrovok;

/// <summary>Сообщения из программ: имя, значок и текст на острове. Берутся уведомления, которые Windows уже показала, и никуда не отправляются.</summary>
static class Toasts
{
    public record Note(string Aumid, string App, string Launch, string From, string Text)
    {
        public BitmapSource Icon; public bool Long => From.Length + Text.Length > 84; public string Short => Long && Text.Length > 64 ? Text[..60].TrimEnd() + "… нажмите, чтобы открыть" : Text;
    }
    public static Note Now { get; private set; } static DateTime until; static readonly Queue<(Note N, DateTime At)> queue = new(); static long last = -1; static int busy, tick, fails;
    /// <summary>Программы, от которых уже приходили сообщения: их можно выключить в настройках.</summary>
    public static readonly Dictionary<string, string> Seen = new();
    static Settings S => Settings.S;

    /// <summary>Пять раз в секунду, вместе с островом.</summary>
    public static void Tick()
    {
        if (!S.ToastsOn) { Now = null; queue.Clear(); last = -1; return; }
        if (++tick % 5 == 0 && fails < 20 && Interlocked.Exchange(ref busy, 1) == 0) Task.Run(() => { try { Poll(); fails = 0; } catch (Exception e) { if (fails++ == 0) Program.Log("сообщения: " + e.Message); } finally { busy = 0; } });
        var isl = Program.Island; if (Now != null && (DateTime.Now > until && !isl.Hovered || isl.Expanded)) Now = null; if (Now != null || !isl.IsVisible || isl.Expanded || Assistant.Busy) return;
        lock (queue) while (queue.Count > 0) { var (n, at) = queue.Dequeue(); if ((DateTime.Now - at).TotalSeconds > 60) continue; Now = n; until = DateTime.Now.AddSeconds(n.Long ? 10 : Math.Clamp(4 + n.Text.Length / 14.0, 5, 9)); return; }
    }
    public static void Keep() { if (Now != null) until = DateTime.Now.AddSeconds(3); }

    // ---------- чтение ----------
    [DllImport("winsqlite3")] static extern int sqlite3_open_v2(byte[] f, out IntPtr db, int flags, IntPtr vfs); [DllImport("winsqlite3")] static extern int sqlite3_close(IntPtr db); [DllImport("winsqlite3")] static extern int sqlite3_busy_timeout(IntPtr db, int ms);
    [DllImport("winsqlite3")] static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int n, out IntPtr st, IntPtr tail); [DllImport("winsqlite3")] static extern int sqlite3_step(IntPtr st); [DllImport("winsqlite3")] static extern int sqlite3_finalize(IntPtr st);
    [DllImport("winsqlite3")] static extern long sqlite3_column_int64(IntPtr st, int i); [DllImport("winsqlite3")] static extern IntPtr sqlite3_column_blob(IntPtr st, int i); [DllImport("winsqlite3")] static extern int sqlite3_column_bytes(IntPtr st, int i);
    static string Str(IntPtr st, int i) { var p = sqlite3_column_blob(st, i); int n = sqlite3_column_bytes(st, i); if (p == IntPtr.Zero || n == 0) return ""; var b = new byte[n]; Marshal.Copy(p, b, 0, n); return Encoding.UTF8.GetString(b); }
    static byte[] Z(string s) => Encoding.UTF8.GetBytes(s + "\0");
    static readonly string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\Notifications\wpndatabase.db");

    static void Poll()
    {
        if (sqlite3_open_v2(Z(file), out var db, 1, IntPtr.Zero) != 0) { sqlite3_close(db); throw new IOException("не открылась база уведомлений"); } var rows = new List<(string Who, string Xml)>();
        try
        {
            sqlite3_busy_timeout(db, 300); var sql = last < 0 ? "select ifnull(max(Id),0) from Notification" : $"select n.Id,h.PrimaryId,n.Payload from Notification n join NotificationHandler h on h.RecordId=n.HandlerId where n.Type='toast' and n.Id>{last} order by n.Id limit 8";
            if (sqlite3_prepare_v2(db, Z(sql), -1, out var st, IntPtr.Zero) != 0) throw new IOException("база уведомлений устроена иначе");
            try { while (sqlite3_step(st) == 100) { long id = sqlite3_column_int64(st, 0); if (last < 0) { last = id; return; } last = id; rows.Add((Str(st, 1), Str(st, 2))); } } finally { sqlite3_finalize(st); }
        }
        finally { sqlite3_close(db); }
        foreach (var (who, xml) in rows) if (Parse(who, xml) is { } n) Add(n);
    }
    public static Note Parse(string who, string xml)
    {
        if (who.StartsWith("Windows.") || who.StartsWith("Microsoft.Explorer") || who.StartsWith("Microsoft.Windows.")) return null; // служебные сообщения самой Windows
        XElement x; try { x = XElement.Parse(xml.TrimStart('\uFEFF', ' ', '\r', '\n')); } catch { return null; }
        var t = x.Descendants().Where(e => e.Name.LocalName == "text" && (string)e.Attribute("placement") != "attribution" && e.Ancestors().Any(a => a.Name.LocalName == "visual")).Select(e => string.Join(" ", e.Value.Split((char[])null, StringSplitOptions.RemoveEmptyEntries))).Where(s => s != "").ToList(); if (t.Count == 0) return null;
        return new(who, Apps.NameOf(who) ?? (who.StartsWith("Chrome") ? "Chrome" : who.Split('!', '_')[0].Split('.').Last()), (string)x.Attribute("launch") ?? "", t.Count > 1 ? t[0] : "", string.Join(" ", t.Count > 1 ? t.Skip(1) : t));
    }
    public static void Add(Note n)
    {
        lock (Seen) Seen[n.Aumid] = n.App; if (S.ToastSkip.Contains(n.Aumid)) return;
        Shell.Later(() => { try { n.Icon = Shell.Icon(@"shell:AppsFolder\" + n.Aumid, 48); } catch { } lock (queue) { queue.Enqueue((n, DateTime.Now)); while (queue.Count > 12) queue.Dequeue(); } });
    }

    // ---------- открыть чат ----------
    [ComImport, Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")] class Activator_ { }
    [ComImport, Guid("2E941141-7F97-4756-BA1D-9DECDE894A3D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IActivator { [PreserveSig] int Activate([MarshalAs(UnmanagedType.LPWStr)] string id, [MarshalAs(UnmanagedType.LPWStr)] string args, int opt, out int pid); }
    [ComImport, Guid("53E31837-6600-4A81-9395-75CFFE746F94"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface ICallback { [PreserveSig] int Activate([MarshalAs(UnmanagedType.LPWStr)] string id, [MarshalAs(UnmanagedType.LPWStr)] string args, IntPtr data, int n); }
    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
    /// <summary>Открывает программу там же, где её открыло бы само уведомление: в нужном чате.</summary>
    public static void Open()
    {
        var n = Now; Now = null; if (n == null) return; AllowSetForegroundWindow(-1);
        Shell.Later(() =>
        {
            try
            {
                if (n.Aumid.Contains('!')) { int r = ((IActivator)new Activator_()).Activate(n.Aumid, n.Launch, 0, out _); if (r == 0) return; Program.Log($"сообщение: {n.App} {r:X}"); }
                else if (n.Launch != "" && Clsid(n.Aumid) is { } id && Type.GetTypeFromCLSID(id) is { } t) { int r = ((ICallback)Activator.CreateInstance(t)).Activate(n.Aumid, n.Launch, IntPtr.Zero, 0); if (r == 0) return; Program.Log($"сообщение: {n.App} {r:X}"); }
            }
            catch (Exception e) { Program.Log("сообщение: " + e.Message); }
            Commands.Shell("explorer.exe", "\"shell:AppsFolder\\" + n.Aumid + "\"");
        });
    }
    /// <summary>Обычные программы записывают в свой ярлык, кто отвечает за нажатие на уведомление.</summary>
    public static Guid? Clsid(string aumid)
    {
        if (aumid.StartsWith("Chrome")) return new("A2C6CB58-C076-425C-ACB7-6D19D64428CD"); // у Chrome один ответчик на все его сайты и приложения
        try { dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")); dynamic i = sh.NameSpace("shell:AppsFolder").ParseName(aumid); object v = i?.ExtendedProperty("{9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3} 26"); return v switch { Guid g => g, string s when Guid.TryParse(s, out var g) => g, byte[] { Length: 16 } b => new Guid(b), _ => null }; } catch { return null; }
    }
}
