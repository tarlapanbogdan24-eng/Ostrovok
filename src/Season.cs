using System.Drawing.Drawing2D;
using D = System.Drawing;

namespace Ostrovok;

/// <summary>Весна, лето и осень: лепестки, листья, дворник и ветер. Зима живёт в Overlay.cs.</summary>
sealed unsafe partial class SnowForm
{
    const int Frames = 16, TileW = 512, TileH = 280;
    int season = -1; Sprite[][] leaf = []; int[] tile = [];
    float[] shape = [], limit = []; (int, int, int, int[]) limitKey; float tall = 1;
    double gustAt = -99, nextGust, cleanedAt; float gustDur = 1, gustPow; int gustDir = 1;
    bool Leafy => season > 0;

    static uint Hash(int i) { uint h = (uint)i * 2654435761u; h ^= h >> 15; h *= 2246822519u; return h ^ h >> 13; }

    // ---------- смена оформления ----------
    void SetSeason(int n)
    {
        if (sculpt) SetSculpt(false);
        season = n; Melt(); flakes = []; tractorX = float.NaN; gustAt = -99; nextGust = last + 25 + rnd.Next(30); dirty = true; leaf = []; tile = [];
        if (n == 0) return;
        (int Kind, string Color, float Size)[] v = n switch
        {
            1 => [(0, "#FFC4D6", 6), (0, "#FFA8C5", 7), (0, "#FFE3EC", 6), (0, "#FF8FB3", 5.5f), (0, "#FFD2E0", 7.5f), (1, "#9BD46A", 6)],
            2 => [(1, "#5DBB4B", 9), (1, "#8BD15A", 8), (1, "#3E9B45", 10), (1, "#B7DD6B", 7), (0, "#FFF8DC", 5.5f), (0, "#FFD84A", 5.5f)],
            _ => [(2, "#E2582A", 10), (2, "#F2A42E", 11), (2, "#C9372C", 9.5f), (1, "#E9B83A", 9), (1, "#B5651D", 8.5f), (1, "#D9772B", 9.5f)]
        };
        leaf = v.Select(x => Enumerable.Range(0, Frames).Select(f => MakeLeaf(x.Kind, D.ColorTranslator.FromHtml(x.Color), x.Size, f)).ToArray()).ToArray();
        MakeTile();
    }

    static Sprite MakeLeaf(int kind, D.Color c, float size, int frame)
    {
        int n = (int)(size * 2.3f) + 3;
        return MakeSprite(n, n, g =>
        {
            // Поворот вместе со сплющиванием выглядит как кувыркание в воздухе
            g.TranslateTransform(n / 2f, n / 2f); g.RotateTransform(frame * 360f / Frames); g.ScaleTransform(size * (.45f + .55f * Math.Abs(MathF.Cos(frame * MathF.Tau / Frames))), size);
            using var p = new GraphicsPath(); using var b = new D.SolidBrush(c); using var vein = new D.Pen(D.Color.FromArgb(120, c.R / 2, c.G / 2, c.B / 2), .13f);
            if (kind == 0) { p.AddBezier(0, 1, -1.05f, .3f, -.75f, -.9f, -.18f, -.95f); p.AddLine(-.18f, -.95f, 0, -.7f); p.AddLine(0, -.7f, .18f, -.95f); p.AddBezier(.18f, -.95f, .75f, -.9f, 1.05f, .3f, 0, 1); }
            else if (kind == 1) { p.AddBezier(0, -1, .8f, -.45f, .7f, .45f, 0, .8f); p.AddBezier(0, .8f, -.7f, .45f, -.8f, -.45f, 0, -1); }
            else
            {
                D.PointF[] half = [new(0, -1), new(.2f, -.55f), new(.5f, -.72f), new(.45f, -.35f), new(.98f, -.38f), new(.72f, -.02f), new(.86f, .2f), new(.38f, .28f), new(.3f, .5f), new(.06f, .45f)];
                p.AddPolygon(half.Concat(half.Reverse().Select(q => new D.PointF(-q.X, q.Y))).ToArray());
            }
            p.CloseFigure(); g.FillPath(b, p);
            if (kind > 0) g.DrawLine(vein, 0, -.7f, 0, 1); else { using var hi = new D.SolidBrush(D.Color.FromArgb(70, 255, 255, 255)); g.FillEllipse(hi, -.35f, -.5f, .5f, .8f); }
        });
    }

    /// <summary>Плотный ковёр листьев. Собирается один раз, потом куча просто показывает его столбиками.</summary>
    void MakeTile()
    {
        tile = new int[TileW * TileH]; var r = new Random(11); int baseColor = season switch { 1 => 0xD98CA8, 2 => 0x3A7F38, _ => 0x8E4A1E };
        Array.Fill(tile, unchecked((int)0xFF000000) | baseColor);
        for (int n = 0; n < 6500; n++)
        {
            var s = leaf[r.Next(leaf.Length)][r.Next(Frames)]; int x = r.Next(TileW), y = r.Next(-10, TileH), shade = 185 + r.Next(71);
            for (int j = 0; j < s.H; j++)
            {
                int yy = y + j; if (yy < 0 || yy >= TileH) continue;
                for (int i = 0; i < s.W; i++)
                {
                    uint c = (uint)s.Px[j * s.W + i], a = c >> 24; if (a == 0) continue; int at = yy * TileW + (x + i) % TileW; uint d = (uint)tile[at], ia = 255 - a;
                    uint Mix(int sh) => (c >> sh & 255) * (uint)shade / 255 + (d >> sh & 255) * ia / 255;
                    tile[at] = (int)(0xFF000000 | Mix(16) << 16 | Mix(8) << 8 | Mix(0));
                }
            }
        }
    }

    // ---------- форма кучи ----------
    void FindLimit()
    {
        var s = Settings.S; var key = (s.PileMax, s.PileShape, ground, s.PileLine); if (key == limitKey) return; limitKey = key; shape = new float[W]; limit = new float[W]; dirty = true;
        for (int x = 0; x < W; x++)
        {
            float t = x / (float)W, d = (t - .5f) * 2;
            shape[x] = s.PileShape switch
            {
                1 => .22f + .78f * MathF.Pow(.5f + .5f * MathF.Sin(t * MathF.Tau * 3 + .6f + .7f * MathF.Sin(t * 9)), 1.3f), // холмы
                2 => .1f + .9f * MathF.Exp(-d * d * 7),                                                                      // горка посередине
                3 => .1f + .9f * Math.Max(MathF.Exp(-(d + 1) * (d + 1) * 7), MathF.Exp(-(d - 1) * (d - 1) * 7)),             // по краям
                _ => 1
            };
            limit[x] = s.PileMax * shape[x];
        }
        if (s.PileShape == 5) { Array.Fill(shape, 1); Array.Fill(limit, ground); }
        if (s.PileShape == 4)
        {
            for (int x = 0; x < W; x++) limit[x] = LineForm.At(s.PileLine, x / (float)W) * ground;
            float max = Math.Max(1, limit.Max()); for (int x = 0; x < W; x++) shape[x] = limit[x] / max;
        }
        tall = Math.Clamp(limit.Max() / 150, 1, 5); // высокая куча растёт быстрее, иначе её не дождаться
    }

    float[] part = [];
    /// <summary>Разглаживает поверхность. Сглаживается доля от предела, а не высота, поэтому нарисованная линия не расплывается.</summary>
    void Smooth(int passes)
    {
        if (part.Length != W) part = new float[W]; for (int i = 0; i < W; i++) part[i] = limit[i] > 1 ? pile[i] / limit[i] : -1;
        for (int p = 0; p < passes; p++) { float left = part[0]; for (int i = 1; i < W - 1; i++) { float c = part[i], a = left, b = part[i + 1]; left = c; if (c < 0) continue; if (a < 0) a = c; if (b < 0) b = c; part[i] = c + .25f * (a + b - 2 * c); } }
        for (int i = 0; i < W; i++) if (part[i] >= 0) pile[i] = part[i] * limit[i];
    }

    // ---------- ветер ----------
    public void Wind(bool strong)
    {
        if (last - gustAt < gustDur) return;
        gustAt = last; gustPow = strong ? 1 : .2f; gustDur = strong ? 5 : 3.5f; gustDir = rnd.Next(2) * 2 - 1; dirty = true;
    }
    bool Gusty => last - gustAt < gustDur;
    float Gust() => Gusty ? MathF.Sin((float)((last - gustAt) / gustDur) * MathF.PI) * gustPow : 0;

    void BlowPile(float g, float dt)
    {
        float front = (float)(last - gustAt) / 1.6f * W;
        for (int i = 0; i < W; i++)
        {
            int x = gustDir > 0 ? i : W - 1 - i; if (i > front) break; if (pile[x] <= 0) continue;
            float take = Math.Min(pile[x], g * 48 * tall * dt * (.5f + (Hash(x / 6) & 255) / 255f)); pile[x] -= take;
            if (bits.Count < 220 && rnd.NextDouble() < take * .03) bits.Add(new() { X = x, Y = ground - pile[x] - 6, Vx = gustDir * rnd.Next(240, 520), Vy = -rnd.Next(60, 230), Life = 4, Kind = AnyLeaf(), Ph = rnd.Next(16) });
        }
    }
    int AnyLeaf() => Leafy ? 1 + rnd.Next(leaf.Length) : 0;

    void DrawWind(float g)
    {
        using var p = new D.Pen(D.Color.FromArgb((int)(75 * Math.Min(1, g * 1.6f)), 255, 255, 255), 2) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        for (int i = 0; i < 7; i++)
        {
            float len = 150 + i * 23 % 90, t = (float)((last - gustAt) * (.55 + i % 3 * .12) + i * .37) % 1, x = t * (W + 2 * len) - len, y = ground - 40 - (Hash(i + 3) % 330), k = gustDir; if (k < 0) x = W - x;
            G.DrawBezier(p, x, y, x + k * len * .35f, y - 16, x + k * len * .65f, y + 14, x + k * len, y - 4);
        }
    }

    // ---------- рисование ----------
    void DrawLeafPile()
    {
        for (int x = 0; x < W; x++)
        {
            int full = Math.Min((int)pile[x] - 2, ground - 1); if (full < 1) continue; int* p = Px + (ground - 1) * W + x; int tx = x % TileW;
            for (int k = 0; k < full; k++, p -= W) *p = tile[(TileH - 1 - k % TileH) * TileW + tx];
        }
        // Верхний край прикрыт целыми листьями, поэтому он не выглядит обрезанным
        for (int i = 0; i * 6 < W; i++)
        {
            uint h = Hash(i); int x = Math.Min(W - 1, i * 6 + (int)(h % 6)); if (pile[x] < 1.2f) continue;
            var s = leaf[h / 7 % leaf.Length][h / 97 % Frames]; Blit(s, x - s.W / 2, Math.Min(ground - s.H, (int)(ground - pile[x]) - s.H / 2 + (int)(h / 1009 % 4)));
        }
    }

    void DrawJanitor(double now)
    {
        // Куча перед метлой
        float heap = Math.Clamp(MathF.Sqrt(tractorLoad) * .3f, 0, 58); int n = (int)(heap * heap * .11f);
        for (int j = 0; j < n; j++)
        {
            uint h = Hash(j + 500); float u = (h % 1000) / 500f - 1, v = (h / 1000 % 1000) / 1000f; var s = leaf[h / 31 % leaf.Length][(h / 7 + (uint)(tractorX / 9)) % Frames];
            Blit(s, (int)(tractorX + 60 + heap * 1.15f + u * heap * 1.15f) - s.W / 2, Math.Min(ground - s.H, (int)(ground - v * heap * MathF.Sqrt(1 - u * u)) - s.H / 2));
        }
        var st = G.Save(); float step = (float)Math.Sin(now * 7), sweep = (float)Math.Sin(now * 5) * 10; G.TranslateTransform(tractorX, ground - Math.Abs(step) * 1.5f);
        using var pants = new D.Pen(D.Color.FromArgb(48, 66, 110), 9) { StartCap = LineCap.Round, EndCap = LineCap.Round }; using var boot = new D.SolidBrush(D.Color.FromArgb(44, 40, 46)); using var vest = new D.SolidBrush(D.Color.FromArgb(255, 128, 36)); using var shirt = new D.Pen(D.Color.FromArgb(58, 98, 168), 7) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var stripe = new D.SolidBrush(D.Color.FromArgb(240, 255, 120)); using var skin = new D.SolidBrush(D.Color.FromArgb(255, 212, 176)); using var cap = new D.SolidBrush(D.Color.FromArgb(48, 66, 110)); using var stick = new D.Pen(D.Color.FromArgb(150, 104, 62), 3.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var straw = new D.SolidBrush(D.Color.FromArgb(232, 190, 92)); using var twig = new D.Pen(D.Color.FromArgb(176, 132, 52), 1.4f); using var grey = new D.SolidBrush(D.Color.FromArgb(120, 112, 112));
        foreach (int k in new[] { -1, 1 }) { float fx = k * step * 14; G.DrawLine(pants, 0, -42, fx, -8); G.FillEllipse(boot, fx - 6, -9, 18, 10); }
        float bx = 46 + sweep, hx = 20 + sweep * .35f, hy = -56;
        G.DrawLine(shirt, -4, -76, hx - 8, hy - 9);
        using (var body = new GraphicsPath()) { body.AddArc(-15, -84, 30, 24, 180, 180); body.AddLine(15, -40, -15, -40); body.CloseFigure(); G.FillPath(vest, body); }
        G.FillRectangle(stripe, -15, -56, 30, 4.5f); G.FillRectangle(stripe, -15, -48, 30, 4.5f);
        G.FillEllipse(skin, -10, -104, 23, 23); G.FillEllipse(boot, 6, -95, 3, 3.6f); G.FillEllipse(skin, 10, -94, 6, 5); G.FillEllipse(grey, 4, -89, 10, 4.5f); G.FillPie(cap, -12, -109, 25, 22, 180, 180); G.FillRectangle(cap, 6, -100, 14, 3.5f);
        G.DrawLine(stick, hx - 14, hy - 26, bx, -16);
        D.PointF[] brush = [new(bx - 4, -20), new(bx + 5, -18), new(bx + 19, 0), new(bx - 9, 0)]; G.FillPolygon(straw, brush); for (int i = 0; i < 4; i++) G.DrawLine(twig, bx - 2 + i * 2, -16, bx - 5 + i * 7, -1);
        G.DrawLine(shirt, 3, -74, hx, hy); G.FillEllipse(skin, hx - 4, hy - 4, 9, 9); G.FillEllipse(skin, hx - 12, hy - 14, 9, 9);
        G.Restore(st);
    }

    /// <summary>Плавное исчезновение: гасит всё уже нарисованное.</summary>
    void Dim(float k)
    {
        uint a = (uint)(Math.Clamp(k, 0, 1) * 256); int n = W * H;
        for (int i = 0; i < n; i++) { uint c = (uint)Px[i]; if (c != 0) Px[i] = (int)(((c & 0xFF00FF) * a >> 8 & 0xFF00FF) | ((c >> 8 & 0xFF00FF) * a & 0xFF00FF00)); }
    }
}
