using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using D = System.Drawing;

namespace Ostrovok;

/// <summary>Перевод с экрана: обводим слова рамкой, Windows читает текст прямо на компьютере, остров показывает перевод, а оригинал с переводом попадают в буфер.</summary>
static class ScreenText
{
    static Window win;
    public static void Start() => Pick("Обведите слова мышью. Esc — отмена", (_, cut) => Work(cut));
    /// <summary>Затемняет экран и даёт обвести место. done получает место в точках экрана и его снимок.</summary>
    public static void Pick(string hint, Func<D.Rectangle, D.Bitmap, Task> done)
    {
        if (win != null) { win.Close(); return; } Program.Island.Collapse(); var b = Scr.Bounds; var shot = new D.Bitmap(b.Width, b.Height, D.Imaging.PixelFormat.Format32bppRgb); using (var g = D.Graphics.FromImage(shot)) g.CopyFromScreen(b.Location, default, b.Size);
        var data = shot.LockBits(new(0, 0, b.Width, b.Height), D.Imaging.ImageLockMode.ReadOnly, D.Imaging.PixelFormat.Format32bppRgb); var src = BitmapSource.Create(b.Width, b.Height, 96, 96, PixelFormats.Bgr32, null, data.Scan0, data.Stride * b.Height, data.Stride); shot.UnlockBits(data); src.Freeze();
        var dim = new System.Windows.Shapes.Path { Fill = Ui.B("#90000000") }; var frame = new System.Windows.Shapes.Rectangle { Stroke = Ui.Accent, StrokeThickness = 2, RadiusX = 4, RadiusY = 4, Visibility = Visibility.Collapsed }; var c = new Canvas(); c.Children.Add(new Image { Source = src, Width = Scr.W, Height = Scr.H, Stretch = Stretch.Fill }); c.Children.Add(dim); c.Children.Add(frame);
        var tip = new Border { Background = Ui.B("#F0101218"), CornerRadius = new(16), Padding = new(18, 10, 18, 10), Child = Ui.Text(hint, 15) }; tip.Measure(new(900, 100)); Canvas.SetLeft(tip, (Scr.W - tip.DesiredSize.Width) / 2); Canvas.SetTop(tip, 70); c.Children.Add(tip);
        var full = new RectangleGeometry(new(0, 0, Scr.W, Scr.H)); dim.Data = full; Point from = default; Rect area = default; bool down = false;
        win = new Window { Title = "Островок: перевод с экрана", WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true, Left = b.X / Scr.Scale, Top = b.Y / Scr.Scale, Width = Scr.W, Height = Scr.H, Background = Brushes.Black, Cursor = Cursors.Cross, Content = c };
        win.Closed += (_, _) => { win = null; shot.Dispose(); }; win.KeyDown += (_, e) => { if (e.Key == Key.Escape) win?.Close(); }; win.MouseRightButtonUp += (_, _) => win?.Close(); win.Deactivated += (_, _) => { if (!down) win?.Dispatcher.BeginInvoke(() => win?.Close()); };
        win.MouseLeftButtonDown += (_, e) => { down = true; from = e.GetPosition(c); win.CaptureMouse(); tip.Visibility = Visibility.Collapsed; };
        win.MouseMove += (_, e) => { if (!down) return; area = new(from, e.GetPosition(c)); frame.Visibility = Visibility.Visible; Canvas.SetLeft(frame, area.X); Canvas.SetTop(frame, area.Y); frame.Width = area.Width; frame.Height = area.Height; dim.Data = new CombinedGeometry(GeometryCombineMode.Exclude, full, new RectangleGeometry(area)); };
        win.MouseLeftButtonUp += async (_, _) =>
        {
            if (!down) return; down = false; win.ReleaseMouseCapture(); if (area.Width < 8 || area.Height < 6) { win?.Close(); return; } double k = Scr.Scale; var r = D.Rectangle.Intersect(new((int)(area.X * k), (int)(area.Y * k), (int)(area.Width * k), (int)(area.Height * k)), new(0, 0, b.Width, b.Height)); var cut = shot.Clone(r, D.Imaging.PixelFormat.Format32bppRgb); win?.Close(); using (cut) await done(r, cut);
        };
        win.Show(); win.Activate();
    }

    static async Task Work(D.Bitmap cut)
    {
        var isl = Program.Island; isl.Flash("Читаю текст…", null, 20);
        try
        {
            var text = await Read(cut); if (string.IsNullOrWhiteSpace(text)) { isl.Flash("Не вижу текста. Обведите чуть шире", null, 5); return; } isl.Flash("Перевожу…", null, 25);
            bool ru = Cyr(text) > .5; string to = ru ? "en" : Settings.S.AsstLang is "en" ? "ru" : Settings.S.AsstLang; var tr = await Commands.Translate(text, ru ? "ru" : "Autodetect", to); if (tr == null && Ai.On) tr = (await Ai.Ask($"Переведи на язык «{to}». Ответь только переводом:\n\n{text}", false)).Text;
            var clip = tr == null ? text : text + "\r\n\r\n" + tr; bool saved = false; for (int i = 0; i < 4 && !saved; i++) try { Clipboard.SetText(clip); saved = true; } catch { await Task.Delay(120); }
            if (tr == null) { isl.Flash("Переводчик не ответил, текст в буфере", null, 6); return; } isl.Flash("", null, 0); Assistant.Tell(tr, saved ? "Перевод и оригинал в буфере" : "Перевод");
        }
        catch (Exception e) { Program.Log("экран: " + e); isl.Flash("Не получилось прочитать", null, 5); }
    }
    static double Cyr(string s) { int a = 0, c = 0; foreach (var ch in s) if (char.IsLetter(ch)) { a++; if (ch is >= '\u0400' and <= '\u04FF') c++; } return a == 0 ? 0 : c / (double)a; }

    /// <summary>Читает картинку средствами Windows. Пробует русский и языки с латиницей и берёт тот, что подошёл по буквам.</summary>
    public static async Task<string> Read(D.Bitmap src)
    {
        double k = Math.Min(src.Height < 60 ? 3 : src.Width < 1100 ? 2 : 1, 2400.0 / Math.Max(src.Width, src.Height)); int pad = 24; using var big = new D.Bitmap((int)(src.Width * k) + pad * 2, (int)(src.Height * k) + pad * 2, D.Imaging.PixelFormat.Format32bppArgb);
        using (var g = D.Graphics.FromImage(big)) { g.Clear(src.GetPixel(0, 0)); g.InterpolationMode = D.Drawing2D.InterpolationMode.HighQualityBicubic; g.DrawImage(src, pad, pad, (int)(src.Width * k), (int)(src.Height * k)); }
        var ms = new MemoryStream(); big.Save(ms, D.Imaging.ImageFormat.Png); ms.Position = 0; using var ra = ms.AsRandomAccessStream(); var dec = await global::Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(ra); using var soft = await dec.GetSoftwareBitmapAsync(global::Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8, global::Windows.Graphics.Imaging.BitmapAlphaMode.Premultiplied);
        var langs = global::Windows.Media.Ocr.OcrEngine.AvailableRecognizerLanguages.ToList(); async Task<string> By(Func<string, bool> f) { var l = langs.FirstOrDefault(x => f(x.LanguageTag)); var e = l == null ? null : global::Windows.Media.Ocr.OcrEngine.TryCreateFromLanguage(l); return e == null ? "" : Join((await e.RecognizeAsync(soft)).Lines.Select(x => x.Text)); }
        var ru = await By(t => t.StartsWith("ru")); if (Cyr(ru) > .6 && ru.Count(char.IsLetter) > 1) { var check = await By(t => t.StartsWith("en")); if (!Words(check) || ru.Count(char.IsLetter) >= check.Count(char.IsLetter) * .8) return ru; return check; }
        var en = await By(t => t.StartsWith("en")); if (en != "") return en; var any = await By(t => !t.StartsWith("ru")); return any != "" ? any : ru;
    }
    /// <summary>Похоже ли на настоящие английские слова, а не на кириллицу, прочитанную латиницей.</summary>
    static bool Words(string s) => (" " + s.ToLowerInvariant() + " ").Split(' ', '\n').Count(w => w is "the" or "a" or "and" or "to" or "of" or "is" or "in" or "you" or "for" or "it" or "on" or "with" or "not" or "are" or "this" or "that") >= 2;
    /// <summary>Строки одного абзаца склеиваются, перенос по слогам убирается.</summary>
    static string Join(IEnumerable<string> lines) { var s = ""; foreach (var l in lines) s = s == "" ? l : s.EndsWith('-') ? s[..^1] + l : s.EndsWith('.') || s.EndsWith('!') || s.EndsWith('?') || s.EndsWith(':') ? s + "\n" + l : s + " " + l; return s.Trim(); }
}
