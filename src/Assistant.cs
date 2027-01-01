using System.Windows.Input;

namespace Ostrovok;

class StarInfo { public string Id { get; set; } public string Name { get; set; } }
/// <summary>Сочетание клавиш. Do — «listen» или любая команда словами, как её сказали бы вслух.</summary>
class HotkeyInfo { public int Mods { get; set; } public int Key { get; set; } public string Do { get; set; } = ""; }

/// <summary>Помощник: слушает, выполняет, отвечает.</summary>
static class Assistant
{
    public enum Mood { Idle, Starting, Listening, Thinking, Speaking }
    public static Mood Now { get; private set; }
    public static double Level { get; private set; }
    /// <summary>Строка на острове и длинный ответ под ним.</summary>
    public static string Line { get; private set; } public static string Bubble { get; private set; }
    public static bool Busy => Now != Mood.Idle || DateTime.Now < until;
    public static readonly List<(bool Me, string Text)> History = new(); public static int Version; public static string LastAnswer = "";
    static DateTime until; static int job;
    /// <summary>Идёт разговор: от включения микрофона до конца ответа вслух. На это время музыка стоит на паузе.</summary>
    public static bool Talking { get; private set; } public static bool Testing { get; private set; }
    static Settings S => Settings.S;

    /// <summary>Текст на языке помощника. Для остальных языков переводится с английского.</summary>
    public static string L(string ru, string uk, string ro, string en) => S.AsstLang switch { "ru" => ru, "uk" => uk, "ro" => ro, _ => en };

    static void Show(Mood m, string line, double hold = 0) { Now = m; Line = line; until = DateTime.Now.AddSeconds(hold); if (m != Mood.Listening) Level = 0; Program.Island?.AssistantChanged(); }
    static void Remember(bool me, string t) { History.Add((me, t)); if (History.Count > 40) History.RemoveAt(0); Version++; }

    /// <summary>Нажатие на лицо или сочетание клавиш: начать слушать, а если уже слушает — закончить фразу.</summary>
    public static void Toggle()
    {
        if (Now == Mood.Listening) { Voice.Finish(); return; }
        if (Now == Mood.Starting) { Voice.Cancel(); return; }
        if (Now == Mood.Speaking) { Voice.Hush(); }
        _ = Listen();
    }
    public static void Silence() { job++; Talking = Testing = false; Voice.Hush(); Voice.Cancel(); Bubble = null; Show(Mood.Idle, null); }

    /// <summary>Проверка прямо в меню: слушает, показывает услышанное и повторяет голосом. Команды не выполняет.</summary>
    public static void Test() { if (Now is Mood.Starting or Mood.Listening) Toggle(); else { if (Now == Mood.Speaking) Voice.Hush(); _ = Listen(true); } }

    static async Task Listen(bool test = false)
    {
        int my = ++job; Testing = test; Talking = true;
        try { await Hear(my, test); } finally { if (my == job) { Talking = Testing = false; Program.Island.AssistantChanged(); } }
    }
    static async Task Hear(int my, bool test)
    {
        Voice.Hush(); Bubble = null; if (!test) Program.Island.Collapse();
        Show(Mood.Starting, L("Включаю микрофон…", "Вмикаю мікрофон…", "Pornesc microfonul…", "Starting the microphone…"));
        var h = await Voice.Listen(S.AsstLang, ready => { if (my == job && Now is Mood.Starting or Mood.Listening) Show(ready ? Mood.Listening : Mood.Starting, ready ? L("Говорите…", "Говоріть…", "Vorbiți…", "Listening…") : Line); },
            t => { if (my == job && t != "") Show(Mood.Listening, t); }, v => { if (my == job) Level = Level * .4 + v * .6; });
        if (my != job) return; if (h.Texts.Length > 0 && !test) { await Run(h.Texts); return; }
        if (h.Texts.Length > 0)
        {
            var t = L("Я услышал: ", "Я почув: ", "Am auzit: ", "I heard: ") + h.Texts[0]; Remember(true, h.Texts[0]); Remember(false, t); Show(Mood.Thinking, t);
            await Voice.Speak(t, S.AsstLang is "ru" or "uk" or "ro" ? S.AsstLang : "en", () => { if (my == job) Show(Mood.Speaking, t); }); if (my == job) Show(Mood.Idle, t, 4); return;
        }
        if (h.Error == "cancel") { Show(Mood.Idle, null); return; }
        Program.Log("listen: " + h.Error);
        Show(Mood.Idle, h.Error switch
        {
            "no-speech" or "timeout" => L("Ничего не услышал. Попробуйте ещё раз", "Нічого не почув. Спробуйте ще раз", "N-am auzit nimic. Încercați din nou", "I didn't hear anything. Try again"),
            "NotAllowedError" or "not-allowed" => L("Микрофон запрещён. Помощник → «Спросить про микрофон заново»", "Мікрофон заборонено. Дозвольте його на сторінці «Помощник»", "Microfonul este blocat. Permiteți-l în pagina «Помощник»", "Microphone is blocked. Allow it on the assistant page"),
            "NotFoundError" or "audio-capture" => L("Микрофон не найден", "Мікрофон не знайдено", "Nu găsesc microfonul", "No microphone found"),
            "network" or "service-not-allowed" => L("Нет связи с распознаванием. Проверьте интернет", "Немає зв'язку. Перевірте інтернет", "Fără conexiune. Verificați internetul", "No connection. Check the internet"),
            "nobrowser" => L("Для голоса нужен Chrome или Edge", "Для голосу потрібен Chrome або Edge", "Pentru voce este nevoie de Chrome sau Edge", "Voice needs Chrome or Edge"),
            _ => L("Не получилось послушать. Попробуйте ещё раз", "Не вийшло. Спробуйте ще раз", "Nu a mers. Încercați din nou", "That didn't work. Try again")
        }, 6);
    }

    public static Task Run(string text, bool typed = true) => Run([text], typed);
    static async Task Run(string[] texts, bool typed = false)
    {
        int my = ++job; Talking = !typed || S.SpeakOn; try { await Answer(my, texts); } finally { if (my == job) Talking = false; }
    }
    static async Task Answer(int my, string[] texts)
    {
        Bubble = null; Voice.Hush(); Remember(true, texts[0]); Show(Mood.Thinking, texts[0]); Commands.Answer a;
        try { a = await Commands.Do(texts); }
        catch (Exception e) { Program.Log("command: " + e); a = new(L("Не получилось. Попробуйте ещё раз", "Не вийшло. Спробуйте ще раз", "Nu a mers. Încercați din nou", "That didn't work. Try again")); }
        if (my != job) return; if (a == null) { Show(Mood.Idle, null); return; }
        var text = a.Text; if (a.Lang == null && S.AsstLang is not ("ru" or "uk" or "ro" or "en")) text = await Commands.Translate(text, "en", S.AsstLang) ?? text; if (my != job) return;
        Remember(false, text); LastAnswer = text; Bubble = text.Length > 58 ? text : null; double hold = Math.Clamp(text.Length / 11.0, 4, 25); var line = Bubble != null ? texts[0] : text; Show(Mood.Idle, line, hold);
        if (!S.SpeakOn || a.Quiet) return;
        await Voice.Speak(a.Say ?? text, a.Lang ?? S.AsstLang, () => { if (my == job) Show(Mood.Speaking, line, hold); });
        if (my == job && Now == Mood.Speaking) Show(Mood.Idle, line, 3);
    }
    /// <summary>Показывает готовый текст на острове, длинный — в облачке. Вслух не читает.</summary>
    public static void Tell(string text, string title)
    {
        job++; Remember(false, text); LastAnswer = text; Bubble = text.Length > 58 ? text : null; Show(Mood.Idle, Bubble != null ? title : text, Math.Clamp(text.Length / 11.0, 6, 30));
    }
    /// <summary>Проба голоса в настройках.</summary>
    public static async void Sample(string lang)
    {
        int my = ++job; var t = lang switch { "ru" => "Привет! Я ваш помощник. Чем помочь?", "uk" => "Привіт! Я ваш помічник. Чим допомогти?", "ro" => "Bună! Sunt asistentul tău. Cu ce te pot ajuta?", "en" => "Hi! I'm your assistant. How can I help?", "pl" => "Cześć! Jestem twoim asystentem. W czym mogę pomóc?", "bg" => "Здравей! Аз съм твоят помощник. С какво да помогна?", "cs" => "Ahoj! Jsem tvůj asistent. S čím mohu pomoci?", "sk" => "Ahoj! Som tvoj asistent. S čím môžem pomôcť?", "sr" => "Здраво! Ја сам твој помоћник. Како могу да помогнем?", "hr" => "Bok! Ja sam tvoj pomoćnik. Kako mogu pomoći?", _ => "Živjo! Sem tvoj pomočnik. Kako lahko pomagam?" };
        Voice.Hush(); Bubble = null; Talking = true; Show(Mood.Thinking, t); await Voice.Speak(t, lang, () => { if (my == job) Show(Mood.Speaking, t); }); if (my == job) { Talking = false; Show(Mood.Idle, null); }
    }

    /// <summary>Пять раз в секунду: убирает ответ, когда его время вышло.</summary>
    public static void Tick() { if (Line != null && !Busy) { Line = Bubble = null; Program.Island.AssistantChanged(); } }
}

/// <summary>Глобальные сочетания клавиш: работают из любой программы.</summary>
static class Hotkeys
{
    static IntPtr hwnd; static int count; static readonly HashSet<int> failed = new();
    public static bool Ok(int i) => !failed.Contains(i);
    public static void Attach(IntPtr h) { hwnd = h; Apply(); }
    public static void Pause() { for (int i = 0; i < count; i++) Native.UnregisterHotKey(hwnd, 100 + i); count = 0; }
    public static void Apply()
    {
        if (hwnd == IntPtr.Zero) return; Pause(); failed.Clear(); var l = Settings.S.Hotkeys; count = l.Count;
        for (int i = 0; i < count; i++) if (l[i].Key == 0 || !Native.RegisterHotKey(hwnd, 100 + i, (uint)l[i].Mods | 0x4000, (uint)l[i].Key)) failed.Add(i);
    }
    public static void Fire(int id)
    {
        int i = id - 100; if (i < 0 || i >= Settings.S.Hotkeys.Count) return; var d = Settings.S.Hotkeys[i].Do.Trim();
        if (d == "listen") Assistant.Toggle(); else if (d == "буфер") Program.Island.Expand(Pages.Clip); else if (d == "исправь") Repair(); else if (d == "экран") ScreenText.Start(); else if (d == "видео") Pip.Start(); else if (d != "") _ = Assistant.Run(d);
    }
    static async void Repair()
    {
        Program.Island.Flash("Проверяю текст…", null, 15); string r; try { r = await Typist.FixSelection(); } catch (Exception e) { Program.Log("fix: " + e.Message); r = ""; }
        Program.Island.Flash(r == null ? "Сначала выделите текст" : r == "" ? "Нет связи с проверкой" : r, null, 4);
    }
    public static string Name(HotkeyInfo h)
    {
        if (h.Key == 0) return "Нажмите клавиши"; var k = KeyInterop.KeyFromVirtualKey(h.Key); var n = k switch { Key.Space => "Пробел", Key.Return => "Enter", Key.OemTilde => "~", >= Key.D0 and <= Key.D9 => ((int)k - (int)Key.D0).ToString(), _ => k.ToString() };
        return ((h.Mods & 8) != 0 ? "Win + " : "") + ((h.Mods & 2) != 0 ? "Ctrl + " : "") + ((h.Mods & 1) != 0 ? "Alt + " : "") + ((h.Mods & 4) != 0 ? "Shift + " : "") + n;
    }
}
