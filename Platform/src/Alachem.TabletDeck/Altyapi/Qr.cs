using System.Text;

namespace Alachem.TabletDeck;

/// <summary>Bağımsız QR kod üretici (ISO/IEC 18004): bayt kipi, hata düzeltme M, sürüm 1–10 (~200 bayt). Dış paket yok.</summary>
public static class Qr
{
    static readonly Dictionary<int, (int Ec, (int Sayi, int Veri)[] Gruplar)> Bloklar = new()
    {
        [1] = (10, [(1, 16)]), [2] = (16, [(1, 28)]), [3] = (26, [(1, 44)]), [4] = (18, [(2, 32)]), [5] = (24, [(2, 43)]),
        [6] = (16, [(4, 27)]), [7] = (18, [(4, 31)]), [8] = (22, [(2, 38), (2, 39)]), [9] = (22, [(3, 36), (2, 37)]), [10] = (26, [(4, 43), (1, 44)]),
    };
    static readonly Dictionary<int, int[]> Hiza = new()
    {
        [1] = [], [2] = [6, 18], [3] = [6, 22], [4] = [6, 26], [5] = [6, 30], [6] = [6, 34], [7] = [6, 22, 38], [8] = [6, 24, 42], [9] = [6, 26, 46], [10] = [6, 28, 50],
    };
    const int EcM = 0;
    static readonly int[] Exp = new int[512], Log = new int[256];

    static Qr()
    {
        int x = 1;
        for (int i = 0; i < 255; i++) { Exp[i] = x; Log[x] = i; x <<= 1; if ((x & 0x100) != 0) x ^= 0x11D; }
        for (int i = 255; i < 512; i++) Exp[i] = Exp[i - 255];
    }

    static int Mul(int a, int b) => a == 0 || b == 0 ? 0 : Exp[Log[a] + Log[b]];

    static int[] Rs(List<int> data, int n)
    {
        var gen = new List<int> { 1 };
        for (int i = 0; i < n; i++)
        {
            var nxt = new int[gen.Count + 1];
            for (int j = 0; j < gen.Count; j++) { nxt[j] ^= gen[j]; nxt[j + 1] ^= Mul(gen[j], Exp[i]); }
            gen = [.. nxt];
        }
        var rem = new int[n];
        foreach (var b in data)
        {
            int f = b ^ rem[0];
            Array.Copy(rem, 1, rem, 0, n - 1); rem[n - 1] = 0;
            for (int j = 0; j < n; j++) rem[j] ^= Mul(gen[j + 1], f);
        }
        return rem;
    }

    static (int Ver, List<int> Sozcukler) KodSozcukleri(string metin)
    {
        var ham = Encoding.UTF8.GetBytes(metin);
        int ver = 0, cap = 0, ccBits = 8;
        foreach (var (v, (_, gruplar)) in Bloklar.OrderBy(k => k.Key))
        {
            cap = gruplar.Sum(g => g.Sayi * g.Veri); ccBits = v < 10 ? 8 : 16;
            if (4 + ccBits + 8 * ham.Length <= cap * 8) { ver = v; break; }
        }
        if (ver == 0) throw new KimlikHatasi("QR için metin çok uzun (en fazla ~200 bayt).");
        var bits = new List<int> { 0, 1, 0, 0 };
        for (int i = ccBits - 1; i >= 0; i--) bits.Add((ham.Length >> i) & 1);
        foreach (var b in ham) for (int i = 7; i >= 0; i--) bits.Add((b >> i) & 1);
        bits.AddRange(Enumerable.Repeat(0, Math.Min(4, cap * 8 - bits.Count)));
        bits.AddRange(Enumerable.Repeat(0, (8 - bits.Count % 8) % 8));
        var data = new List<int>();
        for (int i = 0; i < bits.Count; i += 8) { int v = 0; for (int j = 0; j < 8; j++) v = v << 1 | bits[i + j]; data.Add(v); }
        int pad = 0xEC;
        while (data.Count < cap) { data.Add(pad); pad ^= 0xEC ^ 0x11; }
        var (ec, gr) = Bloklar[ver];
        var bloklar = new List<List<int>>(); int k = 0;
        foreach (var (sayi, boy) in gr) for (int i = 0; i < sayi; i++) { bloklar.Add(data.GetRange(k, boy)); k += boy; }
        var ecs = bloklar.Select(b => Rs(b, ec)).ToList();
        var outp = new List<int>();
        for (int i = 0; i < bloklar.Max(b => b.Count); i++) foreach (var b in bloklar) if (i < b.Count) outp.Add(b[i]);
        for (int i = 0; i < ec; i++) foreach (var e in ecs) outp.Add(e[i]);
        return (ver, outp);
    }

    static readonly Func<int, int, bool>[] Maskeler =
    [
        (x, y) => (x + y) % 2 == 0, (x, y) => y % 2 == 0, (x, y) => x % 3 == 0, (x, y) => (x + y) % 3 == 0,
        (x, y) => (x / 3 + y / 2) % 2 == 0, (x, y) => x * y % 2 + x * y % 3 == 0,
        (x, y) => (x * y % 2 + x * y % 3) % 2 == 0, (x, y) => ((x + y) % 2 + x * y % 3) % 2 == 0,
    ];

    static void Bicim(Action<int, int, bool> put, int size, int mask)
    {
        int data = EcM << 3 | mask, rem = data;
        for (int i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
        int bits = (data << 10 | rem) ^ 0x5412;
        bool g(int i) => ((bits >> i) & 1) == 1;
        for (int i = 0; i < 6; i++) put(8, i, g(i));
        put(8, 7, g(6)); put(8, 8, g(7)); put(7, 8, g(8));
        for (int i = 9; i < 15; i++) put(14 - i, 8, g(i));
        for (int i = 0; i < 8; i++) put(size - 1 - i, 8, g(i));
        for (int i = 8; i < 15; i++) put(8, size - 15 + i, g(i));
        put(8, size - 8, true);
    }

    static int Ceza(bool[,] m, int size)
    {
        int p = 0;
        for (int yon = 0; yon < 2; yon++)
            for (int a = 0; a < size; a++)
            {
                int run = 0; bool? prev = null; var sb = new StringBuilder(size);
                for (int b = 0; b < size; b++)
                {
                    bool v = yon == 0 ? m[a, b] : m[b, a];
                    if (v == prev) run++;
                    else { if (run >= 5) p += 3 + run - 5; run = 1; prev = v; }
                    sb.Append(v ? '1' : '0');
                }
                if (run >= 5) p += 3 + run - 5;
                var s = sb.ToString();
                p += 40 * (Say(s, "10111010000") + Say(s, "00001011101"));
            }
        for (int y = 0; y < size - 1; y++)
            for (int x = 0; x < size - 1; x++)
                if (m[y, x] == m[y, x + 1] && m[y, x] == m[y + 1, x] && m[y, x] == m[y + 1, x + 1]) p += 3;
        int dark = 0; foreach (var v in m) if (v) dark++;
        int total = size * size;
        p += 10 * Math.Max(0, (Math.Abs(dark * 20 - total * 10) + total - 1) / total - 1);
        return p;
    }

    static int Say(string s, string alt) { int n = 0, i = 0; while ((i = s.IndexOf(alt, i, StringComparison.Ordinal)) >= 0) { n++; i += alt.Length; } return n; }

    /// <summary>Kare matris [y, x]; true = koyu.</summary>
    public static bool[,] Matris(string metin)
    {
        var (ver, sozler) = KodSozcukleri(metin);
        int size = ver * 4 + 17;
        var tban = new bool[size, size]; var fn = new bool[size, size];
        void put(int x, int y, bool d) { tban[y, x] = d; fn[y, x] = true; }
        for (int i = 0; i < size; i++) { put(6, i, i % 2 == 0); put(i, 6, i % 2 == 0); }
        foreach (var (cx, cy) in new[] { (3, 3), (size - 4, 3), (3, size - 4) })
            for (int dy = -4; dy <= 4; dy++)
                for (int dx = -4; dx <= 4; dx++)
                {
                    int x = cx + dx, y = cy + dy;
                    if (x >= 0 && x < size && y >= 0 && y < size) { int d = Math.Max(Math.Abs(dx), Math.Abs(dy)); put(x, y, d != 2 && d != 4); }
                }
        var pos = Hiza[ver]; int last = pos.Length - 1;
        for (int i = 0; i < pos.Length; i++)
            for (int j = 0; j < pos.Length; j++)
            {
                if ((i, j) == (0, 0) || (i, j) == (0, last) || (i, j) == (last, 0)) continue;
                for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++) put(pos[i] + dx, pos[j] + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
            }
        Bicim(put, size, 0);
        if (ver >= 7)
        {
            int rem = ver;
            for (int i = 0; i < 12; i++) rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
            int bits = ver << 12 | rem;
            for (int i = 0; i < 18; i++) { bool bit = ((bits >> i) & 1) == 1; int a = size - 11 + i % 3, b = i / 3; put(a, b, bit); put(b, a, bit); }
        }
        (int Puan, bool[,] M)? en = null;
        for (int mask = 0; mask < 8; mask++)
        {
            var m = (bool[,])tban.Clone();
            int i = 0, right = size - 1, total = sozler.Count * 8;
            while (right >= 1)
            {
                if (right == 6) right = 5;
                for (int vert = 0; vert < size; vert++)
                    for (int j = 0; j < 2; j++)
                    {
                        int x = right - j; bool up = ((right + 1) & 2) == 0; int y = up ? size - 1 - vert : vert;
                        if (!fn[y, x])
                        {
                            bool bit = i < total && ((sozler[i >> 3] >> (7 - (i & 7))) & 1) == 1;
                            m[y, x] = bit != Maskeler[mask](x, y); i++;
                        }
                    }
                right -= 2;
            }
            Bicim((x, y, d) => m[y, x] = d, size, mask);
            int puan = Ceza(m, size);
            if (en is null || puan < en.Value.Puan) en = (puan, m);
        }
        return en!.Value.M;
    }

    /// <summary>SVG yol verisi (1 birim = 1 modül) ve kenar uzunluğu — etiket şablonlarına gömülür.</summary>
    public static (int N, string D) Yol(string metin)
    {
        var m = Matris(metin); int n = m.GetLength(0); var sb = new StringBuilder();
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) if (m[y, x]) sb.Append($"M{x},{y}h1v1h-1z");
        return (n, sb.ToString());
    }

    /// <summary>Tam SVG (4 modül sessiz alan).</summary>
    public static string Svg(string metin, int modul = 4, int sessiz = 4)
    {
        var m = Matris(metin); int n = m.GetLength(0) + 2 * sessiz, px = n * modul; var sb = new StringBuilder();
        for (int y = 0; y < m.GetLength(0); y++) for (int x = 0; x < m.GetLength(0); x++)
                if (m[y, x]) sb.Append($"M{(x + sessiz) * modul},{(y + sessiz) * modul}h{modul}v{modul}h-{modul}z");
        return $"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {px} {px}\" width=\"{px}\" height=\"{px}\" shape-rendering=\"crispEdges\">" +
               $"<rect width=\"{px}\" height=\"{px}\" fill=\"#fff\"/><path d=\"{sb}\" fill=\"#000\"/></svg>";
    }
}
