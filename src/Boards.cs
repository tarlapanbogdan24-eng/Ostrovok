namespace Ostrovok;

/// <summary>Ход в шахматах. Kind: 1 — пешка на две клетки, 2 — взятие на проходе, 3 — рокировка.</summary>
readonly record struct Mv(int From, int To, int Promo = 0, int Kind = 0);

/// <summary>Шахматная позиция. Клетка 0 — a8, 63 — h1. Белые больше нуля: 1 пешка, 2 конь, 3 слон, 4 ладья, 5 ферзь, 6 король.</summary>
class ChessPos
{
    public int[] B = new int[64]; public int Side = 1, Castle = 15, Ep = -1, Half; int wk = 60, bk = 4;
    public readonly record struct Undo(int Cap, int Castle, int Ep, int Half);

    static readonly int[][][] rays = new int[64][][]; static readonly int[][] knight = new int[64][], king = new int[64][]; static readonly int[] mask = Enumerable.Repeat(15, 64).ToArray(); static readonly int[,] table = new int[7, 64];
    static ChessPos()
    {
        (int R, int C)[] d = [(0, 1), (1, 0), (0, -1), (-1, 0), (1, 1), (1, -1), (-1, 1), (-1, -1)], n = [(1, 2), (2, 1), (-1, 2), (-2, 1), (1, -2), (2, -1), (-1, -2), (-2, -1)]; bool In(int r, int c) => r is >= 0 and < 8 && c is >= 0 and < 8;
        for (int s = 0; s < 64; s++)
        {
            int r = s / 8, c = s % 8; rays[s] = d.Select(q => Enumerable.Range(1, 7).Select(k => (R: r + q.R * k, C: c + q.C * k)).TakeWhile(x => In(x.R, x.C)).Select(x => x.R * 8 + x.C).ToArray()).ToArray();
            knight[s] = n.Where(q => In(r + q.R, c + q.C)).Select(q => (r + q.R) * 8 + c + q.C).ToArray(); king[s] = d.Where(q => In(r + q.R, c + q.C)).Select(q => (r + q.R) * 8 + c + q.C).ToArray();
            // Насколько фигуре хорошо на клетке, если смотреть со стороны белых
            int mid = 7 - (int)(Math.Abs(r - 3.5) + Math.Abs(c - 3.5)), up = 6 - r;
            table[1, s] = up * up * 2 + (c is 3 or 4 && up >= 2 ? 18 : 0) - (c is 3 or 4 && up == 0 ? 12 : 0); table[2, s] = mid * 9 - 30; table[3, s] = mid * 5 - 14 - (r == 7 ? 8 : 0); table[4, s] = r == 1 ? 16 : c is 3 or 4 ? 6 : 0; table[5, s] = mid * 2 - 5; table[6, s] = r == 7 ? (c is 6 or 2 ? 30 : c is 3 or 4 or 5 ? -5 : 15) : -20 * Math.Min(3, 7 - r);
        }
        mask[60] = 12; mask[63] = 14; mask[56] = 13; mask[4] = 3; mask[7] = 11; mask[0] = 7;
    }
    public ChessPos(string fen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq -")
    {
        var p = fen.Split(' '); int s = 0; foreach (var ch in p[0]) { if (ch == '/') continue; if (char.IsDigit(ch)) { s += ch - '0'; continue; } int v = "pnbrqk".IndexOf(char.ToLower(ch)) + 1; B[s] = char.IsUpper(ch) ? v : -v; if (v == 6) { if (B[s] > 0) wk = s; else bk = s; } s++; }
        Side = p[1] == "w" ? 1 : -1; Castle = (p[2].Contains('K') ? 1 : 0) | (p[2].Contains('Q') ? 2 : 0) | (p[2].Contains('k') ? 4 : 0) | (p[2].Contains('q') ? 8 : 0); Ep = p[3] == "-" ? -1 : ('8' - p[3][1]) * 8 + p[3][0] - 'a';
    }
    public ChessPos Copy() => new() { B = (int[])B.Clone(), Side = Side, Castle = Castle, Ep = Ep, Half = Half, wk = wk, bk = bk };
    public string Key { get { var c = new char[66]; for (int i = 0; i < 64; i++) c[i] = (char)('A' + B[i] + 6); c[64] = (char)('A' + Castle + (Side > 0 ? 16 : 0)); c[65] = (char)('A' + Ep + 1); return new(c); } }
    public int King(int side) => side > 0 ? wk : bk;

    public bool Attacked(int s, int by)
    {
        int c = s % 8, r = s / 8 + by; if (r is >= 0 and < 8) { if (c > 0 && B[r * 8 + c - 1] == by) return true; if (c < 7 && B[r * 8 + c + 1] == by) return true; }
        foreach (int t in knight[s]) if (B[t] == 2 * by) return true; foreach (int t in king[s]) if (B[t] == 6 * by) return true;
        for (int d = 0; d < 8; d++) foreach (int t in rays[s][d]) { int p = B[t] * by; if (B[t] == 0) continue; if (p == 5 || p == (d < 4 ? 4 : 3)) return true; break; }
        return false;
    }
    public bool Check => Attacked(King(Side), -Side);

    /// <summary>Все ходы без проверки, не остаётся ли король под ударом.</summary>
    public void Gen(List<Mv> l, bool caps)
    {
        for (int s = 0; s < 64; s++)
        {
            int p = B[s] * Side; if (p <= 0) continue;
            if (p == 1)
            {
                int r = s / 8, c = s % 8, f = s - 8 * Side; bool last = f / 8 == (Side > 0 ? 0 : 7); void Add(int t, int k = 0) { if (last) for (int q = 5; q >= 2; q--) l.Add(new(s, t, q)); else l.Add(new(s, t, 0, k)); }
                if (B[f] == 0 && (!caps || last)) { Add(f); if (!caps && r == (Side > 0 ? 6 : 1) && B[f - 8 * Side] == 0) Add(f - 8 * Side, 1); }
                if (c > 0 && (B[f - 1] * Side < 0 || f - 1 == Ep)) Add(f - 1, f - 1 == Ep ? 2 : 0); if (c < 7 && (B[f + 1] * Side < 0 || f + 1 == Ep)) Add(f + 1, f + 1 == Ep ? 2 : 0);
            }
            else if (p is 2 or 6) { foreach (int t in p == 2 ? knight[s] : king[s]) if (B[t] * Side < 0 || (!caps && B[t] == 0)) l.Add(new(s, t)); }
            else for (int d = p == 3 ? 4 : 0; d < (p == 4 ? 4 : 8); d++) foreach (int t in rays[s][d]) { if (B[t] == 0) { if (!caps) l.Add(new(s, t)); continue; } if (B[t] * Side < 0) l.Add(new(s, t)); break; }
        }
        if (caps) return; int k = Side > 0 ? 60 : 4, bits = Side > 0 ? Castle & 3 : Castle >> 2; if (bits == 0 || Attacked(k, -Side)) return;
        if ((bits & 1) != 0 && B[k + 1] == 0 && B[k + 2] == 0 && !Attacked(k + 1, -Side)) l.Add(new(k, k + 2, 0, 3));
        if ((bits & 2) != 0 && B[k - 1] == 0 && B[k - 2] == 0 && B[k - 3] == 0 && !Attacked(k - 1, -Side)) l.Add(new(k, k - 2, 0, 3));
    }
    public Undo Make(Mv m)
    {
        int p = B[m.From], cap = m.Kind == 2 ? -Side : B[m.To]; var u = new Undo(cap, Castle, Ep, Half); B[m.From] = 0; B[m.To] = m.Promo > 0 ? m.Promo * Side : p; if (m.Kind == 2) B[m.To + 8 * Side] = 0;
        if (m.Kind == 3) { bool sh = m.To > m.From; B[sh ? m.To + 1 : m.To - 2] = 0; B[sh ? m.To - 1 : m.To + 1] = 4 * Side; } if (p == 6) wk = m.To; else if (p == -6) bk = m.To;
        Ep = m.Kind == 1 ? m.To + 8 * Side : -1; Castle &= mask[m.From] & mask[m.To]; Half = cap != 0 || p == Side ? 0 : Half + 1; Side = -Side; return u;
    }
    public void Back(Mv m, Undo u)
    {
        Side = -Side; int p = m.Promo > 0 ? Side : B[m.To]; B[m.From] = p; B[m.To] = m.Kind == 2 ? 0 : u.Cap; if (m.Kind == 2) B[m.To + 8 * Side] = -Side;
        if (m.Kind == 3) { bool sh = m.To > m.From; B[sh ? m.To + 1 : m.To - 2] = 4 * Side; B[sh ? m.To - 1 : m.To + 1] = 0; } if (p == 6) wk = m.From; else if (p == -6) bk = m.From; Castle = u.Castle; Ep = u.Ep; Half = u.Half;
    }
    public List<Mv> Legal() { var l = new List<Mv>(); Gen(l, false); l.RemoveAll(m => { var u = Make(m); bool bad = Attacked(King(-Side), Side); Back(m, u); return bad; }); return l; }
    public long Perft(int d) { if (d == 0) return 1; long n = 0; foreach (var m in Legal()) { if (d == 1) { n++; continue; } var u = Make(m); n += Perft(d - 1); Back(m, u); } return n; }
    /// <summary>Осталось так мало фигур, что мат невозможен.</summary>
    public bool Bare => B.Count(p => p != 0) is var n && (n == 2 || (n == 3 && B.Any(p => Math.Abs(p) is 2 or 3)));

    static readonly int[] worth = [0, 100, 320, 330, 500, 900, 0];
    public int Eval()
    {
        int s = 0, big = 0, wb = 0, bb = 0; for (int i = 0; i < 64; i++) { int p = B[i]; if (p == 0) continue; int a = p > 0 ? p : -p; if (a is > 1 and < 6) big += worth[a]; if (a == 6) continue; if (p > 0) { s += worth[a] + table[a, i]; if (a == 3) wb++; } else { s -= worth[a] + table[a, i ^ 56]; if (a == 3) bb++; } }
        if (wb > 1) s += 30; if (bb > 1) s -= 30; if (big > 2600) s += table[6, wk] - table[6, bk ^ 56]; else { s += table[2, wk] / 2 - table[2, bk] / 2; int dist = Math.Max(Math.Abs(wk / 8 - bk / 8), Math.Abs(wk % 8 - bk % 8)); if (s > 300) s += (7 - dist) * 6 - table[2, bk]; else if (s < -300) s -= (7 - dist) * 6 - table[2, wk]; } return s * Side;
    }
    public static int Worth(int p) => worth[Math.Abs(p)];
}

/// <summary>Соперник в шахматах: перебирает ходы вглубь, пока есть время.</summary>
class ChessBrain(ChessPos p, Func<bool> cancel)
{
    readonly System.Diagnostics.Stopwatch sw = new(); int limit, nodes; bool stop; readonly Random rnd = new(); readonly List<Mv>[] pool = Enumerable.Range(0, 64).Select(_ => new List<Mv>(60)).ToArray(); readonly Mv[] killer = new Mv[64]; public int Depth;
    /// <summary>level: 0 — легко, 1 — средне, 2 — сложно.</summary>
    public Mv Best(int level, Func<string, int> seen)
    {
        var moves = p.Legal().OrderBy(_ => rnd.Next()).ToList(); var best = moves[0]; if (moves.Count == 1) return best; limit = level == 0 ? 400 : level == 1 ? 900 : 2800; int max = level == 0 ? 1 : level == 1 ? 3 : 30; sw.Restart(); moves = moves.OrderByDescending(Rate).ToList();
        for (int d = 1; d <= max && !stop; d++)
        {
            int a = -99999; Mv top = best; var done = new List<(Mv M, int S)>();
            foreach (var m in moves)
            {
                var u = p.Make(m); int s = seen(p.Key) >= 2 ? 0 : -Go(d - 1, -99999, level == 0 ? 99999 : -a, 1); p.Back(m, u); if (stop) break; if (level == 0) s += rnd.Next(-90, 91); done.Add((m, s)); if (s > a) { a = s; top = m; }
            }
            if (!stop || done.Count > 0 && done[0].M == best) best = top; if (stop) break; Depth = d; moves = done.OrderByDescending(x => x.S).Select(x => x.M).ToList(); moves.Remove(best); moves.Insert(0, best); if (Math.Abs(a) > 29000) break;
        }
        return best;
    }
    int Rate(Mv m) => (p.B[m.To] != 0 ? 10000 + ChessPos.Worth(p.B[m.To]) * 10 - ChessPos.Worth(p.B[m.From]) : 0) + m.Promo * 2000;
    void Sort(List<Mv> l, int ply) { var k = killer[ply]; var r = new int[l.Count]; for (int i = 0; i < r.Length; i++) r[i] = l[i] == k ? 9000 : Rate(l[i]); for (int i = 1; i < r.Length; i++) { int v = r[i], j = i - 1; var m = l[i]; while (j >= 0 && r[j] < v) { r[j + 1] = r[j]; l[j + 1] = l[j]; j--; } r[j + 1] = v; l[j + 1] = m; } }
    int Go(int d, int a, int b, int ply)
    {
        if ((++nodes & 1023) == 0 && (sw.ElapsedMilliseconds > limit || cancel())) stop = true; if (stop) return 0; if (p.Half >= 100) return 0; bool check = p.Check; if (check && ply < 24) d++; if (ply > 60) return p.Eval(); bool quiet = d <= 0;
        if (quiet) { int e = p.Eval(); if (e >= b) return e; if (e > a) a = e; }
        var l = pool[ply]; l.Clear(); p.Gen(l, quiet); Sort(l, ply); bool any = false; int best = quiet ? a : -99999;
        foreach (var m in l)
        {
            var u = p.Make(m); if (p.Attacked(p.King(-p.Side), p.Side)) { p.Back(m, u); continue; } any = true; int s = -Go(d - 1, -b, -a, ply + 1); p.Back(m, u); if (stop) return 0;
            if (s > best) best = s; if (s > a) a = s; if (a >= b) { if (u.Cap == 0) killer[ply] = m; break; }
        }
        return !quiet && !any ? check ? -30000 + ply : 0 : best;
    }
}

/// <summary>Ход в шашках: клетки, через которые прошла шашка, и кого она побила.</summary>
class DraughtMove { public List<int> Path = new(), Caps = new(); }

/// <summary>Русские шашки: бить обязательно, назад тоже, дамка ходит на любое расстояние. Белые больше нуля, 2 — дамка.</summary>
class DraughtPos
{
    public int[] B = new int[64]; public int Side = 1, Quiet; static readonly (int R, int C)[] dirs = [(-1, -1), (-1, 1), (1, -1), (1, 1)];
    public DraughtPos(bool empty = false) { if (!empty) for (int i = 0; i < 64; i++) if ((i / 8 + i % 8) % 2 == 1) B[i] = i / 8 < 3 ? -1 : i / 8 > 4 ? 1 : 0; }
    static int At(int s, (int R, int C) d, int k) { int r = s / 8 + d.R * k, c = s % 8 + d.C * k; return r is >= 0 and < 8 && c is >= 0 and < 8 ? r * 8 + c : -1; }
    public List<DraughtMove> Moves()
    {
        var l = new List<DraughtMove>(); for (int s = 0; s < 64; s++) if (B[s] * Side > 0) { int p = B[s]; B[s] = 0; Jump(s, p, [s], [], l); B[s] = p; } if (l.Count > 0) return l;
        for (int s = 0; s < 64; s++)
        {
            int p = B[s] * Side; if (p <= 0) continue;
            foreach (var d in dirs) if (p == 2 || d.R == -Side) for (int k = 1; k <= (p == 2 ? 7 : 1); k++) { int t = At(s, d, k); if (t < 0 || B[t] != 0) break; l.Add(new() { Path = [s, t] }); }
        }
        return l;
    }
    /// <summary>Куда можно приземлиться, побив кого-нибудь прямо сейчас.</summary>
    List<(int Hit, int Land)> Hits(int s, int p, List<int> caps)
    {
        var l = new List<(int, int)>(); bool dam = Math.Abs(p) == 2;
        foreach (var d in dirs)
        {
            int k = 1, t = At(s, d, 1); while (dam && t >= 0 && B[t] == 0) t = At(s, d, ++k); if (t < 0 || B[t] * Side >= 0 || caps.Contains(t)) continue; int hit = t;
            for (int q = k + 1; ; q++) { int e = At(s, d, q); if (e < 0 || B[e] != 0) break; l.Add((hit, e)); if (!dam) break; }
        }
        return l;
    }
    bool Jump(int s, int p, List<int> path, List<int> caps, List<DraughtMove> res)
    {
        var h = Hits(s, p, caps); if (h.Count == 0) { if (caps.Count > 0) res.Add(new() { Path = path, Caps = caps }); return false; }
        foreach (var g in h.GroupBy(x => x.Hit))
        {
            List<int> c = [.. caps, g.Key]; int Up(int e) => p == Side && e / 8 == (Side > 0 ? 0 : 7) ? 2 * Side : p;
            // Если с какой-то клетки можно бить дальше, выбирать надо из таких клеток
            var next = g.Where(x => Hits(x.Land, Up(x.Land), c).Count > 0).ToList(); foreach (var x in next.Count > 0 ? next : g.ToList()) Jump(x.Land, Up(x.Land), [.. path, x.Land], c, res);
        }
        return true;
    }
    public DraughtPos After(DraughtMove m)
    {
        var n = new DraughtPos(true) { B = (int[])B.Clone(), Side = -Side }; int p = B[m.Path[0]]; n.B[m.Path[0]] = 0; foreach (int c in m.Caps) n.B[c] = 0; if (Math.Abs(p) == 1 && m.Path.Skip(1).Any(s => s / 8 == (Side > 0 ? 0 : 7))) p = 2 * Side; n.B[m.Path[^1]] = p; n.Quiet = m.Caps.Count > 0 || Math.Abs(B[m.Path[0]]) == 1 ? 0 : Quiet + 1; return n;
    }
    public int Eval() { int s = 0; for (int i = 0; i < 64; i++) { int p = B[i]; if (p == 0) continue; int c = i % 8; s += p == 2 ? 320 : p == -2 ? -320 : p > 0 ? 100 + (7 - i / 8) * 4 + (i / 8 == 7 ? 9 : 0) + (c is > 1 and < 6 ? 3 : 0) : -(100 + i / 8 * 4 + (i / 8 == 0 ? 9 : 0) + (c is > 1 and < 6 ? 3 : 0)); } return s * Side; }

    /// <summary>Лучший ход: перебор на заданную глубину, размены считаются до конца.</summary>
    public DraughtMove Best(int level, Func<bool> cancel)
    {
        var rnd = new Random(); var sw = System.Diagnostics.Stopwatch.StartNew(); bool stop = false; int n = 0, limit = level == 2 ? 2500 : 1200, max = level == 0 ? 1 : level == 1 ? 4 : 20; var moves = Moves().OrderBy(_ => rnd.Next()).ToList(); var best = moves[0]; if (moves.Count == 1) return best;
        int Go(DraughtPos p, int d, int a, int b, int ply)
        {
            if ((++n & 255) == 0 && (sw.ElapsedMilliseconds > limit || cancel())) stop = true; if (stop) return 0; if (p.Quiet >= 30) return 0; var l = p.Moves(); if (l.Count == 0) return -30000 + ply; if ((d <= 0 && l[0].Caps.Count == 0) || ply > 40) return p.Eval();
            foreach (var m in l.OrderByDescending(m => m.Caps.Count)) { int s = -Go(p.After(m), d - 1, -b, -a, ply + 1); if (stop) return 0; if (s > a) a = s; if (a >= b) break; } return a;
        }
        for (int d = 1; d <= max && !stop; d++) { int a = -99999; var top = best; foreach (var m in moves) { int s = -Go(After(m), d - 1, -99999, level == 0 ? 99999 : -a, 1) + (level == 0 ? rnd.Next(-60, 61) : 0); if (stop) break; if (s > a) { a = s; top = m; } } if (stop) break; best = top; moves.Remove(best); moves.Insert(0, best); if (Math.Abs(a) > 29000) break; }
        return best;
    }
}
