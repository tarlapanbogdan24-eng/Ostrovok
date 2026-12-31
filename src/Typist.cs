using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows.Threading;

namespace Ostrovok;

/// <summary>Проверка слов словарями самой Windows: без интернета, для всех языков, которые установлены в системе.</summary>
sealed class Speller
{
    [ComImport, Guid("7AB36653-1796-484B-BDFA-E74F1DB7C1DC")] class Factory { }
    [ComImport, Guid("8E018A9D-2415-4677-BF08-794EA61F94BB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFactory { IntPtr Languages(); [return: MarshalAs(UnmanagedType.Bool)] bool IsSupported([MarshalAs(UnmanagedType.LPWStr)] string tag); IChecker Create([MarshalAs(UnmanagedType.LPWStr)] string tag); }
    [ComImport, Guid("B6FD0B71-E2BC-4653-8D05-F197E412770B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IChecker { [return: MarshalAs(UnmanagedType.LPWStr)] string Tag(); IErrors Check([MarshalAs(UnmanagedType.LPWStr)] string text); IStrings Suggest([MarshalAs(UnmanagedType.LPWStr)] string word); }
    [ComImport, Guid("803E3BD4-2828-4410-8290-418D1D73C762"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IErrors { [PreserveSig] int Next(out IError e); }
    [ComImport, Guid("B7C82D61-FBE8-4B47-9B27-6C0D2E0DE0A3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IError { uint Start(); uint Length(); int Action(); [return: MarshalAs(UnmanagedType.LPWStr)] string Replacement(); }
    [ComImport, Guid("00000101-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IStrings { [PreserveSig] int Next(int n, [MarshalAs(UnmanagedType.LPWStr)] out string s, out int got); }

    readonly IFactory factory; readonly Dictionary<string, IChecker> by = new(); readonly Dictionary<string, bool> known = new();
    public Speller() { try { factory = (IFactory)new Factory(); } catch (Exception e) { Program.Log("speller: " + e.Message); } }
    IChecker Get(string tag) { if (by.TryGetValue(tag, out var c)) return c; try { c = factory != null && factory.IsSupported(tag) ? factory.Create(tag) : null; } catch { c = null; } return by[tag] = c; }
    public bool Has(string tag) => Get(tag) != null;

    /// <summary>Живые слова, которых нет в словарях, но портить их нельзя.</summary>
    static readonly HashSet<string> slang = new("норм спс пж плиз прив чел щас ща кста мб хз го лан дз инст тг вк имхо лол кек ору бро топчик че чё ваще збс инфа комп ноут винда мем мемы чат чатик крипово кринж вайб рофл юзать гуглить ютуб телега дискорд стрим стример донат скрин скрины фотка норм ок окей ага угу неа ну блин капец офигеть клёво прикол прикольно влог блогер лайк лайки репост тикток инста вотсап вайбер спотифай роблокс майнкрафт дота кс го".Split(' '));
    public bool Word(string tag, string w)
    {
        if (tag.StartsWith("ru") && slang.Contains(w.ToLowerInvariant())) return true; var c = Get(tag); if (c == null) return false; var key = tag + w; if (known.TryGetValue(key, out var v)) return v; if (known.Count > 4000) known.Clear();
        // Имена и названия словарь знает только с большой буквы
        bool ok = Clean(c, w) || (w.Length > 2 && char.IsLower(w[0]) && Clean(c, char.ToUpper(w[0]) + w[1..])); return known[key] = ok;
    }
    static bool Clean(IChecker c, string w) { try { return c.Check(w).Next(out _) != 0; } catch { return true; } }
    public (string Sure, List<string> Maybe) Suggest(string tag, string w)
    {
        var l = new List<string>(); string sure = null; var c = Get(tag); if (c == null) return (null, l);
        try { if (c.Check(w).Next(out var e) == 0 && e.Action() == 2) sure = e.Replacement(); var s = c.Suggest(w); while (l.Count < 5 && s.Next(1, out var x, out var got) == 0 && got == 1) l.Add(x); } catch { }
        return (sure, l);
    }
}

/// <summary>
/// Следит за набором: чинит слова, набранные не в той раскладке, и явные опечатки.
/// Текст никуда не отправляется и не сохраняется: в памяти только текущая строка, она стирается при щелчке, смене окна и Enter.
/// </summary>
static class Typist
{
    delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] struct KEY { public uint Vk, Scan, Flags, Time; public IntPtr Extra; }
    [StructLayout(LayoutKind.Explicit, Size = 40)] struct INPUT { [FieldOffset(0)] public int Type; [FieldOffset(8)] public ushort Vk; [FieldOffset(10)] public ushort Scan; [FieldOffset(12)] public uint Flags; [FieldOffset(24)] public IntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] struct GUITHREAD { public int Size, Flags; public IntPtr Active, Focus, Capture, Menu, Move, Caret; public Native.RECT Rc; }
    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, HookProc p, IntPtr mod, uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
    [StructLayout(LayoutKind.Sequential)] struct LASTINPUT { public int Size; public int Time; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUT i);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int c, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string n);
    [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint thread);
    [DllImport("user32.dll")] static extern int GetKeyboardLayoutList(int n, [Out] IntPtr[] l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ToUnicodeEx(uint vk, uint scan, byte[] state, [Out] char[] buf, int n, uint flags, IntPtr hkl);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int k);
    [DllImport("user32.dll")] static extern short GetKeyState(int k);
    [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] i, int size);
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint t, ref GUITHREAD i);
    static readonly IntPtr mark = 0x0577;

    readonly record struct Stroke(uint Vk, uint Scan, bool Shift, bool Caps, char Ch);
    sealed class Token { public List<Stroke> Keys = new(); public string Text => string.Concat(Keys.Select(k => k.Ch)); }
    sealed record Fix(string Before, string After, int Erase, string Insert, string Sep, IntPtr From, IntPtr To, string Word);

    static IntPtr hook; static HookProc proc; static Dispatcher loop, ear; static long calls, slowest; static readonly bool slowTest = Environment.GetCommandLineArgs().Contains("slow"); static DateTime heard = DateTime.Now; static Speller speller;
    static Token word = new(); static readonly List<Token> line = new(); static bool dirty, loose; static IntPtr window; static bool allowed; static Fix last, pending; static Token was; static IntPtr wasIn;
    public static int Count; // сколько раз помогли за этот запуск
    static readonly Dictionary<string, int> back = new(); static int keys, words, told; static string home = "";
    /// <summary>Что видно на странице «Текст»: слышим ли клавиши вообще.</summary>
    public static string State => hook == IntPtr.Zero ? "Клавиши не слышны: Windows не дала доступ" : keys == 0 ? "Жду первых нажатий" : $"Клавиши слышу. Проверено слов: {words}, исправлено: {Count}";

    public static void Start(bool listen)
    {
        // Одна нить только слушает клавиши и отвечает мгновенно, вторая думает: если задержать ответ, Windows отключит слушателя
        var t = new Thread(() =>
        {
            loop = Dispatcher.CurrentDispatcher; speller = new(); foreach (var l in Layouts()) { speller.Word(Tag(l), "test"); speller.Suggest(Tag(l), "тестт"); speller.Suggest(Tag(l), "testt"); } // словари загружаются заранее, а код прогревается, иначе первое слово не успеет
            foreach (var from in Layouts()) foreach (var s in new[] { "GHBDTN", "HELLO", "GRFMMAR" }) try { Decide(new() { Keys = s.Select(c => { uint sc = MapVirtualKeyEx(c, 0, from); return new Stroke(c, sc, false, false, CharOf(c, sc, false, false, from)); }).ToList() }, new(), false, from, " "); } catch { }
            if (listen) { var e = new Thread(Listen) { IsBackground = true, Name = "Keys", Priority = ThreadPriority.Highest }; e.Start(); } Dispatcher.Run();
        }) { IsBackground = true, Name = "Typist", Priority = ThreadPriority.AboveNormal }; t.SetApartmentState(ApartmentState.STA); t.Start();
    }
    static void Listen()
    {
        ear = Dispatcher.CurrentDispatcher; proc = Hook; void Set() { if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook); hook = SetWindowsHookEx(13, proc, GetModuleHandle(null), 0); if (hook == IntPtr.Zero) Program.Log("typist: " + Marshal.GetLastWin32Error()); heard = DateTime.Now; }
        var tm = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        // Клавиши нажимают, а мы не слышим — значит, Windows отключила слушателя; включаем снова
        tm.Tick += (_, _) => { var i = new LASTINPUT { Size = 8 }; if (GetLastInputInfo(ref i) && Environment.TickCount - i.Time < 5000 && (DateTime.Now - heard).TotalSeconds > 15) Set(); if (words - told >= 40) { told = words; Program.Log($"typist: {home}, клавиш {keys}, слов {words}, исправлено {Count}, дольше всего {slowest} мс"); } if (Program.Testing && calls > 0) { Program.Log($"keys {calls}, худшее {slowest} мс"); calls = 0; slowest = 0; } }; tm.Start(); rest = new(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(650) }; rest.Tick += (_, _) => { rest.Stop(); Rest(false); }; rest2 = new(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(1300) }; rest2.Tick += (_, _) => { rest2.Stop(); Rest(true); }; Set(); Dispatcher.Run();
    }

    // ---------- без пробела ----------
    static DispatcherTimer rest, rest2; static bool asking;
    // Человек остановился: если слово явно набрано не в той раскладке, чиним его сразу
    static void Rest(bool late)
    {
        var fg = Native.GetForegroundWindow(); if (!allowed || dirty || pending != null || fg != window || word.Keys.Count < 4 || Password(fg)) return; var (w, l, n, hkl) = (word, line.ToList(), word.Keys.Count, Lay(fg));
        loop.InvokeAsync(() => Decide(w, l, loose, hkl, "", true, late)).Task.ContinueWith(j => { if (j.Status != TaskStatus.RanToCompletion || j.Result is not { } f || !Plain(fg)) return; ear.BeginInvoke(() => { if (pending != null || dirty || !ReferenceEquals(word, w) || w.Keys.Count != n || Native.GetForegroundWindow() != fg) return; pending = f; was = null; Apply(); }); }, TaskScheduler.Default);
    }
    // Одно слово и сразу Enter: сначала узнаём, не пароль ли это
    static bool Ask(IntPtr fg)
    {
        var (w, hkl) = (word, Lay(fg)); var job = loop.InvokeAsync(() => Decide(w, new(), false, hkl, "\r"), DispatcherPriority.Send); if (!job.Task.Wait(110) || job.Task.Result is not { } f) return false;
        pending = f; was = null; asking = true; void Answer(bool ok) { if (!asking || pending != f) return; asking = false; if (ok) Apply(); else { pending = null; Reset(false); Send(0, "", 0x0D); } }
        Task.Run(() => Plain(fg)).ContinueWith(j => ear.BeginInvoke(() => Answer(j.Status == TaskStatus.RanToCompletion && j.Result))); var tm = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) }; tm.Tick += (_, _) => { tm.Stop(); Answer(false); }; tm.Start(); return true;
    }
    // Обычное ли это поле. Браузер сам говорит, что поле с паролем; если не ответил, лучше не трогать
    static bool Plain(IntPtr fg)
    {
        Native.GetWindowThreadProcessId(fg, out var pid); if (pid == Environment.ProcessId) return true; bool web = Native.ClassOf(fg) is var c && (c.StartsWith("Chrome_") || c.StartsWith("Mozilla"));
        for (int i = 0; i < 3; i++) { try { var e = System.Windows.Automation.AutomationElement.FocusedElement; if (e != null) { if (e.Current.IsPassword) return false; if (!web) return true; var t = e.Current.ControlType; if (t == System.Windows.Automation.ControlType.Edit || t == System.Windows.Automation.ControlType.ComboBox || t == System.Windows.Automation.ControlType.Group) return true; } } catch { } Thread.Sleep(120); } return !web;
    }

    /// <summary>Здесь текст не трогаем: код, команды, пароли, удалённые столы.</summary>
    static readonly HashSet<string> skip = new(StringComparer.OrdinalIgnoreCase) { "cmd", "powershell", "pwsh", "WindowsTerminal", "conhost", "wt", "Code", "devenv", "rider64", "idea64", "pycharm64", "webstorm64", "clion64", "studio64", "sublime_text", "notepad++", "putty", "mstsc", "vmware", "VirtualBoxVM", "KeePass", "KeePassXC", "1Password", "Bitwarden", "Arduino IDE", "Unity", "regedit" };
    static bool Allowed(IntPtr h)
    {
        var tid = Native.GetWindowThreadProcessId(h, out var pid); if (pid == Environment.ProcessId) return true;
        try { using var p = Process.GetProcessById(pid); home = p.ProcessName; if ((skip.Contains(p.ProcessName) && !Program.Testing) || Settings.S.TypeSkip.Contains(p.ProcessName, StringComparer.OrdinalIgnoreCase)) return false; } catch { return false; }
        return true;
    }
    static bool Password(IntPtr h)
    {
        var tid = Native.GetWindowThreadProcessId(h, out _); var g = new GUITHREAD { Size = Marshal.SizeOf<GUITHREAD>() }; if (!GetGUIThreadInfo(tid, ref g) || g.Focus == IntPtr.Zero) return false;
        return Native.ClassOf(g.Focus).Contains("Edit", StringComparison.OrdinalIgnoreCase) && (Native.GetWindowLong(g.Focus, Native.GWL_STYLE).ToInt64() & 0x20) != 0;
    }
    static void Reset(bool dirt, bool loos = false) { word = new(); line.Clear(); dirty = dirt; loose = loos; last = null; }

    static IntPtr Hook(int code, IntPtr w, IntPtr l)
    {
        if (code < 0) return CallNextHookEx(hook, code, w, l); long t0 = Stopwatch.GetTimestamp(); calls++; heard = DateTime.Now;
        try
        {
            var k = Marshal.PtrToStructure<KEY>(l); bool down = w == 0x100 || w == 0x104;
            if (k.Extra != mark && WinKey(k, down)) return 1;
            if (down && k.Extra != mark && k.Vk != 0xE7) // экранная клавиатура и программы клавиш тоже считаются, свои нажатия — нет
            { if ((sending || queue.Count > 0) && !Modifier(k.Vk)) { queue.Enqueue(k); return 1; } if (Take(k)) return 1; }
        }
        catch (Exception e) { Program.Log("typist: " + e.Message); }
        finally { slowest = Math.Max(slowest, (long)Stopwatch.GetElapsedTime(t0).TotalMilliseconds); }
        return CallNextHookEx(hook, code, w, l);
    }
    // ---------- клавиша Win ----------
    static bool winAlone; public static DateTime RealWin;
    // Win нажали и отпустили без других клавиш: вместо «Пуска» Windows открываем свой. Сочетания проходят как обычно
    static bool WinKey(KEY k, bool down)
    {
        bool win = k.Vk is 0x5B or 0x5C; if (down) { if (!win) winAlone = false; else if (!Held((int)k.Vk)) winAlone = !Held(0x11) && !Held(0x12) && !Held(0x10); return false; }
        if (!win || !winAlone) return false; winAlone = false; if (!Settings.S.StartWin || Fx.Fullscreen || DateTime.Now < RealWin) return false;
        // Незаметная клавиша между нажатием и отпусканием говорит Windows, что это было сочетание
        var l = new INPUT[] { new() { Type = 1, Vk = 0xE8, Extra = mark }, new() { Type = 1, Vk = 0xE8, Flags = 2, Extra = mark }, new() { Type = 1, Vk = (ushort)k.Vk, Scan = (ushort)k.Scan, Flags = 3, Extra = mark } }; SendInput(3, l, Marshal.SizeOf<INPUT>()); Program.Island?.Dispatcher.BeginInvoke(Launch.Toggle); return true;
    }
    static bool Take(KEY k) => (pending != null && !Modifier(k.Vk) && Flush(k)) || ((Settings.S.FixLayout || Settings.S.FixSpelling) && !Fx.Fullscreen && Down(k));
    // Клавиши, нажатые ровно в тот миг, когда печатается исправление: они ждут его конца, иначе вклинятся в середину слова
    static bool sending, draining; static readonly Queue<KEY> queue = new();
    static void Drain() { if (draining) return; draining = true; try { while (queue.TryDequeue(out var k)) if (!Take(k)) Again(k); } finally { draining = false; } }
    static bool Modifier(uint v) => v is 0x10 or 0x11 or 0x12 or 0x14 or 0x5B or 0x5C or (>= 0xA0 and <= 0xA5);
    // Исправление ещё не напечатано, а уже нажата следующая клавиша: сначала исправление, потом она, иначе буквы перемешаются
    static bool Flush(KEY k)
    {
        if (asking) { asking = false; pending = null; Reset(false); Send(0, "", 0x0D); return Down(k) || Again(k); } // не дождались ответа: Enter уходит как был
        if (was != null && (k.Vk is 0x08 or 0x09 or 0x1B or (>= 0x21 and <= 0x2E) || Held(0x11) || Held(0x12) || Held(0x5B))) { pending = null; was = null; return false; }
        if (!Apply()) return false; return Down(k) || Again(k);
    }
    static bool Again(KEY k)
    {
        bool shift = Held(0x10), caps = (GetKeyState(0x14) & 1) != 0; var c = Held(0x11) || Held(0x12) ? (char)0 : CharOf(k.Vk, k.Scan, shift, caps, Lay(Native.GetForegroundWindow())); if (c != 0 && k.Vk != 0x20) Send(0, c.ToString(), 0); else Send(0, "", (ushort)k.Vk); return true;
    }
    // Программа переключает раскладку не мгновенно, поэтому первые полсекунды считаем её уже новой
    static IntPtr force; static DateTime forceTill;
    static IntPtr Lay(IntPtr fg) => DateTime.Now < forceTill ? force : GetKeyboardLayout(Native.GetWindowThreadProcessId(FocusOf(fg), out _));
    // У приложений из магазина поле ввода живёт в другом окне, и раскладка у него своя
    static IntPtr FocusOf(IntPtr fg) { var g = new GUITHREAD { Size = Marshal.SizeOf<GUITHREAD>() }; return GetGUIThreadInfo(0, ref g) && g.Focus != IntPtr.Zero ? g.Focus : fg; }
    static bool Held(int k) => (GetAsyncKeyState(k) & 0x8000) != 0;

    /// <summary>true — нажатие проглотить: вместо него уйдёт исправление.</summary>
    public static volatile bool Playing; // в мини-игре буквы — это управление, а не текст
    static bool Down(KEY k)
    {
        if (Playing && Native.GetForegroundWindow() is var own && Native.GetWindowThreadProcessId(own, out var pid) != 0 && pid == Environment.ProcessId) { Reset(false, true); return false; }
        if (Modifier(k.Vk)) return false; keys++; rest.Stop(); rest2.Stop();
        var fg = Native.GetForegroundWindow(); if (fg != window) { window = fg; forceTill = default; allowed = Allowed(fg); Reset(false, true); }
        if ((GetAsyncKeyState(1) & 1) != 0) Reset(false, true); // был щелчок мышью: курсор мог переехать
        if (!allowed) return false; if (Held(0x11) || Held(0x12) || Held(0x5B) || Held(0x5C)) { Reset(false, true); return false; }
        switch (k.Vk)
        {
            case 0x08:
                // Backspace сразу после исправления возвращает как было. Вернули слово дважды — больше его не трогаем
                if (last != null) { var f = last; last = null; forceTill = default; if (back.TryGetValue(f.Word, out var times) && !Settings.S.TypeKeep.Contains(f.Word)) { Settings.S.TypeKeep.Add(f.Word); Program.Island.Dispatcher.BeginInvoke(Settings.Save); } back[f.Word] = times + 1; Reset(false); Send(f.Insert.Length + f.Sep.Length, f.Before + f.Sep, 0); Switch(f.From); Tell("Вернул: " + f.Before); return true; }
                if (word.Keys.Count > 0) word.Keys.RemoveAt(word.Keys.Count - 1); else if (line.Count > 0) { word = line[^1]; line.RemoveAt(line.Count - 1); } else Reset(false, true); return false; // стёрли пробел — вернулись к прошлому слову
            case 0x20: case 0x0D:
                {
                    last = null; bool enter = k.Vk == 0x0D; Fix f = null;
                    // Одно слово и Enter — это часто пароль, поэтому там не исправляем
                    if (!dirty && word.Keys.Count > 0 && (!enter || line.Count > 0) && !Password(fg))
                    {
                        // Ждём решения недолго. Не успели — пробел уходит, а слово чинится следом, вместе с тем, что уже набрали дальше
                        var hkl0 = Lay(fg); word = new() { Keys = word.Keys.ToList() }; var (w0, l0, loose0, sep) = (word, line.ToList(), loose, enter ? "\r" : " "); var job = loop.InvokeAsync(() => Decide(w0, l0, loose0, hkl0, sep), DispatcherPriority.Send);
                        if (job.Task.Wait(slowTest ? 0 : 110)) f = job.Task.Result; else if (!enter) { job.Task.ContinueWith(j => { if (j.Status == TaskStatus.RanToCompletion && j.Result is { } g) ear.BeginInvoke(() => Late(g, w0, fg)); }); }
                    }
                    words++; if (f == null && enter && !dirty && line.Count == 0 && word.Keys.Count > 2 && !Password(fg) && Ask(fg)) return true;
                    if (f == null) { if (enter) Reset(false); else { if (!dirty) line.Add(word); word = new(); dirty = loose = false; if (line.Count > 40) line.RemoveAt(0); } return false; }
                    pending = f; was = null; ear.BeginInvoke(DispatcherPriority.Send, () => { if (pending == f) Apply(); }); return true;
                }
            case 0x09: Reset(false, true); return false;
            case >= 0x21 and <= 0x28: case 0x2D: case 0x2E: case 0x1B: Reset(false, true); return false;
        }
        last = null; bool shift = Held(0x10), caps = (GetKeyState(0x14) & 1) != 0; var hkl = Lay(fg); var c = CharOf(k.Vk, k.Scan, shift, caps, hkl);
        if (c != '\0') { word.Keys.Add(new(k.Vk, k.Scan, shift, caps, c)); rest.Stop(); rest.Start(); rest2.Stop(); rest2.Start(); } return false;
    }
    static char CharOf(uint vk, uint scan, bool shift, bool caps, IntPtr hkl)
    {
        var st = new byte[256]; if (shift) st[0x10] = 0x80; if (caps) st[0x14] = 1; var b = new char[8]; int n = ToUnicodeEx(vk, scan, st, b, 8, 4, hkl); return n == 1 && !char.IsControl(b[0]) ? b[0] : '\0';
    }

    // ---------- решение ----------
    public static string Tag(IntPtr hkl) { try { return CultureInfo.GetCultureInfo((int)(hkl.ToInt64() & 0xFFFF)).Name switch { "ro-MD" => "ro-RO", "ru-MD" => "ru-RU", var n => n }; } catch { return ""; } }
    static List<IntPtr> Layouts() { var a = new IntPtr[16]; int n = GetKeyboardLayoutList(16, a); return a.Take(n).ToList(); }
    static (string Pre, string Core, string Post) Strip(string s) { int a = 0, b = s.Length; while (a < b && !char.IsLetter(s[a])) a++; while (b > a && !char.IsLetter(s[b - 1])) b--; return (s[..a], s[a..b], s[b..]); }
    static bool Letters(string s) => s.Length > 0 && s.All(c => char.IsLetter(c) || c == '-') && s[0] != '-';
    static string Convert(Token t, IntPtr hkl) => string.Concat(t.Keys.Select(k => CharOf(k.Vk, k.Scan, k.Shift, k.Caps, hkl)).Select(c => c == '\0' ? '?' : c));

    /// <summary>Слово правильное хотя бы в одном из языков, которые установлены в Windows.</summary>
    static bool Known(string core, IntPtr cur) => Letters(core) && Layouts().Append(cur).Select(Tag).Distinct().Any(t => speller.Has(t) && core.Split('-').All(p => p == "" || speller.Word(t, p)));
    /// <summary>То же слово в другой раскладке, если там оно существует, а здесь нет.</summary>
    static (string Text, IntPtr To)? Other(Token t, IntPtr cur, int min)
    {
        var raw = t.Text; if (raw.Any(char.IsDigit) || raw.Contains('@') || raw.Contains("://") || raw.Contains('\\')) return null; var here = Strip(raw).Core; if (Known(here, cur)) return null;
        if (here.Length is > 1 and <= 5 && here.All(char.IsUpper) && here.All(char.IsAscii)) return null; // USB, HTML
        foreach (var o in Layouts().Where(o => o != cur && Tag(o) != Tag(cur)).OrderByDescending(o => Tag(o) == Settings.S.TypeLast).ThenByDescending(o => Tag(o).StartsWith("ru") || Tag(o).StartsWith("en")))
        {
            var tag = Tag(o); if (!speller.Has(tag)) continue; var full = Convert(t, o); if (full == raw) continue; var (_, core, _) = Strip(full);
            if (core.Length >= min && Letters(core) && speller.Word(tag, core)) return (full, o);
            // Знак в конце мог быть набран уже правильно: «ghbdtn,»
            var (pre, c1, post) = Strip(raw); if (post != "" && pre == "" && c1.Length >= min) { var cut = new Token { Keys = t.Keys.Take(c1.Length).ToList() }; var cv = Convert(cut, o); if (Letters(cv) && speller.Word(tag, cv)) return (cv + post, o); }
        }
        return null;
    }
    /// <summary>Ошибки, которые видны только по соседним словам: «он учиться», «думаю что».</summary>
    static Fix Near(Token word, List<Token> line, IntPtr cur, string sep, bool idle)
    {
        if (idle || line.Count == 0 || !Tag(cur).StartsWith("ru")) return null; var raw = word.Text; string Low(int back) => line.Count >= back && line[^back].Text is { Length: > 0 } s && char.IsLetter(s[^1]) ? Strip(s).Core.ToLowerInvariant() : null; var (pre, core, post) = Strip(raw); var low = core.ToLowerInvariant(); string p1 = Low(1), p2 = p1 == null ? null : Low(2);
        if (Russian.Soft(low, p1, p2) is { } soft && speller.Word(Tag(cur), soft)) { var good = pre + (char.IsUpper(core[0]) ? char.ToUpper(soft[0]) + soft[1..] : soft) + post; return new(raw, good, raw.Length, good, sep, cur, cur, raw); }
        if (!Settings.S.FixCommas || pre != "" || raw != low) return null; int n = Russian.Comma(low, p1, p2); if (n == 0) return null; var olds = line.TakeLast(n).Select(t => t.Text).Append(raw).ToList(); var news = olds.ToList(); news[0] += ","; string before = string.Join(" ", olds), after = string.Join(" ", news); return new(before, after, before.Length, after, sep, cur, cur, raw);
    }
    /// <summary>После исправления помним, что теперь написано: следующему слову нужны соседи.</summary>
    static IEnumerable<Token> Tokens(string s) => s.Split(' ').Select(w => new Token { Keys = w.Select(c => new Stroke(0, 0, false, false, c)).ToList() });
    static Fix Decide(Token word, List<Token> line, bool loose, IntPtr cur, string sep, bool idle = false, bool late = false)
    {
        var raw = word.Text; if (Settings.S.TypeKeep.Contains(raw)) return null;
        if (Settings.S.FixLayout && Other(word, cur, idle ? 4 : 3) is { } o)
        {
            // Короткие слова перед ним («z», «ns») сами по себе неоднозначны, поэтому чинятся вместе с ним. И то, что не успели исправить раньше, тоже
            int from = line.Count; while (from > 0) { var p = line[from - 1]; var s = Strip(p.Text).Core; if (p.Keys.Count == 0 || s is "a" or "A" or "I" || Settings.S.TypeKeep.Contains(p.Text) || back.ContainsKey(p.Text) || (p.Keys.Count > 2 && Known(s, cur))) break; var cv = Strip(Convert(p, o.To)).Core; if (!Letters(cv) || !speller.Word(Tag(o.To), cv)) break; from--; }
            var olds = line.Skip(from).Select(t => t.Text).Append(raw).ToList(); var news = line.Skip(from).Select(t => Convert(t, o.To)).Append(Settings.S.FixSpelling && !idle ? Spell(o.Text, o.To) ?? o.Text : o.Text).ToList(); string before = string.Join(" ", olds), after = string.Join(" ", news);
            return new(before, after, before.Length, after, sep, cur, o.To, raw);
        }
        if (Settings.S.FixLayout && Settings.S.FixSpelling && !idle && !Tag(cur).StartsWith("ru") && raw.All(char.IsAscii) && !raw.Any(char.IsDigit) && !Known(Strip(raw).Core, cur) && Layouts().FirstOrDefault(h => Tag(h).StartsWith("ru")) is var rus && rus != IntPtr.Zero && Russian.Both(Convert(word, rus).ToLowerInvariant()) is { } both) { if (char.IsUpper(raw[0])) both = char.ToUpper(both[0]) + both[1..]; return new(raw, both, raw.Length, both, sep, cur, rus, raw); }
        if (Settings.S.FixSpelling && Near(word, line, cur, sep, idle) is { } near) return near;
        if (Settings.S.FixSpelling && (!idle || late) && (!loose || Strip(raw).Core.Length >= 5) && Spell(raw, cur, idle) is { } fixedText && fixedText != raw) return new(raw, fixedText, raw.Length, fixedText, sep, cur, cur, raw);
        return null;
    }
    static int Distance(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1]; for (int i = 0; i <= a.Length; i++) d[i, 0] = i; for (int j = 0; j <= b.Length; j++) d[0, j] = j;
        for (int i = 1; i <= a.Length; i++) for (int j = 1; j <= b.Length; j++) { d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1)); if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1); } return d[a.Length, b.Length];
    }
    static string Spell(string raw, IntPtr hkl, bool pause = false)
    {
        var (pre, core, post) = Strip(raw); var tag = Tag(hkl); bool ru = tag.StartsWith("ru"); if (core.Length < (ru ? 3 : 4) || (pause && core.Length < 5) || !core.All(char.IsLetter) || pre.Any(c => c is '@' or '#' or '/') || core.Skip(1).Any(char.IsUpper) || !speller.Has(tag) || (Known(core, hkl) && !(ru && Russian.Fixed.ContainsKey(core.ToLowerInvariant())))) return null;
        var low = core.ToLowerInvariant(); if (Settings.S.TypeKeep.Contains(core) || Settings.S.TypeKeep.Contains(low)) return null; var (sure, maybe) = speller.Suggest(tag, low); string pick = null;
        if (ru) { pick = Russian.Pick(low, maybe, char.IsUpper(core[0]) && raw != core.ToUpper() && line.Count > 0, pause); if (pick == null) return null; }
        else if (pause) return null;
        else if (sure is { Length: > 0 } && Distance(low, sure.ToLowerInvariant()) <= 3) pick = sure;
        else
        {
            var near = maybe.Where(m => m.All(char.IsLetter)).Select((m, i) => (Text: m, D: Distance(low, m.ToLowerInvariant()), I: i)).Where(m => m.D > 0).OrderBy(m => m.D).ThenBy(m => m.I).ToList(); if (near.Count == 0) return null; var best = near[0]; int max = low.Length >= 8 ? 2 : 1;
            if (best.D > max || best.I > 1) return null; if (low.Length < 6 && near.Count > 1 && near[1].D == best.D && near[1].I < best.I + 2 && best.I > 0) return null;
            if (best.Text.StartsWith(low, StringComparison.OrdinalIgnoreCase) || low.StartsWith(best.Text, StringComparison.OrdinalIgnoreCase)) return null; // это просто незнакомое слово или сокращение
            pick = best.Text;
        }
        if (char.IsUpper(core[0])) pick = char.ToUpper(pick[0]) + pick[1..]; return pre + pick + post;
    }

    // ---------- действие ----------
    static bool Apply()
    {
        var f = pending; var w = was; pending = null; was = null; if (f == null) return false; int erase = f.Erase; string tail = "";
        if (w != null)
        {
            // Пробел уже напечатан, а за ним, может быть, и начало следующего слова
            if (dirty || Native.GetForegroundWindow() != wasIn || line.Count == 0 || !ReferenceEquals(line[^1], w)) return false; erase += 1 + word.Keys.Count; tail = f.To == f.From ? word.Text : Convert(word, f.To);
        }
        bool mid = f.Sep == ""; var now = f.After[(f.After.LastIndexOf(' ') + 1)..]; 
        // Сначала состояние, потом печать: во время печати уже могут прийти новые клавиши
        var next = new Token(); for (int i = 0; i < tail.Length; i++) next.Keys.Add(word.Keys[i] with { Ch = tail[i] }); if (mid) for (int i = 0; i < now.Length; i++) next.Keys.Add(now.Length == word.Keys.Count ? word.Keys[i] with { Ch = now[i] } : new Stroke(0, 0, false, false, now[i])); line.Clear(); if (f.Sep != "\r") line.AddRange(mid ? Tokens(f.After).SkipLast(1) : Tokens(f.After)); word = next; dirty = loose = false; last = f.Sep == "\r" || tail != "" ? null : f; Count++; if (f.To != f.From) { force = f.To; forceTill = DateTime.Now.AddMilliseconds(500); Settings.S.TypeLast = Tag(f.To); }
        if (tail != "") Send(erase, f.Insert + " " + tail, 0); else Send(erase, f.Insert, (ushort)(mid ? 0 : f.Sep == "\r" ? 0x0D : 0x20)); if (f.To != f.From) Switch(f.To); Tell($"{f.Before} → {f.After}"); return true;
    }
    // Решение пришло после пробела: чиним при следующей клавише, а если её нет — через четверть секунды
    static void Late(Fix g, Token w, IntPtr fg)
    {
        if (pending != null) return; pending = g; was = w; wasIn = fg; var tm = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(250) }; tm.Tick += (_, _) => { tm.Stop(); if (pending == g) Apply(); }; tm.Start();
    }
    static void Tell(string s) => Program.Island?.Dispatcher.BeginInvoke(() => Program.Island.Flash(s, null, 3));
    
    static void Switch(IntPtr hkl) { var fg = Native.GetForegroundWindow(); var f = FocusOf(fg); Native.PostMessage(fg, 0x50, IntPtr.Zero, hkl); if (f != fg && Native.GetWindowThreadProcessId(f, out _) != Native.GetWindowThreadProcessId(fg, out _)) Native.PostMessage(f, 0x50, IntPtr.Zero, hkl); }
    static void Send(int erase, string text, ushort then)
    {
        var l = new List<INPUT>(); void Key(ushort vk, ushort scan, uint flags) { l.Add(new() { Type = 1, Vk = vk, Scan = scan, Flags = flags, Extra = mark }); l.Add(new() { Type = 1, Vk = vk, Scan = scan, Flags = flags | 2, Extra = mark }); }
        for (int i = 0; i < erase; i++) Key(8, 0x0E, 0); foreach (var c in text) Key(0, c, 4); if (then != 0) Key(then, (ushort)MapVirtualKeyEx(then, 0, IntPtr.Zero), 0); sending = true; try { SendInput((uint)l.Count, l.ToArray(), Marshal.SizeOf<INPUT>()); } finally { sending = false; }
        if (queue.Count > 0) ear.BeginInvoke(DispatcherPriority.Send, Drain);
    }

    /// <summary>Самопроверка без клавиатуры: набирает строку в раскладке from и говорит, что получилось бы.</summary>
    public static Task<string> Dry(string text, string from)
    {
        var r = new TaskCompletionSource<string>();
        loop.BeginInvoke(() =>
        {
            try
            {
                var hkl = Layouts().First(x => Tag(x).StartsWith(from)); Reset(false); var res = new StringBuilder(); var sw = Stopwatch.StartNew(); long worst = 0;
                foreach (var w in text.Split(' '))
                {
                    word = new(); foreach (var c in w) { short v = VkKeyScanEx(c, hkl); word.Keys.Add(new((uint)(v & 0xFF), MapVirtualKeyEx((uint)(v & 0xFF), 0, hkl), (v & 0x100) != 0, false, c)); }
                    var t0 = sw.ElapsedMilliseconds; var f = Decide(word, line, false, hkl, " "); worst = Math.Max(worst, sw.ElapsedMilliseconds - t0);
                    if (f != null) { res.Length -= f.Erase - w.Length; res.Append(f.After).Append(' '); hkl = f.To; line.Clear(); line.AddRange(Tokens(f.After)); } else { res.Append(w).Append(' '); line.Add(word); }
                }
                Reset(false); r.SetResult($"{res.ToString().Trim()}  (худшее {worst} мс)");
            }
            catch (Exception e) { r.SetResult("ошибка: " + e.Message); }
        }); return r.Task;
    }
    public static Task<string> Why(string w) => loop.InvokeAsync(() => { var (s, m) = speller.Suggest("ru-RU", w.ToLowerInvariant()); return $"[{s}] {string.Join(",", m)}"; }).Task;
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern short VkKeyScanEx(char c, IntPtr hkl);
    [DllImport("user32.dll")] static extern uint MapVirtualKeyEx(uint c, uint t, IntPtr hkl);

    // ---------- выделенный текст: грамматика, запятые, согласование ----------
    /// <summary>Только по просьбе: выделенный текст уходит на проверку в LanguageTool и возвращается исправленным.</summary>
    public static async Task<string> FixSelection()
    {
        for (int i = 0; i < 40 && (Held(0x11) || Held(0x10) || Held(0x12) || Held(0x5B)); i++) await Task.Delay(40); // ждём, пока отпустят сочетание
        var home = Native.GetForegroundWindow(); if (Password(home)) return null; Clips.Quiet(3); System.Windows.IDataObject old = null; try { old = Clips.Snapshot(); System.Windows.Clipboard.Clear(); } catch { }
        Chord(0x43); string text = ""; for (int i = 0; i < 12 && text == ""; i++) { await Task.Delay(60); try { if (System.Windows.Clipboard.ContainsText()) text = System.Windows.Clipboard.GetText(); } catch { } }
        if (text.Trim() == "") { Clips.Restore(old); return null; }
        var (good, n) = await Grammar(text); if (n > 0 && Native.GetForegroundWindow() != home) { Clips.Quiet(0); try { System.Windows.Clipboard.SetText(good); } catch { } return "Готово: исправленный текст в буфере"; } // окно сменилось, чужое не трогаем
        if (n > 0) { Clips.Quiet(3); try { System.Windows.Clipboard.SetText(good); } catch { } Chord(0x56); await Task.Delay(500); } Clips.Quiet(2); Clips.Restore(old); return n < 0 ? "" : n == 0 ? "Ошибок не нашёл" : $"Исправил ошибок: {n}";
    }
    static void Chord(ushort vk) { var l = new List<INPUT>(); void K(ushort v, uint f) => l.Add(new() { Type = 1, Vk = v, Flags = f, Extra = mark }); K(0x11, 0); K(vk, 0); K(vk, 2); K(0x11, 2); SendInput((uint)l.Count, l.ToArray(), Marshal.SizeOf<INPUT>()); }
    public static async Task<(string Text, int Fixes)> Grammar(string text)
    {
        try
        {
            string tail = ""; if (text.Length > 9000) { tail = text[9000..]; text = text[..9000]; } // проверяется начало, остальное остаётся как было
            int n = 0; text = System.Text.RegularExpressions.Regex.Replace(text, @"\p{IsCyrillic}+", m => { if (!Russian.Fixed.TryGetValue(m.Value.ToLowerInvariant(), out var c)) return m.Value; n++; return char.IsUpper(m.Value[0]) ? char.ToUpper(c[0]) + c[1..] : c; });
            using var r = await Net.Http.PostAsync("https://api.languagetool.org/v2/check", new FormUrlEncodedContent(new Dictionary<string, string> { ["text"] = text, ["language"] = "auto", ["preferredVariants"] = "en-US" })); r.EnsureSuccessStatusCode();
            using var d = JsonDocument.Parse(await r.Content.ReadAsStringAsync()); var s = text;
            foreach (var m in d.RootElement.GetProperty("matches").EnumerateArray().OrderByDescending(m => m.GetProperty("offset").GetInt32()))
            {
                var rep = m.GetProperty("replacements"); if (rep.GetArrayLength() == 0) continue; int at = m.GetProperty("offset").GetInt32(), len = m.GetProperty("length").GetInt32(); if (at + len > s.Length) continue; s = s[..at] + rep[0].GetProperty("value").GetString() + s[(at + len)..]; n++;
            }
            return (s + tail, n);
        }
        catch (Exception e) { Program.Log("grammar: " + e.Message); return (text, -1); }
    }
}
