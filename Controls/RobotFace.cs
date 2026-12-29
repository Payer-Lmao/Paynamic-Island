using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using Paynamic.Core;
using Paynamic.Services;

namespace Paynamic.Controls;

/// <summary>Menggambar muka robot sebagai panel LED dot-matrix. Hanya digambar ulang saat muka benar-benar berubah.</summary>
public sealed class RobotFace : FrameworkElement
{
    static readonly Dictionary<int, Brush> BrushCache = new();
    static readonly Brush OffBrush = MakeFrozen(Color.FromArgb(0x22, 0x40, 0x60, 0x60));

    RobotService? _robot;
    bool _subscribed;

    public bool ShowHat { get; set; }
    public bool ShowGrid { get; set; }
    public bool Glow { get; set; } = true;
    /// <summary>Dipasang di panel hitam (Pengaturan), jadi warnanya tidak perlu digelapkan di tema terang.</summary>
    public bool ShowGridOnDark { get; set; }

    public RobotService? Robot
    {
        get => _robot;
        set
        {
            Unsubscribe();
            _robot = value;
            if (IsLoaded) Subscribe();
            InvalidateVisual();
        }
    }

    public RobotFace()
    {
        IsHitTestVisible = false;
        Loaded += (_, _) => { Subscribe(); InvalidateVisual(); };
        Unloaded += (_, _) => Unsubscribe();
    }

    void Subscribe()
    {
        if (_robot == null || _subscribed) return;
        _robot.Frame += OnFrame;
        _subscribed = true;
    }

    void Unsubscribe()
    {
        if (_robot != null && _subscribed) _robot.Frame -= OnFrame;
        _subscribed = false;
    }

    void OnFrame() { if (IsVisible) InvalidateVisual(); }

    static Brush MakeFrozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    static Brush GetBrush(float r, float g, float b, float a)
    {
        int key = ((int)r >> 3) << 20 | ((int)g >> 3) << 15 | ((int)b >> 3) << 10 | (int)(a * 15.99f);
        if (BrushCache.TryGetValue(key, out var br)) return br;
        if (BrushCache.Count > 800) BrushCache.Clear();
        br = MakeFrozen(Color.FromArgb((byte)(Math.Clamp(a, 0, 1) * 255), (byte)r, (byte)g, (byte)b));
        BrushCache[key] = br;
        return br;
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_robot == null || ActualWidth < 4 || ActualHeight < 4) return;
        var f = _robot.Face;

        int rows = ShowHat ? FaceState.TotalRows : FaceState.Rows;
        int r0 = ShowHat ? 0 : FaceState.HatRows;
        int cols = FaceState.Cols;

        double pitch = Math.Min(ActualWidth / cols, ActualHeight / rows);
        double ox = (ActualWidth - pitch * cols) / 2, oy = (ActualHeight - pitch * rows) / 2;
        double rad = pitch * 0.43;
        bool glow = Glow && pitch >= 4, solid = pitch < 3.4;           // di ukuran kecil titiknya disatukan supaya terang dan tajam
        float k = ThemeManager.Current.Light && !ShowGridOnDark ? 0.62f : 1;

        for (int y = 0; y < rows; y++)
            for (int x = 0; x < cols; x++)
            {
                int i = (y + r0) * cols + x;
                float a = f.A[i];
                var c = new Point(ox + (x + 0.5) * pitch, oy + (y + 0.5) * pitch);

                if (a > 0.04f)
                {
                    if (glow && a > 0.5f)
                        dc.DrawEllipse(GetBrush(f.R[i] * k, f.G[i] * k, f.B[i] * k, 0.14f), null, c, rad * 2.0, rad * 2.0);
                    var b = GetBrush(f.R[i] * k, f.G[i] * k, f.B[i] * k, a);
                    if (solid) dc.DrawRectangle(b, null, new Rect(c.X - pitch / 2, c.Y - pitch / 2, pitch + 0.15, pitch + 0.15));
                    else dc.DrawEllipse(b, null, c, rad, rad);
                }
                else if (ShowGrid && y + r0 >= FaceState.HatRows)
                {
                    dc.DrawEllipse(OffBrush, null, c, rad * 0.7, rad * 0.7);
                }
            }
    }
}
