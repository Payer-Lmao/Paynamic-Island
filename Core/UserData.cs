using System;
using System.Collections.Generic;
using System.IO;

namespace Paynamic.Core;

public sealed class AlarmItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Time { get; set; } = "07:00";
    public string Label { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public bool Daily { get; set; } = false;
    public string LastFired { get; set; } = "";
}

public sealed class NoteItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Text { get; set; } = "";
    public DateTime Created { get; set; } = DateTime.Now;
}

public sealed class TimerItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Label { get; set; } = "";
    public DateTime EndsAt { get; set; } = DateTime.Now;
}

public sealed class TodoItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Title { get; set; } = "";
    public DateTime Date { get; set; } = DateTime.Today;
    public string Start { get; set; } = "";     // "HH:mm" atau kosong
    public string End { get; set; } = "";
    public bool Done { get; set; }
    public bool Reminded { get; set; }

    public string TimeText => Start.Length == 0 ? "" : (End.Length == 0 ? Start : Start + "-" + End);

    public DateTime? StartAt =>
        TimeSpan.TryParseExact(Start, "hh\\:mm", System.Globalization.CultureInfo.InvariantCulture, out var t) ? Date.Date + t : null;
}

/// <summary>Data pengguna di %AppData%\Paynamic\data.json.</summary>
public sealed class UserData
{
    public List<AlarmItem> Alarms { get; set; } = new();
    public List<NoteItem> Notes { get; set; } = new();
    public List<TimerItem> Timers { get; set; } = new();
    public List<TodoItem> Todos { get; set; } = new();
    public List<string> Shelf { get; set; } = new();
    public int WaterMl { get; set; }
    public string WaterDate { get; set; } = "";
    public DateTime LastWaterAt { get; set; } = DateTime.MinValue;
    public int FocusSecToday { get; set; }
    public int FocusSessionsToday { get; set; }
    public string FocusDate { get; set; } = "";
    public Dictionary<string, int> FocusWeek { get; set; } = new();   // yyyy-MM-dd -> detik
    public int Xp { get; set; }
    public Dictionary<string, double> LyricOffset { get; set; } = new();  // kunci lagu -> geser detik
    public List<string> LyricHidden { get; set; } = new();                // lagu yang liriknya ditandai salah

    static string FilePath => Path.Combine(SafeFile.DataDir, "data.json");

    public static UserData Load()
    {
        var d = SafeFile.Load<UserData>(FilePath) ?? new();
        d.Alarms ??= new(); d.Notes ??= new(); d.Timers ??= new(); d.Todos ??= new(); d.Shelf ??= new();
        d.FocusWeek ??= new(); d.LyricOffset ??= new(); d.LyricHidden ??= new();
        return d;
    }

    public void Save() => SafeFile.SaveSoon(FilePath, this);

    public void RolloverDay(DateTime now)
    {
        string today = now.ToString("yyyy-MM-dd");
        if (WaterDate != today) { WaterDate = today; WaterMl = 0; }
        if (FocusDate != today) { FocusDate = today; FocusSecToday = 0; FocusSessionsToday = 0; }
        var old = new List<string>();
        foreach (var k in FocusWeek.Keys) if (DateTime.TryParse(k, out var d) && (now.Date - d).TotalDays > 14) old.Add(k);
        foreach (var k in old) FocusWeek.Remove(k);
    }

    public void AddFocus(int seconds, DateTime now)
    {
        if (seconds <= 0) return;
        RolloverDay(now);
        FocusSecToday += seconds;
        string k = now.ToString("yyyy-MM-dd");
        FocusWeek[k] = FocusWeek.TryGetValue(k, out var v) ? v + seconds : seconds;
    }
}
