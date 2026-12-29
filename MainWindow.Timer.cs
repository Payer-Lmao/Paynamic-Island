using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Paynamic.Controls;
using Paynamic.Core;

namespace Paynamic;

/// <summary>Pomodoro (fokus, istirahat, istirahat panjang), timer biasa, dan stopwatch.</summary>
public partial class MainWindow
{
    string _tmMode = "focus";          // focus | timer | stopwatch
    string _phase = "focus";           // focus | break | long
    int _round = 1;
    bool _tmRunning, _tmPaused;
    DateTime _tmEnd, _swStart, _focusMark;
    double _tmRemain = 25 * 60, _tmTotal = 25 * 60, _swElapsed, _focusCarry;
    int _timerPreset = 10;

    /// <summary>Timer sedang berjalan atau dijeda di tengah jalan.</summary>
    bool TimerAlive => _tmRunning || _tmPaused;

    int PhaseSeconds() => (_phase == "focus" ? _set.FocusMin : _phase == "break" ? _set.BreakMin : _set.LongBreakMin) * 60;

    string TimerModeLabel() => _tmMode switch
    {
        "timer" => "Timer",
        "stopwatch" => "Stopwatch",
        _ => _phase == "focus" ? $"Fokus {_round} dari {_set.FocusRounds}" : _phase == "break" ? "Istirahat" : "Istirahat panjang"
    };

    double TimerSeconds() => _tmMode == "stopwatch"
        ? (_tmRunning ? (DateTime.Now - _swStart).TotalSeconds : _swElapsed)
        : (_tmRunning ? Math.Max(0, (_tmEnd - DateTime.Now).TotalSeconds) : _tmRemain);

    double TimerFrac()
    {
        double s = TimerSeconds();
        return _tmMode == "stopwatch" ? s % 60 / 60 : _tmTotal > 0 ? Math.Clamp(s / _tmTotal, 0, 1) : 0;
    }

    string TimerShort() => FmtClock(_tmMode == "stopwatch" ? Math.Floor(TimerSeconds()) : TimerSeconds());

    /// <summary>Durasi di Pengaturan berubah: pakai langsung kalau sesi belum dimulai.</summary>
    void SyncTimerToSettings()
    {
        if (!TimerAlive && _tmMode == "focus") _tmTotal = _tmRemain = PhaseSeconds();
    }

    void TimerMode_Click(object? sender, EventArgs e) => SetTimerMode((string)((FrameworkElement)sender!).Tag);

    void SetTimerMode(string mode)
    {
        if (mode == _tmMode) return;
        if (_tmRunning) PauseTimer();
        _tmPaused = false;
        _tmMode = mode;
        if (mode == "focus") { _phase = "focus"; _round = 1; _tmTotal = _tmRemain = PhaseSeconds(); }
        else if (mode == "timer") _tmTotal = _tmRemain = _timerPreset * 60;
        else _swElapsed = 0;
        UpdateTimerUi();
        UpdateBubble();
    }

    void TimerPlay_Click(object? sender, EventArgs e) => ToggleTimer();

    void ToggleTimer()
    {
        if (_tmRunning) PauseTimer(); else StartTimer();
        UpdateTimerUi();
        UpdateBubble();
    }

    void TimerReset_Click(object? sender, EventArgs e)
    {
        if (_tmRunning) PauseTimer();
        _tmPaused = false;
        if (_tmMode == "stopwatch") _swElapsed = 0;
        else if (_tmMode == "focus") { _phase = "focus"; _round = 1; _tmTotal = _tmRemain = PhaseSeconds(); }
        else _tmRemain = _tmTotal;
        UpdateTimerUi();
        UpdateBubble();
    }

    void TimerSkip_Click(object? sender, EventArgs e)
    {
        if (_tmMode != "focus") return;
        if (_tmRunning) PauseTimer();
        _tmPaused = false;
        AdvancePhase(false);
        UpdateTimerUi();
        UpdateBubble();
    }

    void StartTimer()
    {
        var now = DateTime.Now;
        if (_tmMode == "stopwatch") _swStart = now - TimeSpan.FromSeconds(_swElapsed);
        else
        {
            if (_tmRemain <= 0) _tmRemain = _tmTotal;
            _tmEnd = now + TimeSpan.FromSeconds(_tmRemain);
        }
        _focusMark = now;
        _tmRunning = true; _tmPaused = false;
        _guardLast = "";
    }

    void PauseTimer()
    {
        var now = DateTime.Now;
        BankFocus(now);
        if (_tmMode == "stopwatch") _swElapsed = (now - _swStart).TotalSeconds;
        else _tmRemain = Math.Max(0, (_tmEnd - now).TotalSeconds);
        _tmRunning = false; _tmPaused = true;
        _data.Save();
    }

    /// <summary>
    /// Catat waktu fokus dari jam sebenarnya (bukan jumlah detak timer) dan simpan berkala, jadi tidak hilang kalau
    /// aplikasi ditutup. Jeda besar berarti laptop tidur; yang dihitung hanya sampai sesi seharusnya selesai.
    /// </summary>
    void BankFocus(DateTime now)
    {
        if (!_tmRunning || _tmMode != "focus" || _phase != "focus") { _focusMark = now; return; }
        var until = now < _tmEnd ? now : _tmEnd;
        double sec = (until - _focusMark).TotalSeconds;
        _focusMark = now;
        if (sec <= 0 || sec > 90 * 60) return;
        _focusCarry += sec;
        int whole = (int)_focusCarry;
        _focusCarry -= whole;
        _data.AddFocus(whole, now);
    }

    void AdvancePhase(bool completed)
    {
        if (_phase == "focus")
        {
            if (completed) { _data.FocusSessionsToday++; AddXp(Levels.Focus); }
            _phase = _round % Math.Max(1, _set.FocusRounds) == 0 ? "long" : "break";
        }
        else
        {
            _round = _phase == "long" ? 1 : _round + 1;
            _phase = "focus";
        }
        _tmTotal = _tmRemain = PhaseSeconds();
    }

    /// <summary>Dipanggil tiap detik.</summary>
    void TickFocusTimer(DateTime now)
    {
        if (!_tmRunning) return;
        if (_tmMode != "stopwatch")
        {
            BankFocus(now);
            if (now.Second == 0) _data.Save();
            if (now >= _tmEnd) { FinishTimer(); return; }
            CheckGuard(now);
        }
        UpdateBubble();
        if (_mode == Mode.Expanded && _pageKey == "timer") UpdateTimerUi();
    }

    void FinishTimer()
    {
        _tmRunning = false; _tmPaused = false; _tmRemain = 0;
        Chime(false);
        if (_tmMode == "focus")
        {
            bool wasFocus = _phase == "focus";
            AdvancePhase(true);
            int min = PhaseSeconds() / 60;
            var t = new ToastItem
            {
                Icon = wasFocus ? "coffee" : "target", Key = "focus", Priority = 2, Ms = 14000,
                Title = wasFocus ? "Sesi fokus selesai" : "Istirahat selesai",
                Sub = wasFocus ? $"Bagus! Istirahat {min} menit dulu." : $"Siap untuk {min} menit berikutnya?",
                Click = () => OpenPage("timer")
            };
            if (_set.FocusAutoNext) { StartTimer(); t.Sub = wasFocus ? $"Istirahat {min} menit sudah dimulai." : $"Fokus {min} menit sudah dimulai."; t.Ms = 6000; }
            else t.Actions.Add((wasFocus ? "Mulai istirahat" : "Mulai fokus", () => { if (!_tmRunning) ToggleTimer(); }));
            Push(t);
            _robot.Say(wasFocus ? Emo.Excited : Emo.Happy, 5);
        }
        else
        {
            _tmRemain = _tmTotal;
            Push(new ToastItem { Icon = "hourglass", Key = "focus", Priority = 2, Ms = 14000, Title = "Timer selesai", Sub = $"{FmtDur((int)_tmTotal)} sudah lewat",
                Actions = { ("Ulangi", () => { if (!_tmRunning) ToggleTimer(); }) } });
            _robot.Say(Emo.Excited, 5);
        }
        _data.Save();
        UpdateTimerUi();
        UpdateBubble();
    }

    static string FmtClock(double sec)
    {
        int t = (int)Math.Max(0, Math.Ceiling(sec));
        return t >= 3600 ? $"{t / 3600}:{t % 3600 / 60:00}:{t % 60:00}" : $"{t / 60:00}:{t % 60:00}";
    }

    static string FmtDur(int sec)
    {
        int m = sec / 60;
        return m >= 60 ? (m % 60 == 0 ? $"{m / 60} jam" : $"{m / 60} j {m % 60} m") : $"{m} menit";
    }

    static readonly Brush Green = Frozen(0x34, 0xC7, 0x59);

    void UpdateTimerUi()
    {
        TimerText.Text = TimerShort();
        TimerText.SetResourceReference(TextBlock.FontSizeProperty, TimerText.Text.Length > 5 ? "S.22" : "S.28");
        bool rest = _tmMode == "focus" && _phase != "focus";
        TimerRing.Fill = rest ? Green : _accent;
        if (_tmRunning) TimerRing.Glide(_tmMode == "stopwatch" ? TimerFrac() : Math.Max(0, TimerFrac() - 1 / Math.Max(1, _tmTotal)), 1000, true);
        else TimerRing.Glide(TimerFrac(), 450, false);
        TimerLabel.Text = TimerModeLabel();
        TimerPlayIcon.Morph(_tmRunning ? "pause" : "play");
        TimerSkip.Visibility = _tmMode == "focus" ? Visibility.Visible : Visibility.Collapsed;
        TimerStats.Text = FmtDur(_data.FocusSecToday);
        TimerSessions.Text = _data.FocusSessionsToday == 0 ? "Belum ada sesi" : $"{_data.FocusSessionsToday} sesi selesai";
        ModeFocus.Selected = _tmMode == "focus"; ModeTimer.Selected = _tmMode == "timer"; ModeStopwatch.Selected = _tmMode == "stopwatch";

        BuildRounds();
        BuildPresets();
        FillWeek(TimerWeek, 34);
    }

    string _roundsKey = "", _presetKey = "";

    void BuildRounds()
    {
        TimerRounds.Visibility = _tmMode == "focus" ? Visibility.Visible : Visibility.Collapsed;
        string key = $"{_round}|{_phase}|{_set.FocusRounds}";
        if (key == _roundsKey) return;
        _roundsKey = key;
        TimerRounds.Children.Clear();
        for (int i = 1; i <= _set.FocusRounds; i++)
        {
            bool done = i < _round || (i == _round && _phase != "focus"), now = i == _round && _phase == "focus";
            var dot = new Border { Width = now ? 22 : 8, Height = 8, Margin = new Thickness(0, 0, 6, 0) };
            dot.SetResourceReference(Border.CornerRadiusProperty, "R.8");
            dot.SetResourceReference(Border.BackgroundProperty, done || now ? "Accent" : "TrackBrush");
            TimerRounds.Children.Add(dot);
        }
        TimerRounds.Children.Add(At(Txt(_phase == "focus" ? "lalu istirahat" : "isi tenaga dulu", "T.Medium", "S.11", "FgDim"), 4));
    }

    void BuildPresets()
    {
        TimerPresets.Visibility = _tmMode == "timer" ? Visibility.Visible : Visibility.Collapsed;
        string key = $"{_timerPreset}|{_tmMode}";
        if (key == _presetKey) return;
        _presetKey = key;
        TimerPresets.Children.Clear();
        foreach (int m in new[] { 3, 5, 10, 15, 30 })
        {
            var chip = Button(Txt(m + "m", "T.SemiBold", "S.11"), () =>
            {
                _timerPreset = m; _tmTotal = _tmRemain = m * 60; StartTimer(); UpdateTimerUi(); UpdateBubble();
            }, "Chip", $"Mulai timer {m} menit");
            chip.Padding = new Thickness(8, 0, 8, 0);
            chip.Margin = new Thickness(0, 0, 5, 0);
            chip.Selected = m == _timerPreset;
            TimerPresets.Children.Add(chip);
        }
    }

    /// <summary>Tujuh batang fokus seminggu terakhir, hari ini di kanan.</summary>
    void FillWeek(Panel host, double height)
    {
        var today = DateTime.Today;
        var sec = Enumerable.Range(0, 7).Select(i => _data.FocusWeek.GetValueOrDefault(today.AddDays(i - 6).ToString("yyyy-MM-dd"), 0)).ToArray();
        int max = Math.Max(60, sec.Max());
        host.Children.Clear();
        for (int i = 0; i < 7; i++)
        {
            var d = today.AddDays(i - 6);
            var bar = new Border { Width = 9, Height = Math.Max(4, height * sec[i] / max), VerticalAlignment = VerticalAlignment.Bottom, ToolTip = $"{d.ToString("dddd", Id)}: {FmtDur(sec[i])}" };
            bar.SetResourceReference(Border.CornerRadiusProperty, "R.8");
            bar.SetResourceReference(Border.BackgroundProperty, sec[i] > 0 ? "Accent" : "TrackBrush");
            if (i < 6) bar.Opacity = 0.6;
            var day = Txt(DayLetters[((int)d.DayOfWeek + 6) % 7], i == 6 ? "T.Bold" : "T.Medium", "S.9", i == 6 ? "Fg" : "FgDim");
            day.HorizontalAlignment = HorizontalAlignment.Center;
            var sp = Stack(bar, At(day, 0, 3)); sp.VerticalAlignment = VerticalAlignment.Bottom;
            host.Children.Add(sp);
        }
    }

    // ---------- penjaga fokus ----------

    string _guardLast = "";
    DateTime _guardAt;

    /// <summary>Robot menegur kalau situs hiburan dibuka saat sesi fokus. Judul jendela hanya dibaca, tidak disimpan.</summary>
    void CheckGuard(DateTime now)
    {
        if (!_set.FocusGuard || _tmMode != "focus" || _phase != "focus" || now.Second % 3 != 0) return;
        var (title, proc) = Native_Foreground();
        string? site = DistractionGuard.Match(title, proc);
        if (site == null) { _guardLast = ""; return; }
        if (site == _guardLast && (now - _guardAt).TotalSeconds < 60) return;
        _guardLast = site; _guardAt = now;
        _robot.Say(Emo.Angry, 6);
        Push(new ToastItem
        {
            Icon = "warning", Robot = true, Key = "guard", Priority = 1, Ms = 6000,
            Title = $"Hei, {site} nanti dulu", Sub = $"Fokus tinggal {TimerShort()}. Kamu pasti bisa!"
        });
    }

    static (string, string) Native_Foreground() => Services.Native.ForegroundInfo();
}
