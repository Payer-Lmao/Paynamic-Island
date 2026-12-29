using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Paynamic.Controls;

/// <summary>Teks satu baris yang berjalan pelan kalau tidak muat, dengan tepi memudar. Diam kalau muat.</summary>
public sealed class Marquee : Grid
{
    readonly TextBlock _t = new() { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, TextWrapping = TextWrapping.NoWrap };
    readonly TranslateTransform _x = new();
    readonly Canvas _c = new();
    double _over = -1;

    public Marquee()
    {
        ClipToBounds = true;
        _t.RenderTransform = _x;
        TextColor = "Fg";
        _c.Children.Add(_t);
        Children.Add(_c);
        SizeChanged += (_, _) => Update();
        IsVisibleChanged += (_, _) => Update();
        _t.SizeChanged += (_, _) => Update();
    }

    public TextBlock Block => _t;
    public bool Centered { get; set; }
    /// <summary>Tanpa pudar saat teks berganti (sudah diatur pemakainya).</summary>
    public bool Silent { get; set; }
    public string TextStyle { set => _t.SetResourceReference(StyleProperty, value); }
    public string TextSize { set => _t.SetResourceReference(TextBlock.FontSizeProperty, value); }
    public string TextColor { set => _t.SetResourceReference(TextBlock.ForegroundProperty, value); }

    public string Text
    {
        get => _t.Text;
        set
        {
            if (_t.Text == value) return;
            _t.Text = value; _over = -1;
            if (IsVisible && !Silent && !Tap.Calm) BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(280)));
            Update();
        }
    }

    void Update()
    {
        if (ActualWidth < 2) return;
        _t.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double tw = _t.DesiredSize.Width, over = tw - ActualWidth;
        Canvas.SetTop(_t, (ActualHeight - _t.DesiredSize.Height) / 2);
        bool run = over > 1 && IsVisible && !Tap.Calm;
        if (run && Math.Abs(over - _over) < 0.5) return;
        _over = run ? over : -1;

        if (!run)
        {
            _x.BeginAnimation(TranslateTransform.XProperty, null);
            _x.X = over <= 1 && Centered ? -over / 2 : 0;
            OpacityMask = over > 1 ? Mask(false) : null;
            return;
        }
        OpacityMask = Mask(true);
        double move = over + 14, sec = Math.Max(2.2, move / 26);
        var k = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever };
        var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
        double t = 0;
        void Key(double at, double v, bool e = false) { t = at; k.KeyFrames.Add(e ? new EasingDoubleKeyFrame(v, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(t)), ease) : new LinearDoubleKeyFrame(v, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(t)))); }
        Key(0, 0); Key(2.0, 0); Key(2 + sec, -move, true); Key(3.6 + sec, -move); Key(3.6 + 2 * sec, 0, true); Key(4.4 + 2 * sec, 0);
        Timeline.SetDesiredFrameRate(k, 60);
        _x.BeginAnimation(TranslateTransform.XProperty, k);
    }

    /// <summary>Koordinat mutlak: ukuran relatif akan dihitung dari teks yang meluber, bukan dari kotaknya.</summary>
    Brush Mask(bool both)
    {
        var g = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, 0), EndPoint = new Point(ActualWidth, 0) };
        g.GradientStops.Add(new GradientStop(both ? Color.FromArgb(0xD0, 0, 0, 0) : Colors.Black, 0));
        g.GradientStops.Add(new GradientStop(Colors.Black, 0.03));
        g.GradientStops.Add(new GradientStop(Colors.Black, 0.9));
        g.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
        g.Freeze();
        return g;
    }
}

/// <summary>Guliran halus untuk ScrollViewer. Kalau isinya muat, roda mouse diteruskan ke pulau (ganti halaman).</summary>
public static class SmoothScroll
{
    public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached("Enabled", typeof(bool), typeof(SmoothScroll),
        new PropertyMetadata(false, (d, e) => { if (d is ScrollViewer s && (bool)e.NewValue) s.PreviewMouseWheel += OnWheel; }));
    public static void SetEnabled(DependencyObject o, bool v) => o.SetValue(EnabledProperty, v);
    public static bool GetEnabled(DependencyObject o) => (bool)o.GetValue(EnabledProperty);

    static readonly DependencyProperty OffsetProperty = DependencyProperty.RegisterAttached("Offset", typeof(double), typeof(SmoothScroll),
        new PropertyMetadata(0.0, (d, e) => ((ScrollViewer)d).ScrollToVerticalOffset((double)e.NewValue)));
    static readonly DependencyProperty GoalProperty = DependencyProperty.RegisterAttached("Goal", typeof(double), typeof(SmoothScroll), new PropertyMetadata(double.NaN));

    static void OnWheel(object sender, MouseWheelEventArgs e)
    {
        var s = (ScrollViewer)sender;
        if (s.ScrollableHeight < 1)
        {
            // ScrollViewer menelan roda mouse walau tidak ada yang digulir, jadi teruskan sendiri ke induknya
            if (VisualTreeHelper.GetParent(s) is not UIElement up) return;
            e.Handled = true;
            up.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent, Source = s });
            return;
        }
        double goal = (double)s.GetValue(GoalProperty);
        if (double.IsNaN(goal)) goal = s.VerticalOffset;
        goal = Math.Clamp(goal - e.Delta * 0.75, 0, s.ScrollableHeight);
        e.Handled = true;
        To(s, goal, 300);
    }

    public static void To(ScrollViewer s, double goal, int ms)
    {
        s.SetValue(GoalProperty, goal);
        var a = new DoubleAnimation(s.VerticalOffset, goal, TimeSpan.FromMilliseconds(Tap.Calm ? 0 : ms)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        a.Completed += (_, _) =>
        {
            if ((double)s.GetValue(GoalProperty) == goal)
            {
                s.SetValue(GoalProperty, double.NaN);
                s.SetValue(OffsetProperty, goal);               // nilai dasar dulu, supaya posisinya tidak kembali ke nol saat animasi dilepas
                s.BeginAnimation(OffsetProperty, null);
            }
        };
        s.BeginAnimation(OffsetProperty, a);
    }
}
