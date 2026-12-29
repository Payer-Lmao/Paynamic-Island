using System;
using System.Collections.Generic;
using System.Text;

namespace Paynamic.Core;

public enum Emo
{
    Neutral, Happy, Sleepy, Sleeping, Yawn, Startled, Confused, Copy, Paste, Snap,
    Love, Cat, Uwu, Blush, Squint, Sad, Thinking, Excited, Music, Drink, Angry, Cool
}

public enum HatKind { None, Beanie, Party, Crown, CatEars, Bow, Headphone, Halo, Grad }

/// <summary>Palet LED. Huruf kapital = terang penuh, huruf kecil = setengah. '#'/'+' = warna LED pilihan pengguna.</summary>
public static class Palette
{
    public const int Led = 0, Pink = 1, White = 2, Yellow = 3, Red = 4, Blue = 5, Green = 6;

    public static readonly (byte r, byte g, byte b)[] Defaults =
    {
        (46, 230, 214), (255, 105, 180), (240, 248, 255), (255, 214, 10), (255, 69, 58), (64, 156, 255), (48, 209, 88)
    };

    public static bool Decode(char c, out int slot, out float a)
    {
        a = 1f; slot = 0;
        switch (c)
        {
            case '#': return true;
            case '+': a = .5f; return true;
            case 'P': slot = Pink; return true;
            case 'p': slot = Pink; a = .5f; return true;
            case 'W': slot = White; return true;
            case 'w': slot = White; a = .5f; return true;
            case 'Y': slot = Yellow; return true;
            case 'y': slot = Yellow; a = .5f; return true;
            case 'R': slot = Red; return true;
            case 'r': slot = Red; a = .5f; return true;
            case 'B': slot = Blue; return true;
            case 'b': slot = Blue; a = .5f; return true;
            case 'G': slot = Green; return true;
            case 'g': slot = Green; a = .5f; return true;
            default: a = 0f; return false;
        }
    }

    public static char Half(char c) => c == '#' ? '+' : char.ToLowerInvariant(c);
}

/// <summary>Kanvas piksel 28x16 (mata di baris 0-9, mulut di baris 10-15).</summary>
public sealed class Sprite
{
    public const int W = 28, H = 16;
    public readonly char[] C = new char[W * H];

    public Sprite() { Array.Fill(C, '.'); }

    public char Get(int x, int y) => (x < 0 || y < 0 || x >= W || y >= H) ? '.' : C[y * W + x];

    public Sprite Set(int x, int y, char c)
    {
        if (x >= 0 && y >= 0 && x < W && y < H) C[y * W + x] = c;
        return this;
    }

    public Sprite Rect(int x, int y, int w, int h, char c, bool round = true)
    {
        for (int j = 0; j < h; j++)
            for (int i = 0; i < w; i++)
            {
                bool corner = round && w >= 3 && h >= 3 && (i == 0 || i == w - 1) && (j == 0 || j == h - 1);
                Set(x + i, y + j, corner ? Palette.Half(c) : c);
            }
        return this;
    }

    public Sprite Clear(int x, int y, int w, int h)
    {
        for (int j = 0; j < h; j++) for (int i = 0; i < w; i++) Set(x + i, y + j, '.');
        return this;
    }

    public Sprite HLine(int x, int y, int len, char c)
    {
        for (int i = 0; i < len; i++) Set(x + i, y, c);
        return this;
    }

    /// <summary>'#' = terang penuh, '+' = setengah, lainnya kosong.</summary>
    public Sprite Stamp(string[] shape, int x, int y, char color)
    {
        for (int j = 0; j < shape.Length; j++)
            for (int i = 0; i < shape[j].Length; i++)
            {
                char ch = shape[j][i];
                if (ch == '#') Set(x + i, y + j, color);
                else if (ch == '+') Set(x + i, y + j, Palette.Half(color));
            }
        return this;
    }

    public string Ascii(int rowFrom = 0, int rowTo = H)
    {
        var sb = new StringBuilder();
        for (int y = rowFrom; y < rowTo; y++)
        {
            for (int x = 0; x < W; x++) sb.Append(C[y * W + x]);
            sb.AppendLine();
        }
        return sb.ToString();
    }
}

public sealed class EmotionDef
{
    public Sprite Eyes = new();
    public Sprite Mouth = new();
    public Sprite[] Fx = Array.Empty<Sprite>();
    public int FxPeriodMs = 500;
    public bool Blinkable = true;
    public double GazeScale = 1.0;
    public (double x, double y)? ForcedGaze;
}

public static class Shapes
{
    public static readonly string[] Caret = { "..###..", ".#...#.", "#.....#" };
    public static readonly string[] Cup = { "#.....#", ".#...#.", "..###.." };
    public static readonly string[] Gt = { "#....", ".##..", "...##", ".##..", "#...." };
    public static readonly string[] Lt = { "....#", "..##.", "##...", "..##.", "....#" };
    public static readonly string[] Heart = { ".##.##.", "#######", "#######", ".#####.", "..###..", "...#..." };

    public static readonly string[] MouthSmile = { "#........#", ".#......#.", "..######.." };
    public static readonly string[] MouthBig = { "##########", ".########.", "..######..", "...####..." };
    public static readonly string[] MouthRing = { ".##.", "#..#", "#..#", ".##." };
    public static readonly string[] MouthRingBig = { ".####.", "#....#", "#....#", "#....#", ".####." };
    public static readonly string[] MouthFrown = { "..######..", ".#......#.", "#........#" };
    public static readonly string[] MouthWavy = { ".##..##..##.", "#..##..##..#" };
    public static readonly string[] MouthWavySmall = { ".#..#.", "#.##.#" };
    public static readonly string[] MouthCat = { "#...##...#", ".##....##." };

    public static readonly string[] Z = { "###", ".#.", "###" };
    public static readonly string[] Question = { "###", "..#", ".##", "...", ".#." };
    public static readonly string[] Bang = { "##", "##", "##", "##", "..", "##" };
    public static readonly string[] CopyIcon = { "..####", "..#..#", "####.#", "#..###", "#..#..", "####.." };
    public static readonly string[] PasteIcon = { "..##..", "######", "#....#", "#.##.#", "#....#", "######" };
    public static readonly string[] CameraIcon = { "..###..", "#######", "#.###.#", "#.###.#", "#######" };
    public static readonly string[] Note = { ".###", ".#..", ".#..", "##..", "##.." };
    public static readonly string[] Drop = { ".#.", "###", "###", ".#." };
    public static readonly string[] Spark = { ".#.", "###", ".#." };
    public static readonly string[] Slash = { ".#", "#." };
}

public static class FaceLibrary
{
    const int LX = 7, RX = 20; // pusat mata kiri/kanan (simetris terhadap 13.5)

    static readonly Dictionary<Emo, EmotionDef> Cache = new();
    static readonly Dictionary<HatKind, Sprite> Hats = new();
    static Sprite[]? _talk;

    static Sprite Eyes(Action<Sprite, int, bool> f)
    {
        var s = new Sprite();
        f(s, LX, false);
        f(s, RX, true);
        return s;
    }

    static Sprite Mouth(string[] shape, int y, char color = '#')
    {
        int w = 0; foreach (var r in shape) w = Math.Max(w, r.Length);
        return new Sprite().Stamp(shape, 14 - w / 2, y, color);
    }

    static void Eye(Sprite s, int cx, string[] shape, int y, char color)
        => s.Stamp(shape, cx - shape[0].Length / 2, y, color);

    public static EmotionDef Get(Emo e)
    {
        if (!Cache.TryGetValue(e, out var d)) Cache[e] = d = Build(e);
        return d;
    }

    public static Sprite[] TalkMouths => _talk ??= new[]
    {
        Mouth(new[] { "####" }, 13),
        Mouth(Shapes.MouthRing, 11),
        Mouth(new[] { "......", "######", "######", ".####." }, 11),
        Mouth(Shapes.MouthRing, 12),
    };

    static EmotionDef Build(Emo e)
    {
        var d = new EmotionDef();
        switch (e)
        {
            case Emo.Neutral:
                d.Eyes = Eyes((s, cx, r) => s.Rect(cx - 2, 1, 5, 8, '#'));
                d.Mouth = new Sprite().Rect(11, 12, 6, 2, '#', false);
                break;

            case Emo.Happy:
                d.Eyes = Eyes((s, cx, r) => Eye(s, cx, Shapes.Caret, 3, '#'));
                d.Mouth = Mouth(Shapes.MouthSmile, 11);
                d.Blinkable = false;
                break;

            case Emo.Sleepy:
                d.Eyes = Eyes((s, cx, r) => { s.Rect(cx - 2, 4, 5, 3, '#', false); s.HLine(cx - 2, 3, 5, '+'); });
                d.Mouth = new Sprite().Rect(12, 13, 4, 1, '+', false);
                d.Blinkable = false; d.GazeScale = 0.3;
                break;

            case Emo.Sleeping:
                d.Eyes = Eyes((s, cx, r) => { s.HLine(cx - 3, 5, 7, '#'); s.HLine(cx - 3, 6, 7, '+'); });
                d.Mouth = new Sprite().Rect(13, 12, 2, 2, '+', false);
                d.Blinkable = false; d.GazeScale = 0;
                d.FxPeriodMs = 650;
                d.Fx = new[]
                {
                    new Sprite().Stamp(Shapes.Z, 22, 2, 'w'),
                    new Sprite().Stamp(Shapes.Z, 22, 2, 'W').Stamp(Shapes.Z, 25, 0, 'w'),
                    new Sprite().Stamp(Shapes.Z, 22, 2, 'w').Stamp(Shapes.Z, 25, 0, 'W'),
                    new Sprite().Stamp(Shapes.Z, 25, 0, 'w'),
                };
                break;

            case Emo.Yawn:
                d.Eyes = Eyes((s, cx, r) => { s.HLine(cx - 3, 5, 7, '#'); s.HLine(cx - 3, 6, 7, '+'); });
                d.Mouth = Mouth(Shapes.MouthRingBig, 10);
                d.Blinkable = false; d.GazeScale = 0;
                break;

            case Emo.Startled:
                d.Eyes = Eyes((s, cx, r) => { s.Rect(cx - 3, 0, 7, 9, '#'); s.Clear(cx - 1, 3, 3, 3); });
                d.Mouth = Mouth(Shapes.MouthRing, 11);
                d.Blinkable = false; d.GazeScale = 0.2;
                d.Fx = new[] { new Sprite().Stamp(Shapes.Bang, 25, 0, 'Y') };
                break;

            case Emo.Confused:
                d.Eyes = Eyes((s, cx, r) =>
                {
                    if (!r) s.Rect(cx - 1, 3, 3, 3, '#');
                    else { s.Rect(cx - 3, 0, 7, 9, '#'); s.Clear(cx - 1, 3, 3, 3); }
                });
                d.Mouth = Mouth(Shapes.MouthWavy, 12);
                d.GazeScale = 0.3; d.FxPeriodMs = 450;
                d.Fx = new[]
                {
                    new Sprite().Stamp(Shapes.Question, 25, 0, 'W'),
                    new Sprite().Stamp(Shapes.Question, 25, 1, 'W'),
                };
                break;

            case Emo.Copy:
                d.Eyes = Eyes((s, cx, r) => s.Rect(cx - 2, 2, 5, 6, '#'));
                d.Mouth = new Sprite().Rect(12, 12, 4, 2, '#', false);
                d.ForcedGaze = (2.0, -0.4);
                d.Fx = new[] { new Sprite().Stamp(Shapes.CopyIcon, 21, 10, 'W') };
                break;

            case Emo.Paste:
                d.Eyes = Eyes((s, cx, r) => s.Rect(cx - 2, 2, 5, 6, '#'));
                d.Mouth = Mouth(Shapes.MouthRing, 11);
                d.ForcedGaze = (0, 1.0);
                d.Fx = new[] { new Sprite().Stamp(Shapes.PasteIcon, 21, 10, 'W') };
                break;

            case Emo.Snap:
                d.Eyes = Eyes((s, cx, r) =>
                {
                    if (!r) Eye(s, cx, Shapes.Gt, 2, '#');
                    else s.Rect(cx - 2, 1, 5, 8, '#');
                });
                d.Mouth = Mouth(Shapes.MouthSmile, 11);
                d.Blinkable = false;
                d.Fx = new[] { new Sprite().Stamp(Shapes.CameraIcon, 20, 10, 'W') };
                break;

            case Emo.Love:
                d.Eyes = Eyes((s, cx, r) => Eye(s, cx, Shapes.Heart, 2, 'P'));
                d.Mouth = Mouth(Shapes.MouthSmile, 11);
                d.Blinkable = false; d.GazeScale = 0.5;
                break;

            case Emo.Cat:
                d.Eyes = Eyes((s, cx, r) => Eye(s, cx, Shapes.Caret, 3, '#'));
                d.Mouth = Mouth(Shapes.MouthCat, 12);
                d.Blinkable = false;
                d.Fx = new[]
                {
                    new Sprite()
                        .HLine(0, 8, 4, 'w').HLine(0, 10, 4, 'w').HLine(1, 9, 2, 'w')
                        .HLine(24, 8, 4, 'w').HLine(24, 10, 4, 'w').HLine(25, 9, 2, 'w')
                };
                break;

            case Emo.Uwu:
                d.Eyes = Eyes((s, cx, r) => Eye(s, cx, Shapes.Cup, 4, '#'));
                d.Mouth = Mouth(Shapes.MouthCat, 12);
                d.Blinkable = false;
                d.Fx = new[]
                {
                    new Sprite().HLine(2, 9, 3, 'P').HLine(23, 9, 3, 'P')
                };
                break;

            case Emo.Blush:
                d.Eyes = Eyes((s, cx, r) => Eye(s, cx, r ? Shapes.Lt : Shapes.Gt, 2, '#'));
                d.Mouth = Mouth(Shapes.MouthWavySmall, 12);
                d.Blinkable = false; d.GazeScale = 0;
                {
                    var fx = new Sprite();
                    foreach (int x in new[] { 2, 5, 8, 17, 20, 23 }) fx.Stamp(Shapes.Slash, x, 8, 'P');
                    d.Fx = new[] { fx };
                }
                break;

            case Emo.Squint:
                d.Eyes = Eyes((s, cx, r) => Eye(s, cx, r ? Shapes.Lt : Shapes.Gt, 2, '#'));
                d.Mouth = Mouth(Shapes.MouthBig, 11);
                d.Blinkable = false; d.GazeScale = 0;
                break;

            case Emo.Sad:
                d.Eyes = Eyes((s, cx, r) => { s.Rect(cx - 2, 3, 5, 6, '#'); s.HLine(cx - 2, 2, 5, '+'); });
                d.Mouth = Mouth(Shapes.MouthFrown, 12);
                d.GazeScale = 0.4; d.FxPeriodMs = 700;
                d.Fx = new[]
                {
                    new Sprite().Rect(22, 9, 2, 2, 'B', false),
                    new Sprite().Rect(22, 10, 2, 2, 'b', false),
                };
                break;

            case Emo.Thinking:
                d.Eyes = Eyes((s, cx, r) => s.Rect(cx - 2, 1, 5, 7, '#'));
                d.Mouth = new Sprite().Rect(12, 13, 4, 1, '#', false);
                d.ForcedGaze = (2.0, -1.0); d.FxPeriodMs = 420;
                d.Fx = new[]
                {
                    new Sprite().Set(20, 13, 'W'),
                    new Sprite().Set(20, 13, 'W').Set(23, 13, 'W'),
                    new Sprite().Set(20, 13, 'W').Set(23, 13, 'W').Set(26, 13, 'W'),
                    new Sprite(),
                };
                break;

            case Emo.Excited:
                d.Eyes = Eyes((s, cx, r) => s.Rect(cx - 2, 0, 5, 9, '#'));
                d.Mouth = Mouth(Shapes.MouthBig, 11);
                d.FxPeriodMs = 320; d.GazeScale = 0.5;
                d.Fx = new[]
                {
                    new Sprite().Stamp(Shapes.Spark, 0, 0, 'Y').Stamp(Shapes.Spark, 25, 3, 'y'),
                    new Sprite().Stamp(Shapes.Spark, 0, 1, 'y').Stamp(Shapes.Spark, 25, 2, 'Y'),
                };
                break;

            case Emo.Music:
                d.Eyes = Eyes((s, cx, r) => Eye(s, cx, Shapes.Caret, 3, '#'));
                d.Mouth = Mouth(Shapes.MouthSmile, 11);
                d.Blinkable = false; d.FxPeriodMs = 450;
                d.Fx = new[]
                {
                    new Sprite().Stamp(Shapes.Note, 24, 0, 'B'),
                    new Sprite().Stamp(Shapes.Note, 24, 1, 'B'),
                };
                break;

            case Emo.Drink:
                d.Eyes = Eyes((s, cx, r) => Eye(s, cx, Shapes.Caret, 3, '#'));
                d.Mouth = Mouth(Shapes.MouthRing, 11);
                d.Blinkable = false; d.FxPeriodMs = 500;
                d.Fx = new[]
                {
                    new Sprite().Stamp(Shapes.Drop, 24, 0, 'B'),
                    new Sprite().Stamp(Shapes.Drop, 24, 1, 'B'),
                };
                break;

            case Emo.Angry:
                d.Eyes = Eyes((s, cx, r) =>
                {
                    s.Rect(cx - 2, 2, 5, 7, '#');
                    for (int i = 0; i < 5; i++) s.Clear(cx - 2 + i, 1, 1, r ? 4 - i : i);   // alis menukik ke tengah
                });
                d.Mouth = Mouth(Shapes.MouthFrown, 12);
                d.GazeScale = 0.4; d.FxPeriodMs = 260;
                d.Fx = new[]
                {
                    new Sprite().Set(24, 0, 'R').Set(26, 0, 'R').Set(24, 2, 'R').Set(26, 2, 'R').Set(25, 1, 'r'),
                    new Sprite().Set(24, 0, 'r').Set(26, 0, 'r').Set(24, 2, 'r').Set(26, 2, 'r').Set(25, 1, 'R'),
                };
                break;

            case Emo.Cool:
                d.Eyes = new Sprite().HLine(2, 2, 24, 'W').Rect(3, 3, 9, 4, 'W', false).Rect(16, 3, 9, 4, 'W', false)
                                     .Clear(3, 6, 1, 1).Clear(11, 6, 1, 1).Clear(16, 6, 1, 1).Clear(24, 6, 1, 1);
                d.Mouth = new Sprite().HLine(11, 13, 5, '#').Set(16, 12, '#');
                d.Blinkable = false; d.GazeScale = 0.2;
                break;
        }
        return d;
    }

    // ---- Kosmetik (baris 0-5 di atas muka) ----
    public static Sprite? GetHat(HatKind k)
    {
        if (k == HatKind.None) return null;
        if (Hats.TryGetValue(k, out var s)) return s;
        s = new Sprite();
        switch (k)
        {
            case HatKind.Beanie:
                s.Rect(13, 0, 2, 1, 'W', false).Rect(12, 1, 4, 1, 'W', false)
                 .Rect(9, 2, 10, 1, 'R', false).Rect(7, 3, 14, 1, 'R', false)
                 .Rect(5, 4, 18, 1, 'R', false).Rect(4, 5, 20, 1, 'r', false);
                break;
            case HatKind.Party:
                s.Set(13, 0, 'Y').Set(14, 0, 'Y')
                 .Rect(13, 1, 2, 1, 'P', false).Rect(12, 2, 4, 1, 'P', false)
                 .Rect(11, 3, 6, 1, 'P', false).Rect(10, 4, 8, 1, 'P', false).Rect(9, 5, 10, 1, 'P', false)
                 .Set(13, 3, 'Y').Set(12, 4, 'Y').Set(15, 4, 'Y').Set(11, 5, 'Y').Set(14, 5, 'Y').Set(17, 5, 'Y');
                break;
            case HatKind.Crown:
                s.Set(7, 1, 'Y').Set(13, 1, 'Y').Set(14, 1, 'Y').Set(20, 1, 'Y')
                 .Rect(7, 2, 2, 1, 'Y', false).Rect(12, 2, 4, 1, 'Y', false).Rect(19, 2, 2, 1, 'Y', false)
                 .Rect(7, 3, 14, 1, 'Y', false).Rect(7, 4, 14, 1, 'Y', false).Rect(7, 5, 14, 1, 'y', false)
                 .Set(10, 4, 'R').Set(13, 4, 'P').Set(14, 4, 'P').Set(17, 4, 'R');
                break;
            case HatKind.CatEars:
                s.Set(4, 0, 'W').Rect(4, 1, 2, 1, 'W', false).Rect(3, 2, 4, 1, 'W', false)
                 .Rect(3, 3, 5, 1, 'W', false).Rect(3, 4, 6, 1, 'W', false).Rect(3, 5, 6, 1, 'w', false)
                 .Set(4, 3, 'P').Set(5, 4, 'P');
                foreach (var (x, y, c) in Mirror(s, 3, 9)) s.Set(x, y, c);
                break;
            case HatKind.Bow:
                s.Stamp(new[] { "##...##", "#######", "##...##" }, 19, 2, 'P').Set(22, 3, 'R');
                break;
            case HatKind.Headphone:
                s.HLine(8, 0, 12, 'W').HLine(6, 1, 3, 'W').HLine(19, 1, 3, 'W').Rect(4, 2, 2, 2, 'W', false).Rect(22, 2, 2, 2, 'W', false)
                 .Rect(2, 3, 3, 3, 'P', false).Rect(23, 3, 3, 3, 'P', false);
                break;
            case HatKind.Halo:
                s.HLine(10, 0, 8, 'Y').Rect(8, 1, 2, 1, 'Y', false).Rect(18, 1, 2, 1, 'Y', false).HLine(10, 2, 8, 'y');
                break;
            case HatKind.Grad:
                s.HLine(12, 0, 4, 'B').HLine(8, 1, 12, 'B').HLine(5, 2, 18, 'B').HLine(9, 3, 10, 'B').HLine(9, 4, 10, 'b').HLine(9, 5, 10, 'b')
                 .Set(22, 3, 'Y').Set(22, 4, 'Y').Set(22, 5, 'y');
                break;
        }
        Hats[k] = s;
        return s;
    }

    static IEnumerable<(int x, int y, char c)> Mirror(Sprite s, int xFrom, int xTo)
    {
        var list = new List<(int, int, char)>();
        for (int y = 0; y < 6; y++)
            for (int x = xFrom; x <= xTo; x++)
            {
                char c = s.Get(x, y);
                if (c != '.') list.Add((Sprite.W - 1 - x, y, c));
            }
        return list;
    }

    public static Sprite GlassesFrame()
    {
        var s = new Sprite();
        foreach (int cx in new[] { LX, RX })
        {
            int x0 = cx - 4, x1 = cx + 4;
            for (int x = x0; x <= x1; x++) { s.Set(x, 0, 'w'); s.Set(x, 9, 'w'); }
            for (int y = 0; y <= 9; y++) { s.Set(x0, y, 'w'); s.Set(x1, y, 'w'); }
        }
        s.HLine(12, 4, 4, 'w').HLine(0, 4, 3, 'w').HLine(25, 4, 3, 'w');
        return s;
    }

    public static bool TryParse(string name, out Emo emo)
    {
        emo = Emo.Neutral;
        switch ((name ?? "").Trim().ToLowerInvariant())
        {
            case "neutral": case "normal": case "biasa": emo = Emo.Neutral; return true;
            case "happy": case "senang": case "senyum": case "smile": emo = Emo.Happy; return true;
            case "sleepy": case "ngantuk": emo = Emo.Sleepy; return true;
            case "sleep": case "sleeping": case "tidur": emo = Emo.Sleeping; return true;
            case "yawn": case "menguap": emo = Emo.Yawn; return true;
            case "startled": case "surprised": case "kaget": emo = Emo.Startled; return true;
            case "confused": case "bingung": emo = Emo.Confused; return true;
            case "copy": emo = Emo.Copy; return true;
            case "paste": emo = Emo.Paste; return true;
            case "snap": case "wink": case "foto": emo = Emo.Snap; return true;
            case "love": case "cinta": case "heart": emo = Emo.Love; return true;
            case "cat": case "kucing": case "meow": emo = Emo.Cat; return true;
            case "uwu": emo = Emo.Uwu; return true;
            case "blush": case "malu": case ">///<": emo = Emo.Blush; return true;
            case "squint": case "><": case "> <": case "lucu": emo = Emo.Squint; return true;
            case "sad": case "sedih": emo = Emo.Sad; return true;
            case "thinking": case "mikir": case "think": emo = Emo.Thinking; return true;
            case "excited": case "semangat": case "wow": emo = Emo.Excited; return true;
            case "music": case "musik": case "joget": emo = Emo.Music; return true;
            case "drink": case "minum": emo = Emo.Drink; return true;
            case "angry": case "marah": case "galak": emo = Emo.Angry; return true;
            case "cool": case "keren": case "santuy": emo = Emo.Cool; return true;
        }
        return false;
    }
}

/// <summary>State muka: transisi crossfade, tatapan, kedip, bicara, kilatan kamera. Hasil akhir berupa array warna per LED.</summary>
public sealed class FaceState
{
    public const int Cols = Sprite.W, Rows = Sprite.H, HatRows = 6, TotalRows = Rows + HatRows;

    public readonly float[] R = new float[Cols * TotalRows];
    public readonly float[] G = new float[Cols * TotalRows];
    public readonly float[] B = new float[Cols * TotalRows];
    public readonly float[] A = new float[Cols * TotalRows];

    readonly float[] _pr = new float[Cols * TotalRows], _pg = new float[Cols * TotalRows],
                     _pb = new float[Cols * TotalRows], _pa = new float[Cols * TotalRows];

    public (byte r, byte g, byte b) Led = Palette.Defaults[0];
    public HatKind Hat = HatKind.None;
    public bool Glasses;

    public Emo Current { get; private set; } = Emo.Neutral;
    Emo _prev = Emo.Neutral;
    double _blend = 1, _gx, _gy, _tgx, _tgy, _blinkT = 1, _talkPhase, _flash, _clock;
    bool _talking, _dirty = true;
    int _lastFx = -1;

    /// <summary>Interval timer yang disarankan (ms) agar CPU tetap hemat.</summary>
    public double SuggestedIntervalMs { get; private set; } = 250;

    public void Set(Emo e)
    {
        if (e == Current) return;
        _prev = Current; Current = e; _blend = 0; _dirty = true; _lastFx = -1;
    }

    public void Blink() { if (_blinkT >= 1) _blinkT = 0; }
    public void LookAt(double gx, double gy) { _tgx = Math.Clamp(gx, -3, 3); _tgy = Math.Clamp(gy, -1.5, 1.5); }
    public void SetTalking(bool on) { _talking = on; _dirty = true; }
    public void Flash() { _flash = 1; }
    public void Touch() { _dirty = true; }

    static (byte r, byte g, byte b) Col(int slot, (byte r, byte g, byte b) led) => slot == 0 ? led : Palette.Defaults[slot];

    /// <summary>Maju sebesar dt detik. Mengembalikan true jika tampilan berubah dan perlu digambar ulang.</summary>
    public bool Update(double dt)
    {
        _clock += dt;
        var def = FaceLibrary.Get(Current);
        bool anim = false;

        if (_blend < 1) { _blend = Math.Min(1, _blend + dt / 0.16); anim = true; }

        double tx = def.ForcedGaze?.x ?? _tgx * def.GazeScale;
        double ty = def.ForcedGaze?.y ?? _tgy * def.GazeScale;
        if (Glasses) tx = Math.Clamp(tx, -1.5, 1.5);
        double k = 1 - Math.Exp(-dt * 12);
        if (Math.Abs(tx - _gx) > 0.004 || Math.Abs(ty - _gy) > 0.004)
        {
            _gx += (tx - _gx) * k; _gy += (ty - _gy) * k; anim = true;
        }
        else if (_gx != tx || _gy != ty) { _gx = tx; _gy = ty; _dirty = true; }

        if (_blinkT < 1) { _blinkT = Math.Min(1, _blinkT + dt / 0.18); anim = true; }
        if (_talking) { _talkPhase += dt * 8; anim = true; }
        if (_flash > 0) { _flash = Math.Max(0, _flash - dt * 4.5); anim = true; }

        int fxIdx = def.Fx.Length > 1 ? (int)(_clock * 1000 / def.FxPeriodMs) % def.Fx.Length : 0;
        if (fxIdx != _lastFx) { _lastFx = fxIdx; _dirty = true; }

        SuggestedIntervalMs = anim ? 33 : (def.Fx.Length > 1 ? 120 : 250);

        if (!anim && !_dirty) return false;
        _dirty = false;

        double c = def.Blinkable ? Math.Sin(Math.PI * _blinkT) : 0;
        Render(def, FaceLibrary.Get(_prev), c, fxIdx);
        return true;
    }

    void Acc(Sprite s, double sx, double sy, double w, int dst)
    {
        int x0 = (int)Math.Floor(sx), y0 = (int)Math.Floor(sy);
        double fx = sx - x0, fy = sy - y0;
        for (int j = 0; j < 2; j++)
            for (int i = 0; i < 2; i++)
            {
                double wc = (i == 0 ? 1 - fx : fx) * (j == 0 ? 1 - fy : fy);
                if (wc < 0.01) continue;
                if (!Palette.Decode(s.Get(x0 + i, y0 + j), out int slot, out float a)) continue;
                double ww = w * wc * a;
                var col = Col(slot, Led);
                _pr[dst] += (float)(col.r * ww); _pg[dst] += (float)(col.g * ww); _pb[dst] += (float)(col.b * ww);
                _pa[dst] += (float)ww;
            }
    }

    void Over(char ch, int dst)
    {
        if (!Palette.Decode(ch, out int slot, out float a)) return;
        var col = Col(slot, Led);
        _pr[dst] = col.r * a; _pg[dst] = col.g * a; _pb[dst] = col.b * a; _pa[dst] = a;
    }

    void Render(EmotionDef cur, EmotionDef prev, double closing, int fxIdx)
    {
        Array.Clear(_pr); Array.Clear(_pg); Array.Clear(_pb); Array.Clear(_pa);

        // kosmetik
        var hat = FaceLibrary.GetHat(Hat);
        if (hat != null)
            for (int y = 0; y < HatRows; y++)
                for (int x = 0; x < Cols; x++) Over(hat.Get(x, y), y * Cols + x);

        double halfH = 5.5 + (0.9 - 5.5) * closing;
        Sprite[] talk = FaceLibrary.TalkMouths;
        Sprite mouthCur = (_talking && Current != Emo.Sleeping) ? talk[(int)_talkPhase % talk.Length] : cur.Mouth;
        double b = _blend;

        for (int y = 0; y < Rows; y++)
            for (int x = 0; x < Cols; x++)
            {
                int dst = (y + HatRows) * Cols + x;
                if (y < 10)
                {
                    double m = Math.Clamp(halfH - Math.Abs(y - 4.5) + 0.5, 0, 1);
                    if (m <= 0) continue;
                    if (b < 1) Acc(prev.Eyes, x - _gx, y - _gy, (1 - b) * m, dst);
                    Acc(cur.Eyes, x - _gx, y - _gy, b * m, dst);
                }
                else
                {
                    double mx = x - _gx * 0.25, my = y - _gy * 0.2;
                    if (b < 1) Acc(prev.Mouth, mx, my, 1 - b, dst);
                    Acc(mouthCur, mx, my, b, dst);
                }
            }

        if (cur.Fx.Length > 0)
        {
            var fx = cur.Fx[Math.Min(fxIdx, cur.Fx.Length - 1)];
            for (int y = 0; y < Rows; y++)
                for (int x = 0; x < Cols; x++) Over(fx.Get(x, y), (y + HatRows) * Cols + x);
        }

        if (Glasses)
        {
            var gl = FaceLibrary.GlassesFrame();
            for (int y = 0; y < Rows; y++)
                for (int x = 0; x < Cols; x++) { var ch = gl.Get(x, y); if (ch != '.') Over(ch, (y + HatRows) * Cols + x); }
        }

        for (int i = 0; i < A.Length; i++)
        {
            float pa = _pa[i];
            if (pa <= 0.001f) { A[i] = 0; continue; }
            float a = Math.Min(1f, pa);
            float r = _pr[i] / pa, g = _pg[i] / pa, bl = _pb[i] / pa;
            if (_flash > 0 && i >= HatRows * Cols)
            {
                float f = (float)_flash * 0.9f;
                r += (255 - r) * f; g += (255 - g) * f; bl += (255 - bl) * f; a = Math.Max(a, f);
            }
            R[i] = r; G[i] = g; B[i] = bl; A[i] = a;
        }
        if (_flash > 0)
            for (int i = HatRows * Cols; i < A.Length; i++)
                if (A[i] <= 0.001f) { float f = (float)_flash * 0.9f; R[i] = G[i] = B[i] = 255; A[i] = f; }
    }

    /// <summary>Untuk pengujian: gambar frame sebagai teks.</summary>
    public string Ascii(bool withHat = false)
    {
        var sb = new StringBuilder();
        for (int y = withHat ? 0 : HatRows; y < TotalRows; y++)
        {
            for (int x = 0; x < Cols; x++)
            {
                float a = A[y * Cols + x];
                sb.Append(a > 0.66f ? '#' : a > 0.25f ? '+' : '.');
            }
            sb.AppendLine();
        }
        return sb.ToString();
    }
}
