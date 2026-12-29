using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Paynamic.Core;

namespace Paynamic.Services;

public sealed record WeatherNow(double Temp, string Symbol, double High, double Low, double RainNow, double RainNext);

/// <summary>Cuaca dari MET Norway (gratis, CC BY 4.0). Koordinat dibulatkan, cache 30 menit.</summary>
public static class WeatherService
{
    static (double lat, double lon, DateTime at, WeatherNow w)? _cache;

    public static async Task<WeatherNow?> GetAsync(double lat, double lon, CancellationToken ct = default)
    {
        if (_cache is { } c && Math.Abs(c.lat - lat) < 0.05 && Math.Abs(c.lon - lon) < 0.05 && (DateTime.Now - c.at).TotalMinutes < 30) return c.w;
        var inv = CultureInfo.InvariantCulture;
        string url = $"https://api.met.no/weatherapi/locationforecast/2.0/compact?lat={Math.Round(lat, 2).ToString(inv)}&lon={Math.Round(lon, 2).ToString(inv)}";
        var json = await Net.GetStringAsync(url, 15, "PaynamicIsland/3.0 (personal desktop app)", ct);
        if (json == null) return _cache?.w;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var ts = doc.RootElement.GetProperty("properties").GetProperty("timeseries");
            var first = ts[0];
            double temp = first.GetProperty("data").GetProperty("instant").GetProperty("details").GetProperty("air_temperature").GetDouble();
            string sym = "";
            foreach (var key in new[] { "next_1_hours", "next_6_hours", "next_12_hours" })
                if (first.GetProperty("data").TryGetProperty(key, out var nx) && nx.TryGetProperty("summary", out var sm) && sm.TryGetProperty("symbol_code", out var sc))
                { sym = sc.GetString() ?? ""; break; }

            double Rain(int i)
            {
                try { return ts[i].GetProperty("data").GetProperty("next_1_hours").GetProperty("details").GetProperty("precipitation_amount").GetDouble(); }
                catch { return 0; }
            }
            // entri pertama mencakup jam berjalan, entri kedua jam berikutnya
            double rainNow = Rain(0), rainNext = ts.GetArrayLength() > 1 ? Rain(1) : 0;

            double hi = temp, lo = temp;
            var limit = DateTime.UtcNow.AddHours(24);
            foreach (var e in ts.EnumerateArray())
            {
                if (!DateTime.TryParse(e.GetProperty("time").GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t) || t > limit) break;
                double v = e.GetProperty("data").GetProperty("instant").GetProperty("details").GetProperty("air_temperature").GetDouble();
                hi = Math.Max(hi, v); lo = Math.Min(lo, v);
            }
            var w = new WeatherNow(temp, sym, hi, lo, rainNow, rainNext);
            _cache = (lat, lon, DateTime.Now, w);
            return w;
        }
        catch { return _cache?.w; }
    }

    /// <summary>Teks, nama ikon, dan warna langit (atas, bawah) untuk kode cuaca MET.</summary>
    public static (string Text, string Icon, uint Top, uint Bottom) Describe(string symbol)
    {
        bool night = symbol.EndsWith("_night") || (!symbol.EndsWith("_day") && DateTime.Now.Hour is < 6 or >= 18);
        string s = symbol.Replace("_day", "").Replace("_night", "").Replace("_polartwilight", "");
        uint rainT = night ? 0xFF2A3A52 : 0xFF4B6A88, rainB = night ? 0xFF121A28 : 0xFF2A4058;
        if (s.Contains("thunder")) return ("Badai petir", "cloud-lightning", 0xFF3D3A63, 0xFF17182B);
        if (s.Contains("snow")) return ("Salju", "cloud-snow", 0xFF7C93AB, 0xFF3E5368);
        if (s.Contains("sleet")) return ("Hujan es", "cloud-snow", 0xFF6F87A0, 0xFF35495D);
        if (s.Contains("heavyrain")) return ("Hujan lebat", "cloud-rain", rainT, rainB);
        if (s.Contains("lightrain")) return ("Hujan ringan", "cloud-rain", rainT, rainB);
        if (s.Contains("showers")) return ("Hujan lokal", "cloud-rain", rainT, rainB);
        if (s.Contains("rain")) return ("Hujan", "cloud-rain", rainT, rainB);
        if (s == "fog") return ("Berkabut", "cloud-fog", 0xFF66717C, 0xFF343C45);
        if (s == "cloudy") return ("Berawan", "cloud", night ? 0xFF3A4656 : 0xFF607A92, night ? 0xFF1B222C : 0xFF364B5F);
        if (s == "partlycloudy") return ("Berawan sebagian", night ? "cloud-moon" : "cloud-sun", night ? 0xFF2C3B5C : 0xFF3F88BF, night ? 0xFF141B2E : 0xFF285A86);
        if (s == "fair") return ("Cukup cerah", night ? "moon-stars" : "sun", night ? 0xFF25345A : 0xFF2F8FD0, night ? 0xFF10172B : 0xFF1F6299);
        if (s == "clearsky") return ("Cerah", night ? "moon-stars" : "sun", night ? 0xFF1E2C54 : 0xFF2A93DB, night ? 0xFF0C1226 : 0xFF1B66A6);
        return ("--", "cloud", 0xFF3A4656, 0xFF1B222C);
    }
}

/// <summary>Kurs dari open.er-api.com (tanpa key). Disimpan ke disk agar tetap bisa dipakai offline.</summary>
public static class RatesService
{
    static Dictionary<string, double>? _rates;
    static DateTime _at = DateTime.MinValue;
    static string CachePath => Path.Combine(SafeFile.DataDir, "rates.json");

    public static async Task<IReadOnlyDictionary<string, double>?> GetAsync(CancellationToken ct = default)
    {
        if (_rates != null && (DateTime.Now - _at).TotalHours < 6) return _rates;
        var json = await Net.GetStringAsync("https://open.er-api.com/v6/latest/USD", 12, null, ct);
        if (json != null)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                var d = new Dictionary<string, double>();
                foreach (var p in doc.RootElement.GetProperty("rates").EnumerateObject()) d[p.Name.ToUpperInvariant()] = p.Value.GetDouble();
                if (d.Count > 10)
                {
                    _rates = d; _at = DateTime.Now;
                    SafeFile.WriteAtomic(CachePath, JsonSerializer.Serialize(d));
                    return d;
                }
            }
            catch { }
        }
        if (_rates != null) return _rates;
        try { if (File.Exists(CachePath)) _rates = JsonSerializer.Deserialize<Dictionary<string, double>>(File.ReadAllText(CachePath)); } catch { }
        return _rates;
    }
}

/// <summary>Google Calendar lewat alamat rahasia iCal. Hanya dibaca, tidak ada login.</summary>
public static class CalendarService
{
    static List<CalEvent> _events = new();
    static DateTime _fetched = DateTime.MinValue;
    static string _url = "";

    public static IReadOnlyList<CalEvent> Events => _events;
    public static bool Configured => _url.Length > 0;

    public static async Task<bool> RefreshAsync(string url, bool force = false, CancellationToken ct = default)
    {
        url = (url ?? "").Trim().Replace("webcal://", "https://");
        bool changed = url != _url;
        _url = url;
        if (url.Length == 0) { _events = new(); return false; }
        if (!force && !changed && (DateTime.Now - _fetched).TotalMinutes < 30) return true;

        var ics = await Net.GetStringAsync(url, 20, null, ct);
        if (ics == null || !ics.Contains("BEGIN:VCALENDAR")) return false;
        try
        {
            _events = IcsParser.Parse(ics, DateTime.Today.AddDays(-35), DateTime.Today.AddDays(120));
            _fetched = DateTime.Now;
            return true;
        }
        catch { return false; }
    }

    public static List<CalEvent> On(DateTime day)
    {
        var d0 = day.Date; var d1 = d0.AddDays(1);
        return _events.Where(e => e.Start < d1 && (e.AllDay ? e.End > d0 : e.End >= d0)).ToList();
    }
}
