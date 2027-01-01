using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Ostrovok;

/// <summary>Перевод речи из видео. Звук, который играет на компьютере, распознаёт Chrome (через Google), переводит тоже Chrome, прямо на компьютере.</summary>
static class Subs
{
    public static readonly (string Code, string Locale, string Name)[] Langs = [("en", "en-US", "Английский"), ("de", "de-DE", "Немецкий"), ("fr", "fr-FR", "Французский"), ("es", "es-ES", "Испанский"), ("it", "it-IT", "Итальянский"), ("pl", "pl-PL", "Польский"), ("ro", "ro-RO", "Румынский"), ("uk", "uk-UA", "Украинский"), ("tr", "tr-TR", "Турецкий"), ("ja", "ja-JP", "Японский"), ("ko", "ko-KR", "Корейский"), ("zh", "zh-CN", "Китайский")];
    static Settings S => Settings.S; static string text = ""; static DateTime until, wantAt, retry; static bool on, wired, force; static int net; static Capture cap;
    public static string Text => DateTime.Now < until ? text : ""; public static string State { get; private set; } = ""; public static string Translator { get; private set; } = "";
    static string Target => S.AsstLang; static bool Video => Media.Has && Media.Playing && Media.App is "Chrome" or "Edge" or "Opera" or "Firefox" or "Яндекс" or "VLC" or "Медиаплеер" or "Telegram" or "Unigram" or "Discord";
    /// <summary>Видео на своём языке и песни со словами переводить не нужно.</summary>
    static bool Foreign => !(S.SubsSkipOwn && Media.Title.Count(c => c is >= '\u0400' and <= '\u04FF') * 2 > Media.Title.Count(char.IsLetter)) && !(Lyrics.Synced && Lyrics.Lines.Count > 0);

    /// <summary>Раз в секунду решает, слушать ли.</summary>
    public static void Tick()
    {
        bool want = (S.SubsOn && Video && Foreign || force) && Voice.HasChrome && S.SubsLang != Target; if (want) wantAt = DateTime.Now;
        if (want && !on && DateTime.Now > retry) _ = Start(); else if (on && !want && (DateTime.Now - wantAt).TotalSeconds > 6) Stop(); if (S.SubsMode == 1 && Text != "") Overlay.Put(Text); else Overlay.Clear();
    }
    /// <summary>Самопроверка: вместо звука компьютера речь из файла.</summary>
    public static byte[] TestPcm; static long heard; static async Task Feed(Voice.Engine e) { await Task.Delay(2500); for (int i = 0; i < TestPcm.Length && on; i += 6400) { await e.SendRaw(TestPcm[i..Math.Min(TestPcm.Length, i + 6400)]); await Task.Delay(200); } await Task.Delay(9000); Program.Log($"речь кончилась; захват звука дал {heard} байт"); }
    public static void Force(bool v) { force = v; if (!v && !S.SubsOn) Stop(); }
    static async Task Start()
    {
        on = true; State = "Включаю…"; try
        {
            var e = Voice.ForSubs; if (!wired) { wired = true; e.Got += Got; } if (!await e.Ensure()) { State = "Chrome не открылся"; on = false; retry = DateTime.Now.AddSeconds(40); return; } if (!on) return;
            await e.Send(new { cmd = "subs", on = true, lang = Langs.First(l => l.Code == S.SubsLang).Locale, from = S.SubsLang, to = Target }); if (TestPcm != null) _ = Feed(e); cap = new(b => { if (TestPcm == null) _ = e.SendRaw(b); else heard += b.Length; }); State = "Слушаю видео";
        }
        catch (Exception ex) { Program.Log("субтитры: " + ex.Message); State = "Не получилось послушать звук компьютера"; Stop(); retry = DateTime.Now.AddSeconds(40); }
    }
    public static void Stop() { if (on && State == "Слушаю видео") State = ""; on = false; cap?.Dispose(); cap = null; until = default; _ = Voice.ForSubs.Send(new { cmd = "subs", on = false }); }
    public static void Restart() { if (on) Stop(); retry = default; }
    /// <summary>Открывает окошко Chrome с одной кнопкой: браузер качает переводчик, только когда нажал человек.</summary>
    public static async void GetTranslator()
    {
        var e = Voice.ForSubs; if (!wired) { wired = true; e.Got += Got; } Translator = "Открываю…"; if (!await e.Ensure()) { Translator = "Chrome не открылся"; return; } await e.Send(new { cmd = "trget", from = S.SubsLang, to = Target }); e.Reveal(true);
    }
    static async void Got(string t, JsonElement j)
    {
        string P(string n) => j.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : "";
        if (t == "subtr") { Translator = P("s"); if (Translator == "ready") return; if (Translator is "available" or "unavailable") Voice.ForSubs.Reveal(false); if (Translator == "available") Restart(); return; }
        if (t == "suberr") { State = P("e") switch { "network" => "Нет связи с распознаванием", "not-allowed" or "service-not-allowed" => "Chrome не разрешает распознавание", "language-not-supported" => "Chrome не понимает этот язык", var x => "Распознавание: " + x }; return; }
        if (t != "sub" || !on) return; var o = P("o"); var r = P("r"); if (TestPcm != null) Program.Log($"услышал «{o}» → «{r}» {j}"); bool last = j.TryGetProperty("f", out var f) && f.ValueKind == JsonValueKind.True; State = "Слушаю видео";
        if (r == "" && last && o != "") { if (net + o.Length > 4000) { State = "Сайт-переводчик на сегодня закончился. Скачайте переводчик Chrome"; r = o; } else { net += o.Length; r = await Commands.Translate(o, S.SubsLang, Target) ?? o; } }
        if (r == "") return; if (r.Length > 120) { int i = r.IndexOf(' ', r.Length - 110); if (i > 0) r = "…" + r[(i + 1)..]; } text = r; until = DateTime.Now.AddSeconds(Math.Clamp(2.5 + r.Length / 14.0, 4, 9));
    }

    // ---------- звук компьютера ----------
    sealed class Capture : IDisposable
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class En { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IEn { [PreserveSig] int A(); [PreserveSig] int Default(int flow, int role, out IDev d); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IDev { [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); [PreserveSig] int Open(int a, out IntPtr s); [PreserveSig] int Id([MarshalAs(UnmanagedType.LPWStr)] out string s); }
        [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IClient { [PreserveSig] int Init(int share, uint flags, long buf, long per, ref Wave f, IntPtr ses); [PreserveSig] int Size(out int n); [PreserveSig] int Lat(out long l); [PreserveSig] int Pad(out int n); [PreserveSig] int Ok(int s, ref Wave f, out IntPtr c); [PreserveSig] int Mix(out IntPtr f); [PreserveSig] int Period(out long a, out long b); [PreserveSig] int Start(); [PreserveSig] int Stop(); [PreserveSig] int Reset(); [PreserveSig] int Event(IntPtr h); [PreserveSig] int Service(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
        [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface ICap { [PreserveSig] int Get(out IntPtr p, out int n, out int flags, out long a, out long b); [PreserveSig] int Free(int n); [PreserveSig] int Next(out int n); }
        [StructLayout(LayoutKind.Sequential, Pack = 2)] struct Wave { public short Tag, Ch; public int Rate, Bytes; public short Align, Bits, Extra; }
        volatile bool stop; readonly Thread th;
        public Capture(Action<byte[]> send) { th = new(() => { try { Run(send); } catch (Exception e) { Program.Log("звук компьютера: " + e.Message); } }) { IsBackground = true, Name = "Subs" }; th.Start(); }
        void Run(Action<byte[]> send)
        {
            while (!stop)
            {
                // Windows сама переводит звук в один канал 16 кГц: столько и нужно для речи
                if (((IEn)new En()).Default(0, 0, out var d) != 0) { Thread.Sleep(2000); continue; } d.Id(out var id); var iid = typeof(IClient).GUID; d.Activate(ref iid, 23, IntPtr.Zero, out var o); var c = (IClient)o; var f = new Wave { Tag = 1, Ch = 1, Rate = 16000, Bits = 16, Align = 2, Bytes = 32000 };
                int r = c.Init(0, 0x20000 | 0x80000000 | 0x08000000, 5_000_000, 0, ref f, IntPtr.Zero); if (r != 0) throw new COMException("захват", r); iid = typeof(ICap).GUID; c.Service(ref iid, out o); var q = (ICap)o; c.Start(); var buf = new List<byte>(8000); var check = DateTime.Now;
                try
                {
                    while (!stop)
                    {
                        Thread.Sleep(60); int got = 0; while (q.Next(out int n) == 0 && n > 0) { if (q.Get(out var p, out n, out int fl, out _, out _) != 0) break; var b = new byte[n * 2]; if ((fl & 2) == 0) Marshal.Copy(p, b, 0, b.Length); q.Free(n); buf.AddRange(b); got += n; }
                        if (buf.Count >= 6400) { send(buf.ToArray()); buf.Clear(); } if ((DateTime.Now - check).TotalSeconds > 3) { check = DateTime.Now; if (((IEn)new En()).Default(0, 0, out var d2) != 0) break; d2.Id(out var now); if (now != id) break; } // сменились колонки или наушники
                    }
                }
                finally { c.Stop(); }
            }
        }
        public void Dispose() => stop = true;
    }

    // ---------- поверх экрана ----------
    class Overlay : Window
    {
        static Overlay one; readonly System.Windows.Controls.TextBlock t = Ui.Text("", 24, Brushes.White, true, true);
        Overlay()
        {
            Title = "Островок: перевод"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ShowInTaskbar = false; ShowActivated = false; Topmost = true; ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight; IsHitTestVisible = false; t.MaxWidth = Math.Min(1000, Scr.W * .7); t.TextAlignment = TextAlignment.Center;
            Content = new System.Windows.Controls.Border { Background = Ui.B("#C4000000"), CornerRadius = new(14), Padding = new(22, 10, 22, 12), Child = t }; SourceInitialized += (_, _) => Native.AddEx(new WindowInteropHelper(this).Handle, Native.EX_TOOL | Native.EX_NOACTIVATE | Native.EX_TRANSPARENT); SizeChanged += (_, _) => { Left = (Scr.W - ActualWidth) / 2; Top = Scr.H * .86 - ActualHeight; };
        }
        public static void Put(string s) { one ??= new(); if (one.t.Text != s) one.t.Text = s; if (!one.IsVisible) { one.Show(); Native.SetWindowPos(new WindowInteropHelper(one).Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x13); } }
        public static void Clear() { if (one is { IsVisible: true }) one.Hide(); }
    }
}
