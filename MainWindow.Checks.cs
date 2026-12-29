using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Paynamic.Core;
using Paynamic.Services;
using Forms = System.Windows.Forms;

namespace Paynamic;

/// <summary>Pemeriksaan berkala: tiap detik (alarm, timer, pengingat) dan tiap dua detik (layar penuh, baterai, kamera).</summary>
public partial class MainWindow
{
    DateTime _day = DateTime.MinValue, _lastTickAt = DateTime.Now, _askIdleSince = DateTime.MinValue;
    DateTime _lastWaterRemind = DateTime.Now, _lastWeatherTry = DateTime.MinValue, _lastCalTry = DateTime.MinValue, _lastRain = DateTime.MinValue;
    int _lastMinute = -1;
    readonly HashSet<string> _reminded = new();

    void OnTick(object? sender, EventArgs e)
    {
        var now = DateTime.Now;
        if (now.Date != _day)
        {
            bool first = _day == DateTime.MinValue;
            _day = now.Date;
            _data.RolloverDay(now);
            if (_reminded.Count > 400) _reminded.Clear();
            if (!first) { _calSel = now.Date; _calMonth = new DateTime(now.Year, now.Month, 1); UpdatePageContent(); }
        }

        CheckPrayerAlert();
        CheckAlarms(now);
        CheckTodos(now);
        CheckWater(now);
        CheckEyes(now);
        TickFocusTimer(now);
        _lastTickAt = now;

        if (now.Minute != _lastMinute)
        {
            _lastMinute = now.Minute;
            UpdateClock(now);
            _ = RefreshExternalAsync();
            if (_mode == Mode.Expanded && _pageKey is "prayer" or "widgets") UpdatePageContent();
        }

        if (_mode == Mode.Expanded)
        {
            if (_pageKey == "notes") TickTimers();
            else if (_pageKey == "robot") UpdateRobotPage();
        }

        // pil musik yang dijeda kembali ke wajah robot, dan pulau mengecil kalau lama sepi
        if ((_mode == Mode.Compact && !_state.Playing) || (_mode == Mode.Idle && _set.ShrinkIdle)) ApplyMode();

        if (_mode == Mode.Ask && !IsActive && !_asking && !CursorOverPill())
        {
            if (_askIdleSince == DateTime.MinValue) _askIdleSince = now;
            else if ((now - _askIdleSince).TotalSeconds > 4) CloseAsk(false);
        }
        else _askIdleSince = DateTime.MinValue;

        // jaga-jaga kalau Windows tidak mengabari bahwa kursor sudah pergi
        if ((_hover || _toastHeld) && !_dragging && !_seeking && !_leaveTimer.IsEnabled && !CursorOverPill()) _leaveTimer.Start();
    }

    void CheckAlarms(DateTime now)
    {
        bool changed = false;
        foreach (var a in _data.Alarms.ToList())
        {
            if (AlarmLogic.Due(a, _lastTickAt, now) is not { } at) continue;
            a.LastFired = AlarmLogic.Stamp(at);
            if (!a.Daily) _data.Alarms.Remove(a);
            changed = true;
            Ring("alarm", "Alarm " + a.Time, a.Label.Length > 0 ? a.Label : "Waktunya!", a.Label.Length > 0 ? a.Label : "Alarm " + a.Time);
        }
        foreach (var t in _data.Timers.Where(t => now >= t.EndsAt).ToList())
        {
            _data.Timers.Remove(t);
            changed = true;
            Ring("hourglass", "Timer selesai", t.Label.Length > 0 ? t.Label : "Waktu habis", t.Label.Length > 0 ? t.Label : "Timer");
        }
        if (changed) { _data.Save(); if (_pageKey == "notes") RefreshAlarmList(); }
    }

    void Ring(string icon, string title, string sub, string label)
    {
        Chime(true);
        Push(new ToastItem
        {
            Icon = icon, Title = title, Sub = sub, Ms = 30000, Priority = 2,
            Click = StopSound,
            Actions =
            {
                ("Selesai", StopSound),
                ("Tunda 5 menit", () => { StopSound(); _data.Timers.Add(new TimerItem { Label = label, EndsAt = DateTime.Now.AddMinutes(5) }); _data.Save(); })
            }
        });
        _robot.Say(Emo.Excited, 8);
    }

    void CheckWater(DateTime now)
    {
        if (!_set.WaterEnabled || now.Hour < 7 || now.Hour > 22 || Native.IdleMs() > 5 * 60000) return;
        var last = _data.LastWaterAt > _lastWaterRemind ? _data.LastWaterAt : _lastWaterRemind;
        if ((now - last).TotalMinutes < Math.Max(15, _set.WaterIntervalMin)) return;
        _lastWaterRemind = now;
        int left = Math.Max(0, _set.WaterGoalMl - _data.WaterMl);
        Push(new ToastItem
        {
            Icon = "drop", Key = "water", Title = "Minum dulu, yuk", Sub = left > 0 ? $"Kurang {left} ml lagi hari ini" : "Target hari ini sudah tercapai", Ms = 8000, Priority = 1,
            Actions = { ("Sudah, +250 ml", () => AddWater(250)) }
        });
        _robot.Say(Emo.Drink, 4);
    }

    /// <summary>Muat ulang cuaca dan kalender di latar belakang, paling sering tiap 20 menit.</summary>
    async Task RefreshExternalAsync()
    {
        try
        {
            var now = DateTime.Now;
            if ((now - _lastWeatherTry).TotalMinutes >= 20)
            {
                _lastWeatherTry = now;
                var c = _set.ResolveCity();
                var w = await WeatherService.GetAsync(c.Lat, c.Lon);
                if (_closed) return;
                _weatherTried = true;
                if (w != null) { _weather = w; CheckRain(w, now); }
                else _lastWeatherTry = now.AddMinutes(-17);               // gagal: coba lagi 3 menit kemudian
                if (_pageKey == "widgets") RefreshWidgets();
            }
            if ((now - _lastCalTry).TotalMinutes >= 20)
            {
                _lastCalTry = now;
                string url = Secrets.Unprotect(_set.IcsUrlEnc);
                if (await CalendarService.RefreshAsync(url, true) && !_closed && _pageKey == "today") RefreshToday();
            }
        }
        catch (Exception ex) { Log.Write(ex); }
    }

    void CheckRain(WeatherNow w, DateTime now)
    {
        if (!_set.RainAlerts || w.RainNow >= 0.1 || w.RainNext < 0.4 || (now - _lastRain).TotalHours < 4) return;
        _lastRain = now;
        Push(new ToastItem { Icon = "umbrella", Title = "Sebentar lagi hujan", Sub = $"Perkiraan satu jam ke depan di {_set.ResolveCity().Name}", Ms = 6000, Priority = 1, Key = "rain" });
    }

    // =====================================================================
    //  Tiap dua detik
    // =====================================================================

    bool _parkedByFullscreen, _mic, _cam, _checkingPrivacy;

    void PollSystem()
    {
        if (_closed || !_ready) return;
        if (!_quickHidden)
        {
            if (_set.Monitor == "cursor" && _mode <= Mode.Compact && HomeScreen().Bounds != _screen) Place();
            bool hide = ParkedByUser || (Native.IsFullscreenOn(_screen, Hwnd) && (_set.Fullscreen != "music" || !MusicAlive));
            _parkedByFullscreen = hide;
            if (hide && !_parked && _mode is not (Mode.Ask or Mode.Expanded or Mode.Toast)) Leave();
            else if (!hide && _parked) Enter();
            if (!_parked) Native.KeepOnTop(Hwnd);
        }
        PollBattery();
        PollPrivacy();
    }

    async void PollPrivacy()
    {
        if (!_set.PrivacyDots) { if (_mic || _cam) { _mic = _cam = false; ApplyMode(); StartLoop(); } return; }
        if (_checkingPrivacy) return;
        _checkingPrivacy = true;
        try
        {
            var (mic, cam, _) = await PrivacyMonitor.CheckAsync();
            if (_closed || (mic == _mic && cam == _cam)) return;
            _mic = mic; _cam = cam;
            ApplyMode();
            StartLoop();
        }
        catch { }
        finally { _checkingPrivacy = false; }
    }

    bool _hasBattery, _plugged, _lowWarned;
    bool? _plugState;
    int _batPct, _batSecondsLeft = -1;

    void PollBattery()
    {
        try
        {
            var ps = Forms.SystemInformation.PowerStatus;
            _hasBattery = ps.BatteryChargeStatus != Forms.BatteryChargeStatus.Unknown && (ps.BatteryChargeStatus & Forms.BatteryChargeStatus.NoSystemBattery) == 0;
            if (!_hasBattery) return;

            _batPct = (int)Math.Round(Math.Clamp(ps.BatteryLifePercent, 0f, 1f) * 100);
            _plugged = ps.PowerLineStatus == Forms.PowerLineStatus.Online;
            _batSecondsLeft = ps.BatteryLifeRemaining;

            if (_set.BatteryAlerts)
            {
                if (_plugState is bool before && before != _plugged)
                {
                    ShowToast(_plugged ? "battery-charging" : "battery-full", _plugged ? "Mengisi daya" : "Memakai baterai", $"Baterai {_batPct}%", 3000);
                    if (_plugged) _robot.Say(Emo.Love, 3);
                }
                if (!_plugged && _batPct <= 20 && !_lowWarned)
                {
                    _lowWarned = true;
                    ShowToast("battery-low", $"Baterai tinggal {_batPct}%", "Colok charger sebelum kerjaanmu hilang.", 6000, 1);
                    _robot.Say(Emo.Sad, 5);
                }
            }
            if (_plugged || _batPct > 25) _lowWarned = false;
            _plugState = _plugged;
        }
        catch { }
    }
}
