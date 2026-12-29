using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Paynamic.Controls;
using Paynamic.Core;
using Paynamic.Services;

namespace Paynamic;

/// <summary>
/// Gerak pulau. Setiap frame hanya memindahkan pegas, menggambar satu bentuk, dan mengubah transform serta opacity.
/// Tidak ada ukuran elemen yang berubah selama animasi, jadi WPF tidak pernah menghitung layout di tengah gerakan.
/// </summary>
public partial class MainWindow
{
    enum Mode { Tiny, Idle, Compact, Hud, Toast, Expanded, Ask }

    const double PillH = 36, FloatTop = 8;
    const double ExpW = 604, ExpH = 214, AskW = 604, AskH = 294, ToastW = 388;

    Mode _mode = Mode.Idle;
    readonly Spring _w = new(120, 300, 28), _h = new(PillH, 300, 28), _r = new(18, 300, 28, 0.02);
    readonly Spring _drop = new(-1, 170, 23, 0.002);        // 0 = di tempat, -1 = tersembunyi di atas layar
    Fade _aIdle, _aCompact, _aHud, _aToast, _aExp, _aAsk, _aGlow, _aBubble;
    readonly Spring _bw = new(36, 300, 30);
    ShapeInfo _shape = new() { Cx = StageW / 2, Top = FloatTop, W = 120, H = PillH, R = 18 };
    Color _glow = Colors.Transparent, _glowTo = Colors.Transparent;

    bool _loopOn, _parked;
    TimeSpan _lastRt = TimeSpan.MinValue;
    DateTime _calmSince = DateTime.Now;

    bool MusicAlive => _state.HasTrack && (_state.Playing || (DateTime.Now - _pausedAt).TotalSeconds < 8);
    bool WideCompact => _set.ShowLyrics && _lyrics != null;

    Mode Desired()
    {
        if (_askOpen) return Mode.Ask;
        if (_dragging) return Mode.Expanded;
        if (_hover && !_toastHeld) return Mode.Expanded;
        if (_hudOn && !_toastHeld) return Mode.Hud;
        if (_toasts.Current != null) return Mode.Toast;
        if (MusicAlive) return Mode.Compact;
        if (_set.ShrinkIdle && (DateTime.Now - _calmSince).TotalSeconds > 6) return Mode.Tiny;
        return Mode.Idle;
    }

    double IdleW
    {
        get
        {
            bool px = ThemeManager.Current.Pixel;
            double w = _set.RobotEnabled ? 96 : 30;
            if (IdleClock.Visibility == Visibility.Visible) w += (px ? 48 : 40) + (_set.RobotEnabled ? 10 : 4);
            return w + (_mic || _cam ? 12 : 0);
        }
    }

    double CompactW => WideCompact ? 372 : Math.Clamp(_titleW + 92, 196, 300);

    void ApplyMode()
    {
        if (_closed) return;
        var m = Desired();
        var was = _mode;
        bool changed = m != was;
        if (changed && (int)was > (int)Mode.Idle && m <= Mode.Idle) { _calmSince = DateTime.Now; m = Desired(); }
        _mode = m;
        // info biasa sudah cukup dilihat begitu pulaunya dibuka; yang penting tetap menunggu sampai ditutup lagi
        if (changed && m == Mode.Expanded && was == Mode.Toast && _toasts.Current is { Holds: false } && _toasts.Next(DateTime.Now) != null) ShowCurrent();

        var (tw, th, tr) = m switch
        {
            Mode.Tiny => (76.0, 14.0, 7.0),
            Mode.Compact => (CompactW, PillH, 18.0),
            Mode.Hud => (272.0, 40.0, 20.0),
            Mode.Toast => (ToastW, _toastH, 26.0),
            Mode.Expanded => (ExpW, ExpH, 32.0),
            Mode.Ask => (AskW, AskH, 32.0),
            _ => (IdleW, PillH, 18.0)
        };

        bool moved = _w.Target != tw || _h.Target != th || _r.Target != tr;
        if (moved)
        {
            var t = ThemeManager.Current;
            bool grow = tw * th > _w.Value * _h.Value;
            if (grow)
            {
                _w.Tune(t.OpenK * 1.12, t.OpenZ); _h.Tune(t.OpenK, t.OpenZ);       // lebar sedikit mendahului tinggi
            }
            else
            {
                _w.Tune(t.CloseK * 0.92, 1); _h.Tune(t.CloseK * 1.1, 1);            // tinggi menutup lebih dulu
            }
            _r.Tune(t.CloseK, 1);
            _w.Target = tw; _h.Target = th; _r.Target = tr;
        }

        if (changed)
        {
            _aIdle.T = m == Mode.Idle ? 1 : 0;
            _aCompact.T = m == Mode.Compact ? 1 : 0;
            _aHud.T = m == Mode.Hud ? 1 : 0;
            _aToast.T = m == Mode.Toast ? 1 : 0;
            _aExp.T = m == Mode.Expanded ? 1 : 0;
            _aAsk.T = m == Mode.Ask ? 1 : 0;
            ExpandedLayer.IsHitTestVisible = m == Mode.Expanded;
            AskLayer.IsHitTestVisible = m == Mode.Ask;
            ToastLayer.IsHitTestVisible = m == Mode.Toast;
            if (was == Mode.Toast) PauseToastClock();
            if (m == Mode.Toast) ResumeToastClock();
            if (m == Mode.Expanded) OnOpened();
            if (was == Mode.Expanded) OnCollapsed();
            RefreshGlow();
        }
        if (m == Mode.Compact) FitCompact();
        UpdateBubble();
        SyncClocks();
        if (changed || moved) StartLoop();
    }

    void OnOpened()
    {
        if (_tabAuto && !_dragging) SelectPage(DefaultPageKey(), false, 0);
        UpdateClock(DateTime.Now);
        UpdateTimeline(true);
        UpdatePageContent();
        Reveal();
    }

    void OnCollapsed()
    {
        if (_pageKey == "share" && !(_share?.Running ?? false)) _pageKey = "";
        _tabAuto = true;
    }

    /// <summary>Header dan isi masuk bergantian supaya terasa mengalir saat dibuka.</summary>
    void Reveal()
    {
        if (_set.BatterySaver) return;
        HeaderShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-7, 0, TimeSpan.FromMilliseconds(420)) { EasingFunction = Out });
        _pageLift.Snap(12); _pageLift.Target = 0;
    }

    static readonly CubicEase Out = new() { EasingMode = EasingMode.EaseOut };
    readonly Spring _pageLift = new(0, 190, 25);

    /// <summary>Nyalakan hanya jam yang sedang dibutuhkan: ekualiser saat pil musik terlihat, posisi lagu saat diputar.</summary>
    void SyncClocks()
    {
        bool eq = !_parked && !_set.BatterySaver && _mode == Mode.Compact && (_state.Playing || !Eq.Quiet);
        if (eq != _eqTimer.IsEnabled) { if (eq) _eqTimer.Start(); else _eqTimer.Stop(); }

        bool pos = !_parked && _state.HasTrack && _state.Playing && ((_mode == Mode.Compact && _lyrics != null) || (_mode == Mode.Expanded && _pageKey == "music"));
        if (pos != _posTimer.IsEnabled) { if (pos) _posTimer.Start(); else _posTimer.Stop(); }
    }

    void EqTick()
    {
        if (_state.Playing) _audio.PollPeak();
        Eq.Step(Environment.TickCount64 / 1000.0, _state.Playing, _audio.Available ? _audio.Peak : null);
        if (!_state.Playing && Eq.Quiet) SyncClocks();
    }

    // =====================================================================
    //  Render loop
    // =====================================================================

    void StartLoop()
    {
        if (_loopOn || _closed) return;
        _loopOn = true;
        _lastRt = TimeSpan.MinValue;
        CompositionTarget.Rendering += OnRender;
    }

    void StopLoop()
    {
        if (!_loopOn) return;
        _loopOn = false;
        CompositionTarget.Rendering -= OnRender;
    }

    void OnRender(object? sender, EventArgs e)
    {
        var rt = ((RenderingEventArgs)e).RenderingTime;
        if (rt == _lastRt) return;                                          // WPF kadang memanggil dua kali per frame
        double dt = _lastRt == TimeSpan.MinValue ? 1 / 60.0 : Math.Clamp((rt - _lastRt).TotalSeconds, 0, 0.05);
        _lastRt = rt;
        if (!Advance(dt)) StopLoop();
    }

    /// <summary>Majukan semua animasi sebesar dt detik. Mengembalikan false kalau semuanya sudah diam.</summary>
    bool Advance(double dt)
    {
        _w.Step(dt); _h.Step(dt); _r.Step(dt); _drop.Step(dt); _bw.Step(dt); _pageLift.Step(dt);
        bool busy = !_w.IsSettled || !_h.IsSettled || !_r.IsSettled || !_drop.IsSettled || !_bw.IsSettled || !_pageLift.IsSettled;

        busy |= _aIdle.Step(dt, 13, 30);
        busy |= _aCompact.Step(dt, 13, 30);
        busy |= _aHud.Step(dt, 16, 28);
        busy |= _aToast.Step(dt, 13, 26);
        busy |= _aExp.Step(dt, 16, 20);
        busy |= _aAsk.Step(dt, 16, 20);
        busy |= _aGlow.Step(dt, 5, 9);
        busy |= _aBubble.Step(dt, 11, 20);
        busy |= StepPages(dt);
        busy |= Rail.Step(dt);
        busy |= Art.Step(dt);
        busy |= StepGlow(dt);

        Compose();

        bool wipe = _mode == Mode.Expanded && _pageKey == "music" && _state.Playing && _lyrics != null && Fx;
        if (wipe) UpdateWipe();
        if (_drop.IsSettled && _drop.Target < -0.5) { Visibility = Visibility.Hidden; return false; }
        return busy || wipe;
    }

    bool StepGlow(double dt)
    {
        if (_glow == _glowTo) return false;
        double k = 1 - Math.Exp(-dt * 6);
        byte L(byte a, byte b) { double v = a + (b - a) * k; return (byte)Math.Round(Math.Abs(b - v) < 1.2 ? b : v); }
        _glow = Color.FromRgb(L(_glow.R, _glowTo.R), L(_glow.G, _glowTo.G), L(_glow.B, _glowTo.B));
        return true;
    }

    /// <summary>Terapkan keadaan pegas ke layar.</summary>
    void Compose()
    {
        var th = ThemeManager.Current;
        bool notch = _set.NotchMode;
        double w = Math.Max(30, _w.Value), h = Math.Max(10, _h.Value);
        double r = Math.Clamp(_r.Value * th.RadiusScale, 0, Math.Min(w, h) / 2);
        double top = notch ? 0 : FloatTop;

        _shape.Cx = StageW / 2; _shape.Top = top; _shape.W = w; _shape.H = h; _shape.R = r; _shape.Notch = notch;
        _shape.Glow = _aGlow.V * (th.Pixel ? 0 : th.Light ? 0.55 : 1); _shape.GlowColor = _glow; _shape.GlowSide = 0.12;

        double b = Math.Clamp(_aBubble.V, 0, 1), be = b * b * (3 - 2 * b);
        _shape.BubbleA = Curve.Smooth(b, 0.1, 0.6);
        _shape.BubbleW = Math.Max(30, _bw.Value);
        _shape.BubbleX = _shape.Cx + w / 2 - (_shape.BubbleW + 4) * (1 - be) + 8 * be;      // muncul dari balik pil
        Shape.Draw(_shape);

        Host.SetShape(notch ? new Rect(_shape.Cx - w / 2, -r, w, h + r) : new Rect(_shape.Cx - w / 2, top, w, h), r);
        LayersShift.Y = top;
        StageShift.Y = _drop.Value * (h + top + 44);

        if (Bubble.Visibility == Visibility.Visible || b > 0)
        {
            Show(Bubble, Curve.Smooth(b, 0.45, 1));
            BubbleShift.X = _shape.BubbleX; BubbleShift.Y = top;
            Bubble.IsHitTestVisible = b > 0.6;
        }

        // isi baru muncul setelah bentuknya cukup besar, dan hilang sebelum mengecil
        double open = Curve.Smooth(h, 84, 186);
        double exp = _aExp.V * open, ask = _aAsk.V * Curve.Smooth(h, 84, 230), toast = _aToast.V * Curve.Smooth(w, 250, 370);
        Show(IdleLayer, _aIdle.V * Curve.Smooth(h, 20, 34));
        Show(CompactLayer, _aCompact.V * _aCompact.V);
        Show(HudLayer, _aHud.V * Curve.Smooth(w, 180, 262));
        Show(ToastLayer, toast);
        Show(ExpandedLayer, exp);
        Show(AskLayer, ask);
        ExpScale.ScaleX = ExpScale.ScaleY = 0.955 + 0.045 * exp;
        AskScale.ScaleX = AskScale.ScaleY = 0.955 + 0.045 * ask;

        // isi pil menempel di kedua ujungnya
        double left = _shape.Cx - w / 2, right = _shape.Cx + w / 2;
        CTextShift.X = left + 40; EqShift.X = right - 23 - 13;
        PlaceArt(left, h, toast);
        PaintDots(right, h);
    }

    static void Show(UIElement el, double a)
    {
        bool on = a > 0.005;
        if (on) el.Opacity = a;
        var v = on ? Visibility.Visible : Visibility.Collapsed;
        if (el.Visibility != v) el.Visibility = v;
    }

    /// <summary>Sampul lagu tumbuh dari pil (atau notifikasi) ke pemutar mengikuti tinggi pulau.</summary>
    void PlaceArt(double left, double h, double toast)
    {
        double sx = left + 6, sy = 6, ss = 24, sr = 8, pill = _aCompact.V;
        if (_toastArt && toast > 0.01)
        {
            double q = Curve.Smooth(h, PillH, _toastH);
            sx = Curve.Lerp(sx, left + 13, q); sy = Curve.Lerp(sy, 12, q); ss = Curve.Lerp(ss, 44, q); sr = Curve.Lerp(sr, 12, q);
            pill = Math.Max(pill, toast);
        }
        double p = _music.A.V < 0.01 ? 0 : Curve.Smooth(h, PillH + 6, ExpH - 10) * Curve.Smooth(_aExp.V, 0, 0.35);
        double ex = StageW / 2 - 278 + _music.X.Value, ey = 51 + _pageLift.Value;
        double side = Curve.Lerp(ss, 96, p), a = Math.Clamp(1.3 * (pill + _music.A.V * _aExp.V), 0, 1);
        Art.Place(new Rect(Curve.Lerp(sx, ex, p), Curve.Lerp(sy, ey, p), side, side), ThemeManager.Current.Pixel ? 0 : Curve.Lerp(sr, 16, p), a);
    }

    (double X, double Y, int M) _dotsAt;

    /// <summary>Titik kecil: hijau = kamera, jingga = mikrofon sedang dipakai aplikasi lain.</summary>
    void PaintDots(double right, double h)
    {
        int m = _parked || _mode >= Mode.Toast || h > 60 ? 0 : (_mic ? 1 : 0) | (_cam ? 2 : 0);
        var at = (right - 11, 9.0, m);
        if (at == _dotsAt) return;
        _dotsAt = at;
        Dots.Draw(dc =>
        {
            double x = at.Item1;
            if ((m & 2) != 0) { dc.DrawEllipse(CamDot, null, new Point(x, at.Item2), 2.6, 2.6); x -= 7; }
            if ((m & 1) != 0) dc.DrawEllipse(MicDot, null, new Point(x, at.Item2), 2.6, 2.6);
        });
    }

    static readonly Brush CamDot = Frozen(0x32, 0xD7, 0x4B), MicDot = Frozen(0xFF, 0x9F, 0x0A);
    static Brush Frozen(byte r, byte g, byte b) { var s = new SolidColorBrush(Color.FromRgb(r, g, b)); s.Freeze(); return s; }

    // =====================================================================
    //  Masuk dan keluar layar
    // =====================================================================

    /// <summary>Pulau turun dari tepi atas layar.</summary>
    void Enter()
    {
        _parked = false;
        if (Visibility != Visibility.Visible) Visibility = Visibility.Visible;
        _drop.Tune(170, 0.82);
        _drop.Target = 0;
        if (_set.BatterySaver) _drop.Snap(0);
        ApplyMode();
        StartLoop();
    }

    /// <summary>Pulau naik keluar layar, lalu berhenti bekerja sampai dipanggil lagi.</summary>
    void Leave()
    {
        _parked = true;
        _hover = false;
        _drop.Tune(260, 1);
        _drop.Target = -1;
        SyncClocks();
        StartLoop();
    }

    // =====================================================================
    //  Warna aksen
    // =====================================================================

    Color _artAccent;
    bool _hasArt;

    void RefreshAccent(bool animate)
    {
        var th = ThemeManager.Current;
        Color c = _set.Accent != "auto" ? Led(_set.Accent) : _hasArt ? _artAccent : th.DefaultAccent;
        var a = ThemeManager.Readable(c);
        if (animate && !_set.BatterySaver) _accent.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(a, TimeSpan.FromMilliseconds(500)));
        else { _accent.BeginAnimation(SolidColorBrush.ColorProperty, null); _accent.Color = a; }
        _glowTo = _hasArt ? _artAccent : c;
        if (!animate) _glow = _glowTo;
        RefreshGlow();
    }

    static Color Led(string key) { var (r, g, b) = LedColors.Get(key); return Color.FromRgb(r, g, b); }

    void RefreshGlow()
    {
        _aGlow.T = _mode == Mode.Expanded && _pageKey == "music" && _state.HasTrack && _hasArt ? 1 : 0;
        StartLoop();
    }
}
