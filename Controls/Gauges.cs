using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Paynamic.Controls;

/// <summary>Batang kemajuan. Halus dengan kepala bercahaya, atau deretan LED seperti muka robot (Segments &gt; 0).</summary>
public sealed class MeterBar : FrameworkElement
{
    static FrameworkPropertyMetadata M(object v) => new(v, FrameworkPropertyMetadataOptions.AffectsRender);
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(MeterBar), M(0.0));
    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(nameof(Fill), typeof(Brush), typeof(MeterBar), M(Brushes.White));
    public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(nameof(Track), typeof(Brush), typeof(MeterBar), M(Brushes.Gray));
    public static readonly DependencyProperty HeadProperty = DependencyProperty.Register(nameof(Head), typeof(double), typeof(MeterBar), M(0.0));

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public Brush Fill { get => (Brush)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public Brush Track { get => (Brush)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }
    /// <summary>0..1: seberapa terlihat kepala bulatnya.</summary>
    public double Head { get => (double)GetValue(HeadProperty); set => SetValue(HeadProperty, value); }
    public double Thickness { get; set; } = 5;
    public int Segments { get; set; }

    public MeterBar() { SetResourceReference(TrackProperty, "TrackBrush"); }

    public void Glide(double to, int ms = 260)
    {
        to = Math.Clamp(to, 0, 1);
        if (Math.Abs(to - Value) < 0.0004) return;
        if (Tap.Calm || !IsVisible) { BeginAnimation(ValueProperty, null); Value = to; return; }
        BeginAnimation(ValueProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ms > 600 ? null : new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    public void Jump(double to)
    {
        to = Math.Clamp(to, 0, 1);
        if (HasAnimatedProperties) BeginAnimation(ValueProperty, null);
        if (Math.Abs(to - Value) > 0.0002) Value = to;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, v = Math.Clamp(Value, 0, 1);
        if (w < 4) return;
        if (Segments > 0)
        {
            double gap = 3, sw = (w - gap * (Segments - 1)) / Segments, r = Math.Min(sw, Thickness) / 2, y0 = (h - Thickness) / 2;
            for (int i = 0; i < Segments; i++)
            {
                var rc = new Rect(i * (sw + gap), y0, sw, Thickness);
                dc.DrawRoundedRectangle(Track, null, rc, r, r);
                double lit = Math.Clamp(v * Segments - i, 0, 1);
                if (lit <= 0.02) continue;
                dc.PushOpacity(lit); dc.DrawRoundedRectangle(Fill, null, rc, r, r); dc.Pop();
            }
            return;
        }
        double t = Thickness, y = (h - t) / 2, rr = t / 2;
        dc.DrawRoundedRectangle(Track, null, new Rect(0, y, w, t), rr, rr);
        double fw = Math.Max(v > 0.001 ? t : 0, w * v);
        if (fw > 0) dc.DrawRoundedRectangle(Fill, null, new Rect(0, y, fw, t), rr, rr);
        if (Head > 0.01) { double hr = rr + 3.5 * Head; dc.DrawEllipse(Fill, null, new Point(Math.Clamp(w * v, hr, w - hr), h / 2), hr, hr); }
    }
}

/// <summary>Cincin kemajuan dari titik-titik LED (Ticks &gt; 0) atau busur halus (Ticks = 0) untuk ukuran kecil.</summary>
public sealed class RingGauge : FrameworkElement
{
    static FrameworkPropertyMetadata M(object v) => new(v, FrameworkPropertyMetadataOptions.AffectsRender);
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(RingGauge), M(0.0));
    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(nameof(Fill), typeof(Brush), typeof(RingGauge), M(Brushes.White));
    public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(nameof(Track), typeof(Brush), typeof(RingGauge), M(Brushes.Gray));

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public Brush Fill { get => (Brush)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public Brush Track { get => (Brush)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }
    public int Ticks { get; set; }
    public double Stroke { get; set; } = 3;

    public RingGauge() { SetResourceReference(TrackProperty, "TrackBrush"); }

    /// <summary>Bergerak lurus selama ms, dipakai agar hitung mundur mengalir di antara detik.</summary>
    public void Glide(double to, int ms, bool linear)
    {
        to = Math.Clamp(to, 0, 1);
        if (Tap.Calm || !IsVisible) { BeginAnimation(ValueProperty, null); Value = to; return; }
        BeginAnimation(ValueProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = linear ? null : new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    protected override void OnRender(DrawingContext dc)
    {
        double d = Math.Min(ActualWidth, ActualHeight), v = Math.Clamp(Value, 0, 1);
        if (d < 6) return;
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        if (Ticks > 0)
        {
            double r = d / 2 - Stroke, len = Stroke * 2.4;
            for (int i = 0; i < Ticks; i++)
            {
                double lit = Math.Clamp(v * Ticks - i, 0, 1);
                dc.PushTransform(new RotateTransform(360.0 * i / Ticks, c.X, c.Y));
                var rc = new Rect(c.X - Stroke / 2, c.Y - r - Stroke / 2, Stroke, len);
                dc.DrawRoundedRectangle(Track, null, rc, Stroke / 2, Stroke / 2);
                if (lit > 0.02) { dc.PushOpacity(lit); dc.DrawRoundedRectangle(Fill, null, rc, Stroke / 2, Stroke / 2); dc.Pop(); }
                dc.Pop();
            }
            return;
        }
        double rad = (d - Stroke) / 2;
        dc.DrawEllipse(null, new Pen(Track, Stroke), c, rad, rad);
        if (v <= 0.002) return;
        var pen = new Pen(Fill, Stroke) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (v >= 0.999) { dc.DrawEllipse(null, pen, c, rad, rad); return; }
        double a = v * 2 * Math.PI;
        var g = new StreamGeometry();
        using (var x = g.Open())
        {
            x.BeginFigure(new Point(c.X, c.Y - rad), false, false);
            x.ArcTo(new Point(c.X + rad * Math.Sin(a), c.Y - rad * Math.Cos(a)), new Size(rad, rad), 0, v > 0.5, SweepDirection.Clockwise, true, false);
        }
        g.Freeze();
        dc.DrawGeometry(null, pen, g);
    }
}

/// <summary>Ekualiser kecil. Digambar ke DrawingVisual, jadi 30 kali per detik tanpa satu pun proses layout.</summary>
public sealed class EqBars : FrameworkElement
{
    readonly DrawingVisual _v = new();
    readonly double[] _h = new double[5];
    double _env;
    public Brush Fill = Brushes.White;

    public EqBars() { IsHitTestVisible = false; Width = 23; Height = 18; AddVisualChild(_v); Loaded += (_, _) => Draw(); }
    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => _v;
    public bool Quiet { get; private set; } = true;

    /// <summary>level 0..1 dari speaker, atau null kalau tidak diketahui (dipakai gelombang buatan).</summary>
    public void Step(double t, bool playing, double? level)
    {
        double target = !playing ? 0 : level is { } l ? Math.Pow(Math.Clamp(l, 0, 1), 0.6) * 1.1 : 0.75;
        _env += (target - _env) * (target > _env ? 0.55 : 0.16);
        double sum = 0;
        for (int i = 0; i < _h.Length; i++)
        {
            double wob = 0.55 + 0.45 * Math.Sin(t * (6.1 + i * 1.7) + i * 2.3) * Math.Sin(t * (2.3 + i * 0.6) + i);
            double mid = 1 - Math.Abs(i - 2) * 0.13;
            double want = Math.Clamp(_env * wob * mid * 1.25, 0, 1);
            _h[i] += (want - _h[i]) * 0.5;
            sum += _h[i];
        }
        Quiet = sum < 0.02 && !playing;
        Draw();
    }

    public void Still() { double[] a = { 0.35, 0.7, 0.45, 0.8, 0.4 }; Array.Copy(a, _h, 5); Draw(); }

    void Draw()
    {
        using var dc = _v.RenderOpen();
        for (int i = 0; i < _h.Length; i++)
        {
            double h = 3 + (Height - 3) * _h[i];
            dc.DrawRoundedRectangle(Fill, null, new Rect(i * 5, (Height - h) / 2, 3, h), 1.5, 1.5);
        }
    }
}

/// <summary>Kode QR: modul bulat di atas kartu putih, dengan tiga penanda sudut yang tetap tegas supaya mudah dipindai.</summary>
public sealed class QrView : FrameworkElement
{
    bool[,]? _m;
    public void Set(bool[,]? m) { _m = m; InvalidateVisual(); }

    protected override void OnRender(DrawingContext dc)
    {
        double s = Math.Min(ActualWidth, ActualHeight);
        dc.DrawRoundedRectangle(Brushes.White, null, new Rect(0, 0, s, s), 14, 14);
        if (_m == null) return;
        int n = _m.GetLength(0);
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        double cell = Math.Floor((s - 14) / n * dpi) / dpi;          // modul pas di piksel supaya tidak kabur
        double o = Math.Round((s - cell * n) / 2 * dpi) / dpi;
        var g = new StreamGeometry { FillRule = FillRule.Nonzero };
        using (var c = g.Open())
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    if (!_m[y, x]) continue;
                    int x2 = x; while (x2 + 1 < n && _m[y, x2 + 1]) x2++;
                    double l = o + x * cell, t = o + y * cell, r = o + (x2 + 1) * cell, b = t + cell;
                    c.BeginFigure(new Point(l, t), true, true);
                    c.LineTo(new Point(r, t), false, false); c.LineTo(new Point(r, b), false, false); c.LineTo(new Point(l, b), false, false);
                    x = x2;
                }
        g.Freeze();
        dc.PushGuidelineSet(new GuidelineSet());
        dc.DrawGeometry(Brushes.Black, null, g);
        dc.Pop();
    }
}
