using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Paynamic.Controls;

/// <summary>
/// Permukaan yang bisa ditekan: cahaya hover yang memudar halus, mengecil saat ditekan, membal saat dilepas.
/// Click hanya terjadi kalau tombol ditekan dan dilepas di elemen yang sama.
/// </summary>
public class Tap : Border
{
    public event EventHandler? Click;
    public static bool Calm;      // hemat baterai: tanpa animasi

    public static readonly DependencyProperty HoverProperty = DependencyProperty.Register("Hover", typeof(double), typeof(Tap),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty SelectedProperty = DependencyProperty.Register(nameof(Selected), typeof(bool), typeof(Tap),
        new FrameworkPropertyMetadata(false, (d, e) => ((Tap)d).AnimateSel((bool)e.NewValue)));
    static readonly DependencyProperty SelAmtProperty = DependencyProperty.Register("SelAmt", typeof(double), typeof(Tap),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty HoverBrushProperty = DependencyProperty.Register(nameof(HoverBrush), typeof(Brush), typeof(Tap),
        new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromArgb(0x24, 255, 255, 255)), FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty SelBrushProperty = DependencyProperty.Register(nameof(SelBrush), typeof(Brush), typeof(Tap),
        new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromArgb(0x3A, 255, 255, 255)), FrameworkPropertyMetadataOptions.AffectsRender));

    public bool Selected { get => (bool)GetValue(SelectedProperty); set => SetValue(SelectedProperty, value); }
    public Brush HoverBrush { get => (Brush)GetValue(HoverBrushProperty); set => SetValue(HoverBrushProperty, value); }
    public Brush SelBrush { get => (Brush)GetValue(SelBrushProperty); set => SetValue(SelBrushProperty, value); }
    /// <summary>Seberapa mengecil saat ditekan.</summary>
    public double PressScale { get; set; } = 0.92;

    readonly ScaleTransform _st = new(1, 1);
    bool _down;

    public Tap()
    {
        Background = Brushes.Transparent;
        Cursor = Cursors.Hand;
        RenderTransformOrigin = new Point(0.5, 0.5);
        RenderTransform = _st;
        SetResourceReference(HoverBrushProperty, "FillHover");
        SetResourceReference(SelBrushProperty, "FillSel");
    }

    static void Go(IAnimatable o, DependencyProperty p, double to, int ms, IEasingFunction? ease = null) =>
        o.BeginAnimation(p, new DoubleAnimation(to, TimeSpan.FromMilliseconds(Calm ? 0 : ms)) { EasingFunction = ease });

    void AnimateSel(bool on)
    {
        if (!IsLoaded) { BeginAnimation(SelAmtProperty, null); SetValue(SelAmtProperty, on ? 1.0 : 0.0); }
        else Go(this, SelAmtProperty, on ? 1 : 0, 200);
    }

    void Press(double to, bool bounce)
    {
        IEasingFunction e = bounce ? new BackEase { Amplitude = 0.9, EasingMode = EasingMode.EaseOut } : new CubicEase { EasingMode = EasingMode.EaseOut };
        Go(_st, ScaleTransform.ScaleXProperty, to, bounce ? 280 : 90, e);
        Go(_st, ScaleTransform.ScaleYProperty, to, bounce ? 280 : 90, e);
    }

    protected override void OnMouseEnter(MouseEventArgs e) { base.OnMouseEnter(e); Go(this, HoverProperty, 1, 110); }
    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        Go(this, HoverProperty, 0, 220);
        if (_down) { _down = false; Press(1, true); }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        _down = true;
        Press(PressScale, false);
        if (Click != null) e.Handled = true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_down) return;
        _down = false;
        Press(1, true);
        if (Click != null) { e.Handled = true; Click(this, EventArgs.Empty); }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!IsFocused || Click == null || e.Key is not (Key.Space or Key.Enter)) return;
        e.Handled = true;
        Click(this, EventArgs.Empty);
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double r = Math.Min(CornerRadius.TopLeft, Math.Min(ActualWidth, ActualHeight) / 2);
        var rc = new Rect(0, 0, ActualWidth, ActualHeight);
        double s = (double)GetValue(SelAmtProperty), h = (double)GetValue(HoverProperty);
        if (s > 0.004) { dc.PushOpacity(s); dc.DrawRoundedRectangle(SelBrush, null, rc, r, r); dc.Pop(); }
        if (h > 0.004) { dc.PushOpacity(h); dc.DrawRoundedRectangle(HoverBrush, null, rc, r, r); dc.Pop(); }
    }
}
