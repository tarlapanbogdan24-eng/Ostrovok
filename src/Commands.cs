using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Ostrovok;

/// <summary>Понимает команды на русском, украинском, румынском и английском. Остальные языки сначала переводятся на английский.</summary>
static class Commands
{
    /// <summary>Lang — язык ответа, если он другой (перевод). Say — что произнести вместо текста. Quiet — не говорить вслух.</summary>
    public record Answer(string Text, string Lang = null, string Say = null, bool Quiet = false);
    /// <summary>Команда выполнена, отвечать нечего.</summary>
    static readonly Answer Silent = new("");
    static string L(string ru, string uk, string ro, string en) => Assistant.L(ru, uk, ro, en);
    static Settings S => Settings.S;

    // ---------- разбор текста ----------
    /// <summary>Нижний регистр, без знаков и румынских хвостиков. Длина не меняется, поэтому по найденному месту можно взять исходный текст.</summary>
    public static string Fold(string s)
    {
        var b = new char[s.Length];
        for (int i = 0; i < s.Length; i++)
        {
            char c = char.ToLowerInvariant(s[i]);
            if (c == 'ё') c = 'е'; else if (c == 'ł') c = 'l'; else if (c == 'đ') c = 'd'; else if (c is '’' or 'ʼ' or '`') c = '\'';
            else if (c > 127 && c < 0x400 || c is >= '\u1E00' and <= '\u1EFF') { var d = c.ToString().Normalize(NormalizationForm.FormD); if (d.Length > 0) c = d[0]; }
            b[i] = char.IsLetterOrDigit(c) || c is '\'' or '+' or '*' or '/' or '%' or '-' or '.' or '=' or '(' or ')' ? c : ' ';
        }
        for (int i = 0; i < b.Length; i++) if (b[i] == '.' && (i + 1 >= b.Length || !char.IsLetterOrDigit(b[i + 1]))) b[i] = ' ';
        return new(b);
    }
    static readonly Regex lead = new(@"^\s*(?:(?:эй|слушай|окей|ок|пожалуйста|помощник|помоги|будь ласка|слухай|te rog|asculta|please|hey|ok|okay|ты можешь|можешь|сможешь|а ты можешь|скажи мне|скажи|подскажи|ответь|можеш|скажи мені|poti sa|spune-mi|can you|could you|tell me)\s+)+");
    static bool M(string f, string pattern, out Match m) { m = Regex.Match(f, pattern, RegexOptions.CultureInvariant); return m.Success; }
    static bool Has(string f, string pattern) => Regex.IsMatch(f, pattern, RegexOptions.CultureInvariant);

    // ---------- вопросы ----------
    static readonly Regex asks = new(@"^\s*(?:а\s+|и\s+|ну\s+|and\s+|so\s+)?(?:(?:в|на|о|об|у|с|от|до|из|по|для|за|к|про|чи|la|de|pe|in|cu|din|with|from|at|for)\s+)?(?:"
        + "как|почему|зачем|отчего|где|куда|откуда|когда|кто|кого|кому|кем|что|чего|чем|чему|чей|чья|чье|чьи|какой|какая|какое|какие|какого|каком|каких|какую|каким|сколько|правда ли|можно ли|есть ли|нужно ли|стоит ли|бывает ли|"
        + "як|чому|навіщо|де|куди|звідки|коли|хто|кого|що|чого|чим|який|яка|яке|які|якого|якому|скільки|чи|"
        + "cum|de ce|ce|unde|cand|cine|care|cat|cata|cati|cate|cui|oare|este adevarat|"
        + @"how|why|where|when|who|whom|whose|what|what's|which|is|are|was|were|does|do|did|should|will|would|has|have)(?=\s|$)");
    static readonly Regex chat = new(@"кто ты|как тебя зовут|как дела|как ты\b|хто ти|як справи|cine esti|ce faci|who are you|how are you|что (сейчас )?играет|какая (это |сейчас )?(песня|играет)|що грає|ce canta|what's playing|what song");
    static bool Question(string f) => asks.IsMatch(f) && !chat.IsMatch(f);
    /// <summary>Открывает вопрос в Google в обычном браузере пользователя.</summary>
    static readonly Answer AskAi = new("?"); static string aiQuestion; static bool Asks => S.AskGoogle || Ai.On;
    static Answer Google(string q)
    {
        q = q.Trim(); if (Ai.On) { aiQuestion = q; return AskAi; } Site("https://www.google.com/search?q=" + Uri.EscapeDataString(q));
        return new(L("Ищу в Google: ", "Шукаю в Google: ", "Caut în Google: ", "Searching Google: ") + q, Say: L("Открываю ответ в Google", "Відкриваю відповідь у Google", "Deschid răspunsul în Google", "Here is what Google found"));
    }

    public static async Task<Answer> Do(string[] heard)
    {
        var a = await Plain(heard); if (!ReferenceEquals(a, AskAi)) return a; var q = aiQuestion; var (text, error) = await Ai.Ask(q); if (text != null) return new(text);
        return new(error); // ключ есть, но нейросеть не ответила: честно говорим почему
    }
    static async Task<Answer> Plain(string[] heard)
    {
        var raws = heard.Select(h => { var m = lead.Match(Fold(h)); return (m.Success && m.Length < h.Length ? h[m.Length..] : h).Trim(); }).Where(h => h != "").Distinct().ToArray(); if (raws.Length == 0) return null;
        var a = await Try(raws); if (a != null) return a == Silent ? null : a;
        if (S.AsstLang is not ("ru" or "uk" or "ro" or "en") && await Translate(raws[0], S.AsstLang, "en") is { } en && await Try([en], raws[0]) is { } b) return b == Silent ? null : b;
        // Сказали просто название: «Телеграм»
        if (raws.Select(r => Apps.Find(r)).Where(x => x.Score >= 88).OrderByDescending(x => x.Score).FirstOrDefault() is { App: { } app }) { Apps.Start(app); return new(L("Открываю ", "Відкриваю ", "Deschid ", "Opening ") + app.Name); }
        // Непонятная длинная фраза или фраза со знаком вопроса — скорее всего тоже вопрос
        if (Asks && (heard[0].TrimEnd().EndsWith((char)63) || raws[0].Split((char)32, StringSplitOptions.RemoveEmptyEntries).Length >= 4)) return Google(raws[0]);
        if (Ai.On) return Google(raws[0]);
        return new(L($"Не понял: «{raws[0]}». Скажите «что ты умеешь»", $"Не зрозумів: «{raws[0]}». Скажіть «що ти вмієш»", $"Nu am înțeles: „{raws[0]}”. Spuneți „ce știi să faci”", $"I didn't get that: “{raws[0]}”. Say “what can you do”"));
    }

    static async Task<Answer> Try(string[] raws, string original = null)
    {
        var raw = raws[0]; var f = Fold(raw); Match m; string Raw(Group g) => raw.Substring(g.Index, g.Length).Trim(' ', ',', '.', ':', '-', '«', '»', '"', '?', '!');
        string ok = L("Готово", "Готово", "Gata", "Done");

        // ---------- перевод ----------
        if (M(f, @"^\s*(?:как (?:будет|сказать)|як (?:буде|сказати)|cum se spune|how do you say|jak se rekne|jak powiedziec)\s+(.+?)\s+(?:на|по|in|po)[\s-]+(?:limba\s+)?(\S+)\s*$", out m) && LangOf(m.Groups[2].Value) is { } hl) return await TranslateTo(Raw(m.Groups[1]), hl);
        if (M(f, @"^\s*(?:переведи(?:те)?|перевести|перевод|переклади|перекласти|переклад|tradu|traduci|traducere|translate|przetlumacz|преведи|preloz|prevedi)(?:\s+(?:мне|мені|мени|to me))?(?=\s|$)(.*)$", out m)) return await TranslateCommand(raw, f, m.Groups[1]);

        // ---------- текст и заметки ----------
        if (M(f, @"^\s*(?:напечатай|напиши|введи|надрукуй|scrie|tasteaza|type|write)\s+(.+)$", out m)) { var t = raw[m.Groups[1].Index..].Trim(); return Native.TypeText(t) ? new(t, null, null, true) : new(L("Сначала поставьте курсор туда, где печатать", "Спочатку поставте курсор туди, де друкувати", "Mai întâi puneți cursorul acolo unde să scriu", "First click where I should type")); }
        if (M(f, @"^\s*(?:запиши|заметка|(?:создай|сделай|добавь) заметку|запомни|запиши в заметки|занотуй|нотатка|запам'ятай|noteaza|(?:take a |make a )?note|remember)\s+(.+)$", out m)) { S.Notes = (S.Notes.TrimEnd() + "\n" + raw[m.Groups[1].Index..].Trim()).TrimStart('\n'); Settings.Save(); if (Widgets.IsOpen("notes")) Widgets.Reopen(); return new(L("Записал в заметки", "Записав у нотатки", "Am notat", "Noted")); }

        if (Has(f, @"^\s*(?:(?:открой|покажи|відкрий|deschide|open|show)\s+)?(?:буфер(?: обмена| обміну)?|clipboard)\s*$")) { Act(() => Program.Island.Expand(Pages.Clip)); return Silent; }
        if (Has(f, @"^\s*(?:(?:открой|включи|запусти|давай|хочу|сыграем|поиграем|играть|сыграть|поиграть|open|play)\s+)*(?:в\s+)?(?:мини\s*)?(игры|игру|шахматы|шашки|2048|сап[её]р[а]?|змейк[уа]|chess|games)\s*$")) { int g = f.Contains("шахм") || f.Contains("chess") ? 0 : f.Contains("шашк") ? 1 : f.Contains("2048") ? 2 : f.Contains("сап") ? 3 : f.Contains("змей") ? 4 : -1; Act(() => Pages.OpenGame(g)); return Silent; }
        if (Has(f, @"^\s*(?:(?:открой|покажи|open|show)\s+)?(?:меню\s+)?(?:пуск|все (?:приложения|программы)|start menu)\s*$")) { Act(Launch.Toggle); return Silent; }
        // ---------- вопросы ----------
        if (Has(f, @"что ты умеешь|что умеешь|що ти вмієш|ce stii sa faci|ce poti face|what can you do|^\s*(помощь|help|ajutor)\s*$")) return new(L("Открываю программы, папки и сайты, ищу, перевожу, включаю музыку, меняю громкость, ставлю таймер, пишу заметки и текст, говорю погоду и время. А на любой вопрос открою ответ в Google", "Відкриваю програми, папки й сайти, шукаю, перекладаю, вмикаю музику, змінюю гучність, ставлю таймер, пишу нотатки й текст, кажу погоду та час", "Deschid programe, dosare și site-uri, caut, traduc, pornesc muzica, schimb volumul, pun cronometrul, scriu note și text, spun vremea și ora", "I open apps, folders and sites, search, translate, control music and volume, set timers, take notes, type text, and tell the time and weather"));
        if (Has(f, @"котор(ый|ого) час|сколько (сейчас )?времени|котра година|cat e (ceasul|ora)|ce ora|what time|what's the time")) { var n = DateTime.Now; return new(n.ToString("H:mm")); }
        if (Has(f, @"какое (сегодня )?число|как(ой|ая) сегодня (день|дата)|яке (сьогодні )?число|який сьогодні день|ce (zi|data) (e|este)|what (day|date)|what's the date|today's date")) return new(DateTime.Now.ToString(S.AsstLang == "en" ? "dddd, MMMM d" : "dddd, d MMMM", CultureInfo.GetCultureInfo(Voice.Locale(S.AsstLang is "ru" or "uk" or "ro" ? S.AsstLang : "en"))));
        // Своя погода есть только для выбранного города и на сейчас, остальное знает Google
        bool weather = Has(f, @"погод|\bvremea\b|\bweather\b"); if (weather && Asks && (Has(f, @"завтра|недел|выходн|тижн|maine|saptaman|tomorrow|\bweek|почему|чому|why") || (M(f, @"\s(?:в|у|во|in|la|din)\s+(?!город|місті|the\b|oras)(\S{3,})", out m) && Apps.Alike(Apps.Latin(m.Groups[1].Value), Apps.Latin(Fold(S.City ?? "").Trim())) < .6))) return Google(original ?? raw);
        if (weather && !Has(f, @"^\s*(?:найди|загугли|search|cauta)")) return !Weather.Ok ? new(L("Погода ещё не загрузилась", "Погода ще не завантажилась", "Vremea nu s-a încărcat încă", "Weather isn't loaded yet")) : new($"{S.City}: {Weather.T(Weather.Temp)}" + (S.AsstLang == "ru" ? ", " + Weather.Name(Weather.Code).ToLower() : "") + L($". Ощущается как {Weather.T(Weather.Feels)}", $". Відчувається як {Weather.T(Weather.Feels)}", $". Se simte ca {Weather.T(Weather.Feels)}", $". Feels like {Weather.T(Weather.Feels)}"));
        if (M(f, @"^\s*(?:сколько будет|посчитай|вычисли|скільки буде|порахуй|cat fac(?:e)?|calculeaza|calculate|how much is|what is|what's)\s+(.*(?:\d).*)$", out m) && Calc(m.Groups[1].Value) is { } sum) return new(sum);
        if (M(f, @"^\s*(?:кто так(?:ой|ая|ие)|что такое|хто так(?:ий|а|і)|що таке|cine (?:e|este)|ce (?:e|este|inseamna)|who is|who was|what is|what's|tell me about|расскажи (?:про|о))\s+(.+)$", out m) && !chat.IsMatch(f))
        {
            // Короткий ответ вслух, а подробности открываются страницей
            var w = await Wiki(Raw(m.Groups[1])); if (!Asks) return w; var g = Google(original ?? raw); return w.Text.Length > 40 ? w : g;
        }
        // Вопрос проверяется раньше действий: «как выключить компьютер» не должно ничего выключать
        if (Question(f)) return Asks ? Google(original ?? raw) : new(L("Поиск вопросов в Google выключен в настройках помощника", "Пошук питань у Google вимкнено", "Căutarea întrebărilor este oprită", "Searching questions is turned off"));

        // ---------- звук, музыка, таймер ----------
        if (Has(f, @"(выключи|убери|вимкни) звук|без звук|^\s*(mute|тишина|fara sunet|opreste sunetul)")) { Act(() => Native.MediaKey(0xAD)); return new(ok, Quiet: true); }
        if (Has(f, @"(включи|верни|увімкни) звук|^\s*unmute|porneste sunetul")) { Act(() => Native.MediaKey(0xAF)); return new(ok, Quiet: true); }
        if (M(f, @"(?:громкость|звук|гучність|volum(?:ul|e)?)\D{0,14}(\d{1,3})", out m)) { Act(() => Volume.Value = Math.Clamp(int.Parse(m.Groups[1].Value), 0, 100) / 100.0); return new(L("Громкость ", "Гучність ", "Volum ", "Volume ") + m.Groups[1].Value + "%", Quiet: true); }
        if (Has(f, @"погромче|громче|гучніше|mai tare|louder|volume up|turn (it )?up")) { Act(() => Volume.Value += .12); return new(L("Громкость ", "Гучність ", "Volum ", "Volume ") + $"{Volume.Value * 100:0}%", Quiet: true); }
        if (Has(f, @"потише|\bтише\b|тихіше|mai incet|quieter|volume down|turn (it )?down")) { Act(() => Volume.Value -= .12); return new(L("Громкость ", "Гучність ", "Volum ", "Volume ") + $"{Volume.Value * 100:0}%", Quiet: true); }
        if (Has(f, @"(перевед\w*|прочитай) (текст )?(с|на) экран|переклад\w* з екран|translate (the )?screen")) { Act(ScreenText.Start); return Silent; }
        if (Has(f, @"видео (поверх|в угол|в окошк)|(закрепи|вынеси) видео|картинк\w* в картинке")) { Act(Pip.Start); return Silent; }
        if (Has(f, @"(переводи|перевед\w*) видео|субтитры")) { bool off = Has(f, @"выключи|убери|не переводи"); S.SubsOn = !off; Settings.Save(); Subs.Restart(); return new(off ? "Перевод видео выключен" : "Буду переводить видео"); }
        if (Has(f, @"таймер|\btimer\b|cronometru|засеки"))
        {
            if (Has(f, @"стоп|останови|выключи|отмени|зупини|stop|cancel|opreste|anuleaza")) { FocusTimer.Reset(); return new(L("Таймер остановлен", "Таймер зупинено", "Cronometrul este oprit", "Timer stopped")); }
            if (Minutes(f) is not { } min) return new(L("Скажите, на сколько минут", "Скажіть, на скільки хвилин", "Spuneți câte minute", "Say how many minutes")); FocusTimer.Reset(min); FocusTimer.Toggle(); return new(L($"Таймер на {min} мин", $"Таймер на {min} хв", $"Cronometru de {min} min", $"Timer for {min} min"));
        }
        if (Has(f, @"что (сейчас )?играет|какая (это )?песня|що грає|ce canta|what's playing|what song")) return new(Media.Has ? $"{Media.Title} — {Media.Artist}" : L("Ничего не играет", "Нічого не грає", "Nu cântă nimic", "Nothing is playing"));
        if (Has(f, @"следующ|дальше|наступн|urmatoare|\bnext\b|\bskip\b") && !Has(f, @"^\s*(открой|найди|open|search)")) { Act(() => Media.Next()); return new(ok, Quiet: true); }
        if (Has(f, @"предыдущ|попередн|anterioar|\bprevious\b")) { Act(() => Media.Prev()); return new(ok, Quiet: true); }
        if (Has(f, @"^\s*(пауза|поставь на паузу|постав на паузу|pauza|pause)|(останови|выключи|зупини|вимкни|opreste|stop) (музык|песн|музик|пісн|muzica|melodia|the music|music)")) { Media.Release(); if (Media.Playing) Act(Media.Toggle); return new(ok, Quiet: true); }
        if (Has(f, @"^\s*(продолжи|продовжуй|continua|play|resume)\s*$|(включи|вруби|увімкни|ввімкни|porneste|pune|play|start) (музыку|песню|музику|пісню|muzica|melodia|the music|music)\s*$")) { if (!Media.Has) return new(L("Сначала откройте плеер", "Спочатку відкрийте плеєр", "Mai întâi deschideți playerul", "Open a player first")); if (!Media.Playing) Act(Media.Toggle); return new(ok, Quiet: true); }

        // ---------- компьютер ----------
        if (Has(f, @"^\s*(отмена|отмени|стоп|хватит|скасуй|відміна|досить|anuleaza|stop|cancel)(\s+(выключение|вимкнення|oprirea|shutdown|перезагрузку))?\s*$")) { if (shutdownSoon > DateTime.Now) { shutdownSoon = default; Shell("shutdown.exe", "/a"); return new(L("Выключение отменено", "Вимкнення скасовано", "Oprirea a fost anulată", "Shutdown cancelled")); } Assistant.Silence(); return Silent; }
        bool pc = Has(f, @"компьютер|комп\b|\bпк\b|ноутбук|комп'ютер|calculator|laptop|\bpc\b|computer|систем|windows|виндовс");
        if (Has(f, @"перезагруз|перезапусти|перезавантаж|restart|reboot|reporneste") && (pc || Has(f, @"^\s*\S+\s*$"))) return PowerSoon("/r", L("Перезагружу через минуту. Чтобы отменить, скажите «отмена»", "Перезавантажу за хвилину. Щоб скасувати, скажіть «скасуй»", "Repornesc într-un minut. Ca să anulați, spuneți „anulează”", "Restarting in one minute. Say “cancel” to stop"));
        if (Has(f, @"(выключи|отключи|вимкни|opreste|inchide|shut ?down|turn off|power off)") && pc) return PowerSoon("/s", L("Выключу через минуту. Чтобы отменить, скажите «отмена»", "Вимкну за хвилину. Щоб скасувати, скажіть «скасуй»", "Opresc într-un minut. Ca să anulați, spuneți „anulează”", "Shutting down in one minute. Say “cancel” to stop"));
        if (Has(f, @"спящий режим|усыпи|режим сну|сплячий|\bsleep\b|repaus|hibern") && !Has(f, @"^\s*(открой|найди|open|search)")) { Act(() => System.Windows.Forms.Application.SetSuspendState(System.Windows.Forms.PowerState.Suspend, false, false)); return Silent; }
        if (Has(f, @"заблокируй|блокировк|заблокуй|blocheaza|\block\b")) { Act(() => Native.LockWorkStation()); return Silent; }
        if (Has(f, @"скриншот|снимок экрана|знімок екрана|скріншот|captura|screenshot")) { Shell("ms-screenclip:"); return new(L("Выделите область", "Виділіть область", "Selectați zona", "Select an area"), Quiet: true); }
        if (Has(f, @"сверни (все|окна)|покажи рабочий стол|згорни (все|вікна)|покажи робочий стіл|minimizeaza|arata desktopul|minimize (all|everything)|show (the )?desktop")) { Act(() => Native.MinimizeAll()); return new(ok, Quiet: true); }

        // ---------- остров ----------
        int season = Has(f, @"\bзим[ау]\b|\biarna\b|\bwinter\b") ? 0 : Has(f, @"\bвесн[ау]\b|\bprimavara\b|\bspring\b") ? 1 : Has(f, @"\bлето\b|\bліто\b|\bvara\b|\bsummer\b") ? 2 : Has(f, @"\bосень\b|\bосінь\b|\btoamna\b|\bautumn\b|\bfall\b") ? 3 : -1;
        if (season >= 0 && Has(f, @"^\s*(включи|поставь|сделай|увімкни|постав|зроби|pune|porneste|set|switch|turn on|оформление|time of year)")) { S.Season = season; Settings.Save(); Program.Island.ApplyLook(); Program.Island.Refresh(4); return new(ok); }
        if (Has(f, @"трактор|дворник|двірник|убери (снег|листья|лепестки)|\btractor\b|janitor")) { Act(() => Fx.Tractor()); return new(L("Уже едет", "Уже їде", "Vine acum", "On the way")); }
        if (Has(f, @"салют|фейерверк|феєрверк|artificii|firework")) { Act(() => Fx.Fireworks(20, true)); return Silent; }
        if (Has(f, @"снеговик|сніговик|om de zapada|snowman")) { Act(() => Fx.Snowman()); return new(ok); }

        // ---------- поиск, видео, закрыть, открыть ----------
        if (M(f, @"^\s*(?:включи|найди|поставь|покажи|увімкни|знайди|pune|porneste|cauta|play|find|search(?: for)?)\s+(.+?)\s+(?:на|в|pe|on)\s+(?:ютубе?|ютюбе?|youtube)\s*$", out m)) { Site("https://www.youtube.com/results?search_query=" + Uri.EscapeDataString(Raw(m.Groups[1]))); return new(L("Ищу на YouTube", "Шукаю на YouTube", "Caut pe YouTube", "Searching YouTube")); }
        if (M(f, @"^\s*(?:найди|найти|поищи|загугли|погугли|знайди|пошукай|cauta|search(?: for)?|google|find|look up)\s+(?:в интернете|в гугле|в інтернеті|pe internet|на google\s+)?\s*(.+)$", out m)) { var q = Raw(m.Groups[1]); Site("https://www.google.com/search?q=" + Uri.EscapeDataString(q)); return new(L("Ищу: ", "Шукаю: ", "Caut: ", "Searching: ") + q); }
        if (M(f, @"^\s*(?:закрой|закрыть|закрий|inchide|close|quit)\s+(.+)$", out m)) { var n = Apps.Close(m.Groups[1].Value); return new(n != null ? L("Закрываю ", "Закриваю ", "Închid ", "Closing ") + n : L("Не вижу такого окна", "Не бачу такого вікна", "Nu văd o astfel de fereastră", "I can't see that window")); }
        const string open = @"^\s*(?:открой(?:те)?|открыть|запусти|запустить|зайди|перейди|покажи|включи|вруби|відкрий|відкрити|увімкни|deschide|porneste|open|launch|start|run|go to|play)\s+(?:мне\s+|мені\s+|the\s+|my\s+|мою\s+|мой\s+|мои\s+|в\s+|на\s+)*(.+)$";
        if (M(f, open, out _)) return Open(raws.Select(r => Regex.Match(Fold(r), open)).Where(x => x.Success).Select(x => x.Groups[1].Value.Trim()).Distinct().ToArray(), Raw(Regex.Match(f, open).Groups[1]), Has(f, @"^\s*(включи|вруби|увімкни|play|porneste)"));

        if (Has(f, @"^\s*(привет|здравствуй|добрый|привіт|вітаю|salut|buna|hello|hi\b|hey)")) return new(L("Привет! Чем помочь?", "Привіт! Чим допомогти?", "Bună! Cu ce te ajut?", "Hi! How can I help?"));
        if (Has(f, @"как дела|как ты\b|як справи|ce faci|how are you")) return new(L("Отлично! Чем помочь?", "Чудово! Чим допомогти?", "Foarte bine! Cu ce te ajut?", "Great! How can I help?"));
        if (Has(f, @"спасибо|спс|дякую|multumesc|mersi|thank")) return new(L("Пожалуйста!", "Будь ласка!", "Cu plăcere!", "You're welcome!"));
        if (Has(f, @"кто ты|как тебя зовут|хто ти|cine esti|who are you")) return new(L("Я помощник Островка", "Я помічник Острівця", "Sunt asistentul Insulei", "I'm the Island assistant"));
        return null;
    }

    static Answer Open(string[] names, string shown, bool play)
    {
        foreach (var n in names)
        {
            if (M(n, @"^(?:сайт\s+|site(?:-ul)?\s+)?((?:[\w-]+\.)+[a-z]{2,})(?:/.*)?$", out var d)) { Site("https://" + d.Groups[1].Value); return new(L("Открываю ", "Відкриваю ", "Deschid ", "Opening ") + d.Groups[1].Value); }
            var bare = Regex.Replace(n, @"^(?:папку|папка|теку|folder(?:ul)?|dosarul|сайт|site(?:-ul)?|website|программу|приложение|програму|застосунок|programul|aplicatia|app|диск|файл)\s+|\s+(?:folder|website|app)$", ""); bool folder = Has(n, @"^(папк|теку|folder|dosar)|folder$"), file = Has(n, @"^файл|^file|^fisier");
            if (Places.Known(bare) is { } k) { Shell(k.Path); return new(L("Открываю ", "Відкриваю ", "Deschid ", "Opening ") + shown); }
            if (!folder && !file && Places.Site(bare) is { } u) { Site(u); return new(L("Открываю ", "Відкриваю ", "Deschid ", "Opening ") + shown); }
            if ((folder || file) && Places.Search(bare, folder) is { } p) { Shell(p); return new(L("Открываю ", "Відкриваю ", "Deschid ", "Opening ") + Path.GetFileName(p)); }
        }
        var best = names.Select(n => Apps.Find(Regex.Replace(n, @"^(?:программу|приложение|игру|програму|застосунок|гру|programul|aplicatia|jocul|app|game)\s+", ""))).OrderByDescending(x => x.Score).First();
        if (best.App != null && best.Score >= (play ? 80 : 60)) { Apps.Start(best.App); return new(L("Открываю ", "Відкриваю ", "Deschid ", "Opening ") + best.App.Name); }
        if (play) { Site("https://www.youtube.com/results?search_query=" + Uri.EscapeDataString(shown)); return new(L("Ищу на YouTube: ", "Шукаю на YouTube: ", "Caut pe YouTube: ", "Searching YouTube: ") + shown); }
        foreach (var n in names) if ((Places.Search(n, true) ?? Places.Search(n, false)) is { } p) { Shell(p); return new(L("Открываю ", "Відкриваю ", "Deschid ", "Opening ") + Path.GetFileName(p)); }
        return new(L($"Не нашёл «{shown}»", $"Не знайшов «{shown}»", $"Nu am găsit „{shown}”", $"I couldn't find “{shown}”"));
    }

    // ---------- действия ----------
    static DateTime shutdownSoon;
    static Answer PowerSoon(string how, string text) { shutdownSoon = DateTime.Now.AddSeconds(60); Shell("shutdown.exe", how + " /t 60"); return new(text); }
    /// <summary>В режиме проверки ничего не запускается, только пишется в журнал.</summary>
    public static bool Dry;
    static void Act(Action a, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(a))] string what = null) { if (Dry) Program.Log("  действие: " + what); else a(); }
    public static void Shell(string file, string args = "")
    {
        if (Dry) { Program.Log($"  запуск: {file} {args}"); return; }
        try { Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = true, WindowStyle = file.EndsWith("shutdown.exe") ? ProcessWindowStyle.Hidden : ProcessWindowStyle.Normal }); } catch (Exception e) { Program.Log("shell: " + e.Message); }
    }
    static void Site(string url) => Shell(url);

    static readonly Dictionary<string, int> words = new() { ["один"] = 1, ["одну"] = 1, ["две"] = 2, ["два"] = 2, ["три"] = 3, ["четыре"] = 4, ["пять"] = 5, ["шесть"] = 6, ["семь"] = 7, ["восемь"] = 8, ["девять"] = 9, ["десять"] = 10, ["пятнадцать"] = 15, ["двадцать"] = 20, ["тридцать"] = 30, ["дві"] = 2, ["п'ять"] = 5, ["десять"] = 10, ["doua"] = 2, ["trei"] = 3, ["cinci"] = 5, ["zece"] = 10, ["two"] = 2, ["three"] = 3, ["five"] = 5, ["ten"] = 10 };
    static int? Minutes(string f)
    {
        if (Has(f, @"полчаса|півгодини|half an hour|jumatate de ora")) return 30;
        int? n = Regex.Match(f, @"\d+") is { Success: true } d ? int.Parse(d.Value) : f.Split(' ').Select(w => words.TryGetValue(w, out var v) ? v : (int?)null).FirstOrDefault(v => v != null); bool hour = Has(f, @"\bчас|\bгодин|\bhour|\bor[ae]\b");
        if (n == null) return hour ? 60 : Has(f, @"минут|хвилин|minut") ? 1 : null; if (Has(f, @"секунд|second|secunde")) return Math.Max(1, (int)Math.Ceiling(n.Value / 60.0)); return Math.Clamp(n.Value * (hour ? 60 : 1), 1, 600);
    }
    static string Calc(string f)
    {
        f = Regex.Replace(f, @"умножить на|умноженное на|помножити на|times|multiplied by|inmultit cu|\bori\b|\bна\b(?=\s*\d)|(?<=\d)\s*[xх×]\s*(?=\d)", "*"); f = Regex.Replace(f, @"\*?\s*(?:разделить|делить|поделить|поділити)\s*\*|разделить|делить|divided by|impartit la", "/");
        f = Regex.Replace(f, @"\bплюс\b|\bplus\b|\bи\b", "+"); f = Regex.Replace(f, @"\bминус\b|\bмінус\b|\bminus\b", "-"); f = Regex.Replace(f, @"процент(?:ов|а)? от|відсотк\w* від|% от|% of|percent of|% din|la suta din", "/100*").Replace("=", "");
        f = Regex.Replace(f, @"(?<=\d)\s+(?=\d)", ""); if (!Regex.IsMatch(f, @"^[\d+\-*/(). ]+$") || !Regex.IsMatch(f, @"[+\-*/]")) return null;
        try { var v = Convert.ToDouble(new System.Data.DataTable().Compute(Regex.Replace(f, @"(?<![\d.])(\d+)(?![\d.])", "$1.0"), null), CultureInfo.InvariantCulture); return double.IsFinite(v) ? Math.Round(v, 6).ToString("0.######", CultureInfo.GetCultureInfo(S.AsstLang == "en" ? "en-US" : "ru-RU")) : null; } catch { return null; }
    }

    static async Task<Answer> Wiki(string what)
    {
        foreach (var lang in new[] { S.AsstLang, "ru", "en" }.Distinct())
        {
            var e = await Net.Json($"https://{lang}.wikipedia.org/w/api.php?action=query&format=json&generator=search&gsrsearch={Uri.EscapeDataString(what)}&gsrlimit=1&prop=extracts&exintro=1&explaintext=1&exchars=1200");
            if (e is not { } r || !r.TryGetProperty("query", out var q)) continue; var text = q.GetProperty("pages").EnumerateObject().First().Value.TryGetProperty("extract", out var x) ? x.GetString() : "";
            // Скобки с ударениями и датами мешают слушать
            text ??= ""; for (int k = 0; k < 4; k++) text = Regex.Replace(text, @"\s*\([^()]*\)", ""); text = Regex.Replace(text, @"\s+", " ").Replace("\u0301", "").Trim(); // Два предложения. Точка после сокращения вроде «англ.» предложение не заканчивает
            var ends = Regex.Matches(text, @"(?<=[\p{L}\d]{5}|\d{4}|»)[.!?](?=\s+\p{Lu})"); if (ends.Count > 0) { var cut = ends[Math.Min(1, ends.Count - 1)].Index + 1; if (cut < 40 && ends.Count > 2) cut = ends[2].Index + 1; text = text[..cut]; }
            if (text.Length > 380) text = text[..text.LastIndexOf(' ', 380)] + "…"; if (text.Length > 20) return new(text, lang == S.AsstLang ? null : lang);
        }
        return new(L("Ничего не нашёл", "Нічого не знайшов", "Nu am găsit nimic", "I found nothing"));
    }

    // ---------- перевод ----------
    static readonly (string Code, string Stems)[] langs =
    [
        ("en", "англ engl angl angiel ingl"), ("be", "белорус білорус belarus bialorus bielorus"), ("ru", "русс росій рус rus rosyj"), ("uk", "укра ukra ucra"), ("ro", "румын румун молдав молдов rom rum moldov"), ("pl", "польск польс polon poli pols"), ("bg", "болгар българ bulg"), ("cs", "чешск чесь czech czes ceh cesk cest"), ("sk", "словац slovak slovac slowac slovenc"), ("sl", "словен sloven slowen"),
        ("sr", "серб сърб срп sarb serb srp"), ("hr", "хорват croat hrv chorw"), ("de", "немец німец german niem nemec nemsc njem nemac"), ("fr", "франц french franc fran"), ("es", "испан іспан spani hiszp span"), ("it", "италь італ ital wlos"), ("pt", "португ portug"), ("tr", "турец турк turk turc"), ("zh", "китай chin kit"), ("ja", "япон japan japon"), ("ko", "корей korea core"), ("ar", "араб arab"), ("el", "греч грець greek grec"), ("ka", "грузин georg gruz"), ("he", "иврит hebr ebra")
    ];
    static string LangOf(string word) { var w = Fold(word).Trim(); return w.Length < 3 ? null : langs.FirstOrDefault(l => l.Stems.Split(' ').Any(s => w.StartsWith(s))).Code; }

    static async Task<Answer> TranslateCommand(string raw, string f, Group rest)
    {
        const string tail = @"(?:\s+(?:язык|мову|мова|limba|language|jezyk|език|jazyk|jezik))?"; string body = rest.Value, to = null, what = raw[rest.Index..];
        if (Regex.Match(body, @"^\s*(?:(?:это|слово|фразу|текст|скопированное|буфер|цей|the|this|text|word|textul)\s+)?(?:(?:на|в|na|in|to|into|do|po|u)\s+)?(?:limba\s+)?(\S+)" + tail + @"(?=\s|$)(.*)$") is { Success: true } a && LangOf(a.Groups[1].Value) is { } l1) { to = l1; what = raw.Substring(rest.Index + a.Groups[2].Index, a.Groups[2].Length); }
        else if (Regex.Match(body, @"^(.*?)\s*(?:\s|^)(?:на|в|na|in|to|into|do|po|u)\s+(?:limba\s+)?(\S+)" + tail + @"\s*$") is { Success: true } b && LangOf(b.Groups[2].Value) is { } l2) { to = l2; what = raw.Substring(rest.Index + b.Groups[1].Index, b.Groups[1].Length); }
        what = what.Trim(' ', ',', ':', '-', '—', '«', '»', '"', '.'); if (Regex.IsMatch(Fold(what), @"^\s*(это|слово|фразу|текст|скопированное|скопированный текст|буфер|this|text|the text|textul)?\s*$")) what = "";
        return await TranslateTo(what, to ?? (S.AsstLang == "en" ? "ru" : "en"));
    }
    static async Task<Answer> TranslateTo(string what, string to)
    {
        bool copied = what == ""; if (copied) { try { what = System.Windows.Clipboard.ContainsText() ? System.Windows.Clipboard.GetText().Trim() : ""; } catch { } if (what == "") return new(L("Скажите, что перевести, или скопируйте текст", "Скажіть, що перекласти, або скопіюйте текст", "Spuneți ce să traduc sau copiați textul", "Tell me what to translate, or copy some text")); }
        if (what.Length > 1500) what = what[..1500]; var t = await Translate(what, copied ? "Autodetect" : S.AsstLang, to);
        return t == null ? new(L("Переводчик не ответил. Попробуйте позже", "Перекладач не відповів. Спробуйте пізніше", "Traducătorul nu a răspuns. Încercați mai târziu", "The translator didn't answer. Try later")) : new(t, to);
    }
    /// <summary>Бесплатный переводчик MyMemory. Принимает короткие куски, поэтому длинный текст делится по предложениям.</summary>
    public static async Task<string> Translate(string text, string from, string to)
    {
        if (from == to) return text; var parts = new List<string>(); var cur = "";
        foreach (Match m in Regex.Matches(text, @"[^.!?…\n]+[.!?…\n]*\s*|\S+")) { foreach (var piece in Split(m.Value)) { if (Encoding.UTF8.GetByteCount(cur + piece) > 470 && cur != "") { parts.Add(cur); cur = ""; } cur += piece; } } if (cur != "") parts.Add(cur);
        static IEnumerable<string> Split(string s) { while (Encoding.UTF8.GetByteCount(s) > 460) { int n = Math.Min(s.Length, 220), k = s.LastIndexOf(' ', n - 1); if (k < 40) k = n; yield return s[..k]; s = s[k..]; } yield return s; }
        var res = new StringBuilder(); static string Code(string c) => c == "zh" ? "zh-CN" : c;
        try
        {
            foreach (var p in parts)
            {
                var e = await Net.Json($"https://api.mymemory.translated.net/get?q={Uri.EscapeDataString(p.Trim())}&langpair={Code(from)}%7C{Code(to)}"); if (e is not { } r) return null; if (r.TryGetProperty("responseStatus", out var st) && st.ToString() != "200") { Program.Log("translate: " + st); return null; }
                // Машинный перевод ровнее, чем чужие записи из общей памяти
                string best = null; if (r.TryGetProperty("matches", out var ms) && ms.ValueKind == System.Text.Json.JsonValueKind.Array) best = ms.EnumerateArray().Where(x => x.TryGetProperty("created-by", out var c) && c.ToString().StartsWith("MT")).Concat(ms.EnumerateArray()).Select(x => x.GetProperty("translation").GetString()).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
                best ??= r.GetProperty("responseData").GetProperty("translatedText").GetString(); if (string.IsNullOrWhiteSpace(best)) return null; res.Append(WebUtility.HtmlDecode(best).Trim()).Append(' ');
            }
            var all = res.ToString().Trim(); return text.TrimStart().StartsWith("-") ? all : all.TrimStart((char)45, (char)0x2013, (char)0x2014, (char)32);
        }
        catch (Exception e) { Program.Log("translate: " + e.Message); return null; }
    }
}

/// <summary>Программы из меню «Пуск». Ищет по звучанию: «хром» найдёт Google Chrome, «фотошоп» — Photoshop.</summary>
static class Apps
{
    public record App(string Name, string Id) { public readonly string Fold = Commands.Fold(Name).Trim(), Lat = Latin(Commands.Fold(Name).Trim()); }
    static List<App> list = new(); static DateTime loaded; static Task loading;
    static readonly Dictionary<string, string> alias = new()
    {
        ["телега"] = "telegram", ["тг"] = "telegram", ["телеграм"] = "telegram", ["хром"] = "google chrome", ["гугл хром"] = "google chrome", ["браузер"] = "google chrome", ["эдж"] = "microsoft edge", ["едж"] = "microsoft edge", ["ворд"] = "word", ["эксель"] = "excel", ["ексель"] = "excel", ["поверпоинт"] = "powerpoint", ["повер поинт"] = "powerpoint",
        ["кс"] = "counter-strike", ["контра"] = "counter-strike", ["гта"] = "gta", ["вс код"] = "visual studio code", ["ви эс код"] = "visual studio code", ["чат гпт"] = "chatgpt", ["чат джи пи ти"] = "chatgpt", ["майн"] = "minecraft", ["настройки"] = "параметры", ["калькулятор"] = "калькулятор", ["calculatorul"] = "calculator"
    };
    /// <summary>Имена стандартных программ на любом языке Windows.</summary>
    static readonly (string Words, string Run)[] builtin =
    [
        ("блокнот notepad notes bloc de note", "notepad.exe"), ("калькулятор calculator calculatorul", "calc.exe"), ("паинт paint пейнт", "mspaint.exe"), ("проводник explorer провідник file explorer", "explorer.exe"), ("диспетчер задач|task manager|диспетчер завдань|manager activitati", "taskmgr.exe"),
        ("настройки|параметры|налаштування|settings|setari|настройки windows", "ms-settings:"), ("панель управления|control panel|панель керування|panou de control", "control.exe"), ("камера|camera", "microsoft.windows.camera:"), ("магазин|microsoft store|store|майкрософт стор", "ms-windows-store:"), ("командная строка|cmd|command prompt", "cmd.exe")
    ];

    public static IReadOnlyList<App> List => list; public static string NameOf(string id) => list.FirstOrDefault(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase))?.Name;
    public static Task Load()
    {
        if (loading is { IsCompleted: false }) return loading; if ((DateTime.Now - loaded).TotalMinutes < 10 && list.Count > 0) return Task.CompletedTask; var done = new TaskCompletionSource(); loading = done.Task;
        var t = new Thread(() =>
        {
            try
            {
                dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")); var l = new List<App>();
                foreach (dynamic i in sh.NameSpace("shell:AppsFolder").Items()) { string n = i.Name, p = i.Path; if (!Regex.IsMatch(n, @"uninstall|удал|деинсталл|dezinstal|видал|website|manual|documentation|help|readme|release notes", RegexOptions.IgnoreCase)) l.Add(new(n, p)); }
                list = l; loaded = DateTime.Now;
            }
            catch (Exception e) { Program.Log("apps: " + e.Message); }
            done.TrySetResult();
        }) { IsBackground = true }; t.SetApartmentState(ApartmentState.STA); t.Start(); return loading;
    }

    public static string Latin(string s)
    {
        const string ru = "абвгдежзийклмнопрстуфхцчшщъыьэюяіїєґ"; string[] en = ["a", "b", "v", "g", "d", "e", "zh", "z", "i", "i", "k", "l", "m", "n", "o", "p", "r", "s", "t", "u", "f", "h", "ts", "ch", "sh", "sh", "", "i", "", "e", "iu", "ia", "i", "i", "e", "g"];
        var b = new StringBuilder(); foreach (var c in s) { int i = ru.IndexOf(c); b.Append(i >= 0 ? en[i] : c.ToString()); } return b.ToString();
    }
    /// <summary>Скелет из согласных: одинаков для «спотифай» и spotify.</summary>
    static string Bones(string lat)
    {
        var s = Regex.Replace(lat, @"[^a-z0-9 ]", ""); foreach (var (a, b) in new[] { ("tion", "shn"), ("ph", "f"), ("ck", "k"), ("sch", "sh"), ("chr", "hr"), ("ch", "h"), ("qu", "kv"), ("x", "ks"), ("w", "v"), ("c", "k"), ("q", "k"), ("j", "dzh"), ("oo", "u") }) s = s.Replace(a, b);
        return Regex.Replace(Regex.Replace(s, @"(?<=\S)[aeiouy]", ""), @"([a-z])\1+", "$1");
    }
    public static double Alike(string a, string b)
    {
        if (a.Length == 0 || b.Length == 0) return 0; var d = new int[b.Length + 1]; for (int j = 0; j <= b.Length; j++) d[j] = j;
        for (int i = 1; i <= a.Length; i++) { int p = d[0]; d[0] = i; for (int j = 1; j <= b.Length; j++) { int t = d[j]; d[j] = Math.Min(Math.Min(d[j] + 1, d[j - 1] + 1), p + (a[i - 1] == b[j - 1] ? 0 : 1)); p = t; } } return 1 - d[^1] / (double)Math.Max(a.Length, b.Length);
    }
    public static double Score(string q, string nameFold, string nameLat)
    {
        var ql = Latin(q); if (q == nameFold || ql == nameLat) return 100; var nw = nameLat.Split(new[] { ' ', '-', '.' }, StringSplitOptions.RemoveEmptyEntries); var qw = ql.Split(new[] { ' ', '-' }, StringSplitOptions.RemoveEmptyEntries); if (qw.Length == 0 || nw.Length == 0) return 0; double extra = Math.Min(8, (nw.Length - qw.Length) * 1.5);
        if (qw.All(w => nw.Contains(w))) return 94 - extra; if (ql.Length >= 4 && nameLat.StartsWith(ql)) return 88 - extra; if (Bones(ql).Length >= 2 && Bones(ql) == Bones(nameLat)) return 90;
        double sum = 0; foreach (var w in qw) { var bw = Bones(w); sum += nw.Max(n => n == w ? 1 : bw.Length >= 2 && bw == Bones(n) && w[0] == n[0] ? .95 : bw.Length >= 3 && bw == Bones(n) ? .9 : Alike(w, n)); } sum /= qw.Length;
        return Math.Max(sum, Alike(ql, nameLat)) * 90 - Math.Max(0, extra);
    }
    public static (App App, double Score) Find(string name)
    {
        var q = Commands.Fold(name).Trim(); if (q == "") return default; foreach (var (w, run) in builtin) if (w.Contains('|') ? w.Split('|').Contains(q) : q == "bloc de note" && run == "notepad.exe" || w.Split(' ').Contains(q) && q.Length > 3) return (new(name.Trim(), "run:" + run), 97);
        if (alias.TryGetValue(q, out var al)) q = al; _ = Load(); return list.Select(a => (a, Score(q, a.Fold, a.Lat))).OrderByDescending(x => x.Item2).ThenBy(x => x.a.Name.Length).FirstOrDefault();
    }
    public static void Start(App a) { LaunchFx.Play(a.Id.StartsWith("run:") ? null : @"shell:AppsFolder\" + a.Id, a.Name); if (a.Id.StartsWith("run:")) Commands.Shell(a.Id[4..]); else Commands.Shell("explorer.exe", "\"shell:AppsFolder\\" + a.Id + "\""); }

    /// <summary>Вежливо закрывает окно: программа сама спросит, сохранять ли работу.</summary>
    public static string Close(string name)
    {
        var q = Commands.Fold(name).Trim(); if (alias.TryGetValue(q, out var al)) q = al; (Process P, double S, string N) best = default;
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (p.MainWindowHandle == IntPtr.Zero || p.Id == Environment.ProcessId || p.ProcessName is "explorer" or "TextInputHost") continue; string t = Commands.Fold(p.MainWindowTitle).Trim(), n = Commands.Fold(p.ProcessName); var last = t.Split(" - ")[^1].Trim();
                double s = new[] { Score(q, n, Latin(n)), Score(q, last, Latin(last)), Score(q, t, Latin(t)) - 5 }.Max(); if (s > best.S) best = (p, s, last != "" && last.Length < 40 ? p.MainWindowTitle.Split(" - ")[^1].Trim() : p.ProcessName);
            }
            catch { }
        }
        if (best.S < 68) return null; if (Commands.Dry) Program.Log("  закрыть: " + best.N); else best.P.CloseMainWindow(); return best.N;
    }
}

/// <summary>Папки и сайты, которые называют чаще всего.</summary>
static class Places
{
    static readonly (string Words, string Path)[] folders =
    [
        ("загрузки|загрузок|скачанное|завантаження|downloads|download|descarcari|descarcarile", "shell:Downloads"), ("документы|документов|документи|documents|documente|documentele", "shell:Personal"), ("рабочий стол|рабочего стола|робочий стіл|desktop|desktopul", "shell:Desktop"), ("изображения|картинки|фото|фотографии|зображення|світлини|pictures|photos|imagini|poze", "shell:My Pictures"),
        ("папку музыка|музыка|музика|music folder|muzica", "shell:My Music"), ("видео|видосы|відео|videos|videoclipuri", "shell:My Video"), ("этот компьютер|мой компьютер|компьютер|цей комп'ютер|this pc|my computer|acest pc", "shell:MyComputerFolder"), ("корзина|корзину|кошик|recycle bin|trash|cosul de gunoi", "shell:RecycleBinFolder"), ("диск c|диск с|диск ц|c|с|ц", @"C:\"), ("диск d|диск д|d|д", @"D:\"), ("диск e|диск е|e|е", @"E:\")
    ];
    static readonly (string Words, string Url)[] sites =
    [
        ("ютуб|ютюб|ютьюб|youtube", "https://www.youtube.com"), ("гугл|google", "https://www.google.com"), ("гмейл|джимейл|почту|почта|gmail|пошту|mail", "https://mail.google.com"), ("вк|вконтакте|в контакте|vk", "https://vk.com"), ("инстаграм|инсту|instagram|інстаграм", "https://www.instagram.com"), ("тик ток|тикток|tiktok|tik tok", "https://www.tiktok.com"),
        ("фейсбук|facebook", "https://www.facebook.com"), ("вотсап|ватсап|whatsapp", "https://web.whatsapp.com"), ("википедию|википедия|вікіпедію|wikipedia", "https://www.wikipedia.org"), ("гитхаб|github", "https://github.com"), ("твич|twitch", "https://www.twitch.tv"), ("нетфликс|netflix", "https://www.netflix.com"), ("карты|гугл карты|google maps|maps|harti", "https://maps.google.com"), ("переводчик|гугл переводчик|translator|google translate", "https://translate.google.com"), ("пинтерест|pinterest", "https://www.pinterest.com")
    ];
    public static (string Path, bool Ok)? Known(string n)
    {
        foreach (var (w, p) in folders) if (w.Split('|').Contains(n)) return p.Length == 3 && !Directory.Exists(p) ? null : (p, true); return null;
    }
    public static string Site(string n)
    {
        foreach (var (w, u) in sites) if (w.Split('|').Contains(n)) { var app = Apps.Find(n); return app.App != null && app.Score >= 90 && !app.App.Id.StartsWith("run:") && n is not ("гугл" or "google") ? null : u; } return null; // установленная программа важнее сайта
    }
    /// <summary>Ищет папку или документ в личных папках. Программы так не запускаются, только документы.</summary>
    public static string Search(string name, bool folder)
    {
        var q = Commands.Fold(name).Trim(); if (q.Length < 2) return null; string best = null; double top = 74; int left = 15000; var sw = Stopwatch.StartNew();
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); var queue = new Queue<(string, int)>(); foreach (var d in new[] { Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Path.Combine(home, "Downloads"), Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), home }.Distinct()) queue.Enqueue((d, 0));
        var docs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".txt", ".doc", ".docx", ".pdf", ".xls", ".xlsx", ".ppt", ".pptx", ".odt", ".rtf", ".md", ".csv", ".jpg", ".jpeg", ".png", ".gif", ".webp", ".bmp", ".mp3", ".wav", ".flac", ".mp4", ".mkv", ".avi", ".mov", ".zip", ".rar", ".epub", ".fb2" };
        while (queue.Count > 0 && left > 0 && sw.ElapsedMilliseconds < 2500)
        {
            var (dir, depth) = queue.Dequeue(); IEnumerable<FileSystemInfo> items; try { items = new DirectoryInfo(dir).EnumerateFileSystemInfos().ToList(); } catch { continue; }
            foreach (var i in items)
            {
                if (left-- <= 0) break; if (i.Name.StartsWith('.') || (i.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue; bool isDir = i is DirectoryInfo;
                if (isDir && depth < 2 && i.Name is not ("AppData" or "node_modules")) queue.Enqueue((i.FullName, depth + 1)); if (isDir != folder || (!isDir && !docs.Contains(i.Extension))) continue;
                var n = Commands.Fold(isDir ? i.Name : Path.GetFileNameWithoutExtension(i.Name)).Trim(); var s = Apps.Score(q, n, Apps.Latin(n)) - depth; if (s > top) { top = s; best = i.FullName; }
            }
        }
        return best;
    }
}
