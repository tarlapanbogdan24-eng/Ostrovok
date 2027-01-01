using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Ostrovok;

static partial class Pages
{
    public const int Helper = 8;
    static void Again() => Program.Island.Dispatcher.BeginInvoke(() => Program.Island.Refresh(Helper));

    /// <summary>Ряд кнопок-вариантов с переносом строк.</summary>
    static WrapPanel Chips<T>(IEnumerable<(T Id, string Name)> items, Func<T, bool> on, Action<T> pick)
    {
        var w = new WrapPanel(); foreach (var (id, name) in items) { bool s = on(id); var b = Ui.Btn(Ui.Text(name, 12.5, s ? Ui.Dark : Ui.Fg, s), () => pick(id), s ? Ui.Accent : null, 11, 9); b.Margin = new(0, 0, 6, 6); w.Children.Add(b); } return w;
    }

    static FrameworkElement AiBox()
    {
        var key = new PasswordBox { Width = 300, FontSize = 13, Padding = new(8, 5, 8, 5), Background = Ui.B("#22252F"), Foreground = Ui.Fg, CaretBrush = Ui.Fg, BorderBrush = Ui.B("#3A3F4D") }; var res = Ui.Text(Ai.On ? "Ключ сохранён, отвечает " + Ai.Now.Name : "", 12.5, Ui.Accent, false, true);
        void Save() { if (key.Password.Trim() == "") return; Ai.Key = key.Password; key.Password = ""; Again(); } key.KeyDown += (_, e) => { if (e.Key == Key.Enter) Save(); }; async void Test() { res.Text = "Спрашиваю…"; var (t, err) = await Ai.Ask("Скажи одним коротким предложением, что ты готов помогать.", false); res.Text = t ?? err; }
        var model = Ui.Input(S.AiModel ?? "", 230); model.ToolTip = "Оставьте пустым, чтобы была " + Ai.Now.Model; model.TextChanged += (_, _) => { S.AiModel = model.Text.Trim() == "" ? null : model.Text.Trim(); Settings.Save(); };
        var more = Ui.V(Ui.Text("Чей это ключ", 12.5, Ui.Dim).At(0, 8, 0, 6), Chips(Ai.Kinds.Select(k => (k.Id, k.Name)), c => c == Ai.Now.Id, c => { S.AiKind = c; S.AiModel = null; Settings.Save(); Again(); }), Ui.Row("Модель", "Пусто: " + Ai.Now.Model, model), Ui.Wrap(Ui.TextBtn("Проверить", Test, true), Ui.TextBtn("Удалить ключ", () => { Ai.Key = ""; Again(); })).At(0, 6)); more.Visibility = Ai.On ? Visibility.Visible : Visibility.Collapsed;
        return Ui.Box(Ui.V(Head("Своя нейросеть"), Ui.Text("Вставьте ключ от Claude, ChatGPT, Gemini, DeepSeek, OpenRouter или Groq, и на вопросы ответит нейросеть, а не поиск Google. Вопросы уходят этому сервису, деньги за них берёт он. Ключ хранится зашифрованным на этом компьютере.", 12, Ui.Dim, false, true).At(0, 0, 0, 10), Ui.H(key, Ui.Btn(Ui.Text("Сохранить", 13), Save).At(6)), more, res.At(0, 6)));
    }
    static (FrameworkElement, Action) AssistantPage()
    {
        // ---------- разговор ----------
        var face = new PixelFace(76) { Cursor = Cursors.Hand }; face.ToolTip = "Проверка микрофона и голоса"; face.MouseLeftButtonUp += (_, _) => Assistant.Test(); Program.Island.TestFace = face; var box = Ui.Input("", 300); box.ToolTip = "Например: открой Chrome";
        void Send() { var t = box.Text.Trim(); if (t == "") return; box.Text = ""; _ = Assistant.Run(t); } box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Send(); };
        var last = Ui.Text("", 13, null, false, true); last.MaxHeight = 84; var said = Ui.Text("", 12, Ui.Dim, false, true); int ver = -1;
        var talk = Ui.Box(Ui.Cols("92 *", face, Ui.V(Ui.Wrap(Ui.TextBtn("Говорить", Assistant.Toggle, true, "\uE720"), Ui.TextBtn("Копировать ответ", () => { if (Assistant.LastAnswer != "") try { Clipboard.SetText(Assistant.LastAnswer); } catch { } }), Ui.TextBtn("Замолчать", Assistant.Silence)), Ui.H(box, Ui.Btn(Ui.Icon("\uE724", 13), Send).At(6)), said.At(0, 8), last.At(0, 2), Ui.Switch("Открывать вопросы в Google", null, () => S.AskGoogle, v => S.AskGoogle = v))));
        var hint = Ui.Text("Задайте любой вопрос, и ответ откроется в Google. А ещё: «Открой Chrome», «открой папку загрузки», «переведи на английский: где аптека», «громкость 30», «таймер на 10 минут», «кто такой Гагарин», «запиши купить хлеб», «закрой Spotify». Команды понятны на русском, украинском, румынском и английском. Для остальных языков фраза сначала переводится.", 12, Ui.Dim, false, true).At(0, 0, 0, 10);

        // ---------- лицо ----------
        var faces = new WrapPanel(); void Card(string kind, string name, Action del)
        {
            bool on = S.Face == kind; var t = Ui.Text(name, 12, on ? Ui.Dark : Ui.Fg); t.HorizontalAlignment = HorizontalAlignment.Center; t.MaxWidth = 92; var g = new Grid(); g.Children.Add(Ui.V(new PixelFace(60, kind) { HorizontalAlignment = HorizontalAlignment.Center }, t.At(0, 6)));
            if (del != null) { var x = Ui.IconBtn("\uE711", 8, del, Ui.B("#B0000000")); x.HorizontalAlignment = HorizontalAlignment.Right; x.VerticalAlignment = VerticalAlignment.Top; g.Children.Add(x.Tip("Удалить")); }
            var b = Ui.Btn(g, () => { S.Face = kind; Settings.Save(); Program.Island.AssistantChanged(); Again(); }, on ? Ui.Accent : null, 10, 14); b.Width = 114; b.Margin = new(0, 0, 8, 8); faces.Children.Add(b);
        }
        foreach (var (id, name) in PixelFace.Kinds) Card(id, name, null);
        foreach (var st in S.Stars.ToList()) Card("star:" + st.Id, st.Name, () => { S.Stars.Remove(st); if (S.Face == "star:" + st.Id) S.Face = "cat"; try { File.Delete(Stars.FileOf(st.Id)); } catch { } Settings.Save(); Program.Island.AssistantChanged(); Again(); });
        var star = Ui.Input("", 230); star.ToolTip = "Имя и фамилия"; var res = Ui.Text("", 12.5, Ui.Accent, false, true); bool busy = false;
        async void Make()
        {
            var n = star.Text.Trim(); if (n == "" || busy) return; busy = true; res.Text = "Ищу фото и рисую…"; var (s, err) = await Stars.Make(n); busy = false; if (s == null) { res.Text = err; return; }
            S.Stars.RemoveAll(x => x.Id == s.Id); S.Stars.Insert(0, s); S.Face = "star:" + s.Id; Settings.Save(); Program.Island.AssistantChanged(); Again();
        }
        star.KeyDown += (_, e) => { if (e.Key == Key.Enter) Make(); };
        var look = Ui.Box(Ui.V(Head("Лицо помощника"), faces, Ui.Row("Знаменитость", "Нарисую пиксельный портрет по фото из Википедии", Ui.H(star, Ui.Btn(Ui.Text("Нарисовать", 13), Make).At(6))), res));

        // ---------- язык и голос ----------
        var voices = Voice.Speakers.Where(v => v.Lang == S.AsstLang); var mine = Voice.For(S.AsstLang)?.Id;
        var speech = Ui.Box(Ui.V(Head("Язык и голос"), Chips(Voice.Langs.Select(l => (l.Code, l.Name)), c => c == S.AsstLang, c => { S.AsstLang = c; S.Voice = Voice.For(c)?.Id ?? S.Voice; Settings.Save(); Again(); }), Ui.Text("Голос. Нажмите, чтобы послушать", 12, Ui.Dim).At(0, 6, 0, 6),
            Chips(voices.Select(v => (v.Id, v.Name + (v.Woman ? ", женский" : ", мужской"))), id => id == mine, id => { S.Voice = id; Settings.Save(); Assistant.Sample(S.AsstLang); Again(); }),
            Ui.Switch("Отвечать вслух", null, () => S.SpeakOn, v => { S.SpeakOn = v; if (!v) Voice.Hush(); }), Slide("Скорость речи", null, .7, 1.5, () => S.VoiceRate, v => S.VoiceRate = Math.Round(v, 2), v => $"×{v:0.0}"),
            Ui.Switch("Простой голос Windows", "Без интернета и быстрее, но звучит хуже. Есть не для всех языков", () => S.LocalVoice, v => S.LocalVoice = v)));

        // ---------- сочетания клавиш ----------
        var keys = new StackPanel(); string[] ready = ["listen", "исправь", "буфер", "переведи на английский", "открой Chrome", "пауза", "сделай скриншот", "сверни все окна"];
        for (int i = 0; i < S.Hotkeys.Count; i++)
        {
            int n = i; var h = S.Hotkeys[i]; bool ok = Hotkeys.Ok(i) || h.Key == 0; var label = Ui.Text(Hotkeys.Name(h), 12.5, ok ? Ui.Fg : Ui.Red); label.HorizontalAlignment = HorizontalAlignment.Center;
            var cap = new Border { Width = 186, Height = 32, CornerRadius = new(9), Background = Ui.B("#22252F"), BorderBrush = Ui.B("#3A3F4D"), BorderThickness = new(1), Child = label, Cursor = Cursors.Hand, Focusable = true, ToolTip = ok ? "Нажмите сюда, затем нажмите сочетание" : "Это сочетание уже занято другой программой" };
            cap.MouseLeftButtonUp += (_, _) => { Program.Island.Pinned = true; Program.Island.Activate(); Hotkeys.Pause(); cap.Focus(); Keyboard.Focus(cap); label.Text = "Нажмите клавиши…"; cap.BorderBrush = Ui.Accent; };
            cap.LostKeyboardFocus += (_, _) => { Program.Island.Pinned = false; label.Text = Hotkeys.Name(h); cap.BorderBrush = Ui.B("#3A3F4D"); Hotkeys.Apply(); };
            cap.PreviewKeyDown += (_, e) =>
            {
                e.Handled = true; var k = e.Key == Key.System ? e.SystemKey : e.Key; if (k is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.None) return;
                if (k == Key.Escape) { Keyboard.ClearFocus(); return; } int mods = (int)Keyboard.Modifiers; if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) mods |= 8;
                if ((mods & 11) == 0 && k is not (>= Key.F1 and <= Key.F24 or Key.Pause)) { label.Text = "Добавьте Ctrl, Alt или Win"; return; } // иначе обычная клавиша перестала бы печатать
                h.Mods = mods; h.Key = KeyInterop.VirtualKeyFromKey(k); Settings.Save(); Keyboard.ClearFocus(); Hotkeys.Apply(); Again();
            };
            FrameworkElement act; if (h.Do == "listen") act = Ui.Text("Говорить с помощником", 13).At(12);
            else { var t = Ui.Input(h.Do, 250); t.Margin = new(10, 0, 0, 0); t.ToolTip = "Любая команда словами"; t.TextChanged += (_, _) => { h.Do = t.Text; Settings.Save(); }; act = t; }
            var del = Ui.IconBtn("\uE74D", 11, () => { S.Hotkeys.RemoveAt(n); Settings.Save(); Hotkeys.Apply(); Again(); }); keys.Children.Add(Ui.Cols("auto * auto", cap, act, del).At(0, 0, 0, 6));
        }
        var add = new WrapPanel(); foreach (var r in ready.Append("")) { var cmd = r; if (r == "listen" && S.Hotkeys.Any(h => h.Do == "listen")) continue; var b = Ui.Btn(Ui.Text("+ " + (r == "listen" ? "говорить с помощником" : r == "" ? "своя команда" : r), 12), () => { S.Hotkeys.Add(new() { Do = cmd }); Settings.Save(); Hotkeys.Apply(); Again(); }, null, 10, 9); b.Margin = new(0, 0, 6, 6); add.Children.Add(b); }
        var hot = Ui.Box(Ui.V(Head("Сочетания клавиш"), Ui.Text("Работают из любой программы. Нажмите на поле, затем нажмите клавиши. Справа впишите любую команду словами. «Переведи на английский» без текста переводит то, что вы скопировали, «исправь» чинит ошибки в выделенном тексте, «буфер» открывает скопированное.", 12, Ui.Dim, false, true).At(0, 0, 0, 10), keys, add.At(0, 4)));

        // ---------- микрофон ----------
        var ear = Ui.Box(Ui.V(Head("Микрофон"), Ui.Switch("Ставить музыку на паузу", "Пока включён микрофон или говорит помощник. Потом она продолжится", () => S.PauseForMic, v => S.PauseForMic = v), Ui.Row("Распознавание", Voice.HasChrome ? "Chrome понимает точнее" : "Для лучшего качества установите Google Chrome", Ui.Seg(["Авто", "Chrome", "Edge"], S.Ear, v => S.Ear = v)),
            Ui.Switch("Держать наготове", "Помощник слушает сразу. Занимает 200–600 МБ памяти, микрофон при этом выключен", () => Voice.Ready, v => S.EarReady = v),
            Ui.Wrap(Ui.TextBtn("Спросить про микрофон заново", () => { Voice.ForgetMic(); Assistant.Toggle(); }), Ui.TextBtn("Настройки микрофона Windows", () => Commands.Shell("ms-settings:privacy-microphone"))).At(0, 8),
            Ui.Text("Островок слушает, только когда вы нажали на лицо, кнопку или сочетание клавиш. Звук уходит на распознавание в Google (Chrome) или Microsoft (Edge), текст ответа для живого голоса — в Microsoft, перевод — на mymemory.translated.net, имена и вопросы — в Википедию.", 11.5, Ui.Dim, false, true)));

        return (Scroll(Ui.V(talk, hint, AiBox(), look, speech, hot, ear)), () =>
        {
            if (Assistant.Busy && Assistant.Line != null) { ver = -1; said.Text = Assistant.Testing ? "Проверка" : "Помощник"; last.Text = Assistant.Line; return; }
            if (ver == Assistant.Version) return; ver = Assistant.Version; var h = Assistant.History; said.Text = h.LastOrDefault(x => x.Me).Text is { } q ? "Вы: " + q : "Большое лицо — проверка: скажите что-нибудь, и я повторю. Чтобы дать команду, нажмите на маленькое в углу"; last.Text = h.LastOrDefault(x => !x.Me).Text ?? "";
        });
    }
}
