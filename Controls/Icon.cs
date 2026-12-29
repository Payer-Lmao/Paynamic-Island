using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Paynamic.Core;

namespace Paynamic.Controls;

/// <summary>Ikon vektor satu warna. Tajam di semua DPI dan tidak bergantung pada font ikon Windows.</summary>
public sealed class Icon : FrameworkElement
{
    static readonly Dictionary<string, Geometry> Cache = new();

    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(nameof(Kind), typeof(string), typeof(Icon),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(typeof(Icon),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.Inherits));

    public string Kind { get => (string)GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    public Icon()
    {
        Width = Height = 16;
        IsHitTestVisible = false;
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
    }

    public static Geometry? Shape(string kind)
    {
        if (Cache.TryGetValue(kind, out var g)) return g;
        if (!IconData.Paths.TryGetValue(kind, out var d)) return null;
        g = Geometry.Parse("F1 " + d);
        g.Freeze();
        return Cache[kind] = g;
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (Kind.Length == 0 || Shape(Kind) is not { } g) return;
        double s = Math.Min(ActualWidth, ActualHeight) / 256;
        dc.PushTransform(new MatrixTransform(s, 0, 0, s, (ActualWidth - 256 * s) / 2, (ActualHeight - 256 * s) / 2));
        dc.DrawGeometry(Foreground, null, g);
        dc.Pop();
    }

    /// <summary>Ganti ikon dengan sedikit membal, misalnya putar menjadi jeda.</summary>
    public void Morph(string kind)
    {
        if (Kind == kind) return;
        Kind = kind;
        if (RenderTransform is not ScaleTransform st || st.IsFrozen) { RenderTransformOrigin = new Point(0.5, 0.5); RenderTransform = st = new ScaleTransform(1, 1); }
        var a = new DoubleAnimation(0.55, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = new BackEase { Amplitude = 0.6, EasingMode = EasingMode.EaseOut } };
        st.BeginAnimation(ScaleTransform.ScaleXProperty, a);
        st.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        BeginAnimation(OpacityProperty, new DoubleAnimation(0.2, 1, TimeSpan.FromMilliseconds(140)));
    }
}
