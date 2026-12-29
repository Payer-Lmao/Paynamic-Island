using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Paynamic.Controls;
using Paynamic.Core;
using Paynamic.Services;

namespace Paynamic;

/// <summary>Notifikasi berantrean, HUD volume dan kecerahan, serta pulau kecil di samping.</summary>
public partial class MainWindow
{
    readonly ToastQueue _toasts = new();
    double _toastH = 68;
    bool _toastHeld, _toastArt;
    double _toastLeftMs;
    DateTime _toastSince;

    // =====================================================================
    //  Notifikasi
    // =====================================================================

    public void ShowToast(string icon, string title, string sub, int ms = 3500, int priority = 0) =>
        Push(new ToastItem { Icon = icon, Title = title, Sub = sub, Ms = ms, Priority = priority });

    /// <summary>
    /// Masukkan ke antrean. Saat pulau terbuka, kabar kecil cukup lewat header dan yang penting menunggu giliran,
    /// jadi tidak ada alarm atau pengingat yang hilang.
    /// </summary>
    public void Push(ToastItem t)
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.InvokeAsync(() => Push(t)); return; }
        if (_closed) return;
        bool busy = _mode is Mode.Expanded or Mode.Ask, muted = _set.DoNotDisturb && t.Priority < 2;
        if (muted || (t.Priority == 0 && (busy || _parked)))
        {
            if (busy && t.Priority == 0) Flash(Cut(t.Title, 34));
            return;
        }
        if (_toasts.Push(t, DateTime.Now)) ShowCurrent();
        if (_parked && t.Priority >= 2 && !_quickHidden) Enter();        // alarm tetap terlihat di atas layar penuh
        ApplyMode();
    }

    /// <summary>Isi kartu notifikasi dengan yang sedang tampil dan ukur tingginya.</summary>
    void ShowCurrent()
    {
        var t = _toasts.Current;
        if (t == null) return;

        _toastArt = t.UseArt && _hasArt;
        bool pic = t.Image is ImageSource, face = !pic && t.Robot && _set.RobotEnabled;
        ToastTile.Visibility = !_toastArt && !pic && !face ? Visibility.Visible : Visibility.Hidden;
        ToastFace.Visibility = face ? Visibility.Visible : Visibility.Collapsed;
        ToastPic.Visibility = pic ? Visibility.Visible : Visibility.Collapsed;
        ToastPicBrush.ImageSource = pic ? (ImageSource)t.Image! : null;
        ToastIcon.Kind = t.Icon;
        ToastTitle.Text = t.Title;
        ToastSub.Text = t.Sub;
        ToastSub.Visibility = t.Sub.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        ToastTitle.Margin = new Thickness(0, t.Sub.Length > 0 ? 3 : 12, 0, 0);
        WrapToast(false);

        ToastActions.Children.Clear();
        ToastActions.Visibility = t.Actions.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        for (int i = 0; i < t.Actions.Count; i++)
        {
            var (label, run) = t.Actions[i];
            var b = Button(Txt(label, "T.SemiBold", "S.12", i == 0 ? "SelFg" : "Fg"), () => { if (_toasts.Current == t) NextToast(); run(); }, "Chip");
            b.Height = 28;
            b.Padding = new Thickness(14, 0, 14, 0);
            b.Margin = new Thickness(0, 0, 8, 0);
            b.SetResourceReference(Border.CornerRadiusProperty, "R.14");
            if (i == 0) b.SetResourceReference(Border.BackgroundProperty, "SelBg");
            ToastActions.Children.Add(b);
        }
        ToastCount.Visibility = t.Countdown ? Visibility.Visible : Visibility.Collapsed;
        if (t.Countdown)
        {
            ToastCount.Jump(1);
            ToastCount.BeginAnimation(MeterBar.ValueProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(t.Ms)));
        }

        MeasureToast();
        _toastLeftMs = t.Ms;
        _toastSince = DateTime.Now;
        _toastTimer.Stop();
        if (_mode == Mode.Toast)
        {
            if (!_toastHeld) ResumeToastClock();
            if (!_set.BatterySaver) ToastBody.BeginAnimation(OpacityProperty, new DoubleAnimation(0.25, 1, TimeSpan.FromMilliseconds(240)));
        }
    }

    /// <summary>Info biasa cukup satu baris, yang penting sampai dua baris. Saat ditunjuk kursor semuanya terbaca utuh.</summary>
    void WrapToast(bool full)
    {
        ToastSub.TextWrapping = full || (_toasts.Current?.Priority ?? 0) > 0 ? TextWrapping.Wrap : TextWrapping.NoWrap;
        ToastSub.MaxHeight = full ? 130 : ToastSub.FontSize * 2.75;
    }

    void MeasureToast()
    {
        // lapisan yang tersembunyi tidak ditata WPF, jadi tanpa ini ukurannya masih milik notifikasi sebelumnya
        static void Dirty(DependencyObject o)
        {
            if (o is UIElement u) u.InvalidateMeasure();
            for (int i = 0, n = VisualTreeHelper.GetChildrenCount(o); i < n; i++) Dirty(VisualTreeHelper.GetChild(o, i));
        }
        Dirty(ToastBody);
        ToastBody.Measure(new Size(ToastW, 240));
        _toastH = Math.Clamp(Math.Ceiling(ToastBody.DesiredSize.Height), 68, 210);
    }

    void NextToast()
    {
        _toastTimer.Stop();
        _toastHeld = false;
        if (_toasts.Next(DateTime.Now) != null) ShowCurrent();
        ApplyMode();
        if (_parkedByFullscreen && _toasts.Current == null && !_parked) Leave();
    }

    void ToastClose_Click(object? sender, EventArgs e) => NextToast();

    /// <summary>Waktu tampil hanya berjalan saat notifikasi benar-benar terlihat.</summary>
    void ResumeToastClock()
    {
        if (_toasts.Current == null || _toastHeld) return;
        _toastSince = DateTime.Now;
        _toastTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(600, _toastLeftMs));
        _toastTimer.Start();
    }

    void PauseToastClock()
    {
        if (!_toastTimer.IsEnabled) return;
        _toastTimer.Stop();
        _toastLeftMs = Math.Max(1200, _toastLeftMs - (DateTime.Now - _toastSince).TotalMilliseconds);
    }

    /// <summary>Kursor di atas notifikasi: tahan, dan tampilkan teks lengkapnya.</summary>
    void HoldToast()
    {
        if (_toastHeld || _toasts.Current is not { } t) return;
        if (!t.Countdown) PauseToastClock();
        _toastHeld = true;
        WrapToast(true);
        MeasureToast();
        ApplyMode();
    }

    void ReleaseToast()
    {
        if (!_toastHeld) return;
        _toastHeld = false;
        if (_toasts.Current is not { } t) return;
        WrapToast(false);
        MeasureToast();
        if (_mode == Mode.Toast && !t.Countdown) ResumeToastClock();
    }

    // =====================================================================
    //  HUD
    // =====================================================================

    bool _hudOn;

    /// <summary>value null = hanya teks (Caps Lock, bahasa keyboard, mikrofon).</summary>
    void Hud(string icon, string text, double? value)
    {
        if (_closed || _parked) return;
        if (_mode is Mode.Expanded or Mode.Ask) { if (value == null) Flash(text); return; }
        bool fresh = !_hudOn;
        HudIcon.Morph(icon);
        HudText.Text = text;
        HudBar.Visibility = value == null ? Visibility.Collapsed : Visibility.Visible;
        HudText.HorizontalAlignment = value == null ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        HudText.Margin = value == null ? new Thickness(46, 0, 0, 0) : new Thickness(0, 0, 16, 0);
        if (value is { } v) { if (fresh) HudBar.Jump(v); else HudBar.Glide(v, 140); }
        _hudOn = true;
        _hudTimer.Stop();
        _hudTimer.Start();
        if (fresh) ApplyMode();
    }

    // =====================================================================
    //  Pulau kecil: timer berjalan, unduhan, atau mikrofon dibisukan
    // =====================================================================

    string _bubble = "";
    int _dlCount; long _dlBytes;
    bool _micMuted;

    void UpdateBubble()
    {
        string want = TimerAlive ? "timer" : _dlCount > 0 ? "download" : _micMuted ? "mic" : "";
        bool small = _mode is Mode.Idle or Mode.Compact or Mode.Hud or Mode.Tiny;
        bool show = small && !_parked && want.Length > 0;
        _aBubble.T = show ? 1 : 0;

        if (want.Length > 0)
        {
            bool fresh = want != _bubble;
            _bubble = want;
            BubbleText.Text = want switch
            {
                "timer" => TimerShort(),
                "download" => _dlCount > 1 ? $"{_dlCount} file" : Size(_dlBytes),
                _ => "Bisu"
            };
            string icon = want switch { "timer" => _tmRunning ? "pause" : "play", "download" => "download-simple", _ => "microphone-slash" };
            if (fresh) BubbleIcon.Kind = icon; else BubbleIcon.Morph(icon);
            BubbleIcon.Width = BubbleIcon.Height = want == "timer" ? 10 : 15;
            BubbleGauge.Visibility = want == "timer" ? Visibility.Visible : Visibility.Collapsed;
            if (want == "timer") BubbleGauge.Glide(TimerFrac(), _tmRunning ? 1000 : 200, true);
            BubbleRing.ToolTip = want switch { "timer" => _tmRunning ? "Jeda" : "Lanjut", "download" => "Buka folder Unduhan", _ => "Nyalakan mikrofon" };

            BubbleBody.Measure(new Size(200, 36));
            double w = Math.Round(36 + BubbleBody.DesiredSize.Width);
            if (Math.Abs(w - _bw.Target) > 3 || fresh)
            {
                _bw.Target = w;
                if (fresh || _aBubble.V < 0.05) _bw.Snap(w);
            }
        }
        if (_aBubble.V != _aBubble.T) StartLoop();
    }

    static string Size(long b) => b < 1024 * 1024 ? $"{Math.Max(1, b / 1024)} KB" : b < 1L << 30 ? $"{b / 1048576.0:0.#} MB" : $"{b / 1073741824.0:0.##} GB";

    void BubbleRing_Click(object? sender, EventArgs e)
    {
        switch (_bubble)
        {
            case "timer": ToggleTimer(); break;
            case "download": OpenPath(DownloadWatcher.DownloadsDir()); break;
            case "mic": ToggleMic(); break;
        }
    }

    void BubbleBody_Click(object? sender, EventArgs e)
    {
        switch (_bubble)
        {
            case "timer": OpenPage("timer"); break;
            case "download": OpenPath(DownloadWatcher.DownloadsDir()); break;
            case "mic": OpenPage("tools"); break;
        }
    }
}
