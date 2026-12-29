using System;
using System.Collections.Generic;

namespace Paynamic.Core;

public readonly record struct PrayerDay(
    DateTime Fajr, DateTime Sunrise, DateTime Dhuhr, DateTime Asr, DateTime Maghrib, DateTime Isha);

/// <summary>Metode perhitungan: sudut Subuh/Isya, Isya = N menit setelah Maghrib (Makkah), ihtiyath.</summary>
public sealed record PrayerMethod(string Key, string Name, double FajrAngle, double IshaAngle, int IshaAfterMaghrib = 0, int Ihtiyat = 0);

public static class PrayerMethods
{
    public static readonly PrayerMethod[] All =
    {
        new("kemenag", "Kemenag RI (Indonesia)", 20, 18, 0, 2),
        new("muis", "MUIS (Singapura)", 20, 18, 0, 1),
        new("jakim", "JAKIM (Malaysia)", 18, 18),
        new("mwl", "Muslim World League", 18, 17),
        new("makkah", "Umm al-Qura (Makkah)", 18.5, 0, 90),
        new("isna", "ISNA (Amerika Utara)", 15, 15),
        new("egypt", "Egyptian General Authority", 19.5, 17.5),
        new("karachi", "University of Karachi", 18, 18),
        new("diyanet", "Diyanet (Turki)", 18, 17),
        new("tehran", "Tehran Geophysics", 17.7, 14),
    };

    public static PrayerMethod Get(string key)
    {
        foreach (var m in All) if (m.Key == key) return m;
        return All[0];
    }
}

/// <summary>Waktu sholat astronomis (algoritma PrayTimes.org), dihitung lokal di PC tanpa internet.</summary>
public static class PrayerCalc
{
    const double D2R = Math.PI / 180.0;
    static double Sin(double d) => Math.Sin(d * D2R);
    static double Cos(double d) => Math.Cos(d * D2R);
    static double Tan(double d) => Math.Tan(d * D2R);
    static double ArcSin(double x) => Math.Asin(x) / D2R;
    static double ArcCos(double x) => Math.Acos(x) / D2R;
    static double ArcTan2(double y, double x) => Math.Atan2(y, x) / D2R;
    static double ArcCot(double x) => Math.Atan(1.0 / x) / D2R;
    static double FixAngle(double a) => a - 360.0 * Math.Floor(a / 360.0);
    static double FixHour(double h) => h - 24.0 * Math.Floor(h / 24.0);

    static double Julian(int y, int m, int d)
    {
        if (m <= 2) { y -= 1; m += 12; }
        double a = Math.Floor(y / 100.0);
        double b = 2 - a + Math.Floor(a / 4.0);
        return Math.Floor(365.25 * (y + 4716)) + Math.Floor(30.6001 * (m + 1)) + d + b - 1524.5;
    }

    static (double decl, double eqt) Sun(double jd)
    {
        double D = jd - 2451545.0;
        double g = FixAngle(357.529 + 0.98560028 * D);
        double q = FixAngle(280.459 + 0.98564736 * D);
        double L = FixAngle(q + 1.915 * Sin(g) + 0.020 * Sin(2 * g));
        double e = 23.439 - 0.00000036 * D;
        double ra = ArcTan2(Cos(e) * Sin(L), Cos(L)) / 15.0;
        return (ArcSin(Sin(e) * Sin(L)), q / 15.0 - FixHour(ra));
    }

    public static PrayerDay Compute(DateTime date, double lat, double lng, double tzHours, PrayerMethod m, bool hanafi = false)
    {
        double jd = Julian(date.Year, date.Month, date.Day) - lng / (15.0 * 24.0);
        double MidDay(double t) => FixHour(12 - Sun(jd + t).eqt);

        double AngleTime(double angle, double t, bool ccw)
        {
            double decl = Sun(jd + t).decl;
            double x = (-Sin(angle) - Sin(decl) * Sin(lat)) / (Cos(decl) * Cos(lat));
            double dt = ArcCos(Math.Clamp(x, -1.0, 1.0)) / 15.0;
            return MidDay(t) + (ccw ? -dt : dt);
        }

        double AsrTime(int factor, double t)
        {
            double decl = Sun(jd + t).decl;
            return AngleTime(-ArcCot(factor + Tan(Math.Abs(lat - decl))), t, false);
        }

        double adj = tzHours - lng / 15.0;
        double fajr = AngleTime(m.FajrAngle, 5 / 24.0, true) + adj;
        double sunrise = AngleTime(0.833, 6 / 24.0, true) + adj;
        double dhuhr = MidDay(12 / 24.0) + adj;
        double asr = AsrTime(hanafi ? 2 : 1, 13 / 24.0) + adj;
        double maghrib = AngleTime(0.833, 18 / 24.0, false) + adj;
        double isha = (m.IshaAfterMaghrib > 0 ? maghrib + m.IshaAfterMaghrib / 60.0 : AngleTime(m.IshaAngle, 18 / 24.0, false) + adj);

        int ih = m.Ihtiyat;
        DateTime At(double hours, int extra)
        {
            double minutes = (ih > 0 ? Math.Ceiling(hours * 60.0 - 1e-9) : Math.Round(hours * 60.0)) + extra;
            return date.Date.AddMinutes(minutes);
        }

        return new PrayerDay(At(fajr, ih), At(sunrise, -ih), At(dhuhr, ih), At(asr, ih), At(maghrib, ih), At(isha, m.IshaAfterMaghrib > 0 ? 0 : ih));
    }

    /// <summary>Kompatibel dengan kode lama: metode Kemenag.</summary>
    public static PrayerDay Compute(DateTime date, double lat, double lng, double tzHours)
        => Compute(date, lat, lng, tzHours, PrayerMethods.Get("kemenag"));
}
