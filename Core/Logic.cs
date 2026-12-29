using System;
using System.Collections.Generic;
using System.Linq;

namespace Paynamic.Core;

// Logika murni tanpa UI, supaya bisa diuji sendiri.

/// <summary>Satu notifikasi di pulau.</summary>
public sealed class ToastItem
{
    public string Icon = "bell", Title = "", Sub = "", Key = "";
    public int Ms = 3500;
    /// <summary>0 = info, 1 = penting, 2 = harus terlihat (alarm, sholat, timer).</summary>
    public int Priority;
    public bool UseArt, Robot, Countdown;
    /// <summary>Kursor di atasnya langsung membuka pulau, walau notifikasinya penting.</summary>
    public bool HoverOpens;
    /// <summary>Kursor di atasnya menahan notifikasi supaya bisa dibaca dan tombolnya diklik. Info biasa tidak menahan: pulaunya terbuka seperti biasa.</summary>
    public bool Holds => !HoverOpens && !UseArt && (Priority > 0 || Countdown || Click != null || Actions.Count > 0);
    public object? Image;
    public List<(string Label, Action Run)> Actions = new();
    public Action? Click;
    public DateTime Created = DateTime.Now;
}

/// <summary>
/// Antrean notifikasi. Yang penting tidak pernah tertimpa atau hilang: kalau pulau sedang dibuka atau disembunyikan,
/// notifikasi menunggu. Yang sekadar info dibuang kalau sudah basi.
/// </summary>
public sealed class ToastQueue
{
    readonly List<ToastItem> _q = new();
    public ToastItem? Current { get; private set; }
    public int Waiting => _q.Count;

    /// <summary>true jika notifikasi ini langsung menjadi yang tampil.</summary>
    public bool Push(ToastItem t, DateTime now)
    {
        if (Current != null && t.Key.Length > 0 && Current.Key == t.Key) { Current = t; return true; }
        if (t.Key.Length > 0) _q.RemoveAll(x => x.Key == t.Key);
        if (Current == null) { Current = t; return true; }
        if (t.Priority > Current.Priority || Current.Priority == 0)
        {
            if (Current.Priority > 0) _q.Insert(0, Current);
            Current = t;
            return true;
        }
        if (t.Priority > 0) _q.Add(t);
        return false;
    }

    /// <summary>Selesai dengan yang sekarang; ambil berikutnya (prioritas tertinggi dulu).</summary>
    public ToastItem? Next(DateTime now)
    {
        _q.RemoveAll(t => (now - t.Created).TotalMinutes > (t.Priority >= 2 ? 30 : 3));
        Current = _q.OrderByDescending(t => t.Priority).ThenBy(t => t.Created).FirstOrDefault();
        if (Current != null) _q.Remove(Current);
        return Current;
    }
}

public static class AlarmLogic
{
    /// <summary>
    /// Waktu alarm yang jatuh di antara dua pemeriksaan. Memakai rentang (bukan "menit ini persis") supaya alarm
    /// tetap berbunyi setelah laptop bangun dari tidur, selama belum lewat 30 menit.
    /// </summary>
    public static DateTime? Due(AlarmItem a, DateTime prev, DateTime now)
    {
        if (!a.Enabled || !TimeSpan.TryParseExact(a.Time, "hh\\:mm", System.Globalization.CultureInfo.InvariantCulture, out var t)) return null;
        if ((now - prev).TotalMinutes > 30) prev = now.AddMinutes(-30);
        for (var d = prev.Date; d <= now.Date; d = d.AddDays(1))
        {
            var at = d + t;
            if (at > prev && at <= now && a.LastFired != Stamp(at)) return at;
        }
        return null;
    }

    public static string Stamp(DateTime at) => at.ToString("yyyyMMddHHmm", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>Poin robot dari fokus, tugas, minum, dan istirahat mata.</summary>
public static class Levels
{
    public const int Focus = 25, Todo = 10, Water = 2, Eyes = 5;
    static readonly string[] Titles = { "Baut kecil", "Asisten magang", "Rekan kerja", "Teman fokus", "Ahli ritme", "Kapten pixel", "Legenda pixel" };

    /// <summary>Total poin untuk mencapai level n (level 1 = 0).</summary>
    public static int XpFor(int level) => 30 * level * (level - 1);

    public static int Of(int xp)
    {
        int l = 1;
        while (l < 99 && xp >= XpFor(l + 1)) l++;
        return l;
    }

    public static double Progress(int xp)
    {
        int l = Of(xp);
        return Math.Clamp((xp - XpFor(l)) / (double)(XpFor(l + 1) - XpFor(l)), 0, 1);
    }

    public static string Title(int level) => Titles[Math.Clamp((level - 1) / 2, 0, Titles.Length - 1)];

    /// <summary>Level yang dibutuhkan untuk aksesori bonus. Aksesori lama tetap bebas dipakai.</summary>
    public static int Required(string hat) => hat switch { "headphone" => 2, "halo" => 3, "grad" => 5, _ => 1 };
}

/// <summary>Menebak dari judul jendela apakah pengguna sedang tergoda situs hiburan saat fokus.</summary>
public static class DistractionGuard
{
    static readonly string[] Sites =
    {
        "youtube", "netflix", "tiktok", "instagram", "facebook", "twitter", "reddit", "twitch",
        "disney+", "prime video", "vidio", "bilibili", "9gag", "webtoon", "shopee", "tokopedia"
    };
    static readonly string[] Browsers = { "chrome", "edge", "firefox", "opera", "brave", "vivaldi", "arc" };

    public static string? Match(string windowTitle, string processName)
    {
        string t = (windowTitle ?? "").ToLowerInvariant(), p = (processName ?? "").ToLowerInvariant();
        bool browser = Browsers.Any(b => p.Contains(b));
        // YouTube Music dan video belajar dibiarkan
        if (t.Contains("youtube music") || t.Contains("tutorial") || t.Contains("belajar") || t.Contains("lecture") || t.Contains("kuliah")) return null;
        foreach (var s in Sites)
        {
            if (p.Contains(s.Replace("+", "").Replace(" ", ""))) return Nice(s);
            if (browser && t.Contains(s)) return Nice(s);
        }
        if (browser && (t.EndsWith(" / x") || t.Contains(" / x - ") || t.Contains(" / x \u2014 "))) return "X";
        return null;
    }

    static string Nice(string s) => s switch
    {
        "youtube" => "YouTube", "tiktok" => "TikTok", "9gag" => "9GAG", _ => char.ToUpperInvariant(s[0]) + s[1..]
    };
}

public static class Gate
{
    /// <summary>
    /// Mengubah guliran roda atau touchpad (banyak delta kecil) menjadi satu langkah halaman, dengan jeda,
    /// supaya satu usapan tidak meloncati beberapa halaman.
    /// </summary>
    public sealed class WheelStep
    {
        int _acc; long _lastStep = -9999, _lastMsg = -9999;
        public int Add(int delta, long nowMs)
        {
            if (nowMs - _lastMsg > 250 || Math.Sign(delta) != Math.Sign(_acc)) _acc = 0;
            _lastMsg = nowMs;
            if (nowMs - _lastStep < 260) return 0;
            _acc += delta;
            if (Math.Abs(_acc) < 90) return 0;
            int dir = _acc < 0 ? 1 : -1;
            _acc = 0; _lastStep = nowMs;
            return dir;
        }
    }
}
