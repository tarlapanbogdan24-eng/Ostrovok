using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Ostrovok;

enum ClipKind { Text, Link, Image, Files }
class ClipItem { public ClipKind Kind; public string Text = "", From = "", Hash; public string[] Files = []; public byte[] Png; public BitmapSource Thumb; public DateTime At = DateTime.Now; public bool Pin; public int W, H; }

/// <summary>Всё скопированное с момента запуска. Хранится только в памяти: после выключения не остаётся ничего.</summary>
static class Clips
{
    [DllImport("user32.dll")] static extern bool AddClipboardFormatListener(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetClipboardOwner();
    public static readonly List<ClipItem> Items = new(); public static int Version; static DateTime quiet; static bool busy;
    const long MaxImages = 150_000_000; static readonly string temp = Path.Combine(Path.GetTempPath(), "Ostrovok");

    public static void Attach(IntPtr h) { try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch { } if (!AddClipboardFormatListener(h)) Program.Log("clips: не удалось подписаться"); }
    /// <summary>Не записывать изменения буфера, которые делает сам Островок.</summary>
    public static void Quiet(double sec) => quiet = DateTime.Now.AddSeconds(sec);

    public static async void Changed()
    {
        if (DateTime.Now < quiet || busy) return; if (!Settings.S.ClipsOn) { try { if (Clipboard.GetDataObject()?.GetFormats(false).Length > 0) Tell(); } catch { } return; } busy = true;
        try
        {
            var from = ""; try { Native.GetWindowThreadProcessId(GetClipboardOwner(), out var pid); if (pid != 0) { using var p = Process.GetProcessById(pid); from = p.ProcessName; } } catch { }
            for (int i = 0; i < 6; i++) { await Task.Delay(70 + i * 60); try { if (Read(from)) { Tell(); break; } } catch (COMException) { } catch (ExternalException) { } } // буфер часто занят программой, которая копирует
        }
        catch (Exception e) { Program.Log("clips: " + e.Message); }
        finally { busy = false; }
    }

    /// <summary>Короткая надпись на острове. Если он уже говорит что-то своё, не перебивает.</summary>
    static void Tell() { if (Settings.S.ClipFlash && !Program.Island.Flashing && Assistant.Line == null) Program.Island.Flash("Скопировано в буфер", null, 2); }

    static readonly Regex link = new(@"^\s*(https?://|www\.)\S+\s*$", RegexOptions.IgnoreCase);
    static bool Read(string from)
    {
        var d = Clipboard.GetDataObject(); if (d == null) return false; var f = d.GetFormats(false);
        // Менеджеры паролей просят не запоминать скопированное
        if (f.Contains("ExcludeClipboardContentFromMonitorProcessing") || f.Contains("Clipboard Viewer Ignore")) return true;
        if (f.Contains("CanIncludeInClipboardHistory") && d.GetData("CanIncludeInClipboardHistory") is MemoryStream ms && ms.ReadByte() == 0) return true;
        ClipItem c = null;
        if (d.GetDataPresent(DataFormats.FileDrop) && d.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files) c = new() { Kind = ClipKind.Files, Files = files, Text = string.Join("\n", files.Select(Path.GetFileName)), Hash = "f" + string.Join("|", files) };
        else if (d.GetDataPresent(DataFormats.UnicodeText) && d.GetData(DataFormats.UnicodeText) is string t && t.Trim() != "") { if (t.Length > 200_000) t = t[..200_000]; c = new() { Kind = link.IsMatch(t) ? ClipKind.Link : ClipKind.Text, Text = t, Hash = "t" + t }; }
        else if (d.GetDataPresent(DataFormats.Bitmap) || f.Contains("PNG")) c = Image(d);
        if (c == null) return f.Length > 0 && !d.GetDataPresent(DataFormats.Bitmap); c.From = from; Add(c); return true;
    }
    static ClipItem Image(IDataObject d)
    {
        BitmapSource b = null; try { if (d.GetData("PNG") is MemoryStream p) { p.Position = 0; b = BitmapFrame.Create(p, BitmapCreateOptions.None, BitmapCacheOption.OnLoad); } } catch { }
        b ??= Clipboard.GetImage() is { } raw ? new FormatConvertedBitmap(raw, PixelFormats.Bgr32, null, 0) : null; if (b == null) return null; // у обычных картинок прозрачность в буфере бывает испорчена
        var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); var o = new MemoryStream(); e.Save(o); var png = o.ToArray(); return Picture(png);
    }
    public static ClipItem Picture(byte[] png)
    {
        var full = BitmapFrame.Create(new MemoryStream(png), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None); var th = new BitmapImage(); th.BeginInit(); th.CacheOption = BitmapCacheOption.OnLoad; th.DecodePixelWidth = Math.Min(260, full.PixelWidth); th.StreamSource = new MemoryStream(png); th.EndInit(); th.Freeze();
        return new() { Kind = ClipKind.Image, Png = png, Thumb = th, W = full.PixelWidth, H = full.PixelHeight, Text = $"Картинка {full.PixelWidth} × {full.PixelHeight}", Hash = "i" + System.Convert.ToHexString(SHA1.HashData(png)) };
    }
    public static void Add(ClipItem c)
    {
        var same = Items.FirstOrDefault(x => x.Hash == c.Hash); if (Program.Testing) Program.Log($"clip {c.Kind} {c.Text?.Length}"); if (same != null) { Items.Remove(same); c.Pin = same.Pin; } Items.Insert(0, c);
        while (Items.Count > 400 || Items.Sum(x => (long)(x.Png?.Length ?? 0)) > MaxImages) { var old = Items.LastOrDefault(x => !x.Pin && x != c); if (old == null) break; Items.Remove(old); } Version++;
    }
    public static void Remove(ClipItem c) { Items.Remove(c); Version++; }
    public static void Clear() { Items.RemoveAll(x => !x.Pin); Version++; }

    static string TempFile(ClipItem c) { Directory.CreateDirectory(temp); var f = Path.Combine(temp, $"Картинка {c.At:yyyy-MM-dd HH-mm-ss}.png"); if (!File.Exists(f)) File.WriteAllBytes(f, c.Png); return f; }
    /// <summary>То, что получит программа при вставке или перетаскивании.</summary>
    public static DataObject Data(ClipItem c, bool drag)
    {
        var d = new DataObject();
        switch (c.Kind)
        {
            case ClipKind.Files: { var l = new System.Collections.Specialized.StringCollection(); l.AddRange(c.Files); d.SetFileDropList(l); break; }
            case ClipKind.Image:
                { var full = BitmapFrame.Create(new MemoryStream(c.Png), BitmapCreateOptions.None, BitmapCacheOption.OnLoad); d.SetImage(full); d.SetData("PNG", new MemoryStream(c.Png)); if (drag) { var l = new System.Collections.Specialized.StringCollection(); l.Add(TempFile(c)); d.SetFileDropList(l); } break; }
            default: d.SetText(c.Text, TextDataFormat.UnicodeText); if (c.Kind == ClipKind.Link) d.SetData("UniformResourceLocatorW", new MemoryStream(Encoding.Unicode.GetBytes(c.Text.Trim() + "\0"))); break;
        }
        return d;
    }
    public static bool Copy(ClipItem c)
    {
        Quiet(1); for (int i = 0; i < 4; i++) try { Clipboard.SetDataObject(Data(c, false), true); return true; } catch (ExternalException) { Thread.Sleep(40); } return false;
    }
    public static IDataObject Snapshot() { var c = new DataObject(); var d = Clipboard.GetDataObject(); bool any = false; foreach (var f in new[] { DataFormats.UnicodeText, DataFormats.Html, DataFormats.Rtf, DataFormats.FileDrop, DataFormats.Bitmap }) if (d.GetDataPresent(f) && d.GetData(f) is { } v) { c.SetData(f, v); any = true; } return any ? c : null; }
    public static void Restore(IDataObject d) { if (d == null) return; for (int i = 0; i < 4; i++) try { Clipboard.SetDataObject(d, true); return; } catch (ExternalException) { Thread.Sleep(40); } }

    /// <summary>Перетаскивание из острова. Как только мышь ушла с него, остров сворачивается, чтобы не мешать.</summary>
    public static void Drag(FrameworkElement from, ClipItem c)
    {
        var isl = Program.Island; isl.Pinned = true; QueryContinueDragEventHandler q = (_, _) => { if (isl.Expanded && !isl.MouseInside()) isl.Collapse(); }; from.QueryContinueDrag += q;
        try { DragDrop.DoDragDrop(from, Data(c, true), DragDropEffects.Copy); } catch (Exception e) { Program.Log("drag: " + e.Message); } finally { from.QueryContinueDrag -= q; isl.Pinned = false; if (isl.Expanded && !isl.MouseInside()) isl.Collapse(); }
    }
}

static partial class Pages
{
    public const int Clip = 9, Text = 10;
    static int clipFilter; static string clipFind = ""; static int clipShown = 40;

    static (FrameworkElement, Action) ClipPage()
    {
        var list = new StackPanel(); int ver = -1; var find = Ui.Input(clipFind, 200); find.ToolTip = "Найти в буфере"; var count = Ui.Text("", 12, Ui.Dim);
        void Fill()
        {
            ver = Clips.Version; list.Children.Clear(); var q = clipFind.Trim(); var all = Clips.Items.Where(c => (clipFilter == 0 || (int)c.Kind == clipFilter - 1) && (q == "" || c.Text.Contains(q, StringComparison.OrdinalIgnoreCase))).OrderByDescending(c => c.Pin).ToList();
            count.Text = all.Count == 0 ? "" : $"Записей: {all.Count}"; if (all.Count == 0) list.Children.Add(Ui.Text(Clips.Items.Count == 0 ? "Скопируйте что-нибудь, и оно появится здесь: текст, ссылка, картинка или файл." : "Ничего не нашлось.", 13, Ui.Dim, false, true));
            foreach (var c in all.Take(clipShown)) list.Children.Add(Card(c)); if (all.Count > clipShown) list.Children.Add(Ui.Wrap(Ui.TextBtn("Показать ещё", () => { clipShown += 60; Fill(); })));
        }
        FrameworkElement Card(ClipItem c)
        {
            FrameworkElement pic = c.Kind == ClipKind.Image ? new Border { Width = 92, Height = 62, CornerRadius = new(8), Background = new ImageBrush(c.Thumb) { Stretch = Stretch.UniformToFill } } : new Border { Width = 34, Child = Ui.Icon(c.Kind switch { ClipKind.Link => "\uE71B", ClipKind.Files => "\uE8B7", _ => "\uE8A5" }, 17, Ui.Accent) };
            var text = Ui.Text(Regex.Replace(c.Text.Trim(), @"\s*\n\s*", "\n"), 13, null, false, true); text.MaxHeight = 56; text.TextTrimming = TextTrimming.CharacterEllipsis; var when = Ui.Text($"{(c.Pin ? "Закреплено · " : "")}{c.At:HH:mm}{(c.From != "" ? " · " + c.From : "")}", 11, Ui.Dim);
            Border copy = null; copy = Ui.Btn(Ui.Text("Копировать", 12), () => { ((TextBlock)copy.Child).Text = Clips.Copy(c) ? "Скопировано" : "Буфер занят"; }, null, 10, 9);
            var btns = Ui.H(copy, Ui.IconBtn(c.Pin ? "\uE77A" : "\uE718", 11, () => { c.Pin = !c.Pin; Clips.Version++; }).Tip(c.Pin ? "Открепить" : "Закрепить"), Ui.IconBtn("\uE74D", 11, () => Clips.Remove(c)).Tip("Удалить")); btns.VerticalAlignment = VerticalAlignment.Center;
            var b = new Border { Background = Ui.Card, CornerRadius = new(12), Padding = new(10, 9, 8, 9), Margin = new(0, 0, 0, 7), Cursor = Cursors.Hand, ToolTip = "Зажмите и тяните в нужное место", Child = Ui.Cols("auto * auto", pic, Ui.V(text, when.At(0, 3)).At(12, 0, 10), btns) }; Point start = default; bool down = false;
            b.MouseEnter += (_, _) => b.Background = Ui.Hover; b.MouseLeave += (_, _) => b.Background = Ui.Card; b.PreviewMouseLeftButtonDown += (_, e) => { start = e.GetPosition(b); down = !btns.IsMouseOver; }; b.PreviewMouseLeftButtonUp += (_, _) => down = false;
            b.MouseMove += (_, e) => { if (!down || e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(b) - start).Length < 6) return; down = false; Clips.Drag(b, c); }; return b;
        }
        find.TextChanged += (_, _) => { clipFind = find.Text; clipShown = 40; Fill(); };
        var head = Ui.V(Ui.Cols("auto * auto", Ui.Seg(["Всё", "Текст", "Ссылки", "Фото", "Файлы"], clipFilter, v => { clipFilter = v; clipShown = 40; Fill(); }), null, find), Ui.Cols("* auto", count, Ui.H(Ui.TextBtn("Очистить", Clips.Clear))).At(0, 8, 0, 0), Ui.Switch("Писать на острове «Скопировано в буфер»", null, () => S.ClipFlash, v => S.ClipFlash = v));
        var foot = Ui.Box(Ui.V(Ui.Switch("Запоминать скопированное", "Хранится только в памяти и исчезает, когда Островок закрыт. Пароли из менеджеров паролей не сохраняются", () => Settings.S.ClipsOn, v => Settings.S.ClipsOn = v)));
        var dock = new DockPanel(); DockPanel.SetDock(head, Dock.Top); dock.Children.Add(head); dock.Children.Add(Scroll(Ui.V(list, foot))); Fill(); return (dock, () => { if (ver != Clips.Version) Fill(); });
    }

    // ---------- текст ----------
    static (FrameworkElement, Action) TextPage()
    {
        var keep = Ui.Input(string.Join(", ", S.TypeKeep), 560); keep.TextWrapping = TextWrapping.Wrap; keep.MaxHeight = 90; keep.LostFocus += (_, _) => { S.TypeKeep = Words(keep.Text); Settings.Save(); };
        var apps = Ui.Input(string.Join(", ", S.TypeSkip), 560); apps.LostFocus += (_, _) => { S.TypeSkip = Words(apps.Text); Settings.Save(); }; static List<string> Words(string s) => s.Split([',', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToList();
        var stat = Ui.Text("", 12.5, Ui.Accent); var box = Ui.Input("", 560); box.AcceptsReturn = true; box.TextWrapping = TextWrapping.Wrap; box.Height = 74; var res = Ui.Text("", 12.5, Ui.Dim, false, true);
        async void Check() { if (box.Text.Trim() == "") return; res.Text = "Проверяю…"; var (t, n) = await Typist.Grammar(box.Text); if (n > 0) box.Text = t; res.Text = n < 0 ? "Нет связи с проверкой" : n == 0 ? "Ошибок не нашёл" : $"Исправил ошибок: {n}"; }
        return (Scroll(Ui.V(
            Ui.Box(Ui.V(Head("Пока вы печатаете"), Ui.Switch("Исправлять раскладку", "«ghbdtn» станет «привет», а язык переключится сам", () => S.FixLayout, v => S.FixLayout = v), Ui.Switch("Исправлять опечатки", "«граматика» станет «грамматика», «он учиться» — «он учится»", () => S.FixSpelling, v => S.FixSpelling = v), Ui.Switch("Ставить запятые", "В простых случаях: перед «но», «чтобы», «если», «потому что»", () => S.FixCommas, v => S.FixCommas = v),
                Ui.Text("Слово исправляется после пробела или Enter, а если вы остановились — через секунду само. Попробуйте прямо в поле ниже: напечатайте превет или ghbdtn. Если исправлено зря, сразу нажмите Backspace: вернётся как было. Вернули одно слово дважды — больше оно не изменится. В редакторах кода, командной строке, играх и полях пароля Островок ничего не меняет.", 12, Ui.Dim, false, true).At(0, 6), stat.At(0, 6))),
            Ui.Box(Ui.V(Head("Проверить текст целиком"), Ui.Text("Находит часть ошибок в согласовании, запятых и повторах. Выделите текст в любой программе и нажмите сочетание для «исправь» (задаётся в разделе «Помощник»), или вставьте его сюда. Этот текст отправляется на проверку в LanguageTool.", 12, Ui.Dim, false, true).At(0, 0, 0, 8), box, Ui.Wrap(Ui.TextBtn("Исправить", Check, true), Ui.TextBtn("Копировать", () => { try { Clipboard.SetText(box.Text); } catch { } })).At(0, 8), res)),
            Ui.Box(Ui.V(Head("Не трогать"), Ui.Text("Слова через запятую", 12, Ui.Dim).At(0, 0, 0, 4), keep, Ui.Text("Программы через запятую, например: Telegram, WINWORD", 12, Ui.Dim).At(0, 10, 0, 4), apps)))), () => stat.Text = Typist.State);
    }
}
