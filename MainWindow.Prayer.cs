using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Paynamic.Core;
using Paynamic.Services;

namespace Paynamic;

/// <summary>Halaman sholat. Semua perbandingan memakai jam kota yang dipilih, bukan jam PC.</summary>
public partial class MainWindow
{
    PrayerDay _pToday, _pTomorrow, _pYesterday;
    readonly Border[] _pCell = new Border[5];
    readonly TextBlock[] _pName = new TextBlock[5], _pTime = new TextBlock[5];
    DateTime _pDay;

    DateTime CityNow => _set.CityNow(DateTime.UtcNow);

    static (string Name, DateTime Time)[] PrayerList(PrayerDay d) => new[]
    {
        ("Subuh", d.Fajr), ("Dzuhur", d.Dhuhr), ("Ashar", d.Asr), ("Maghrib", d.Maghrib), ("Isya", d.Isha)
    };

    void RecomputePrayer()
    {
        var c = _set.ResolveCity();
        var m = _set.ResolveMethod();
        _pDay = CityNow.Date;
        PrayerDay Day(int add)
        {
            var d = _pDay.AddDays(add);
            return PrayerCalc.Compute(d, c.Lat, c.Lon, Cities.OffsetHours(c.Tz, d), m, _set.AsrHanafi);
        }
        _pYesterday = Day(-1); _pToday = Day(0); _pTomorrow = Day(1);
    }

    /// <summary>Sholat berikutnya, waktunya, dan sejauh mana kita di antara dua waktu.</summary>
    (string Name, DateTime At, double Frac, int Index) NextPrayer(DateTime now)
    {
        var list = PrayerList(_pToday);
        int next = Array.FindIndex(list, p => p.Time > now);
        string name; DateTime at, prev;
        if (next >= 0) { (name, at) = list[next]; prev = next > 0 ? list[next - 1].Time : PrayerList(_pYesterday)[4].Time; }
        else { (name, at) = PrayerList(_pTomorrow)[0]; prev = list[4].Time; }
        return (name, at, Math.Clamp((now - prev).TotalSeconds / Math.Max(1, (at - prev).TotalSeconds), 0, 1), next);
    }

    void BuildPrayerGrid()
    {
        for (int i = 0; i < 5; i++)
        {
            var name = Txt("", "T.Medium", "S.11", "FgDim"); name.HorizontalAlignment = HorizontalAlignment.Center;
            var time = Txt("", "T.SemiBold", "S.13"); time.HorizontalAlignment = HorizontalAlignment.Center;
            var sp = Stack(name, At(time, 0, 2)); sp.VerticalAlignment = VerticalAlignment.Center;
            var cell = new Border { Margin = new Thickness(2, 0, 2, 0), Child = sp };
            cell.SetResourceReference(Border.CornerRadiusProperty, "R.12");
            PrayerGrid.Children.Add(cell);
            _pCell[i] = cell; _pName[i] = name; _pTime[i] = time;
        }
    }

    static readonly string[] HijriMonths =
    {
        "Muharram", "Safar", "Rabiul Awal", "Rabiul Akhir", "Jumadil Awal", "Jumadil Akhir",
        "Rajab", "Syaban", "Ramadan", "Syawal", "Zulkaidah", "Zulhijah"
    };

    /// <summary>Tanggal Hijriah (kalender Umm al-Qura). Bergeser setelah Maghrib.</summary>
    static string Hijri(DateTime now, DateTime maghrib)
    {
        try
        {
            var cal = new UmAlQuraCalendar();
            var d = now >= maghrib ? now.Date.AddDays(1) : now.Date;
            return $"{cal.GetDayOfMonth(d)} {HijriMonths[cal.GetMonth(d) - 1]} {cal.GetYear(d)} H";
        }
        catch { return ""; }
    }

    void UpdatePrayerUi()
    {
        var now = CityNow;
        if (now.Date != _pDay) RecomputePrayer();
        var list = PrayerList(_pToday);
        var (name, at, frac, next) = NextPrayer(now);
        var c = _set.ResolveCity();

        bool far = Math.Abs((now - DateTime.Now).TotalMinutes) > 5;
        PrayerWhere.Text = far ? $"{c.Name}, pukul {now:HH:mm} di sana" : "Berikutnya di " + c.Name;
        PrayerName.Text = name;
        PrayerTime.Text = at.ToString("HH:mm", CultureInfo.InvariantCulture);
        PrayerIn.Text = FmtIn(at - now);
        PrayerHijri.Text = Hijri(now, _pToday.Maghrib);
        PrayerBar.Glide(frac, 500);

        for (int i = 0; i < 5; i++)
        {
            bool isNext = i == next || (next < 0 && i == 0);
            var shown = next < 0 && i == 0 ? PrayerList(_pTomorrow)[0].Time : list[i].Time;
            _pName[i].Text = list[i].Name;
            _pTime[i].Text = shown.ToString("HH:mm", CultureInfo.InvariantCulture);
            _pCell[i].SetResourceReference(Border.BackgroundProperty, isNext ? "Fill3" : "Clear");
            _pName[i].SetResourceReference(TextBlock.ForegroundProperty, isNext ? "Fg" : "FgDim");
            _pTime[i].SetResourceReference(TextBlock.ForegroundProperty, list[i].Time <= now && !isNext ? "FgDim" : "Fg");
        }
        DrawSky(now, list, next);
    }

    /// <summary>Lintasan matahari sehari penuh: di atas cakrawala siang, di bawahnya malam. Tanda = waktu sholat.</summary>
    void DrawSky(DateTime now, (string Name, DateTime Time)[] list, int next)
    {
        const double W = 350, pad = 40, horizon = 62, amp = 46;
        var rise = _pToday.Sunrise; var set = _pToday.Maghrib;
        double dayLen = Math.Max(1, (set - rise).TotalSeconds);
        Point P(DateTime t)
        {
            double u = (t - rise).TotalSeconds / dayLen;                // 0 = terbit, 1 = terbenam
            double x = pad + u * (W - 2 * pad);
            double y = horizon - Math.Sin(Math.PI * Math.Clamp(u, -0.32, 1.32)) * (u is >= 0 and <= 1 ? amp : amp * 0.5);
            return new Point(x, y);
        }
        var from = rise.AddSeconds(-dayLen * 0.115); var to = set.AddSeconds(dayLen * 0.115);
        var accent = new SolidColorBrush(_accent.Color); accent.Freeze();
        var faint = Res("FgFaint"); var fg = Res("Fg");

        StreamGeometry Path(DateTime a, DateTime b)
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(P(a), false, false);
                for (int i = 1; i <= 60; i++) c.LineTo(P(a.AddSeconds((b - a).TotalSeconds * i / 60)), true, true);
            }
            g.Freeze();
            return g;
        }

        PrayerArc.Draw(dc =>
        {
            dc.PushOpacity(0.55);
            dc.DrawLine(new Pen(faint, 1) { DashStyle = new DashStyle(new double[] { 2, 4 }, 0) }, new Point(14, horizon), new Point(W - 14, horizon));
            dc.Pop();
            var cur = now < from ? from : now > to ? to : now;
            dc.DrawGeometry(null, new Pen(faint, 2.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, Path(from, to));
            if (cur > from) dc.DrawGeometry(null, new Pen(accent, 3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, Path(from, cur));

            for (int i = 0; i < list.Length; i++)
            {
                var t = list[i].Time < from ? from : list[i].Time > to ? to : list[i].Time;
                var p = P(t);
                bool isNext = i == next;
                dc.DrawEllipse(isNext ? fg : list[i].Time <= now ? accent : faint, null, p, isNext ? 4.2 : 3.2, isNext ? 4.2 : 3.2);
            }

            bool day = now >= rise && now < set;
            var s = P(cur);
            var core = day ? Color.FromRgb(0xFF, 0xD0, 0x66) : Color.FromRgb(0xC9, 0xD6, 0xFF);
            dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb(0x90, core.R, core.G, core.B), Color.FromArgb(0, core.R, core.G, core.B)), null, s, 17, 17);
            if (Controls.Icon.Shape(day ? "sun" : "moon") is { } g)
            {
                dc.PushTransform(new MatrixTransform(18 / 256.0, 0, 0, 18 / 256.0, s.X - 9, s.Y - 9));
                dc.DrawGeometry(new SolidColorBrush(core), null, g);
                dc.Pop();
            }
        });
    }

    static string FmtIn(TimeSpan t)
    {
        int m = (int)Math.Ceiling(Math.Max(0, t.TotalMinutes)), h = m / 60; m %= 60;
        return h > 0 ? $"{h} j {m} m lagi" : $"{m} menit lagi";
    }

    void CheckPrayerAlert()
    {
        var now = CityNow;
        if (now.Date != _pDay) RecomputePrayer();
        if (!_set.PrayerAlerts) return;
        string city = _set.ResolveCity().Name;
        foreach (var (name, t) in PrayerList(_pToday).Append(PrayerList(_pTomorrow)[0]))
        {
            double after = (now - t).TotalSeconds, before = -after;
            string stamp = t.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture);

            if (after >= 0 && after < 90 && _reminded.Add("p" + stamp))
            {
                var toast = new ToastItem { Icon = "mosque", Title = $"Waktunya {name}", Sub = $"{t:HH:mm}, {city}", Ms = 12000, Priority = 2, Key = "prayer", Click = () => OpenPage("prayer") };
                if (_set.AdzanFile.Length > 0 && PlaySound(_set.AdzanFile)) toast.Actions.Add(("Hentikan suara", StopSound));
                Push(toast);
                _robot.Say(Emo.Happy, 5);
                if (_set.PrayerPauseMusic && _state.Playing) _media.Pause();
                return;
            }

            int rm = _set.PrayerRemindMin;
            if (rm > 0 && before > 0 && before <= rm * 60 && before > rm * 60 - 90 && _reminded.Add("r" + stamp))
            {
                Push(new ToastItem { Icon = "mosque", Title = $"{name} {rm} menit lagi", Sub = $"{t:HH:mm}, {city}", Ms = 6000, Priority = 1, Key = "prayer", Click = () => OpenPage("prayer") });
                return;
            }
        }
    }
}
