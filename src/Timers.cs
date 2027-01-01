using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Ostrovok;

/// <summary>Таймер с именем: на время или до даты.</summary>
class TimerItem
{
    public string Name { get; set; } = ""; public DateTime End { get; set; } public double Left { get; set; } public double Total { get; set; }
    public bool Running { get; set; } = true; public bool ToDate { get; set; } public bool Done { get; set; }
    public TimeSpan Rest => Done ? TimeSpan.Zero : Running ? End - DateTime.Now : TimeSpan.FromSeconds(Left);
}
static class Timers
{
    static List<TimerItem> All => Settings.S.Timers;
    public static void Toggle(TimerItem t)
    {
        if (t.Done) { if (t.ToDate) return; t.Done = false; t.End = DateTime.Now.AddSeconds(t.Total); t.Running = true; } else if (t.ToDate) return;
        else if (t.Running) { t.Left = Math.Max(1, t.Rest.TotalSeconds); t.Running = false; } else { t.End = DateTime.Now.AddSeconds(t.Left); t.Running = true; } Settings.Save();
    }
    /// <summary>Раз в секунду: чьё время вышло.</summary>
    public static void Check()
    {
        foreach (var t in All) if (t.Running && !t.Done && t.End <= DateTime.Now) { t.Done = true; t.Running = false; Settings.Save(); Ring(); Program.Island.Flash((t.Name == "" ? "Таймер" : t.Name) + ": время вышло!", null, 15); }
    }
    public static async void Ring() { for (int i = 0; i < 3; i++) { System.Media.SystemSounds.Exclamation.Play(); await Task.Delay(1100); } }
    public static string Text(TimerItem t)
    {
        if (t.Done) return "Готово!"; var l = t.Rest; if (l < TimeSpan.Zero) l = TimeSpan.Zero; l += TimeSpan.FromSeconds(.999);
        return l.TotalDays >= 1 ? $"{(int)l.TotalDays} д {l.Hours} ч {l.Minutes:00} мин" : l.TotalHours >= 1 ? $"{(int)l.TotalHours}:{l.Minutes:00}:{l.Seconds:00}" : $"{l.Minutes:00}:{l.Seconds:00}";
    }
    static readonly string[] dates = ["d.M.yyyy", "d.M.yy", "d.M", "d M yyyy", "d M"], times = ["H:mm", "H.mm", "H mm", "H"];
    /// <summary>«25.12» и «18:30» → ближайший такой момент. Год можно не писать.</summary>
    public static DateTime? When(string date, string time)
    {
        var ru = CultureInfo.InvariantCulture; var now = DateTime.Now; date = date.Trim().Replace('/', '.').Replace('-', '.').TrimEnd('.'); time = time.Trim(); var day = now.Date; bool year = false; TimeSpan at = TimeSpan.Zero;
        if (time != "") { if (!DateTime.TryParseExact(time, times, ru, DateTimeStyles.None, out var t)) return null; at = t.TimeOfDay; }
        if (date == "") { if (time == "") return null; var r = day + at; return r > now ? r : r.AddDays(1); }
        if (!DateTime.TryParseExact(date, dates, ru, DateTimeStyles.None, out var d)) { if (!DateTime.TryParseExact(date + "." + now.Year, "d.M.yyyy", ru, DateTimeStyles.None, out d) && !DateTime.TryParseExact(date + "." + (now.Year + 1), "d.M.yyyy", ru, DateTimeStyles.None, out d)) return null; } else year = date.Split('.', ' ').Length > 2;
        var x = d.Date + at; if (!year && x <= now) try { x = new DateTime(x.Year + 1, x.Month, x.Day) + at; } catch { return null; } return x > now ? x : null;
    }

    /// <summary>Виджет: быстрый таймер на минуты и список своих, с именами.</summary>
    public static (FrameworkElement, Action) Widget()
    {
        var big = Ui.Text("", 44, null, true); big.HorizontalAlignment = HorizontalAlignment.Center; var play = Ui.IconBtn("\uE768", 17, FocusTimer.Toggle, Ui.Accent, Ui.Dark); var ic = (TextBlock)play.Child; var ctl = Ui.H(play, Ui.IconBtn("\uE72C", 14, () => FocusTimer.Reset()).At(8)); ctl.HorizontalAlignment = HorizontalAlignment.Center;
        int[] ready = [5, 15, 25, 45]; var chips = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center }; var mine = Small("", 44, "Свои минуты, затем Enter"); int painted = -1;
        void Own() { if (double.TryParse(mine.Text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v is > 0 and <= 1440) { FocusTimer.Reset(Math.Max(1, (int)Math.Round(v))); mine.Text = ""; Keyboard.ClearFocus(); } }
        mine.KeyDown += (_, e) => { if (e.Key == Key.Enter) Own(); };
        void Paint() { if (painted == Settings.S.FocusMinutes) return; painted = Settings.S.FocusMinutes; chips.Children.Clear(); foreach (int m in ready) { bool on = m == painted; chips.Children.Add(Ui.Btn(Ui.Text(m.ToString(), 13, on ? Ui.Dark : Ui.Fg, on), () => FocusTimer.Reset(m), on ? Ui.Accent : null, 10, 9).At(0, 0, 5)); } chips.Children.Add(mine); chips.Children.Add(Ui.Btn(Ui.Text("мин", 12.5), Own, null, 8, 9).At(4)); }

        var list = new StackPanel(); var rows = new List<(TimerItem T, TextBlock Time, TextBlock Icon)>(); string shown = null;
        void Rows()
        {
            var key = string.Join("|", All.Select(t => t.GetHashCode())); if (key == shown) return; shown = key; list.Children.Clear(); rows.Clear();
            foreach (var t in All.ToList())
            {
                var time = Ui.Text("", 15, Ui.Accent, true); var name = Ui.Text(t.Name == "" ? "Таймер" : t.Name, 13); name.MaxWidth = 150; name.HorizontalAlignment = HorizontalAlignment.Left; name.ToolTip = t.ToDate ? "До " + t.End.ToString("d MMMM yyyy, HH:mm", Ui.Ru) : t.Name; var b = Ui.IconBtn("\uE769", 10, () => Toggle(t)); b.Visibility = t.ToDate ? Visibility.Collapsed : Visibility.Visible;
                rows.Add((t, time, (TextBlock)b.Child)); list.Children.Add(Ui.Cols("* auto auto", Ui.V(name, time), b, Ui.IconBtn("\uE711", 9, () => { All.Remove(t); Settings.Save(); Rows(); }).Tip("Убрать")).At(2, 6, 0, 0));
            }
        }

        // ---------- новый таймер ----------
        var nm = Small("", 196, "Имя, например: День рождения"); var h = Small("0", 42, "Часы"); var mi = Small("10", 42, "Минуты"); var s = Small("0", 42, "Секунды"); var date = Small("", 92, "Дата: 25.12 или 25.12.2027"); var at = Small("", 58, "Время: 18:30. Можно не писать"); var err = Ui.Text("", 11.5, Ui.Red, false, true); err.MaxWidth = 230;
        var span = Ui.H(h, Ui.Text("ч", 12, Ui.Dim).At(4, 0, 8), mi, Ui.Text("мин", 12, Ui.Dim).At(4, 0, 8), s, Ui.Text("с", 12, Ui.Dim).At(4)); var until = Ui.V(Ui.Text("Дата (25.12) и время (18:30)", 11.5, Ui.Dim).At(0, 0, 0, 3), Ui.H(date, Ui.Text("в", 12, Ui.Dim).At(6, 0, 6), at)); until.Visibility = Visibility.Collapsed; bool byDate = false; StackPanel form = null; Border plus = null;
        void Close() { form.Visibility = Visibility.Collapsed; plus.Visibility = Visibility.Visible; err.Text = ""; Keyboard.ClearFocus(); }
        void Save()
        {
            var t = new TimerItem { Name = nm.Text.Trim() };
            if (byDate) { if (When(date.Text, at.Text) is not { } w) { err.Text = "Напишите дату, которая ещё не прошла: 25.12 или 25.12.2027"; return; } t.ToDate = true; t.End = w; }
            else { double N(TextBox b) => double.TryParse(b.Text.Trim(), out var v) && v >= 0 ? v : 0; double sec = N(h) * 3600 + N(mi) * 60 + N(s); if (sec is < 1 or > 8640000) { err.Text = "Сколько отсчитывать?"; return; } t.Total = sec; t.End = DateTime.Now.AddSeconds(sec); }
            if (All.Count >= 12) { err.Text = "Больше 12 не поместится"; return; } All.Add(t); Settings.Save(); nm.Text = ""; Close(); Rows();
        }
        foreach (var b in new[] { nm, h, mi, s, date, at }) b.KeyDown += (_, e) => { if (e.Key == Key.Enter) Save(); else if (e.Key == Key.Escape) Close(); };
        form = Ui.V(Ui.Text("Имя", 11.5, Ui.Dim), nm.At(0, 3, 0, 8), Ui.Seg(["На время", "До даты"], 0, v => { byDate = v == 1; span.Visibility = byDate ? Visibility.Collapsed : Visibility.Visible; until.Visibility = byDate ? Visibility.Visible : Visibility.Collapsed; err.Text = ""; }), span.At(0, 8), until.At(0, 8), err.At(0, 4), Ui.H(Ui.TextBtn("Добавить", Save, true), Ui.TextBtn("Отмена", Close)).At(0, 6)); nm.HorizontalAlignment = HorizontalAlignment.Left; form.Visibility = Visibility.Collapsed; form.Margin = new(0, 10, 0, 0);
        plus = Ui.Btn(Ui.Text("+ Таймер с именем или до даты", 12.5, Ui.Dim), () => { form.Visibility = Visibility.Visible; plus.Visibility = Visibility.Collapsed; }, null, 10, 9); plus.Margin = new(0, 10, 0, 0);
        var all = Ui.V(chips, big, ctl, list, plus, form); all.Width = 262;
        return (all, () => { Paint(); Rows(); big.Text = FocusTimer.Text; ic.Text = FocusTimer.Running ? "\uE769" : "\uE768"; foreach (var (t, time, icon) in rows) { time.Text = Text(t); time.Foreground = t.Done ? Ui.Green : Ui.Accent; icon.Text = t.Done ? "\uE72C" : t.Running ? "\uE769" : "\uE768"; } });
    }
    static TextBox Small(string text, double w, string tip) { var b = Ui.Input(text, w); b.Padding = new(5, 3, 5, 3); b.ToolTip = tip; b.GotKeyboardFocus += (_, _) => b.Dispatcher.BeginInvoke(b.SelectAll); return b; }
}
