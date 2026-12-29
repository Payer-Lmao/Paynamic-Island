using System;
using System.Collections.Generic;
using System.Text;

namespace Paynamic.Core;

/// <summary>Pembuat kode QR kecil (mode byte, koreksi galat M, versi 1 sampai 10). Cukup untuk alamat dan teks pendek.</summary>
public static class QrCode
{
    // per versi: codeword galat per blok, lalu pasangan (jumlah blok, codeword data per blok) untuk level M
    static readonly (int ec, int n1, int d1, int n2, int d2)[] M =
    {
        (10, 1, 16, 0, 0), (16, 1, 28, 0, 0), (26, 1, 44, 0, 0), (18, 2, 32, 0, 0), (24, 2, 43, 0, 0),
        (16, 4, 27, 0, 0), (18, 4, 31, 0, 0), (22, 2, 38, 2, 39), (22, 3, 36, 2, 37), (26, 4, 43, 1, 44)
    };
    static readonly int[][] Align =
    {
        Array.Empty<int>(), new[] { 6, 18 }, new[] { 6, 22 }, new[] { 6, 26 }, new[] { 6, 30 }, new[] { 6, 34 },
        new[] { 6, 22, 38 }, new[] { 6, 24, 42 }, new[] { 6, 26, 46 }, new[] { 6, 28, 50 }
    };

    public static bool[,] Encode(string text)
    {
        var data = Encoding.UTF8.GetBytes(text);
        int ver = 0, cap = 0;
        for (int v = 1; v <= 10; v++)
        {
            var m = M[v - 1];
            cap = m.n1 * m.d1 + m.n2 * m.d2;
            if (4 + (v < 10 ? 8 : 16) + data.Length * 8 <= cap * 8) { ver = v; break; }
        }
        if (ver == 0) throw new ArgumentException("Teks terlalu panjang untuk kode QR.");

        var bits = new List<bool>();
        void Put(int val, int n) { for (int i = n - 1; i >= 0; i--) bits.Add(((val >> i) & 1) == 1); }
        Put(4, 4); Put(data.Length, ver < 10 ? 8 : 16);
        foreach (var b in data) Put(b, 8);
        for (int i = 0; i < 4 && bits.Count < cap * 8; i++) bits.Add(false);
        while (bits.Count % 8 != 0) bits.Add(false);
        for (bool a = true; bits.Count < cap * 8; a = !a) Put(a ? 0xEC : 0x11, 8);

        var cw = new byte[cap];
        for (int i = 0; i < bits.Count; i++) if (bits[i]) cw[i >> 3] |= (byte)(0x80 >> (i & 7));

        var s = M[ver - 1];
        var blocks = new List<byte[]>(); var ecs = new List<byte[]>();
        var gen = Generator(s.ec);
        for (int i = 0, pos = 0; i < s.n1 + s.n2; i++)
        {
            int len = i < s.n1 ? s.d1 : s.d2;
            var blk = cw.AsSpan(pos, len).ToArray(); pos += len;
            blocks.Add(blk); ecs.Add(Remainder(blk, gen));
        }
        var all = new List<byte>();
        for (int i = 0; i < Math.Max(s.d1, s.d2); i++) foreach (var b in blocks) if (i < b.Length) all.Add(b[i]);
        for (int i = 0; i < s.ec; i++) foreach (var e in ecs) all.Add(e[i]);

        return Draw(ver, all);
    }

    // ---- Reed-Solomon di GF(256) ----
    static byte Mul(int x, int y)
    {
        int z = 0;
        for (int i = 7; i >= 0; i--) { z = (z << 1) ^ ((z >> 7) * 0x11D); z ^= ((y >> i) & 1) * x; }
        return (byte)z;
    }

    static byte[] Generator(int deg)
    {
        var r = new byte[deg]; r[deg - 1] = 1;
        int root = 1;
        for (int i = 0; i < deg; i++)
        {
            for (int j = 0; j < deg; j++) { r[j] = Mul(r[j], root); if (j + 1 < deg) r[j] ^= r[j + 1]; }
            root = Mul(root, 2);
        }
        return r;
    }

    static byte[] Remainder(byte[] data, byte[] gen)
    {
        var r = new byte[gen.Length];
        foreach (var b in data)
        {
            byte f = (byte)(b ^ r[0]);
            Array.Copy(r, 1, r, 0, r.Length - 1); r[^1] = 0;
            for (int i = 0; i < r.Length; i++) r[i] ^= Mul(gen[i], f);
        }
        return r;
    }

    // ---- matriks ----
    static bool[,] Draw(int ver, List<byte> cw)
    {
        int n = 17 + 4 * ver;
        var m = new bool[n, n]; var fn = new bool[n, n];           // [y, x]
        void F(int x, int y, bool v) { if (x >= 0 && y >= 0 && x < n && y < n) { m[y, x] = v; fn[y, x] = true; } }

        for (int i = 0; i < n; i++) { F(6, i, i % 2 == 0); F(i, 6, i % 2 == 0); }
        foreach (var (cx, cy) in new[] { (3, 3), (n - 4, 3), (3, n - 4) })
            for (int dy = -4; dy <= 4; dy++)
                for (int dx = -4; dx <= 4; dx++)
                {
                    int d = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    F(cx + dx, cy + dy, d != 2 && d != 4);
                }
        var al = Align[ver - 1];
        for (int i = 0; i < al.Length; i++)
            for (int j = 0; j < al.Length; j++)
            {
                if ((i == 0 && j == 0) || (i == 0 && j == al.Length - 1) || (i == al.Length - 1 && j == 0)) continue;
                for (int dy = -2; dy <= 2; dy++)
                    for (int dx = -2; dx <= 2; dx++) F(al[i] + dx, al[j] + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
            }
        if (ver >= 7)
        {
            int rem = ver;
            for (int i = 0; i < 12; i++) rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
            int b = ver << 12 | rem;
            for (int i = 0; i < 18; i++) { bool v = ((b >> i) & 1) == 1; int a = n - 11 + i % 3, c = i / 3; F(a, c, v); F(c, a, v); }
        }

        void Format(int mask)
        {
            int data = mask, rem = data;                            // level M = 00
            for (int i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
            int b = (data << 10 | rem) ^ 0x5412;
            bool B(int i) => ((b >> i) & 1) == 1;
            for (int i = 0; i <= 5; i++) F(8, i, B(i));
            F(8, 7, B(6)); F(8, 8, B(7)); F(7, 8, B(8));
            for (int i = 9; i < 15; i++) F(14 - i, 8, B(i));
            for (int i = 0; i < 8; i++) F(n - 1 - i, 8, B(i));
            for (int i = 8; i < 15; i++) F(8, n - 15 + i, B(i));
            F(8, n - 8, true);
        }
        Format(0);

        int k = 0;
        for (int right = n - 1; right >= 1; right -= 2)
        {
            if (right == 6) right = 5;
            for (int v = 0; v < n; v++)
                for (int j = 0; j < 2; j++)
                {
                    int x = right - j; bool up = ((right + 1) & 2) == 0; int y = up ? n - 1 - v : v;
                    if (fn[y, x] || k >= cw.Count * 8) continue;
                    m[y, x] = ((cw[k >> 3] >> (7 - (k & 7))) & 1) == 1; k++;
                }
        }

        void Mask(int mask)
        {
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    if (fn[y, x]) continue;
                    bool inv = mask switch
                    {
                        0 => (x + y) % 2 == 0, 1 => y % 2 == 0, 2 => x % 3 == 0, 3 => (x + y) % 3 == 0,
                        4 => (x / 3 + y / 2) % 2 == 0, 5 => x * y % 2 + x * y % 3 == 0,
                        6 => (x * y % 2 + x * y % 3) % 2 == 0, _ => ((x + y) % 2 + x * y % 3) % 2 == 0
                    };
                    if (inv) m[y, x] = !m[y, x];
                }
        }

        int best = 0, bestP = int.MaxValue;
        for (int i = 0; i < 8; i++)
        {
            Mask(i); Format(i);
            int p = Penalty(m, n);
            if (p < bestP) { bestP = p; best = i; }
            Mask(i);
        }
        Mask(best); Format(best);
        return m;
    }

    static int Penalty(bool[,] m, int n)
    {
        int p = 0, dark = 0;
        for (int a = 0; a < 2; a++)
            for (int i = 0; i < n; i++)
            {
                int run = 0; bool prev = false; int hist = 0;
                for (int j = 0; j < n; j++)
                {
                    bool c = a == 0 ? m[i, j] : m[j, i];
                    if (j > 0 && c == prev) { run++; if (run == 5) p += 3; else if (run > 5) p++; }
                    else { run = 1; prev = c; }
                    hist = ((hist << 1) | (c ? 1 : 0)) & 0x7FF;
                    if (j >= 10 && (hist == 0b10111010000 || hist == 0b00001011101)) p += 40;
                    if (a == 0) { if (c) dark++; if (i > 0 && j > 0 && m[i - 1, j] == c && m[i, j - 1] == c && m[i - 1, j - 1] == c) p += 3; }
                }
            }
        return p + (int)(Math.Abs(dark * 20 - n * n * 10) / (double)(n * n)) * 10;
    }
}
