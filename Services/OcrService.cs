using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Forms = System.Windows.Forms;

namespace Paynamic.Services;

/// <summary>Smart OCR offline memakai pengenal teks bawaan Windows.</summary>
public static class OcrService
{
    public static async Task<string> RecognizeAsync(System.Drawing.Bitmap bmp)
    {
        var engine = OcrEngine.TryCreateFromUserProfileLanguages()
                     ?? OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("en-US"));
        if (engine == null) return "";

        using var ms = new System.IO.MemoryStream();
        bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
        ms.Position = 0;
        var decoder = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(System.IO.WindowsRuntimeStreamExtensions.AsRandomAccessStream(ms));
        using var soft = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
        var result = await engine.RecognizeAsync(soft);
        return (result.Text ?? "").Trim();
    }

    /// <summary>Tangkap layar tempat kursor berada.</summary>
    public static System.Drawing.Bitmap CaptureScreen(out System.Drawing.Rectangle bounds)
    {
        var scr = Native.GetCursorPos(out var p) ? Forms.Screen.FromPoint(new System.Drawing.Point(p.X, p.Y)) : Forms.Screen.PrimaryScreen;
        bounds = scr?.Bounds ?? new System.Drawing.Rectangle(0, 0, 1920, 1080);
        var bmp = new System.Drawing.Bitmap(bounds.Width, bounds.Height);
        using var g = System.Drawing.Graphics.FromImage(bmp);
        g.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size);
        return bmp;
    }

    public static BitmapSource ToSource(System.Drawing.Bitmap bmp)
    {
        nint h = bmp.GetHbitmap();
        try { return Imaging.CreateBitmapSourceFromHBitmap(h, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); }
        finally { Native.DeleteObject(h); }
    }
}

/// <summary>Layar pemilih area untuk OCR dan foto layar: seret untuk memilih, Esc atau klik kanan untuk batal.</summary>
public sealed class AreaPicker : Window
{
    readonly System.Drawing.Bitmap _shot;
    readonly System.Drawing.Rectangle _bounds;
    readonly Action<System.Drawing.Bitmap?> _done;
    readonly RectangleGeometry _all = new(), _hole = new();
    readonly Path _shade = new() { Fill = new SolidColorBrush(Color.FromArgb(0x7A, 0, 0, 0)) };
    readonly Rectangle _frame = new() { Stroke = Brushes.White, StrokeThickness = 1.5, RadiusX = 3, RadiusY = 3, Visibility = Visibility.Collapsed };
    readonly Border _size, _hint;
    readonly bool _clickIsAll;
    Point _p0;
    bool _drag, _finished;

    public AreaPicker(System.Drawing.Bitmap shot, System.Drawing.Rectangle bounds, string hint, bool clickIsAll, Action<System.Drawing.Bitmap?> done)
    {
        _shot = shot; _bounds = bounds; _done = done; _clickIsAll = clickIsAll;
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true;
        Cursor = Cursors.Cross; Background = Brushes.Black; UseLayoutRounding = true;

        _size = Pill("", 12); _size.Visibility = Visibility.Collapsed;
        _hint = Pill(hint, 14);
        _hint.HorizontalAlignment = HorizontalAlignment.Center; _hint.VerticalAlignment = VerticalAlignment.Top; _hint.Margin = new Thickness(0, 64, 0, 0);

        _shade.Data = new GeometryGroup { FillRule = FillRule.EvenOdd, Children = { _all, _hole } };
        var canvas = new Canvas { IsHitTestVisible = false };
        canvas.Children.Add(_shade); canvas.Children.Add(_frame); canvas.Children.Add(_size);
        var grid = new Grid();
        grid.Children.Add(new Image { Source = OcrService.ToSource(shot), Stretch = Stretch.Fill });
        grid.Children.Add(canvas);
        grid.Children.Add(_hint);
        Content = grid;

        SizeChanged += (_, _) => _all.Rect = new Rect(0, 0, ActualWidth, ActualHeight);
        SourceInitialized += (_, _) => Native.SetWindowPos(new WindowInteropHelper(this).Handle, Native.HWND_TOPMOST, _bounds.Left, _bounds.Top, _bounds.Width, _bounds.Height, 0);
        Loaded += (_, _) => { Activate(); Focus(); };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Finish(null); };
        MouseRightButtonUp += (_, _) => Finish(null);
        Deactivated += (_, _) => { if (IsLoaded) Finish(null); };
        Closed += (_, _) => Finish(null);
        MouseLeftButtonDown += (_, e) => { _p0 = e.GetPosition(this); _drag = true; CaptureMouse(); Update(_p0); _frame.Visibility = Visibility.Visible; _hint.Visibility = Visibility.Collapsed; };
        MouseMove += (_, e) => { if (_drag) Update(e.GetPosition(this)); };
        MouseLeftButtonUp += (_, _) => Release();
    }

    static Border Pill(string text, double size) => new()
    {
        Background = new SolidColorBrush(Color.FromArgb(0xE0, 0x14, 0x14, 0x18)), CornerRadius = new CornerRadius(size + 2), Padding = new Thickness(size, size * 0.45, size, size * 0.5), IsHitTestVisible = false,
        Child = new TextBlock { Text = text, Foreground = Brushes.White, FontSize = size, FontFamily = Application.Current.TryFindResource("F.Medium") as FontFamily ?? new FontFamily("Segoe UI") }
    };

    void Update(Point p)
    {
        var r = new Rect(_p0, p);
        _hole.Rect = r;
        Canvas.SetLeft(_frame, r.X); Canvas.SetTop(_frame, r.Y); _frame.Width = r.Width; _frame.Height = r.Height;
        var dpi = VisualTreeHelper.GetDpi(this);
        ((TextBlock)_size.Child).Text = $"{(int)(r.Width * dpi.DpiScaleX)} x {(int)(r.Height * dpi.DpiScaleY)}";
        _size.Visibility = r.Width > 30 ? Visibility.Visible : Visibility.Collapsed;
        Canvas.SetLeft(_size, r.X); Canvas.SetTop(_size, r.Bottom + 8 + 30 < ActualHeight ? r.Bottom + 8 : r.Y + 8);
    }

    void Release()
    {
        if (!_drag) return;
        _drag = false; ReleaseMouseCapture();
        var dpi = VisualTreeHelper.GetDpi(this);
        var r = _hole.Rect;
        int x = Math.Clamp((int)(r.X * dpi.DpiScaleX), 0, _shot.Width - 1), y = Math.Clamp((int)(r.Y * dpi.DpiScaleY), 0, _shot.Height - 1);
        int w = Math.Min((int)(r.Width * dpi.DpiScaleX), _shot.Width - x), h = Math.Min((int)(r.Height * dpi.DpiScaleY), _shot.Height - y);
        if (w < 8 || h < 8)
        {
            if (!_clickIsAll) { Finish(null); return; }
            (x, y, w, h) = (0, 0, _shot.Width, _shot.Height);
        }
        Finish(_shot.Clone(new System.Drawing.Rectangle(x, y, w, h), _shot.PixelFormat));
    }

    void Finish(System.Drawing.Bitmap? crop)
    {
        if (_finished) return;
        _finished = true;
        Close();
        _done(crop);
    }
}
