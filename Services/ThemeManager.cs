using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Paynamic.Core;

namespace Paynamic.Services;

/// <summary>
/// Menerapkan tema lewat resource dinamis (Fg, Fill1..3, IslandBg, F.*, W.*, S.*, ...), jadi semua jendela ikut berubah
/// seketika. Liquid Glass adalah lapisan tambahan di atas tema (kecuali minecraft).
/// </summary>
public static class ThemeManager
{
    public sealed class Info
    {
        public double BorderThickness = 1;
        public double RadiusScale = 1;
        /// <summary>Kekakuan dan rasio redaman saat membuka. Menutup selalu tanpa memantul.</summary>
        public double OpenK = 300, OpenZ = 0.82, CloseK = 420;
        public Color DefaultAccent = Colors.White;
        public Color Text = Colors.White;
        public double Shadow = 1;
        public bool Pixel, Light;
        /// <summary>Terang minimum warna aksen supaya terbaca di atas latar tema gelap.</summary>
        public double MinLum = 0.58;
    }

    public static Info Current { get; private set; } = new();

    static readonly int[] SizeTokens = { 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 20, 22, 24, 26, 28, 30, 34, 40, 44 };

    static SolidColorBrush Solid(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    static Color A(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);
    static FontFamily Pay(string name) => new(new Uri("pack://application:,,,/"), "./Fonts/#" + name);

    static Brush Grad(Point a, Point b, params (string color, double at)[] stops)
    {
        var g = new LinearGradientBrush { StartPoint = a, EndPoint = b };
        foreach (var (color, at) in stops) g.GradientStops.Add(new GradientStop(C(color), at));
        g.Freeze();
        return g;
    }

    /// <summary>Warna aksen yang tetap terbaca di atas latar tema: digelapkan di tema terang, dicerahkan di tema gelap.</summary>
    public static Color Readable(Color c)
    {
        double lum = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255, k;
        if (!Current.Light)
        {
            double min = Current.MinLum;
            if (lum >= min) return c;
            k = (min - lum) / (1 - lum);
            byte Up(byte v) => (byte)Math.Round(v + (255 - v) * k);
            return Color.FromRgb(Up(c.R), Up(c.G), Up(c.B));
        }
        k = lum > 0.42 ? 0.42 / lum : 1;
        return Color.FromRgb((byte)(c.R * k), (byte)(c.G * k), (byte)(c.B * k));
    }

    /// <summary>Hitam atau putih, mana yang lebih terbaca di atas warna c.</summary>
    public static Brush On(Color c) => (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) > 140 ? Brushes.Black : Brushes.White;

    /// <summary>Latar tema untuk kartu pratinjau di Pengaturan.</summary>
    public static (Brush Bg, Brush Edge, Color Fg) Preview(string theme) => theme switch
    {
        "aurora" => (AuroraBg(), Solid(C("#40A8FFE8")), Colors.White),
        "kertas" => (PaperBg(), Solid(C("#2A3B2F1E")), C("#FF2A251D")),
        "ios" => (Brushes.Black, Solid(C("#30FFFFFF")), Colors.White),
        "minecraft" => (DirtBrush(), Solid(C("#FFA37B49")), Colors.White),
        "y2k" => (CandyBg(), Solid(C("#B0FFFFFF")), Colors.White),
        _ => (NightBg(), Solid(C("#30FFFFFF")), Colors.White)
    };

    static Brush NightBg() => Grad(new Point(0, 0), new Point(0, 1), ("#FF111116", 0), ("#FF08080B", 1));
    static Brush AuroraBg() => Grad(new Point(0, 0.1), new Point(1, 0.9), ("#FF121433", 0), ("#FF0E2A44", 0.45), ("#FF0B4A48", 1));
    static Brush PaperBg() => Grad(new Point(0, 0), new Point(0, 1), ("#FFFCF9F2", 0), ("#FFF3EDE0", 1));
    static Brush CandyBg() => Grad(new Point(0, 0), new Point(1, 1), ("#FF2A3A8F", 0), ("#FF7B3FD0", 0.55), ("#FFE860B8", 1));

    public static void Apply(AppSettings s)
    {
        var r = Application.Current.Resources;
        var info = new Info();

        var led = LedColors.Get(s.RobotLed);
        info.DefaultAccent = Color.FromRgb(led.r, led.g, led.b);

        Color fg = Colors.White, dim = C("#B0FFFFFF"), faint = C("#66FFFFFF");
        byte f1 = 0x12, f2 = 0x1E, f3 = 0x30;                 // kartu, chip, chip yang disorot
        Color fill = Colors.White;
        Brush bg = NightBg();
        Brush border = Grad(new Point(0, 0), new Point(0, 1), ("#14FFFFFF", 0), ("#2CFFFFFF", 1));
        Brush sheen = Brushes.Transparent;
        double fontScale = 1;
        FontFamily[] fonts = { Pay("PayUI Regular"), Pay("PayUI Medium"), Pay("PayUI SemiBold"), Pay("PayUI Bold"), Pay("PayUI Heavy") };
        FontWeight[] weights = { FontWeights.Normal, FontWeights.Normal, FontWeights.Normal, FontWeights.Normal, FontWeights.Normal };

        switch (s.Theme)
        {
            case "aurora":
                bg = AuroraBg();
                border = Grad(new Point(0, 0), new Point(1, 1), ("#50B7A6FF", 0), ("#18FFFFFF", 0.5), ("#6078FFD8", 1));
                sheen = Grad(new Point(0, 0), new Point(0.7, 1), ("#30A48CFF", 0), ("#00A48CFF", 0.55), ("#2638FFC8", 1));
                dim = C("#C2E6F4FF"); faint = C("#73E6F4FF");
                f1 = 0x16; f2 = 0x24; f3 = 0x38;
                info.OpenK = 260; info.OpenZ = 0.86;
                info.DefaultAccent = C("#FF7CF5D0");
                break;

            case "kertas":
                info.Light = true;
                bg = PaperBg();
                border = Solid(C("#263B2F1E"));
                fg = C("#FF2A251D"); dim = C("#B82A251D"); faint = C("#7A2A251D");
                fill = C("#FF3B2F1E"); f1 = 0x10; f2 = 0x1A; f3 = 0x2A;
                info.OpenK = 320; info.OpenZ = 0.95; info.Shadow = 0.75;
                info.DefaultAccent = C("#FFC2562D");
                break;

            case "ios":
                bg = Brushes.Black;
                border = Solid(C("#1AFFFFFF"));
                info.RadiusScale = 1.2;
                info.OpenK = 250; info.OpenZ = 0.68;        // lebih membal
                info.DefaultAccent = C("#FF0A84FF");
                break;

            case "minecraft":
                fonts = new[] { Pay("PayUI Pixel") };
                fontScale = 0.68;
                dim = C("#FFD9C7A3"); faint = C("#A6D9C7A3");
                fill = C("#FF000000"); f1 = 0x48; f2 = 0x66; f3 = 0x88;
                bg = DirtBrush();
                border = Grad(new Point(0, 0), new Point(1, 1), ("#FFA37B49", 0), ("#FF5A4126", 0.5), ("#FF1E1409", 1));
                info.BorderThickness = 4; info.RadiusScale = 0;
                info.OpenK = 620; info.OpenZ = 1;           // tanpa memantul, terasa seperti blok
                info.DefaultAccent = C("#FF7BD957");
                info.Pixel = true; info.Shadow = 0;
                break;

            case "y2k":
                var v = new FontFamily("Verdana");
                fonts = new[] { v, v, v, v, v };
                weights = new[] { FontWeights.Normal, FontWeights.Normal, FontWeights.Bold, FontWeights.Bold, FontWeights.Bold };
                fontScale = 0.88;
                dim = C("#E0E6EAFF"); faint = C("#99E6EAFF");
                f1 = 0x26; f2 = 0x38; f3 = 0x50;
                bg = CandyBg();
                border = Grad(new Point(0, 0), new Point(1, 1), ("#FFFFFFFF", 0), ("#FF9EB4FF", 0.5), ("#FFFFFFFF", 1));
                sheen = Grad(new Point(0, 0), new Point(0, 1), ("#59FFFFFF", 0), ("#26FFFFFF", 0.47), ("#00FFFFFF", 0.5), ("#00FFFFFF", 1));
                info.BorderThickness = 2; info.RadiusScale = 0.9;
                info.OpenK = 230; info.OpenZ = 0.56;        // sangat membal
                info.DefaultAccent = C("#FFFFB3E2"); info.MinLum = 0.84;
                break;
        }

        // Liquid Glass: kaca tembus pandang + kilap spekuler + bingkai bercahaya
        if (s.LiquidGlass && s.Theme != "minecraft")
        {
            byte alpha = s.GlassLevel switch { 0 => 0x78, 2 => 0xD0, _ => 0xA6 };
            Color tint = s.Theme switch { "kertas" => C("#FFF6F1E6"), "aurora" => C("#FF0F2238"), "y2k" => C("#FF4B3AA8"), _ => C("#FF10121A") };
            if (info.Light) alpha = (byte)Math.Min(0xE4, alpha + 0x30);      // teks gelap butuh kaca yang lebih pekat
            bg = Solid(A(tint, alpha));
            border = Grad(new Point(0, 0), new Point(1, 1),
                ("#99FFFFFF", 0), ("#1AFFFFFF", 0.42), ("#0CFFFFFF", 0.62), ("#70FFFFFF", 1));
            sheen = Grad(new Point(0, 0), new Point(1, 1),
                ("#3AFFFFFF", 0), ("#00FFFFFF", 0.5), ("#14FFFFFF", 1));
            info.BorderThickness = 1.3;
            info.Shadow *= 0.7;
            info.MinLum = Math.Max(info.MinLum, 0.68);
        }

        string[] names = { "Regular", "Medium", "SemiBold", "Bold", "Heavy" };
        for (int i = 0; i < 5; i++)
        {
            r["F." + names[i]] = fonts.Length == 1 ? fonts[0] : fonts[i];
            r["W." + names[i]] = weights[i];
        }
        foreach (int t in SizeTokens) r["S." + t] = Math.Round(t * fontScale * 2) / 2.0;

        info.Text = fg;
        r["Fg"] = Solid(fg);
        r["FgDim"] = Solid(dim);
        r["FgFaint"] = Solid(faint);
        r["Fill1"] = Solid(A(fill, f1));
        r["Fill2"] = Solid(A(fill, f2));
        r["Fill3"] = r["FillSel"] = Solid(A(fill, f3));
        r["FillHover"] = Solid(A(info.Light ? fill : Colors.White, info.Light ? (byte)0x14 : (byte)0x20));
        r["TrackBrush"] = Solid(info.Pixel ? A(Colors.Black, 0x70) : A(fg, 0x2E));
        r["Clear"] = Brushes.Transparent;
        r["SelBg"] = Solid(fg);
        r["SelFg"] = Solid(info.Light ? C("#FFFBF8F1") : C("#FF0B0B0E"));
        r["IslandBg"] = bg;
        r["IslandBorder"] = border;
        r["Sheen"] = sheen;
        foreach (int n in new[] { 8, 10, 12, 14, 16, 22 }) r["R." + n] = new CornerRadius(info.Pixel ? 0 : n);

        Current = info;
    }

    static Brush DirtBrush()
    {
        const int N = 16;
        var px = new byte[N * N * 4];
        var rnd = new Random(42);
        (byte r, byte g, byte b)[] pal =
        {
            (0x3E, 0x2A, 0x1A), (0x35, 0x23, 0x15), (0x4B, 0x33, 0x22), (0x2E, 0x1E, 0x11), (0x46, 0x30, 0x1F), (0x56, 0x4F, 0x48)
        };
        for (int i = 0; i < N * N; i++)
        {
            int k = rnd.Next(100) < 7 ? 5 : rnd.Next(5);
            px[i * 4] = pal[k].b; px[i * 4 + 1] = pal[k].g; px[i * 4 + 2] = pal[k].r; px[i * 4 + 3] = 255;
        }
        var bmp = BitmapSource.Create(N, N, 96, 96, PixelFormats.Bgra32, null, px, N * 4);
        bmp.Freeze();
        var brush = new ImageBrush(bmp)
        {
            TileMode = TileMode.Tile,
            Stretch = Stretch.Fill,
            ViewportUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(0, 0, 48, 48)
        };
        RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.NearestNeighbor);
        brush.Freeze();
        return brush;
    }
}
