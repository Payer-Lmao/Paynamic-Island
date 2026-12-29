using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Paynamic.Core;

namespace Paynamic.Controls;

/// <summary>Kanvas gambar bebas: isinya diganti lewat Draw tanpa memicu proses layout.</summary>
public class Ink : FrameworkElement
{
    readonly DrawingVisual _v = new();
    public Ink() { IsHitTestVisible = false; AddVisualChild(_v); }
    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => _v;
    public void Draw(Action<DrawingContext> paint) { using var dc = _v.RenderOpen(); paint(dc); }
}

/// <summary>
/// Sampul lagu tunggal yang dipakai bersama oleh pil, notifikasi, dan pemutar. Karena elemennya sama, sampul
/// benar-benar tumbuh dari pil ke pemutar alih-alih dua gambar yang saling memudar. Ganti lagu = silang-pudar.
/// </summary>
public sealed class ArtView : Ink
{
    static readonly Brush Edge = Freeze(new SolidColorBrush(Color.FromArgb(0x24, 255, 255, 255)));
    ImageBrush? _now, _old;
    double _mix = 1;
    Rect _r; double _rad, _a = -1;
    public Brush Empty = Brushes.Gray, EmptyIcon = Brushes.White;
    public bool HasImage => _now != null;
    public ArtView() { RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality); }

    static T Freeze<T>(T f) where T : Freezable { f.Freeze(); return f; }

    public void Set(BitmapSource? img)
    {
        _old = _now; _mix = 0;
        _now = img == null ? null : Freeze(new ImageBrush(img) { Stretch = Stretch.UniformToFill });
        _a = -1;
    }

    /// <summary>true selama silang-pudar masih berjalan.</summary>
    public bool Step(double dt)
    {
        if (_mix >= 1) return false;
        _mix = Math.Min(1, _mix + dt * 3.2);
        if (_mix >= 1) _old = null;
        _a = -1;
        return true;
    }

    public void Place(Rect r, double radius, double alpha)
    {
        if (_a >= 0 && Math.Abs(alpha - _a) < 0.002 && r == _r && radius == _rad) return;
        _r = r; _rad = radius; _a = alpha;
        Draw(dc =>
        {
            if (alpha < 0.01) return;
            dc.PushOpacity(alpha);
            if (_now == null || _mix < 1)
            {
                if (_old != null) dc.DrawRoundedRectangle(_old, null, r, radius, radius);
                else
                {
                    dc.DrawRoundedRectangle(Empty, null, r, radius, radius);
                    if (Icon.Shape("music-notes") is { } g)
                    {
                        double s = r.Width * 0.46 / 256;
                        dc.PushTransform(new MatrixTransform(s, 0, 0, s, r.X + (r.Width - 256 * s) / 2, r.Y + (r.Height - 256 * s) / 2));
                        dc.DrawGeometry(EmptyIcon, null, g);
                        dc.Pop();
                    }
                }
            }
            if (_now != null)
            {
                if (_mix < 1) dc.PushOpacity(_mix);
                dc.DrawRoundedRectangle(_now, null, r, radius, radius);
                if (_mix < 1) dc.Pop();
            }
            if (r.Width > 40) dc.DrawRoundedRectangle(null, new Pen(Edge, 1), new Rect(r.X + 0.5, r.Y + 0.5, r.Width - 1, r.Height - 1), radius, radius);
            dc.Pop();
        });
    }
}

/// <summary>Teks satu baris yang berganti dengan menggeser: baris lama naik keluar, baris baru masuk dari bawah.</summary>
public sealed class Ticker : Grid
{
    readonly Marquee[] _m = { new(), new() };
    int _on;

    public Ticker()
    {
        ClipToBounds = true;
        foreach (var m in _m) { m.RenderTransform = new TranslateTransform(); m.Opacity = 0; m.Silent = true; Children.Add(m); }
        _m[0].Opacity = 1;
    }

    public string TextStyle { set { foreach (var m in _m) m.TextStyle = value; } }
    public string TextSize { set { foreach (var m in _m) m.TextSize = value; } }
    public string Text => _m[_on].Text;

    public void Set(string text, bool animate)
    {
        if (_m[_on].Text == text) return;
        if (!animate || Tap.Calm || !IsVisible)
        {
            foreach (var m in _m) { m.BeginAnimation(OpacityProperty, null); ((TranslateTransform)m.RenderTransform).BeginAnimation(TranslateTransform.YProperty, null); }
            _m[1 - _on].Opacity = 0; _m[1 - _on].Text = "";
            _m[_on].Opacity = 1; _m[_on].Text = text;
            return;
        }
        var old = _m[_on]; _on = 1 - _on; var now = _m[_on];
        now.Text = text;
        Go(old, 1, 0, 0, -11, 170, new CubicEase { EasingMode = EasingMode.EaseIn });
        Go(now, 0, 1, 12, 0, 340, new CubicEase { EasingMode = EasingMode.EaseOut });
    }

    static void Go(Marquee m, double a0, double a1, double y0, double y1, int ms, IEasingFunction e)
    {
        var d = TimeSpan.FromMilliseconds(ms);
        m.BeginAnimation(OpacityProperty, new DoubleAnimation(a0, a1, d));
        ((TranslateTransform)m.RenderTransform).BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(y0, y1, d) { EasingFunction = e });
    }
}

/// <summary>
/// Deretan ikon halaman. Tab aktif melebar menampilkan namanya dan alasnya meluncur di belakang. Semua bergerak lewat
/// transform dan pegas, jadi bisa disela kapan saja tanpa melompat.
/// </summary>
public sealed class TabRail : Canvas
{
    const double IconW = 31, H = 28, Pad = 11;

    sealed class Tab
    {
        public string Key = ""; public Tap Hit = null!; public Icon Ic = null!; public TextBlock Label = null!;
        public double LabelW; public readonly Spring Open = new(0, 340, 32, 0.004);
        public readonly TranslateTransform Tx = new();
    }

    readonly List<Tab> _tabs = new();
    readonly Ink _slab = new();
    readonly Spring _x = new(0, 340, 32), _w = new(60, 340, 32);
    string _sel = "";
    public event Action<string>? Picked;

    public TabRail() { Height = H; Children.Add(_slab); }

    public void Build(IEnumerable<(string Key, string Icon, string Label)> tabs)
    {
        Children.Clear(); _tabs.Clear();
        Children.Add(_slab);
        foreach (var (key, icon, label) in tabs)
        {
            var t = new Tab { Key = key };
            t.Ic = new Icon { Kind = icon, Width = 17, Height = 17, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(7, 0, 0, 0) };
            t.Ic.SetResourceReference(Icon.ForegroundProperty, "FgDim");
            t.Label = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(IconW, 0, 0, 0), Opacity = 0, IsHitTestVisible = false };
            t.Label.SetResourceReference(StyleProperty, "T.SemiBold");
            t.Label.SetResourceReference(TextBlock.FontSizeProperty, "S.12");
            t.Label.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
            t.Label.Measure(new Size(400, 60));

            var g = new Grid { Height = H }; g.Children.Add(t.Ic); g.Children.Add(t.Label);
            t.Hit = new Tap { Height = H, Width = IconW, Child = g, RenderTransform = t.Tx, ToolTip = label };
            t.Hit.SetResourceReference(Border.CornerRadiusProperty, "R.14");
            ToolTipService.SetInitialShowDelay(t.Hit, 700);
            t.Hit.Click += (_, _) => Picked?.Invoke(key);
            _tabs.Add(t);
            Children.Add(t.Hit);
        }
        Dispatcher.InvokeAsync(Measure2, System.Windows.Threading.DispatcherPriority.Loaded);
        Select(_sel, false);
    }

    void Measure2()
    {
        foreach (var t in _tabs) { t.Label.Measure(new Size(400, 60)); t.LabelW = Math.Max(0, t.Label.DesiredSize.Width - IconW); }
        Select(_sel, false);
    }

    public void Select(string key, bool animate)
    {
        bool changed = _sel != key;
        _sel = key;
        double x = 0;
        foreach (var t in _tabs)
        {
            bool on = t.Key == key;
            if (t.LabelW <= 0) t.LabelW = Math.Max(0, t.Label.DesiredSize.Width - IconW);
            t.Open.Target = on ? 1 : 0;
            double w = IconW + (on ? t.LabelW + Pad : 0);
            if (on) { _x.Target = x; _w.Target = w; }
            t.Hit.Width = w;                                  // area klik langsung ukuran akhir; gerakannya lewat transform
            t.Hit.ToolTip = on ? null : t.Label.Text;
            t.Ic.SetResourceReference(Icon.ForegroundProperty, on ? "Accent" : "FgDim");
            x += w + 2;
        }
        Width = Math.Max(1, x);
        if (!animate) { _x.Snap(_x.Target); _w.Snap(_w.Target); foreach (var t in _tabs) t.Open.Snap(t.Open.Target); }
        if (!animate || changed) Paint();
    }

    public bool Step(double dt)
    {
        bool busy = !_x.IsSettled || !_w.IsSettled;
        foreach (var t in _tabs) busy |= !t.Open.IsSettled;
        if (!busy) return false;
        _x.Step(dt); _w.Step(dt);
        foreach (var t in _tabs) t.Open.Step(dt);
        Paint();
        return true;
    }

    void Paint()
    {
        double x = 0;
        foreach (var t in _tabs)
        {
            double o = Math.Clamp(t.Open.Value, 0, 1.1);
            t.Tx.X = x;
            t.Label.Opacity = Curve.Smooth(o, 0.35, 1);
            x += IconW + o * (t.LabelW + Pad) + 2;
        }
        var br = TryFindResource("Fill3") as Brush ?? Brushes.Gray;
        double r = (TryFindResource("R.14") as CornerRadius?)?.TopLeft ?? 14;
        _slab.Draw(dc => dc.DrawRoundedRectangle(br, null, new Rect(_x.Value, 0, Math.Max(10, _w.Value), H), r, r));
    }
}
