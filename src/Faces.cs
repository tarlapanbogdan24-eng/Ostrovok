using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using D = System.Drawing;

namespace Ostrovok;

/// <summary>Лицо помощника в стиле старой пиксельной игры.</summary>
class PixelFace : FrameworkElement
{
    public static readonly (string Id, string Name)[] Kinds = [("cat", "Кошка"), ("panda", "Панда"), ("dog", "Собака"), ("alien", "Инопланетянин")];

    // Рисуется левая половина, правая — зеркально. E — глаз, w — блик, n — нос, m и M — рот
    static readonly Dictionary<string, (string Skin, Dictionary<char, string> Pal, string[] Map)> art = new()
    {
        ["cat"] = ("#F2A35B", new() { ['B'] = "#F2A35B", ['D'] = "#C9742F", ['P'] = "#FFB7B0", ['L'] = "#FFE9CF" },
            [".KK.....", ".KBK....", ".KPBK...", ".KPBBKKK", ".KBBBBBD", "KBBBBBBD", "KBBBBBBD", "KBBwEBBB", "KBBEEBBB", "KBBEEBBB", "KDDBBLLn", "KBBBBLLm", "KDDBBLLM", ".KBBBBLL", "..KKBBBB", "....KKKK"]),
        ["panda"] = ("#F4F5F9", new() { ['B'] = "#F4F5F9", ['D'] = "#2A2D38", ['L'] = "#FFFFFF" },
            [".DDD....", "DDDDD...", "DDDDBBBB", "DDDBBBBB", ".DBBBBBB", ".BBBBBBB", "BBBDDBBB", "BBDDDDBB", "BBDDwDBB", "BBDDDDBB", "BBBDDBBn", "BBBBBBLm", ".BBBBBLM", ".BBBBBBB", "..BBBBBB", "....BBBB"]),
        ["dog"] = ("#E3B27A", new() { ['B'] = "#E3B27A", ['D'] = "#8A5630", ['L'] = "#FFF6E8", ['P'] = "#FFF6E8" },
            ["........", "...KKKKK", "..KBBBBB", ".KBBBBBB", "KDKBBBBP", "KDDBBBBP", "KDDBBBBP", "KDDBwEBP", "KDDBEEBP", "KDDBEELL", "KDDBBLLn", "KDDBBLnn", ".KKBBLLm", "..KBBLLM", "...KBBLL", "....KKKK"]),
        ["alien"] = ("#7BE36B", new() { ['B'] = "#7BE36B", ['D'] = "#C6FF8A", ['L'] = "#9BF08C" },
            ["..D.....", "..K.....", "...K....", "...KKKKK", "..KBBBBB", ".KBLLBBB", "KBBLBBBB", "KBwEBBBB", "KBEEEBBB", "KBEEEEBB", ".KBEEEBB", ".KBBBBBB", "..KBBBBm", "...KBBBM", "....KBBB", ".....KKK"])
    };
    static readonly Dictionary<string, BitmapSource> cache = new();

    static BitmapSource Draw(string kind, bool blink, bool talk)
    {
        var key = kind + blink + talk; if (cache.TryGetValue(key, out var b)) return b; var (skin, pal, map) = art[kind]; var px = new int[256];
        int Hex(string s) { var c = Ui.C(s); return 255 << 24 | c.R << 16 | c.G << 8 | c.B; }
        for (int y = 0; y < 16; y++) for (int x = 0; x < 8; x++)
        {
            char c = map[y][x]; bool lower = y == 15 || map[y + 1][x] != 'E'; if (c == '.') continue;
            string s = c switch
            {
                'K' => "#1D1A26", 'n' => "#3A2530", 'E' => blink ? lower ? "#1D1A26" : skin : "#1D1A26", 'w' => blink ? kind == "panda" ? "#2A2D38" : skin : "#FFFFFF",
                'm' => talk ? "#7A2333" : kind == "alien" ? skin : pal['L'], 'M' => talk ? "#FF7A86" : "#1D1A26", _ => pal[c]
            };
            px[y * 16 + x] = px[y * 16 + 15 - x] = Hex(s);
        }
        b = BitmapSource.Create(16, 16, 96, 96, PixelFormats.Bgra32, null, px, 64); b.Freeze(); return cache[key] = b;
    }

    readonly string fixedKind; double t; BitmapSource photo; string photoFile; string shown;
    static readonly Brush back = Ui.B("#2C3452");
    public PixelFace(double size, string kind = null) { Width = Height = size; fixedKind = kind; RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor); SnapsToDevicePixels = true; }
    public void Step(double dt)
    {
        t += dt; var m = Assistant.Now; bool still = Settings.S.Perf == 0 && m == Assistant.Mood.Idle; var key = still ? "still" + Settings.S.Face : m == Assistant.Mood.Idle ? $"{Settings.S.Face}{Blink}" : null;
        if (key != null && key == shown) return; shown = key; InvalidateVisual();
    }
    bool Blink => t % 4.6 < .18;

    protected override void OnRender(DrawingContext dc)
    {
        double s = Width, r = s * .24; var m = fixedKind == null ? Assistant.Now : Assistant.Mood.Idle; var kind = fixedKind ?? Settings.S.Face ?? "cat";
        dc.DrawRoundedRectangle(back, null, new(0, 0, s, s), r, r); double pad = s * .06, bob = m == Assistant.Mood.Speaking ? Math.Round(Math.Sin(t * 13)) * s / 32 : 0;
        dc.PushClip(new RectangleGeometry(new(0, 0, s, s), r, r)); var at = new Rect(pad, pad + bob, s - pad * 2, s - pad * 2);
        if (kind.StartsWith("star:"))
        {
            var f = Stars.FileOf(kind[5..]); if (f != photoFile) { photoFile = f; try { photo = File.Exists(f) ? Ui.LoadImage(f, 0) : null; } catch { photo = null; } }
            dc.DrawImage(photo ?? Draw("cat", false, false), at);
        }
        else dc.DrawImage(Draw(art.ContainsKey(kind) ? kind : "cat", fixedKind == null && Blink && m != Assistant.Mood.Listening, m == Assistant.Mood.Speaking && Math.Sin(t * 13) > 0), at);
        dc.Pop();
        if (m == Assistant.Mood.Listening) dc.DrawRoundedRectangle(null, new(Ui.Red, 1.4 + Assistant.Level * s * .09), new(1, 1, s - 2, s - 2), r, r);
        else if (m is Assistant.Mood.Thinking or Assistant.Mood.Starting) dc.DrawRoundedRectangle(null, new(Ui.Accent, 2) { DashStyle = new([2, 2], t * 6) }, new(1, 1, s - 2, s - 2), r, r);
        else if (m == Assistant.Mood.Speaking) dc.DrawRoundedRectangle(null, new(Ui.Accent, 2), new(1, 1, s - 2, s - 2), r, r);
    }
}

/// <summary>Пиксельный портрет знаменитости: фото берётся из Википедии, лицо находит сама Windows.</summary>
static class Stars
{
    static string Dir => Path.Combine(Settings.Dir, "faces");
    public static string FileOf(string id) => Path.Combine(Dir, id + ".png");
    const int N = 32;

    /// <summary>Возвращает имя найденного человека или null и причину.</summary>
    public static async Task<(StarInfo Star, string Error)> Make(string name)
    {
        try
        {
            var q = Commands.Fold(name).Trim(); bool any = false;
            foreach (var wiki in new[] { "ru", "en", "ro" }.OrderByDescending(w => w == Settings.S.AsstLang))
            {
                var e = await Net.Json($"https://{wiki}.wikipedia.org/w/api.php?action=query&format=json&generator=search&gsrsearch={Uri.EscapeDataString(name)}&gsrlimit=1&prop=pageimages%7Clanglinks&piprop=thumbnail&pithumbsize=500&lllimit=500");
                if (e is not { } root || !root.TryGetProperty("query", out var res)) continue; var p = res.GetProperty("pages").EnumerateObject().First().Value; var title = p.GetProperty("title").GetString();
                // Берём только статью об этом человеке, чтобы не нарисовать кого-то другого
                var words = Apps.Latin(Commands.Fold(title)).Split(' ', StringSplitOptions.RemoveEmptyEntries); if (!Apps.Latin(q).Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => words.Any(t => Apps.Alike(w, t) >= .6))) continue;
                byte[] png = null, first = null; var seen = new HashSet<string>();
                async Task Look(string u) { if (u == null || png != null || !seen.Add(u.Split('/')[^1])) return; any = true; var img = await Net.Bytes(u); first ??= img; png = await Pixelate(img, false); }
                await Look(Thumb(p));
                // На главном фото лицо бывает повёрнуто, тогда помогают фото из других языков той же статьи
                if (png == null && p.TryGetProperty("langlinks", out var ll)) foreach (var x in ll.EnumerateArray().Where(x => x.GetProperty("lang").GetString() is "en" or "de" or "fr" or "es").ToList())
                {
                    if (png != null) break; var o = await Net.Json($"https://{x.GetProperty("lang").GetString()}.wikipedia.org/w/api.php?action=query&format=json&titles={Uri.EscapeDataString(x.GetProperty("*").GetString())}&prop=pageimages&piprop=thumbnail&pithumbsize=500");
                    if (o is { } or && or.TryGetProperty("query", out var oq)) await Look(Thumb(oq.GetProperty("pages").EnumerateObject().First().Value));
                }
                if (png == null && first != null) png = await Pixelate(first, true); if (png == null) continue;
                var star = new StarInfo { Id = $"{wiki}{p.GetProperty("pageid").GetInt32()}", Name = title }; Directory.CreateDirectory(Dir); await File.WriteAllBytesAsync(FileOf(star.Id), png); return (star, null);
            }
            return (null, any ? "На фото не видно лица. Попробуйте другое имя" : "Не нашёл такого человека. Напишите имя и фамилию");
        }
        catch (Exception e) { Program.Log("star: " + e.Message); return (null, e.Message.Contains("429") ? "Википедия просит подождать. Попробуйте через минуту" : "Не получилось загрузить фото. Проверьте интернет"); }
    }

    static string Thumb(JsonElement page) => page.TryGetProperty("thumbnail", out var t) && t.GetProperty("source").GetString().Split((char)63)[0] is var u && u.StartsWith("https://") ? u : null;

    /// <summary>Пробует несколько размеров: детектор Windows надёжнее, когда лицо не слишком крупное и не слишком мелкое.</summary>
    static async Task<D.Rectangle?> FindFace(byte[] img)
    {
        foreach (var k in new[] { 1, .6, 1.7, .4 })
        {
            using var src = new D.Bitmap(new MemoryStream(img)); using var b = new D.Bitmap(src, Math.Max(40, (int)(src.Width * k)), Math.Max(40, (int)(src.Height * k))); var ms = new MemoryStream(); b.Save(ms, D.Imaging.ImageFormat.Png);
            if (await FindFaceAt(ms.ToArray()) is { } f) return new((int)(f.X / k), (int)(f.Y / k), (int)(f.Width / k), (int)(f.Height / k));
        }
        return null;
    }
    public static async Task<D.Rectangle?> FindFaceAt(byte[] img)
    {
        using var ms = new MemoryStream(img); var dec = await global::Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(ms.AsRandomAccessStream()); using var sb = await dec.GetSoftwareBitmapAsync();
        using var gray = global::Windows.Graphics.Imaging.SoftwareBitmap.Convert(sb, global::Windows.Graphics.Imaging.BitmapPixelFormat.Gray8);
        var fd = await global::Windows.Media.FaceAnalysis.FaceDetector.CreateAsync(); var all = await fd.DetectFacesAsync(gray); if (all.Count == 0) return null;
        var b = all.Select(f => f.FaceBox).OrderByDescending(f => f.Width).First(); return new((int)b.X, (int)b.Y, (int)b.Width, (int)b.Height);
    }

    public static async Task<byte[]> Pixelate(byte[] img, bool guess)
    {
        using var src = new D.Bitmap(new MemoryStream(img)); D.Rectangle f; if (await FindFace(img) is { } found) f = found;
        else if (guess && src.Height >= src.Width * 1.15) f = new((int)(src.Width * .3), (int)(src.Height * .2), (int)(src.Width * .4), (int)(src.Width * .4)); // обычный портрет: лицо сверху посередине
        else return null; double side = f.Width * 1.62, cx = f.X + f.Width / 2.0, cy = f.Y + f.Height * .44;
        using var small = new D.Bitmap(N, N, D.Imaging.PixelFormat.Format32bppArgb);
        using (var g = D.Graphics.FromImage(small))
        {
            g.InterpolationMode = D.Drawing2D.InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = D.Drawing2D.PixelOffsetMode.HighQuality;
            g.DrawImage(src, new D.Rectangle(0, 0, N, N), (float)(cx - side / 2), (float)(cy - side / 2), (float)side, (float)side, D.GraphicsUnit.Pixel);
        }
        // Мало цветов, сочные тона и тёмный контур: так портрет похож на героя игры, а не на мутное фото
        var px = new double[N * N][]; for (int i = 0; i < px.Length; i++) { var c = small.GetPixel(i % N, i / N); px[i] = [c.R, c.G, c.B, c.A]; }
        var lum = px.Where((p, i) => Inside(i)).Select(p => p[0] * .3 + p[1] * .59 + p[2] * .11).OrderBy(v => v).ToArray(); double lo = lum[lum.Length / 25], hi = Math.Max(lo + 40, lum[lum.Length * 24 / 25]);
        foreach (var p in px) { double l = p[0] * .3 + p[1] * .59 + p[2] * .11; double gain = 215 / (hi - lo), nl = (l - lo) * gain + 22, ch = 1.15 * Math.Min(gain, 1.15); for (int k = 0; k < 3; k++) p[k] = Math.Clamp(nl + (p[k] - l) * ch, 0, 255); }
        var pal = Palette(px.Where((p, i) => Inside(i)).ToArray(), 12);
        for (int i = 0; i < px.Length; i++)
        {
            if (!Inside(i)) { small.SetPixel(i % N, i / N, D.Color.Transparent); continue; } bool rim = new[] { i - 1, i + 1, i - N, i + N }.Any(j => j < 0 || j >= N * N || !Inside(j));
            var c = pal.MinBy(q => Dist(q, px[i])); small.SetPixel(i % N, i / N, rim ? D.Color.FromArgb(29, 26, 38) : D.Color.FromArgb((int)c[0], (int)c[1], (int)c[2]));
        }
        var o = new MemoryStream(); small.Save(o, D.Imaging.ImageFormat.Png); return o.ToArray();
    }
    static bool Inside(int i) { double x = (i % N - (N - 1) / 2.0) / (N * .455), y = (i / N - (N - 1) / 2.0) / (N * .5); return Math.Pow(Math.Abs(x), 2.4) + Math.Pow(Math.Abs(y), 2.4) <= 1; }
    static double Dist(double[] a, double[] b) => (a[0] - b[0]) * (a[0] - b[0]) * .3 + (a[1] - b[1]) * (a[1] - b[1]) * .59 + (a[2] - b[2]) * (a[2] - b[2]) * .2;
    static List<double[]> Palette(double[][] px, int n)
    {
        var c = new List<double[]> { px[px.Length / 2].ToArray() }; while (c.Count < n) c.Add(px.MaxBy(p => c.Min(q => Dist(p, q))).ToArray());
        for (int it = 0; it < 12; it++)
        {
            var sum = c.Select(_ => new double[4]).ToArray(); foreach (var p in px) { int b = 0; for (int k = 1; k < n; k++) if (Dist(p, c[k]) < Dist(p, c[b])) b = k; for (int k = 0; k < 3; k++) sum[b][k] += p[k]; sum[b][3]++; }
            for (int k = 0; k < n; k++) if (sum[k][3] > 0) c[k] = [sum[k][0] / sum[k][3], sum[k][1] / sum[k][3], sum[k][2] / sum[k][3]];
        }
        return c;
    }
}
