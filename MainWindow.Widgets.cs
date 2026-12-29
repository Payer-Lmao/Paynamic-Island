using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Paynamic.Controls;
using Paynamic.Core;
using Paynamic.Services;

namespace Paynamic;

/// <summary>Sepuluh widget, tiga tampil sekaligus: cuaca, sholat, fokus, baterai, tahun baru, pekan ini, air, jam dunia, bulan, level robot.</summary>
public partial class MainWindow
{
    WeatherNow? _weather;
    bool _weatherTried;

    void RefreshWidgets()
    {
        PageWidgets.Children.Clear();
        foreach (var key in _set.Widgets.Take(3)) PageWidgets.Children.Add(BuildWidget(key));
    }

    /// <summary>Kartu widget: label kecil di atas, angka besar, keterangan, lalu isi bebas di bawah.</summary>
    Tap Card(string icon, string label, string big, string sub, UIElement? foot = null, Action? click = null, string? tip = null)
    {
        var g = new Grid();
        var head = Line(Pic(icon, 14, "FgDim"), At(Txt(label, "T.Medium", "S.11", "FgDim"), 6));
        head.VerticalAlignment = VerticalAlignment.Top;
        g.Children.Add(head);
        var body = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
        if (big.Length > 0)
        {
            var b = Txt(big, "T.Heavy", big.Length > 9 ? "S.18" : "S.26");
            b.TextTrimming = TextTrimming.CharacterEllipsis;
            body.Children.Add(b);
        }
        if (sub.Length > 0)
        {
            var s = Txt(sub, "T.Medium", "S.11", "FgDim"); s.TextWrapping = TextWrapping.Wrap;
            body.Children.Add(At(s, 0, 2));
        }
        if (foot != null) body.Children.Add(foot);
        g.Children.Add(body);

        var t = new Tap { Margin = new Thickness(5, 0, 5, 0), Padding = new Thickness(14, 12, 14, 13), Child = g, PressScale = click == null ? 1 : 0.97, ToolTip = tip, Height = 146, VerticalAlignment = VerticalAlignment.Top };
        t.SetResourceReference(Border.CornerRadiusProperty, "R.16");
        t.SetResourceReference(Border.BackgroundProperty, "Fill1");
        if (click == null) { t.Cursor = null; t.HoverBrush = Brushes.Transparent; } else t.Click += (_, _) => click();
        return t;
    }

    static MeterBar Meter(double frac, string fill = "Accent")
    {
        var m = new MeterBar { Height = 9, Thickness = 6, Segments = 14, Margin = new Thickness(0, 10, 0, 0), Value = Math.Clamp(frac, 0, 1) };
        m.SetResourceReference(MeterBar.FillProperty, fill);
        return m;
    }

    FrameworkElement BuildWidget(string key)
    {
        var now = DateTime.Now;
        switch (key)
        {
            case "weather": return WeatherCard();

            case "prayer":
            {
                var cn = CityNow;
                var (name, at, frac, _) = NextPrayer(cn);
                return Card("mosque", "Sholat berikutnya", name, $"{at:HH:mm}, {FmtIn(at - cn)}", Meter(frac), () => GoPage("prayer"));
            }

            case "focus":
            {
                var week = new UniformGrid { Rows = 1, Height = 42, Margin = new Thickness(-3, 6, -3, 0) };
                FillWeek(week, 26);
                return Card("timer", "Fokus hari ini", FmtDur(_data.FocusSecToday), "", week, () => GoPage("timer"));
            }

            case "battery":
            {
                string sub = !_hasBattery ? "Tersambung listrik" : _plugged ? (_batPct >= 99 ? "Penuh" : "Mengisi daya")
                    : _batSecondsLeft > 0 ? $"Cukup untuk {_batSecondsLeft / 3600} j {_batSecondsLeft % 3600 / 60} m" : "Memakai baterai";
                string icon = !_hasBattery ? "plug" : _plugged ? "battery-charging" : _batPct <= 20 ? "battery-low" : "battery-full";
                return Card(icon, "Baterai", _hasBattery ? $"{_batPct}%" : "Listrik", sub, Meter(_hasBattery ? _batPct / 100.0 : 1));
            }

            case "countdown":
            {
                var ny = new DateTime(now.Year + 1, 1, 1);
                double frac = (now.DayOfYear - 1) / (DateTime.IsLeapYear(now.Year) ? 366.0 : 365.0);
                return Card("trophy", $"Menuju {ny.Year}", $"{(ny - now.Date).Days} hari", $"{(int)(frac * 100)}% tahun ini sudah lewat", Meter(frac));
            }

            case "week":
            {
                var strip = new UniformGrid { Rows = 1, Margin = new Thickness(-4, 6, -4, 0) };
                for (int i = 0; i < 7; i++)
                {
                    var d = Monday(now).AddDays(i);
                    bool today = d == now.Date;
                    var letter = Txt(DayLetters[i], "T.Medium", "S.9", "FgDim"); letter.HorizontalAlignment = HorizontalAlignment.Center;
                    var num = Txt(d.Day.ToString(CultureInfo.InvariantCulture), today ? "T.Bold" : "T.Medium", "S.11", today ? "SelFg" : DayHasItems(d) ? "Accent" : "Fg");
                    num.HorizontalAlignment = HorizontalAlignment.Center;
                    var circ = new Border { Width = 20, Height = 20, Child = num };
                    circ.SetResourceReference(Border.CornerRadiusProperty, "R.10");
                    if (today) circ.SetResourceReference(Border.BackgroundProperty, "SelBg");
                    strip.Children.Add(Stack(letter, At(circ, 0, 3)));
                }
                int n = _data.Todos.Count(t => t.Date.Date == now.Date && !t.Done);
                return Card("calendar-check", "Pekan ini", n == 0 ? "Lapang" : $"{n} tugas", n == 0 ? "Tidak ada tugas hari ini" : "belum selesai hari ini", strip, () => GoPage("today"));
            }

            case "water":
                return _set.WaterEnabled
                    ? Card("drop", "Air minum", $"{_data.WaterMl / 1000.0:0.##} L", $"dari {_set.WaterGoalMl / 1000.0:0.#} L. Klik: +250 ml", Meter(_data.WaterMl / (double)Math.Max(1, _set.WaterGoalMl)), () => AddWater(250))
                    : Card("drop", "Air minum", "Mati", "Klik untuk menyalakan di Pengaturan", null, () => App.Current.OpenSettings("health"));

            case "world":
            {
                var rows = new StackPanel();
                foreach (var (label, iana, win) in new[] { ("London", "Europe/London", "GMT Standard Time"), ("New York", "America/New_York", "Eastern Standard Time"), ("Tokyo", "Asia/Tokyo", "Tokyo Standard Time") })
                {
                    string time = "--:--", diff = "";
                    foreach (var id in new[] { iana, win })
                    {
                        try
                        {
                            var tz = TimeZoneInfo.FindSystemTimeZoneById(id);
                            time = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, tz).ToString("HH:mm", CultureInfo.InvariantCulture);
                            double d = (tz.GetUtcOffset(DateTime.UtcNow) - TimeZoneInfo.Local.GetUtcOffset(DateTime.UtcNow)).TotalHours;
                            diff = d == 0 ? "sama" : (d > 0 ? "+" : "") + d.ToString("0.#", Id) + " jam";
                            break;
                        }
                        catch { }
                    }
                    var row = new Grid { Margin = new Thickness(0, 3, 0, 0) };
                    row.Children.Add(Stack(Txt(label, "T.SemiBold", "S.12"), Txt(diff, "T.Medium", "S.9", "FgDim")));
                    var t = Txt(time, "T.Heavy", "S.17"); t.HorizontalAlignment = HorizontalAlignment.Right;
                    row.Children.Add(t);
                    rows.Children.Add(row);
                }
                return Card("globe", "Jam dunia", "", "", rows);
            }

            case "moon":
            {
                var (name, illum, age) = Moon(now);
                const double syn = 29.530588853;
                double toFull = ((syn / 2 - age) % syn + syn) % syn;
                var disc = new Ink { Width = 40, Height = 40, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
                disc.Draw(dc => DrawMoon(dc, 20, illum, age < syn / 2));
                var card = Card("moon-stars", "Bulan", name, $"{Math.Round(illum * 100)}% terang. " + (toFull < 1 ? "Purnama hari ini" : $"Purnama {Math.Ceiling(toFull)} hari lagi"));
                ((Grid)card.Child).Children.Add(disc);
                return card;
            }

            case "level":
            {
                int l = Levels.Of(_data.Xp);
                return Card("robot", Levels.Title(l), $"Level {l}", $"{Levels.XpFor(l + 1) - _data.Xp} poin lagi naik level", Meter(Levels.Progress(_data.Xp)), () => GoPage("robot"));
            }
        }
        return Card("info", "Widget", "", "Tidak dikenal");
    }

    Tap WeatherCard()
    {
        string city = _set.ResolveCity().Name;
        if (_weather is not { } w)
            return Card("cloud", city, "", _weatherTried ? "Cuaca belum bisa diambil. Klik untuk coba lagi." : "Mengambil cuaca...", null, () => { _lastWeatherTry = DateTime.MinValue; _ = RefreshExternalAsync(); });

        var (text, icon, top, bottom) = WeatherService.Describe(w.Symbol);
        string sub = w.RainNext >= 0.2 && w.RainNow < 0.2 ? "Hujan sebentar lagi" : $"{Math.Round(w.Low)}\u00B0 sampai {Math.Round(w.High)}\u00B0";
        var card = Card(icon, city, $"{Math.Round(w.Temp)}\u00B0", $"{text}. {sub}", null, null, "Data MET Norway");
        if (!ThemeManager.Current.Pixel)
        {
            // langit sesuai cuaca, jadi teks di atasnya selalu putih
            Color C(uint v) => Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
            var sky = new LinearGradientBrush(C(top), C(bottom), 65); sky.Freeze();
            card.Background = sky;
            Whiten((Grid)card.Child);
        }
        var big = Pic(icon, 46); big.HorizontalAlignment = HorizontalAlignment.Right; big.VerticalAlignment = VerticalAlignment.Top; big.Margin = new Thickness(0, 14, -2, 0);
        big.Foreground = Brushes.White; big.Opacity = 0.92;
        ((Grid)card.Child).Children.Add(big);
        return card;
    }

    static void Whiten(Panel p)
    {
        foreach (var c in p.Children)
        {
            if (c is TextBlock t) t.Foreground = Brushes.White;
            else if (c is Icon i) i.Foreground = Brushes.White;
            else if (c is Panel q) Whiten(q);
        }
    }

    /// <summary>Piringan bulan dengan batas terang yang benar.</summary>
    static void DrawMoon(DrawingContext dc, double r, double illum, bool waxing)
    {
        var c = new Point(r, r);
        dc.DrawEllipse(Frozen(0x3A, 0x3F, 0x55), null, c, r, r);
        double k = Math.Abs(1 - 2 * illum) * r;
        var g = new StreamGeometry();
        using (var x = g.Open())
        {
            var side = waxing ? SweepDirection.Clockwise : SweepDirection.Counterclockwise;
            var back = (illum > 0.5) == waxing ? SweepDirection.Clockwise : SweepDirection.Counterclockwise;
            x.BeginFigure(new Point(r, 0), true, true);
            x.ArcTo(new Point(r, 2 * r), new Size(r, r), 0, false, side, true, false);
            x.ArcTo(new Point(r, 0), new Size(Math.Max(0.01, k), r), 0, false, back, true, false);
        }
        g.Freeze();
        dc.DrawGeometry(Frozen(0xF2, 0xEE, 0xDC), null, g);
    }

    static (string Name, double Illum, double Age) Moon(DateTime date)
    {
        const double syn = 29.530588853;
        double days = (date.ToUniversalTime() - new DateTime(2000, 1, 6, 18, 14, 0, DateTimeKind.Utc)).TotalDays;
        double age = ((days % syn) + syn) % syn;
        double illum = (1 - Math.Cos(2 * Math.PI * age / syn)) / 2;
        string name = age < 1.85 ? "Bulan baru" : age < 5.54 ? "Sabit awal" : age < 9.23 ? "Separuh awal"
                    : age < 12.92 ? "Cembung awal" : age < 16.61 ? "Purnama" : age < 20.30 ? "Cembung akhir"
                    : age < 23.99 ? "Separuh akhir" : age < 27.68 ? "Sabit akhir" : "Bulan baru";
        return (name, illum, age);
    }

    void AddWater(int ml)
    {
        _data.RolloverDay(DateTime.Now);
        bool before = _data.WaterMl >= _set.WaterGoalMl;
        _data.WaterMl += ml;
        _data.LastWaterAt = _lastWaterRemind = DateTime.Now;
        AddXp(Levels.Water);
        _data.Save();
        bool goal = !before && _data.WaterMl >= _set.WaterGoalMl;
        _robot.Say(goal ? Emo.Cool : Emo.Drink, 3);
        if (goal) Flash("Target air hari ini tercapai!");
        if (_pageKey == "widgets") RefreshWidgets();
    }
}
