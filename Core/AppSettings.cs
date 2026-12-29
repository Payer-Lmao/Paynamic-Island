using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Paynamic.Core;

public sealed record City(string Name, string Country, double Lat, double Lon, string Tz, string Method);

public static class Cities
{
    static City Id(string n, double la, double lo, string tz = "Asia/Jakarta") => new(n, "Indonesia", la, lo, tz, "kemenag");
    static City W(string n, string c, double la, double lo, string tz, string m) => new(n, c, la, lo, tz, m);

    public static readonly City[] All =
    {
        Id("Jakarta", -6.2088, 106.8456), Id("Bekasi", -6.2383, 106.9756), Id("Depok", -6.4025, 106.7942),
        Id("Tangerang", -6.1783, 106.6319), Id("Bogor", -6.5950, 106.8166), Id("Bandung", -6.9175, 107.6191),
        Id("Semarang", -6.9667, 110.4167), Id("Yogyakarta", -7.7956, 110.3695), Id("Surabaya", -7.2575, 112.7521),
        Id("Malang", -7.9666, 112.6326), Id("Denpasar", -8.6705, 115.2126, "Asia/Makassar"), Id("Medan", 3.5952, 98.6722),
        Id("Banda Aceh", 5.5483, 95.3238), Id("Padang", -0.9471, 100.4172), Id("Pekanbaru", 0.5071, 101.4478),
        Id("Batam", 1.0456, 104.0305), Id("Palembang", -2.9761, 104.7754), Id("Bandar Lampung", -5.4294, 105.2610),
        Id("Pontianak", -0.0263, 109.3425), Id("Banjarmasin", -3.3194, 114.5908, "Asia/Makassar"),
        Id("Balikpapan", -1.2379, 116.8529, "Asia/Makassar"), Id("Makassar", -5.1477, 119.4327, "Asia/Makassar"),
        Id("Manado", 1.4748, 124.8421, "Asia/Makassar"), Id("Jayapura", -2.5337, 140.7181, "Asia/Jayapura"),

        W("Makkah", "Arab Saudi", 21.4225, 39.8262, "Asia/Riyadh", "makkah"), W("Madinah", "Arab Saudi", 24.4672, 39.6111, "Asia/Riyadh", "makkah"),
        W("Riyadh", "Arab Saudi", 24.7136, 46.6753, "Asia/Riyadh", "makkah"), W("Dubai", "UEA", 25.2048, 55.2708, "Asia/Dubai", "mwl"),
        W("Doha", "Qatar", 25.2854, 51.5310, "Asia/Qatar", "makkah"), W("Istanbul", "Turki", 41.0082, 28.9784, "Europe/Istanbul", "diyanet"),
        W("Kairo", "Mesir", 30.0444, 31.2357, "Africa/Cairo", "egypt"), W("Casablanca", "Maroko", 33.5731, -7.5898, "Africa/Casablanca", "mwl"),
        W("Lagos", "Nigeria", 6.5244, 3.3792, "Africa/Lagos", "mwl"), W("Nairobi", "Kenya", -1.2921, 36.8219, "Africa/Nairobi", "mwl"),
        W("Johannesburg", "Afrika Selatan", -26.2041, 28.0473, "Africa/Johannesburg", "mwl"), W("Teheran", "Iran", 35.6892, 51.3890, "Asia/Tehran", "tehran"),
        W("Karachi", "Pakistan", 24.8607, 67.0011, "Asia/Karachi", "karachi"), W("Delhi", "India", 28.6139, 77.2090, "Asia/Kolkata", "karachi"),
        W("Dhaka", "Bangladesh", 23.8103, 90.4125, "Asia/Dhaka", "karachi"), W("Kuala Lumpur", "Malaysia", 3.1390, 101.6869, "Asia/Kuala_Lumpur", "jakim"),
        W("Singapura", "Singapura", 1.3521, 103.8198, "Asia/Singapore", "muis"), W("Bandar Seri Begawan", "Brunei", 4.9031, 114.9398, "Asia/Brunei", "kemenag"),
        W("Bangkok", "Thailand", 13.7563, 100.5018, "Asia/Bangkok", "mwl"), W("Manila", "Filipina", 14.5995, 120.9842, "Asia/Manila", "mwl"),
        W("Tokyo", "Jepang", 35.6762, 139.6503, "Asia/Tokyo", "mwl"), W("Seoul", "Korea Selatan", 37.5665, 126.9780, "Asia/Seoul", "mwl"),
        W("Beijing", "Tiongkok", 39.9042, 116.4074, "Asia/Shanghai", "mwl"), W("Hong Kong", "Hong Kong", 22.3193, 114.1694, "Asia/Hong_Kong", "mwl"),
        W("Sydney", "Australia", -33.8688, 151.2093, "Australia/Sydney", "mwl"), W("Melbourne", "Australia", -37.8136, 144.9631, "Australia/Melbourne", "mwl"),
        W("London", "Inggris", 51.5074, -0.1278, "Europe/London", "mwl"), W("Paris", "Prancis", 48.8566, 2.3522, "Europe/Paris", "mwl"),
        W("Berlin", "Jerman", 52.5200, 13.4050, "Europe/Berlin", "mwl"), W("Amsterdam", "Belanda", 52.3676, 4.9041, "Europe/Amsterdam", "mwl"),
        W("Moskow", "Rusia", 55.7558, 37.6173, "Europe/Moscow", "mwl"), W("New York", "AS", 40.7128, -74.0060, "America/New_York", "isna"),
        W("Toronto", "Kanada", 43.6532, -79.3832, "America/Toronto", "isna"), W("Los Angeles", "AS", 34.0522, -118.2437, "America/Los_Angeles", "isna"),
    };

    public static City Find(string name)
    {
        foreach (var c in All) if (c.Name == name) return c;
        return All[1];
    }

    /// <summary>Kota terdekat dari sebuah koordinat (dipakai untuk memilih metode sholat saat memakai lokasi).</summary>
    public static (City City, double Km) Nearest(double lat, double lon)
    {
        City best = All[0]; double bestD = double.MaxValue;
        foreach (var c in All)
        {
            double r = Math.PI / 180, dLat = (c.Lat - lat) * r, dLon = (c.Lon - lon) * r;
            double h = Math.Pow(Math.Sin(dLat / 2), 2) + Math.Cos(lat * r) * Math.Cos(c.Lat * r) * Math.Pow(Math.Sin(dLon / 2), 2);
            double d = 12742 * Math.Asin(Math.Min(1, Math.Sqrt(h)));
            if (d < bestD) { bestD = d; best = c; }
        }
        return (best, bestD);
    }

    /// <summary>Offset UTC kota pada tanggal tertentu (jam). Jatuh ke zona waktu PC kalau id tidak dikenal.</summary>
    public static double OffsetHours(string tz, DateTime date)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(tz).GetUtcOffset(date).TotalHours; }
        catch
        {
            // Windows lama tanpa data zona waktu IANA: kota tanpa jam musim panas tetap pasti benar
            return tz switch
            {
                "Asia/Jakarta" or "Asia/Bangkok" => 7, "Asia/Makassar" or "Asia/Singapore" or "Asia/Kuala_Lumpur" or "Asia/Brunei" or "Asia/Manila" or "Asia/Shanghai" or "Asia/Hong_Kong" => 8,
                "Asia/Jayapura" or "Asia/Tokyo" or "Asia/Seoul" => 9, "Asia/Riyadh" or "Asia/Qatar" or "Europe/Istanbul" or "Europe/Moscow" or "Africa/Nairobi" => 3,
                "Asia/Dubai" => 4, "Asia/Karachi" => 5, "Asia/Kolkata" => 5.5, "Asia/Dhaka" => 6, "Asia/Tehran" => 3.5, "Africa/Lagos" => 1, "Africa/Johannesburg" => 2,
                _ => TimeZoneInfo.Local.GetUtcOffset(date).TotalHours
            };
        }
    }
}

public static class LedColors
{
    public static readonly (string Key, string Label, byte R, byte G, byte B)[] All =
    {
        ("cyan", "Cyan", 46, 230, 214), ("pink", "Pink", 255, 120, 190), ("green", "Hijau", 80, 235, 120),
        ("amber", "Amber", 255, 184, 48), ("white", "Putih", 235, 245, 255), ("violet", "Ungu", 170, 130, 255),
    };

    public static (byte r, byte g, byte b) Get(string key)
    {
        foreach (var c in All) if (c.Key == key) return (c.R, c.G, c.B);
        return (All[0].R, All[0].G, All[0].B);
    }
}

public sealed class AppSettings
{
    // ---- umum / tampilan ----
    public string Theme { get; set; } = "normal";      // normal | aurora | kertas | ios | minecraft | y2k
    public string Accent { get; set; } = "auto";       // auto = ikut sampul lagu, atau kunci LedColors
    public bool LiquidGlass { get; set; } = false;
    public int GlassLevel { get; set; } = 1;
    public bool NotchMode { get; set; } = false;       // false = melayang (floating), true = menempel (notch)
    public int NotchScale { get; set; } = 1;           // versi lama: 0 kecil, 1 sedang, 2 besar
    public int ScalePct { get; set; } = 0;             // 80..125 persen, 0 = pindahkan dari NotchScale
    public int OffsetY { get; set; } = 0;              // geser pulau ke bawah (piksel)
    public string Monitor { get; set; } = "primary";   // primary | cursor | nama layar
    public int HoverDelayMs { get; set; } = 90;        // jeda sebelum terbuka saat disentuh kursor; -1 = klik untuk membuka
    public bool ShrinkIdle { get; set; } = false;      // mengecil saat sepi
    public string Fullscreen { get; set; } = "hide";   // hide | music
    public bool DoNotDisturb { get; set; } = false;    // tahan notifikasi yang tidak penting
    public bool ShowClock { get; set; } = true;
    public bool BatterySaver { get; set; } = false;
    public List<string> PageOrder { get; set; } = new() { "music", "today", "timer", "prayer", "widgets", "shelf", "tools", "robot", "notes" };
    public List<string> PageHidden { get; set; } = new();
    public List<string> Widgets { get; set; } = new() { "weather", "prayer", "focus" };

    // ---- musik ----
    public bool ShowLyrics { get; set; } = true;
    public bool LyricEffects { get; set; } = true;
    public bool WheelVolume { get; set; } = true;       // gulir di atas sampul lagu = volume

    // ---- to-do & kalender ----
    public int TodoRemindMin { get; set; } = 10;
    public string IcsUrlEnc { get; set; } = "";         // iCal rahasia Google Calendar, terenkripsi

    // ---- fokus ----
    public int FocusMin { get; set; } = 25;
    public int BreakMin { get; set; } = 5;
    public int LongBreakMin { get; set; } = 15;
    public int FocusRounds { get; set; } = 4;
    public bool FocusGuard { get; set; } = false;       // robot mengomel saat membuka situs hiburan
    public bool FocusAutoNext { get; set; } = false;    // lanjut ke istirahat atau fokus berikutnya tanpa menekan play

    // ---- sholat ----
    public bool PrayerAlerts { get; set; } = true;
    public string City { get; set; } = "Bekasi";
    public bool UseLocation { get; set; } = false;
    public double Lat { get; set; } = 0;
    public double Lon { get; set; } = 0;
    public string PrayerMethod { get; set; } = "auto";  // auto = ikut kota
    public bool AsrHanafi { get; set; } = false;
    public int PrayerRemindMin { get; set; } = 10;      // 0 = mati
    public bool PrayerPauseMusic { get; set; } = true;
    public string AdzanFile { get; set; } = "";         // berkas suara pilihan pengguna, kosong = tanpa suara

    // ---- air minum (mati secara default) ----
    public bool WaterEnabled { get; set; } = false;
    public int WaterGoalMl { get; set; } = 2000;
    public int WaterIntervalMin { get; set; } = 60;
    public int EyeRestMin { get; set; } = 0;            // 0 = mati

    // ---- overlay sistem & alat ----
    public bool BatteryAlerts { get; set; } = true;
    public bool OverlayVolume { get; set; } = true;
    public bool OverlayBrightness { get; set; } = true;
    public bool OverlayCaps { get; set; } = true;
    public bool OverlayLang { get; set; } = true;
    public bool ClipboardHistory { get; set; } = true;
    public bool OcrEnabled { get; set; } = true;
    public bool ShotEnabled { get; set; } = true;       // Ctrl+Alt+S
    public bool QuickHideEnabled { get; set; } = true;  // Ctrl+Alt+B
    public bool PrivacyDots { get; set; } = true;       // titik kamera dan mikrofon
    public bool NetAlerts { get; set; } = true;
    public bool AudioAlerts { get; set; } = true;       // headset tersambung
    public bool DownloadAlerts { get; set; } = true;
    public bool RainAlerts { get; set; } = true;

    // ---- robot ----
    public bool RobotEnabled { get; set; } = true;
    public string RobotLed { get; set; } = "cyan";
    public string RobotHat { get; set; } = "none";
    public bool RobotGlasses { get; set; } = false;
    public bool RobotFollowCursor { get; set; } = true;
    public bool RobotReactKeys { get; set; } = true;
    public bool RobotSleepy { get; set; } = true;
    public bool RobotCute { get; set; } = true;

    // ---- AI & terjemah ----
    public string AiProvider { get; set; } = "gemini";
    public string AiModelGemini { get; set; } = "gemini-flash-latest";
    public string AiModelOpenAi { get; set; } = "chat-latest";
    public string AiModelClaude { get; set; } = "claude-haiku-5-5";
    public Dictionary<string, string> AiKeys { get; set; } = new();
    public string TranslateTo { get; set; } = "en";

    public string ModelFor(string provider) => provider switch
    {
        "openai" => AiModelOpenAi,
        "claude" => AiModelClaude,
        _ => AiModelGemini
    };

    public HatKind HatKind => RobotHat switch
    {
        "beanie" => HatKind.Beanie, "party" => HatKind.Party, "crown" => HatKind.Crown,
        "catears" => HatKind.CatEars, "bow" => HatKind.Bow,
        "headphone" => HatKind.Headphone, "halo" => HatKind.Halo, "grad" => HatKind.Grad, _ => HatKind.None
    };

    /// <summary>Kota aktif (atau "Lokasi saya" bila memakai lokasi).</summary>
    public City ResolveCity()
    {
        if (UseLocation && (Lat != 0 || Lon != 0))
        {
            // metode mengikuti negara terdekat; di Indonesia berarti Kemenag, bukan MWL
            var (near, km) = Cities.Nearest(Lat, Lon);
            return new City("Lokasi saya", near.Country, Lat, Lon, TimeZoneInfo.Local.Id, km < 1200 ? near.Method : "mwl");
        }
        return Cities.Find(City);
    }

    public PrayerMethod ResolveMethod() => PrayerMethods.Get(PrayerMethod == "auto" ? ResolveCity().Method : PrayerMethod);

    /// <summary>Jam dinding di kota aktif. Waktu sholat dihitung dalam jam kota itu, jadi pembandingnya juga harus sama.</summary>
    public DateTime CityNow(DateTime utcNow) => utcNow.AddHours(Cities.OffsetHours(ResolveCity().Tz, utcNow));

    public static readonly string[] AllPages = { "music", "today", "timer", "prayer", "widgets", "shelf", "tools", "robot", "notes" };
    public static readonly string[] AllWidgets = { "weather", "prayer", "focus", "battery", "countdown", "week", "water", "world", "moon", "level" };

    static string FilePath => Path.Combine(SafeFile.DataDir, "settings.json");

    public static AppSettings Load()
    {
        var s = SafeFile.Load<AppSettings>(FilePath) ?? new();
        s.Normalize();
        return s;
    }

    /// <summary>Menambal pengaturan lama: pastikan semua halaman ada dan nilai valid.</summary>
    public void Normalize()
    {
        var all = AllPages;
        PageOrder ??= new(); PageHidden ??= new(); Widgets ??= new(); AiKeys ??= new();
        PageOrder.RemoveAll(k => Array.IndexOf(all, k) < 0);
        PageOrder = PageOrder.Distinct().ToList();
        foreach (var k in all)
            if (!PageOrder.Contains(k)) { int at = PageOrder.IndexOf("robot"); if (k == "tools" && at >= 0) PageOrder.Insert(at, k); else PageOrder.Add(k); }
        PageHidden.RemoveAll(k => !PageOrder.Contains(k));
        if (PageHidden.Count >= PageOrder.Count) PageHidden.Clear();
        Widgets = Widgets.Where(w => Array.IndexOf(AllWidgets, w) >= 0).Distinct().Take(3).ToList();
        foreach (var w in new[] { "weather", "prayer", "focus" }) if (Widgets.Count < 3 && !Widgets.Contains(w)) Widgets.Add(w);
        if (ScalePct == 0) ScalePct = NotchScale switch { 0 => 90, 2 => 110, _ => 100 };
        ScalePct = Math.Clamp(ScalePct, 80, 125);
        OffsetY = Math.Clamp(OffsetY, 0, 80);
        HoverDelayMs = Math.Clamp(HoverDelayMs, -1, 600);
        FocusMin = Math.Clamp(FocusMin, 1, 180); BreakMin = Math.Clamp(BreakMin, 1, 60);
        LongBreakMin = Math.Clamp(LongBreakMin, 1, 120); FocusRounds = Math.Clamp(FocusRounds, 1, 12);
        Theme ??= "normal"; Accent ??= "auto"; Monitor ??= "primary"; AdzanFile ??= ""; Fullscreen ??= "hide";
    }

    public void Save() => SafeFile.SaveSoon(FilePath, this);
}

public static class Languages
{
    public static readonly (string Code, string Name)[] All =
    {
        ("id", "Indonesia"), ("en", "Inggris"), ("ja", "Jepang"), ("ko", "Korea"), ("zh", "Mandarin"), ("ar", "Arab"),
        ("es", "Spanyol"), ("fr", "Prancis"), ("de", "Jerman"), ("pt", "Portugis"), ("ru", "Rusia"), ("hi", "Hindi"),
        ("th", "Thai"), ("tr", "Turki"), ("nl", "Belanda"), ("it", "Italia"),
    };

    public static string Name(string code)
    {
        foreach (var l in All) if (l.Code == code) return l.Name;
        return "Inggris";
    }

    public static string Next(string code)
    {
        for (int i = 0; i < All.Length; i++) if (All[i].Code == code) return All[(i + 1) % All.Length].Code;
        return "en";
    }
}
