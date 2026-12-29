using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Paynamic.Core;
using Paynamic.Services;

namespace Paynamic;

/// <summary>Halaman robot (suasana hati, level) dan halaman catatan, alarm, timer.</summary>
public partial class MainWindow
{
    // =====================================================================
    //  Robot
    // =====================================================================

    static string MoodText(Emo e) => e switch
    {
        Emo.Neutral => "Lagi santai, menemani kamu kerja.", Emo.Happy => "Lagi senang!", Emo.Sleepy => "Mulai ngantuk...", Emo.Sleeping => "Zzz... jangan berisik ya.",
        Emo.Yawn => "Hoaam...", Emo.Startled => "Eh, kaget!", Emo.Confused => "Bingung, kok diklik terus?", Emo.Copy => "Menyalin sesuatu.",
        Emo.Paste => "Menempel sesuatu.", Emo.Snap => "Cekrek! Foto layar.", Emo.Love => "Jatuh cinta.", Emo.Cat => "Mode kucing. Meow.",
        Emo.Uwu => "UwU.", Emo.Blush => "Malu-malu.", Emo.Squint => "Ketawa geli.", Emo.Sad => "Agak sedih.", Emo.Thinking => "Lagi mikir...",
        Emo.Excited => "Semangat!", Emo.Music => "Ikut joget.", Emo.Drink => "Glek, glek, glek.", Emo.Angry => "Hmph! Ayo fokus.", Emo.Cool => "Keren, kan?", _ => ""
    };

    void UpdateRobotPage()
    {
        int l = Levels.Of(_data.Xp);
        RobotTitle.Text = $"Level {l}, {Levels.Title(l)}";
        RobotXp.Text = $"{_data.Xp - Levels.XpFor(l)} / {Levels.XpFor(l + 1) - Levels.XpFor(l)} poin";
        RobotBar.Glide(Levels.Progress(_data.Xp));
        RobotMood.Text = _set.RobotEnabled ? MoodText(_robot.Face.Current) : "Robot sedang dimatikan. Nyalakan di Pengaturan, bagian Robot.";
    }

    /// <summary>Tambah poin robot dari fokus, tugas, minum, dan istirahat mata. Naik level dirayakan.</summary>
    void AddXp(int xp)
    {
        int before = Levels.Of(_data.Xp);
        _data.Xp = Math.Max(0, _data.Xp + xp);
        int now = Levels.Of(_data.Xp);
        if (now > before)
        {
            string gift = now switch { 2 => " Headphone terbuka!", 3 => " Halo terbuka!", 5 => " Topi toga terbuka!", _ => "" };
            Push(new ToastItem { Icon = "trophy", Robot = true, Title = $"Robot naik ke level {now}", Sub = Levels.Title(now) + "." + gift, Ms = 6000, Priority = 1, Key = "level", Click = () => OpenPage("robot") });
            _robot.Say(Emo.Excited, 5);
        }
        if (_pageKey == "robot") UpdateRobotPage();
    }

    void Chat_Click(object? sender, EventArgs e) => OpenAsk();
    void Dress_Click(object? sender, EventArgs e) => App.Current.OpenSettings("robot");

    void RandomFace_Click(object? sender, EventArgs e)
    {
        var pool = new[] { Emo.Happy, Emo.Uwu, Emo.Cat, Emo.Blush, Emo.Squint, Emo.Love, Emo.Excited, Emo.Thinking, Emo.Sad, Emo.Startled, Emo.Music, Emo.Cool, Emo.Angry }.Where(x => x != _robot.Face.Current).ToArray();
        _robot.Say(pool[Random.Shared.Next(pool.Length)], 3);
        UpdateRobotPage();
    }

    // =====================================================================
    //  Catatan, alarm, timer
    // =====================================================================

    void Quick_Click(object? sender, EventArgs e) => OpenAsk((string)((FrameworkElement)sender!).Tag);

    void RefreshNotesUi()
    {
        NotesList.Children.Clear();
        foreach (var n in _data.Notes.OrderByDescending(x => x.Created))
        {
            var note = n;
            var text = Txt(Cut(note.Text, 120), "T.SemiBold", "S.12");
            var row = Row(null, text, note.Created.ToString("d MMM", Id), () => { _data.Notes.Remove(note); _data.Save(); RefreshNotesUi(); });
            row.ToolTip = note.Text + "\n\nKlik untuk menyalin";
            row.Cursor = System.Windows.Input.Cursors.Hand;
            row.MouseLeftButtonUp += async (_, ev) => { ev.Handled = true; if (await CopyText(note.Text)) Flash("Catatan disalin"); };
            NotesList.Children.Add(row);
        }
        if (_data.Notes.Count == 0) NotesList.Children.Add(Empty("notebook", "Belum ada catatan"));
        RefreshAlarmList();
    }

    readonly List<(TimerItem Item, TextBlock Left)> _timerRows = new();
    string _alarmKey = "";

    void RefreshAlarmList()
    {
        _alarmKey = AlarmKey();
        AlarmList.Children.Clear();
        _timerRows.Clear();
        foreach (var t in _data.Timers.OrderBy(x => x.EndsAt))
        {
            var tm = t;
            var row = Row(At(Pic("hourglass", 14, "Accent"), 0, 0, 9), Txt(tm.Label.Length > 0 ? tm.Label : "Timer", "T.SemiBold", "S.12"), Remaining(tm), () => { _data.Timers.Remove(tm); _data.Save(); RefreshAlarmList(); });
            _timerRows.Add((tm, ((Grid)row.Child).Children.OfType<TextBlock>().Last()));
            AlarmList.Children.Add(row);
        }
        foreach (var a in _data.Alarms.OrderBy(x => x.Time))
        {
            var al = a;
            var bell = Button(Pic(al.Enabled ? "alarm" : "bell-slash", 14, al.Enabled ? "Accent" : "FgFaint"), () => { al.Enabled = !al.Enabled; _data.Save(); RefreshAlarmList(); }, "Round", al.Enabled ? "Klik untuk mematikan" : "Klik untuk menyalakan");
            bell.Width = bell.Height = 22; bell.Margin = new Thickness(-4, 0, 5, 0);
            AlarmList.Children.Add(Row(bell, Txt(al.Label.Length > 0 ? al.Label : "Alarm", "T.SemiBold", "S.12", al.Enabled ? "Fg" : "FgDim"), al.Time + (al.Daily ? ", tiap hari" : ""), () => { _data.Alarms.Remove(al); _data.Save(); RefreshAlarmList(); }));
        }
        if (AlarmList.Children.Count == 0) AlarmList.Children.Add(Empty("alarm", "Belum ada alarm atau timer"));
    }

    string AlarmKey() => string.Join(",", _data.Timers.Select(t => t.Id)) + "|" + string.Join(",", _data.Alarms.Select(a => a.Id + a.Enabled));

    static string Remaining(TimerItem t)
    {
        int s = (int)Math.Max(0, Math.Ceiling((t.EndsAt - DateTime.Now).TotalSeconds));
        return FmtClock(s);
    }

    /// <summary>Tiap detik hanya angka hitung mundurnya yang diganti, daftar tidak dibangun ulang.</summary>
    void TickTimers()
    {
        if (AlarmKey() != _alarmKey) { RefreshAlarmList(); return; }
        foreach (var (item, left) in _timerRows) left.Text = Remaining(item);
    }
}
