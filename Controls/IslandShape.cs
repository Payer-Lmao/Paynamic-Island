using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Paynamic.Controls;

/// <summary>Bentuk pulau pada satu frame.</summary>
public struct ShapeInfo
{
    public double Cx, Top, W, H, R;
    public bool Notch;
    public double BubbleX, BubbleW, BubbleA;     // pulau kecil di kanan (tepi kiri, lebar, keburaman)
    public double Glow, GlowSide;                // cahaya warna aksen di dalam pulau
    public Color GlowColor;
}

/// <summary>
/// Menggambar bayangan, badan, dan bingkai pulau dalam satu DrawingVisual. Mengganti ukuran tidak pernah memicu
/// proses layout WPF, jadi setiap frame animasi hanya berupa satu gambar vektor kecil.
/// </summary>
public sealed class IslandShape : FrameworkElement
{
    readonly DrawingVisual _v = new();
    static readonly Brush[] Shade = MakeShade();

    public Brush Fill = Brushes.Black, Edge = Brushes.Transparent, Sheen = Brushes.Transparent;
    public double EdgeWidth = 1, ShadowAmount = 1;
    public bool Pixel;

    public IslandShape() { IsHitTestVisible = false; AddVisualChild(_v); }
    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => _v;

    static Brush[] MakeShade()
    {
        var a = new Brush[12];
        for (int i = 0; i < a.Length; i++) { a[i] = new SolidColorBrush(Color.FromArgb((byte)(3 + i / 3), 0, 0, 0)); a[i].Freeze(); }
        return a;
    }

    public void Draw(in ShapeInfo s)
    {
        using var dc = _v.RenderOpen();
        double x = s.Cx - s.W / 2;

        if (!Pixel && ShadowAmount > 0)
        {
            // tumpukan tipis dari luar ke dalam meniru falloff Gauss; lebih besar pulau, lebih lebar bayangannya
            double spread = (14 + Math.Min(16, s.H * 0.09)) * ShadowAmount;
            Shadow(dc, x, s.Top, s.W, s.H, s.R, spread, s.Notch);
            if (s.BubbleA > 0.6) Shadow(dc, s.BubbleX, s.Top, s.BubbleW, 36, 18, 14 * ShadowAmount, false);
        }

        if (s.BubbleA > 0.01)
        {
            double r = Pixel ? 0 : 18;
            dc.PushOpacity(s.BubbleA);
            Body(dc, new Rect(s.BubbleX, s.Top, Math.Max(1, s.BubbleW), 36), r);
            dc.Pop();
        }

        if (s.Notch && !Pixel)
        {
            double f = Math.Min(10, s.H * 0.3);                    // lekuk kecil di kiri dan kanan, menyatu dengan tepi layar
            var g = new StreamGeometry();
            using (var c = g.Open()) NotchPath(c, x, s.Top, s.W, s.H, s.R, f);
            g.Freeze();
            dc.DrawGeometry(Fill, null, g);
            dc.DrawGeometry(Sheen, null, g);
            Glow(dc, s, x);
            var o = new StreamGeometry();
            using (var c = o.Open()) NotchEdge(c, x, s.Top, s.W, s.H, s.R, f, EdgeWidth / 2);
            o.Freeze();
            dc.DrawGeometry(null, new Pen(Edge, EdgeWidth), o);
        }
        else
        {
            Flat(dc, new Rect(x, s.Top, s.W, s.H), s.R);
            Glow(dc, s, x);
            Rim(dc, new Rect(x, s.Top, s.W, s.H), s.R);
        }
    }

    void Body(DrawingContext dc, Rect r, double rad)
    {
        Flat(dc, r, rad);
        Rim(dc, r, rad);
    }

    void Flat(DrawingContext dc, Rect r, double rad)
    {
        dc.DrawRoundedRectangle(Fill, null, r, rad, rad);
        if (Sheen != Brushes.Transparent) dc.DrawRoundedRectangle(Sheen, null, r, rad, rad);
    }

    void Rim(DrawingContext dc, Rect r, double rad)
    {
        double b = EdgeWidth / 2;
        if (EdgeWidth <= 0 || r.Width <= EdgeWidth || r.Height <= EdgeWidth) return;
        double ir = Math.Max(0, rad - b);
        dc.DrawRoundedRectangle(null, new Pen(Edge, EdgeWidth), new Rect(r.X + b, r.Y + b, r.Width - 2 * b, r.Height - 2 * b), ir, ir);
    }

    static void Glow(DrawingContext dc, in ShapeInfo s, double x)
    {
        if (s.Glow < 0.01) return;
        var c = s.GlowColor;
        var br = new RadialGradientBrush { Center = new Point(s.GlowSide, 0.62), GradientOrigin = new Point(s.GlowSide, 0.62), RadiusX = 0.62, RadiusY = 1.15 };
        br.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(0x66 * s.Glow), c.R, c.G, c.B), 0));
        br.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(0x22 * s.Glow), c.R, c.G, c.B), 0.5));
        br.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1));
        br.Freeze();
        double r = s.R;
        if (s.Notch) { dc.PushClip(new RectangleGeometry(new Rect(x, s.Top, s.W, s.H))); dc.DrawRoundedRectangle(br, null, new Rect(x, s.Top - r, s.W, s.H + r), r, r); dc.Pop(); }
        else dc.DrawRoundedRectangle(br, null, new Rect(x, s.Top, s.W, s.H), r, r);
    }

    static void Shadow(DrawingContext dc, double x, double top, double w, double h, double r, double spread, bool notch)
    {
        int n = Shade.Length;
        for (int i = 0; i < n; i++)
        {
            double u = 1 - i / (double)n, g = spread * u * u;       // rapat di dekat tepi, renggang di luar
            double dy = spread * 0.32 * (notch ? 0.6 : 1), y = notch ? top : top - g + dy;
            double hh = notch ? h + g + dy : h + 2 * g;
            double rr = Math.Min(r + g, Math.Min(w + 2 * g, hh) / 2);
            if (notch) { dc.DrawRoundedRectangle(Shade[i], null, new Rect(x - g, top - rr, w + 2 * g, hh + rr), rr, rr); }
            else dc.DrawRoundedRectangle(Shade[i], null, new Rect(x - g, y, w + 2 * g, hh), rr, rr);
        }
    }

    static void NotchPath(StreamGeometryContext c, double x, double t, double w, double h, double r, double f)
    {
        r = Math.Min(r, Math.Min(w / 2, h - f));
        c.BeginFigure(new Point(x - f, t), true, true);
        c.LineTo(new Point(x + w + f, t), false, false);
        c.ArcTo(new Point(x + w, t + f), new Size(f, f), 0, false, SweepDirection.Counterclockwise, false, true);
        c.LineTo(new Point(x + w, t + h - r), false, false);
        c.ArcTo(new Point(x + w - r, t + h), new Size(r, r), 0, false, SweepDirection.Clockwise, false, true);
        c.LineTo(new Point(x + r, t + h), false, false);
        c.ArcTo(new Point(x, t + h - r), new Size(r, r), 0, false, SweepDirection.Clockwise, false, true);
        c.LineTo(new Point(x, t + f), false, false);
        c.ArcTo(new Point(x - f, t), new Size(f, f), 0, false, SweepDirection.Counterclockwise, false, true);
    }

    static void NotchEdge(StreamGeometryContext c, double x, double t, double w, double h, double r, double f, double b)
    {
        r = Math.Min(r, Math.Min(w / 2, h - f)) - b;
        double l = x + b, rt = x + w - b, bt = t + h - b;
        c.BeginFigure(new Point(rt + f, t), false, false);
        c.ArcTo(new Point(rt, t + f), new Size(f, f), 0, false, SweepDirection.Counterclockwise, true, true);
        c.LineTo(new Point(rt, bt - r), true, true);
        c.ArcTo(new Point(rt - r, bt), new Size(r, r), 0, false, SweepDirection.Clockwise, true, true);
        c.LineTo(new Point(l + r, bt), true, true);
        c.ArcTo(new Point(l, bt - r), new Size(r, r), 0, false, SweepDirection.Clockwise, true, true);
        c.LineTo(new Point(l, t + f), true, true);
        c.ArcTo(new Point(l - f, t), new Size(f, f), 0, false, SweepDirection.Counterclockwise, true, true);
    }
}

/// <summary>
/// Wadah isi pulau yang dipotong mengikuti bentuknya. Potongan diubah lewat geometri yang sama (tanpa InvalidateArrange),
/// dan karena WPF ikut memakai potongan ini untuk hit test, mouse hanya terdeteksi di atas pulau.
/// </summary>
public sealed class ClipHost : Grid
{
    readonly RectangleGeometry _g = new(new Rect(0, 0, 10, 10));

    public void SetShape(Rect r, double radius)
    {
        _g.Rect = r;
        _g.RadiusX = radius; _g.RadiusY = radius;
    }

    public Rect Shape => _g.Rect;
    protected override Geometry GetLayoutClip(Size layoutSlotSize) => _g;
}
