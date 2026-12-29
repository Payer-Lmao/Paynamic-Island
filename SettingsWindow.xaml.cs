using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Paynamic.Controls;
using Paynamic.Core;
using Paynamic.Services;
using Forms = System.Windows.Forms;
using Glyph = Paynamic.Controls.Icon;
using Path = System.IO.Path;

namespace Paynamic;

/// <summary>Jendela Pengaturan. Setiap perubahan langsung berlaku dan tersimpan.</summary>
public partial class SettingsWindow : Window
{
    readonly AppSettings _s;
    readonly UserData _data;
    readonly RobotService _robot;
    readonly Action _changed;

    readonly FontFamily _fMed, _fSemi, _fBold, _fHeavy;
    string _section = "";
    readonly Dictionary<string, Tap> _nav = new();

    static SolidColorBrush B(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }
    static readonly SolidColorBrush Blue = B(0x1F, 0x7C, 0xF2), Grey = B(0x2A, 0x2A, 0x30), Good = B(0x34, 0xC7, 0x59), Off = B(0x3C, 0x3C, 0x43),
                                    Bad = B(0xFF, 0x73, 0x6B), Dim = B(0x9A, 0x9A, 0xA2), CardBg = B(0x19, 0x19, 0x1D), Rule = B(0x28, 0x28, 0x2D);

    static readonly (string Key, string Label, string Icon)[] Sections =
    {
        ("general", "Umum", "gear-six"), ("look", "Tampilan", "palette"), ("pages", "Halaman", "squares-four"), ("music", "Musik", "music-notes"),
        ("widgets", "Widget", "cloud-sun"), ("todo", "To-do dan kalender", "calendar-check"), ("focus", "Fokus", "timer"), ("prayer", "Sholat", "mosque"),
        ("health", "Kesehatan", "drop"), ("ai", "AI dan terjemah", "sparkle"), ("tools", "Alat", "magic-wand"), ("alerts", "Notifikasi", "bell"),
        ("robot", "Robot", "robot"), ("about", "Tentang", "info"),
    };

    static readonly Dictionary<string, (string Title, string Icon)> PageTitles = new()
    {
        ["music"] = ("Musik", "music-notes"), ["today"] = ("To-do dan kalender", "calendar-check"), ["timer"] = ("Fokus dan timer", "timer"), ["prayer"] = ("Sholat", "mosque"),
        ["widgets"] = ("Widget", "squares-four"), ["shelf"] = ("Shelf dan clipboard", "tray"), ["tools"] = ("Alat", "magic-wand"), ["robot"] = ("Robot", "robot"), ["notes"] = ("Catatan dan alarm", "note-pencil")
    };

    static readonly (string Key, string Label)[] WidgetNames =
    {
        ("weather", "Cuaca"), ("prayer", "Sholat berikutnya"), ("focus", "Fokus hari ini"), ("battery", "Baterai"), ("countdown", "Tahun baru"),
        ("week", "Pekan ini"), ("water", "Air minum"), ("world", "Jam dunia"), ("moon", "Bulan"), ("level", "Level robot")
    };

    public SettingsWindow(AppSettings settings, UserData data, RobotService robot, Action changed)
    {
        _s = settings; _data = data; _robot = robot; _changed = changed;
        InitializeComponent();
        static FontFamily Pay(string n) => new(new Uri("pack://application:,,,/"), "./Fonts/#" + n);
        _fMed = Pay("PayUI Medium"); _fSemi = Pay("PayUI SemiBold"); _fBold = Pay("PayUI Bold"); _fHeavy = Pay("PayUI Heavy");
        FontFamily = _fMed;
        NavTitle.FontFamily = _fHeavy;
        SourceInitialized += (_, _) => Native.DarkTitleBar(new WindowInteropHelper(this).Handle);
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        BuildNav();
        ShowSection("general");
    }

    // =====================================================================
    //  Bahan bangunan
    // =====================================================================

    TextBlock T(string text, double size, string weight = "m", Brush? fg = null) => new()
    {
        Text = text, FontSize = size, Foreground = fg ?? Brushes.White, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
        FontFamily = weight switch { "h" => _fHeavy, "b" => _fBold, "s" => _fSemi, _ => _fMed }
    };

    static Glyph Pic(string kind, double size, Brush? fg = null) => new() { Kind = kind, Width = size, Height = size, Foreground = fg ?? Brushes.White };
    static T At<T>(T el, double l = 0, double t = 0, double r = 0, double b = 0) where T : FrameworkElement { el.Margin = new Thickness(l, t, r, b); return el; }
    static StackPanel Col(params UIElement[] items) { var s = new StackPanel(); foreach (var i in items) s.Children.Add(i); return s; }
    static StackPanel Across(params UIElement[] items) { var s = Col(items); s.Orientation = Orientation.Horizontal; return s; }
    static WrapPanel Wrap(params UIElement[] items) { var w = new WrapPanel(); foreach (var i in items) w.Children.Add(i); return w; }

    static readonly CubicEase Out = new() { EasingMode = EasingMode.EaseOut };

    /// <summary>Tombol apa pun di jendela ini bisa dicapai dengan Tab dan ditekan dengan Spasi atau Enter.</summary>
    Tap Press(UIElement child, Action click, Brush bg, double radius, Thickness pad, double scale = 0.96)
    {
        var t = new Tap { Child = child, Background = bg, CornerRadius = new CornerRadius(radius), Padding = pad, PressScale = scale, Focusable = true, FocusVisualStyle = (Style)FindResource("Focus") };
        t.Click += (_, _) => click();
        return t;
    }

    void Card(params UIElement[] rows)
    {
        var sp = new StackPanel();
        for (int i = 0; i < rows.Length; i++)
        {
            if (i > 0) sp.Children.Add(new Border { Height = 1, Background = Rule, Margin = new Thickness(18, 0, 18, 0) });
            sp.Children.Add(rows[i]);
        }
        Body.Children.Add(new Border { Background = CardBg, CornerRadius = new CornerRadius(16), Margin = new Thickness(0, 0, 0, 16), Child = sp });
    }

    Grid Row(string label, string? hint, FrameworkElement? control, string? icon = null)
    {
        var g = new Grid { Margin = new Thickness(18, 13, 18, 13) };
        foreach (var w in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
        if (icon != null) g.Children.Add(At(Pic(icon, 18, Dim), 0, 0, 14));
        var left = Col(T(label, 14, "s"));
        left.VerticalAlignment = VerticalAlignment.Center; left.Margin = new Thickness(0, 0, 18, 0);
        if (!string.IsNullOrEmpty(hint)) left.Children.Add(At(T(hint, 12, "m", Dim), 0, 3));
        Grid.SetColumn(left, 1); g.Children.Add(left);
        if (control != null) { control.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(control, 2); g.Children.Add(control); }
        return g;
    }

    StackPanel Block(string label, string? hint, FrameworkElement body)
    {
        var sp = At(Col(T(label, 14, "s")), 18, 14, 18, 8);
        if (!string.IsNullOrEmpty(hint)) sp.Children.Add(At(T(hint, 12, "m", Dim), 0, 3));
        sp.Children.Add(At(body, 0, 11));
        return sp;
    }

    /// <summary>Sakelar: kenopnya meluncur dan sedikit melebar saat ditekan.</summary>
    Tap Toggle(bool on, Action<bool> set)
    {
        var bg = new SolidColorBrush((on ? Good : Off).Color);
        var tt = new TranslateTransform(on ? 19 : 0, 0);
        var knob = new Border { Width = 21, Height = 21, CornerRadius = new CornerRadius(10.5), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(2.5, 0, 0, 0), RenderTransform = tt };
        bool state = on;
        var t = Press(knob, () =>
        {
            state = !state;
            tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(state ? 19 : 0, TimeSpan.FromMilliseconds(240)) { EasingFunction = new BackEase { Amplitude = 0.35, EasingMode = EasingMode.EaseOut } });
            bg.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation((state ? Good : Off).Color, TimeSpan.FromMilliseconds(180)));
            set(state);
        }, bg, 13, new Thickness(0), 0.95);
        t.Width = 45; t.Height = 26;
        return t;
    }

    /// <summary>Baris sakelar yang langsung tersimpan.</summary>
    Grid Switch(string label, string? hint, bool on, Action<bool> set, string? icon = null) => Row(label, hint, Toggle(on, v => { set(v); Commit(); }), icon);

    WrapPanel Chips(IEnumerable<(string V, string L)> items, Func<string> cur, Action<string> pick, Func<string, UIElement?>? lead = null)
    {
        var wp = new WrapPanel();
        var all = new List<(Tap T, string V)>();
        void Paint() { foreach (var (t, v) in all) t.Background = v == cur() ? Blue : Grey; }
        foreach (var (v, l) in items)
        {
            var text = T(l, 13, "s");
            var body = lead?.Invoke(v) is { } dot ? Across(dot, At(text, 7)) : (UIElement)text;
            var b = At(Press(body, () => { pick(v); Commit(); Paint(); }, Grey, 13, new Thickness(14, 6, 14, 7)), 0, 0, 8, 8);
            b.ToolTip = null;
            all.Add((b, v));
            wp.Children.Add(b);
        }
        Paint();
        return wp;
    }

    Tap Mini(string icon, Action click, string tip)
    {
        var t = Press(Pic(icon, 12), click, Grey, 15, new Thickness(0), 0.9);
        t.Width = t.Height = 30; t.ToolTip = tip;
        return t;
    }

    StackPanel Stepper(Func<int> get, int min, int max, int step, string suffix, Action<int> set, string zero = "Mati")
    {
        var val = T("", 14, "b"); val.Width = 84; val.TextAlignment = TextAlignment.Center;
        void Upd() => val.Text = get() == 0 && min == 0 ? zero : get() + suffix;
        void Go(int d) { set(Math.Clamp(get() + d, min, max)); Upd(); Commit(); }
        Upd();
        return Across(Mini("minus", () => Go(-step), "Kurangi"), val, Mini("plus", () => Go(step), "Tambah"));
    }

    Tap Btn(string text, Action click, bool primary = false, string? icon = null) =>
        At(Press(icon == null ? T(text, 13, "s") : Across(Pic(icon, 14), At(T(text, 13, "s"), 8)), click, primary ? Blue : Grey, 13, new Thickness(15, 7, 16, 8)), 0, 0, 8, 8);

    TextBox Field(string text, double width, Action<string> changed)
    {
        var tb = new TextBox { Text = text, Width = width, FontFamily = _fMed, HorizontalAlignment = HorizontalAlignment.Left };
        tb.TextChanged += (_, _) => changed(tb.Text);
        return tb;
    }

    PasswordBox Secret(string text, double width, Action<string> changed)
    {
        var pb = new PasswordBox { Password = text, Width = width, FontFamily = _fMed, HorizontalAlignment = HorizontalAlignment.Left };
        pb.PasswordChanged += (_, _) => changed(pb.Password);
        return pb;
    }

    DispatcherTimer? _commitTimer;

    void Commit() { _s.Save(); _changed(); }

    /// <summary>Untuk kotak ketik: tunggu sampai berhenti mengetik sebelum menerapkan.</summary>
    void CommitSoon()
    {
        if (_commitTimer == null)
        {
            _commitTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            _commitTimer.Tick += (_, _) => { _commitTimer!.Stop(); Commit(); };
            Closed += (_, _) => { if (_commitTimer.IsEnabled) { _commitTimer.Stop(); Commit(); } };
        }
        _commitTimer.Stop(); _commitTimer.Start();
    }

    void Header(string title, string? sub = null)
    {
        var sp = At(Col(T(title, 27, "h")), 2, 0, 0, 18);
        if (sub != null) sp.Children.Add(At(T(sub, 13, "m", Dim), 0, 4));
        Body.Children.Add(sp);
    }

    // =====================================================================
    //  Navigasi
    // =====================================================================

    void BuildNav()
    {
        foreach (var (key, label, icon) in Sections)
        {
            string k = key;
            var b = Press(Across(Pic(icon, 17, Dim), At(T(label, 13.5, "s"), 12)), () => ShowSection(k), Brushes.Transparent, 10, new Thickness(13, 8, 10, 8), 0.98);
            b.Margin = new Thickness(12, 0, 12, 2);
            _nav[k] = b;
            Nav.Children.Add(b);
        }
    }

    public void ShowSection(string key)
    {
        if (key == "water") key = "health";
        if (!_nav.ContainsKey(key)) return;
        bool fresh = key != _section;
        _section = key;
        foreach (var (k, b) in _nav) { b.Selected = k == key; ((Glyph)((StackPanel)b.Child).Children[0]).Foreground = k == key ? Brushes.White : Dim; }

        Body.Children.Clear();
        switch (key)
        {
            case "general": BuildGeneral(); break;
            case "look": BuildLook(); break;
            case "pages": BuildPages(); break;
            case "music": BuildMusic(); break;
            case "widgets": BuildWidgets(); break;
            case "todo": BuildTodo(); break;
            case "focus": BuildFocus(); break;
            case "prayer": BuildPrayer(); break;
            case "health": BuildHealth(); break;
            case "ai": BuildAi(); break;
            case "tools": BuildTools(); break;
            case "alerts": BuildAlerts(); break;
            case "robot": BuildRobot(); break;
            case "about": BuildAbout(); break;
        }
        if (!fresh) return;
        Scroll.ScrollToTop();
        Body.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
        ContentShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(320)) { EasingFunction = Out });
    }

    // =====================================================================
    //  Umum dan tampilan
    // =====================================================================

    void BuildGeneral()
    {
        Header("Umum", "Semua perubahan langsung berlaku.");
        Card(
            Row("Jalankan saat Windows menyala", null, Toggle(AutoStart.IsEnabled(), AutoStart.Set)),
            Switch("Tampilkan jam dan tanggal", "Di pil saat sepi dan di bagian atas panel.", _s.ShowClock, v => _s.ShowClock = v),
            Switch("Mode hemat baterai", "Animasi tambahan dimatikan: ekualiser, sapuan lirik, dan gerak robot sendiri.", _s.BatterySaver, v => _s.BatterySaver = v));

        Card(
            Block("Cara membuka", "Seberapa lama kursor harus berada di atas pulau sebelum terbuka.",
                Chips(new[] { ("0", "Langsung"), ("90", "Cepat"), ("220", "Santai"), ("420", "Lambat"), ("-1", "Hanya klik") }, () => _s.HoverDelayMs.ToString(), v => _s.HoverDelayMs = int.Parse(v))),
            Block("Saat ada aplikasi layar penuh", "Alarm dan timer tetap muncul walau pulau disembunyikan.",
                Chips(new[] { ("hide", "Sembunyikan pulau"), ("music", "Tetap tampil jika ada musik") }, () => _s.Fullscreen, v => _s.Fullscreen = v)),
            Switch("Mengecil saat sepi", "Tanpa musik dan timer, pulau menyusut jadi garis tipis setelah beberapa detik.", _s.ShrinkIdle, v => _s.ShrinkIdle = v));

        Card(
            Row("Ctrl + Alt + Spasi", "Tanya Paynamic. Tab berpindah ke Terjemah, Esc menutup.", null, "sparkle"),
            Row("Ctrl + Alt + T", "Salin teks dari area layar.", null, "scan"),
            Row("Ctrl + Alt + S", "Foto area layar.", null, "camera"),
            Row("Ctrl + Alt + B", "Sembunyi cepat, tekan lagi untuk kembali.", null, "sunglasses"));

        Card(Block("Data", "Tersimpan hanya di PC ini, di folder AppData. API key dienkripsi dan hanya bisa dibuka oleh akun Windows ini.",
            Wrap(Btn("Buka folder data", OpenFolder, false, "folder-open"), Btn("Hapus semua data", ResetData, false, "trash"))));
    }

    void OpenFolder()
    {
        try { Directory.CreateDirectory(SafeFile.DataDir); Process.Start(new ProcessStartInfo("explorer.exe", "\"" + SafeFile.DataDir + "\"") { UseShellExecute = true }); }
        catch (Exception ex) { Log.Write(ex); }
    }

    void ResetData()
    {
        if (MessageBox.Show(this, "Hapus semua alarm, catatan, tugas, timer, isi shelf, statistik fokus, air minum, dan level robot?\n\nFile asli di shelf tidak ikut terhapus. Pengaturan tetap.", "Hapus semua data", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        _data.Alarms.Clear(); _data.Notes.Clear(); _data.Timers.Clear(); _data.Todos.Clear(); _data.Shelf.Clear();
        _data.LyricOffset.Clear(); _data.LyricHidden.Clear();
        _data.WaterMl = 0; _data.FocusSecToday = 0; _data.FocusSessionsToday = 0; _data.FocusWeek.Clear(); _data.Xp = 0;
        _data.Save();
        _changed();
    }

    static readonly (string Key, string Name, string Note)[] Themes =
    {
        ("normal", "Malam", "Gelap dan tenang"), ("aurora", "Aurora", "Hijau kebiruan"), ("kertas", "Kertas", "Terang, enak siang hari"),
        ("ios", "iOS", "Hitam pekat, membal"), ("minecraft", "Minecraft", "Blok dan font piksel"), ("y2k", "Retro Y2K", "Permen mengilap")
    };

    void BuildLook()
    {
        Header("Tampilan", "Tema mengganti warna, font, bentuk, dan cara pulau bergerak.");

        var wp = new WrapPanel();
        var cards = new List<(Border Edge, string Key)>();
        void Paint() { foreach (var (e, k) in cards) e.BorderBrush = k == _s.Theme ? Blue : Brushes.Transparent; }
        foreach (var (key, name, note) in Themes)
        {
            string k = key;
            var (bg, edge, fg) = ThemeManager.Preview(key);
            bool px = key == "minecraft";
            var ink = new SolidColorBrush(fg); ink.Freeze();
            Rectangle Eye() => new() { Width = 6, Height = 13, RadiusX = px ? 0 : 3, RadiusY = px ? 0 : 3, Fill = ink, Margin = new Thickness(4, 0, 4, 0) };
            var eyes = Across(Eye(), Eye()); eyes.HorizontalAlignment = HorizontalAlignment.Center; eyes.VerticalAlignment = VerticalAlignment.Center;
            var pill = new Border { Width = 96, Height = 32, CornerRadius = new CornerRadius(px ? 0 : 16), Background = bg, BorderBrush = edge, BorderThickness = new Thickness(px ? 2 : 1), Child = eyes, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 12, 0, 0) };
            var wall = new Border { Height = 58, CornerRadius = new CornerRadius(11), Background = new LinearGradientBrush(Color.FromRgb(0x4B, 0x57, 0x72), Color.FromRgb(0x7D, 0x6A, 0x83), 25), Child = pill };
            var frame = new Border { BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(14), Padding = new Thickness(3), Child = wall };
            var card = At(Press(Col(frame, At(T(name, 13, "s"), 6, 6, 0, 0), At(T(note, 11, "m", Dim), 6, 1, 0, 2)), () => { _s.Theme = k; Commit(); Paint(); }, Brushes.Transparent, 14, new Thickness(2), 0.97), 0, 0, 8, 10);
            card.Width = 182;
            cards.Add((frame, k));
            wp.Children.Add(card);
        }
        Paint();
        Card(Block("Tema", null, wp));

        Ellipse Dot(Brush f) => new() { Width = 11, Height = 11, Fill = f };
        Card(
            Block("Warna aksen", "Otomatis mengambil warna dominan dari sampul lagu yang diputar.",
                Chips(new[] { ("auto", "Otomatis") }.Concat(LedColors.All.Select(c => (c.Key, c.Label))), () => _s.Accent, v => _s.Accent = v,
                    v => v == "auto" ? Pic("palette", 13) : Dot(Led(v)))),
            Switch("Liquid Glass", "Pulau jadi kaca gelap tembus pandang. Tidak berlaku di tema Minecraft.", _s.LiquidGlass, v => _s.LiquidGlass = v),
            Block("Kepekatan kaca", null, Chips(new[] { ("0", "Ringan"), ("1", "Sedang"), ("2", "Pekat") }, () => _s.GlassLevel.ToString(), v => _s.GlassLevel = int.Parse(v))));

        var screens = new List<(string, string)> { ("primary", "Layar utama"), ("cursor", "Ikuti kursor") };
        var all = Forms.Screen.AllScreens;
        if (all.Length > 1) for (int i = 0; i < all.Length; i++) screens.Add((all[i].DeviceName, $"Layar {i + 1} ({all[i].Bounds.Width} x {all[i].Bounds.Height})"));
        Card(
            Block("Gaya", null, Chips(new[] { ("float", "Melayang"), ("notch", "Menempel di tepi (notch)") }, () => _s.NotchMode ? "notch" : "float", v => _s.NotchMode = v == "notch")),
            Row("Ukuran", null, Stepper(() => _s.ScalePct, 80, 125, 5, "%", v => _s.ScalePct = v)),
            Row("Jarak dari atas", "Geser pulau turun kalau menutupi tab browser.", Stepper(() => _s.OffsetY, 0, 80, 4, " px", v => _s.OffsetY = v, "Rapat")),
            Block("Tampil di", null, Chips(screens, () => _s.Monitor, v => _s.Monitor = v)));
    }

    static SolidColorBrush Led(string key) { var (r, g, b) = LedColors.Get(key); return B(r, g, b); }

    void BuildPages()
    {
        Header("Halaman", "Atur urutan dan sembunyikan yang tidak dipakai.");
        var rows = new List<UIElement>();
        for (int i = 0; i < _s.PageOrder.Count; i++)
        {
            string key = _s.PageOrder[i]; int idx = i;
            var up = At(Mini("caret-up", () => Move(idx, -1), "Naikkan"), 0, 0, 6);
            var down = At(Mini("caret-down", () => Move(idx, 1), "Turunkan"), 0, 0, 14);
            if (i == 0) { up.Opacity = 0.3; up.IsHitTestVisible = false; }
            if (i == _s.PageOrder.Count - 1) { down.Opacity = 0.3; down.IsHitTestVisible = false; }
            var (title, icon) = PageTitles.GetValueOrDefault(key, (key, "info"));
            rows.Add(Row(title, null, Across(up, down, Toggle(!_s.PageHidden.Contains(key), on =>
            {
                if (on) _s.PageHidden.Remove(key);
                else if (_s.PageHidden.Count < _s.PageOrder.Count - 1 && !_s.PageHidden.Contains(key)) _s.PageHidden.Add(key);
                else { ShowSection("pages"); return; }                     // minimal satu halaman harus tersisa
                Commit();
            })), icon));
        }
        Card(rows.ToArray());
    }

    void Move(int idx, int dir)
    {
        int j = idx + dir;
        if (j < 0 || j >= _s.PageOrder.Count) return;
        (_s.PageOrder[idx], _s.PageOrder[j]) = (_s.PageOrder[j], _s.PageOrder[idx]);
        Commit();
        ShowSection("pages");
    }

    void BuildMusic()
    {
        Header("Musik", "Bekerja dengan pemutar apa pun yang tampil di kontrol media Windows, termasuk Spotify dan YouTube di browser.");
        Card(
            Switch("Lirik tersinkron", "Dari LRCLIB. Judul dan artis lagu dikirim ke sana untuk mencari lirik.", _s.ShowLyrics, v => _s.ShowLyrics = v),
            Switch("Sapuan lirik", "Baris aktif menyala mengikuti nyanyian.", _s.LyricEffects, v => _s.LyricEffects = v),
            Switch("Gulir untuk volume", "Putar roda mouse di atas pil musik atau di atas sampul lagu.", _s.WheelVolume, v => _s.WheelVolume = v));
        Card(Row("Lirik meleset?", "Arahkan kursor ke panel lirik untuk menggesernya setengah detik, atau sembunyikan kalau liriknya salah. Paynamic mengingatnya untuk lagu itu.", null, "info"));
    }

    void BuildWidgets()
    {
        Header("Widget", "Tiga widget tampil berdampingan. Pilih dari sepuluh yang ada.");
        int slot = 0;
        var slots = new List<Tap>();
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new Thickness(-4, 0, -4, 0) };
        var names = new List<TextBlock>();
        var chips = new WrapPanel();
        var all = new List<(Tap T, string K)>();
        void Paint()
        {
            for (int i = 0; i < 3; i++)
            {
                names[i].Text = WidgetNames.First(w => w.Key == _s.Widgets[i]).Label;
                slots[i].BorderBrush = i == slot ? Blue : Brushes.Transparent;
            }
            foreach (var (t, k) in all) t.Background = _s.Widgets[slot] == k ? Blue : Grey;
        }
        for (int i = 0; i < 3; i++)
        {
            int n = i;
            var name = T("", 13, "s");
            names.Add(name);
            var t = Press(Col(T(new[] { "Kiri", "Tengah", "Kanan" }[i], 11, "m", Dim), At(name, 0, 3)), () => { slot = n; Paint(); }, Grey, 13, new Thickness(12, 10, 12, 11));
            t.BorderThickness = new Thickness(2); t.Margin = new Thickness(4, 0, 4, 0);
            slots.Add(t); grid.Children.Add(t);
        }
        foreach (var (key, name) in WidgetNames)
        {
            string k = key;
            var b = At(Press(T(name, 13, "s"), () =>
            {
                int at = _s.Widgets.IndexOf(k);
                if (at >= 0) (_s.Widgets[at], _s.Widgets[slot]) = (_s.Widgets[slot], _s.Widgets[at]);      // sudah dipakai: tukar tempat
                else _s.Widgets[slot] = k;
                Commit(); Paint();
            }, Grey, 13, new Thickness(14, 6, 14, 7)), 0, 0, 8, 8);
            all.Add((b, k));
            chips.Children.Add(b);
        }
        Paint();
        Card(Block("Posisi", "Pilih posisinya, lalu pilih widget di bawah.", At(grid, -4, 0, -4)), Block("Isi", null, chips));
    }

    // =====================================================================
    //  Produktivitas
    // =====================================================================

    void BuildTodo()
    {
        Header("To-do dan kalender", "Google Calendar dibaca lewat alamat iCal rahasia, jadi tidak perlu login.");
        var status = T("", 12, "m", Dim);
        var box = Secret(Secrets.Unprotect(_s.IcsUrlEnc), 440, v => { _s.IcsUrlEnc = v.Trim().Length == 0 ? "" : Secrets.Protect(v.Trim()); CommitSoon(); });
        async void Test()
        {
            status.Foreground = Dim; status.Text = "Menghubungkan...";
            bool ok = await CalendarService.RefreshAsync(box.Password.Trim(), true);
            status.Foreground = ok ? Good : Bad;
            status.Text = ok ? $"Terhubung. {CalendarService.Events.Count} acara terbaca." : "Belum berhasil. Pastikan itu alamat rahasia iCal (.ics) dan PC tersambung internet.";
            _changed();
        }
        Card(Block("Google Calendar", "Di Google Calendar: Pengaturan, pilih kalender, Integrasikan kalender, salin Alamat rahasia dalam format iCal. Jangan bagikan alamat ini.",
            Col(box, At(Across(Btn("Tempel", () => { try { box.Password = Clipboard.GetText().Trim(); } catch { } }, false, "clipboard-text"), Btn("Hubungkan", Test, true)), 0, 10), status)));
        Card(Row("Ingatkan sebelum mulai", "Untuk tugas yang punya jam dan acara kalender.", Stepper(() => _s.TodoRemindMin, 0, 60, 5, " menit", v => _s.TodoRemindMin = v)));
    }

    void BuildFocus()
    {
        Header("Fokus", "Pomodoro dengan statistik harian dan mingguan.");
        Card(
            Row("Durasi fokus", null, Stepper(() => _s.FocusMin, 5, 90, 5, " menit", v => _s.FocusMin = v)),
            Row("Istirahat pendek", null, Stepper(() => _s.BreakMin, 1, 30, 1, " menit", v => _s.BreakMin = v)),
            Row("Istirahat panjang", null, Stepper(() => _s.LongBreakMin, 5, 60, 5, " menit", v => _s.LongBreakMin = v)),
            Row("Sesi sebelum istirahat panjang", null, Stepper(() => _s.FocusRounds, 2, 8, 1, " sesi", v => _s.FocusRounds = v)));
        Card(
            Switch("Lanjut otomatis", "Istirahat dan sesi berikutnya langsung berjalan tanpa menekan putar.", _s.FocusAutoNext, v => _s.FocusAutoNext = v),
            Switch("Penjaga fokus", "Saat sesi fokus berjalan, robot menegur kalau jendela aktif adalah YouTube, TikTok, Instagram, Netflix, atau game. Judul jendela hanya diperiksa di PC ini.", _s.FocusGuard, v => _s.FocusGuard = v));
    }

    void BuildPrayer()
    {
        Header("Sholat", "Dihitung di PC ini tanpa internet. Bisa selisih 1 sampai 2 menit dari jadwal resmi daerahmu.");

        var locStatus = T(_s.UseLocation ? $"Memakai koordinat {_s.Lat:0.00}, {_s.Lon:0.00}" : "", 12, "m", Dim);
        async void UseLoc()
        {
            locStatus.Text = "Mencari lokasi...";
            try
            {
                var gl = new Windows.Devices.Geolocation.Geolocator { DesiredAccuracyInMeters = 5000 };
                var pos = await gl.GetGeopositionAsync(TimeSpan.FromMinutes(10), TimeSpan.FromSeconds(15));
                _s.Lat = pos.Coordinate.Point.Position.Latitude; _s.Lon = pos.Coordinate.Point.Position.Longitude;
                _s.UseLocation = true;
                Commit();
                locStatus.Text = $"Memakai koordinat {_s.Lat:0.00}, {_s.Lon:0.00}";
            }
            catch (UnauthorizedAccessException) { locStatus.Text = "Izin lokasi ditolak. Nyalakan di Pengaturan Windows, Privasi, Lokasi, lalu izinkan aplikasi desktop."; }
            catch (Exception ex) { Log.Write(ex); locStatus.Text = "Lokasi belum bisa didapat. Pilih kota secara manual saja."; }
        }

        var cities = new WrapPanel();
        var cityChips = new List<(Tap T, City C)>();
        void PaintCity() { foreach (var (t, c) in cityChips) t.Background = !_s.UseLocation && c.Name == _s.City ? Blue : Grey; }
        foreach (var c in Cities.All)
        {
            var b = At(Press(T(c.Name, 13, "s"), () => { _s.City = c.Name; _s.UseLocation = false; locStatus.Text = ""; Commit(); PaintCity(); }, Grey, 13, new Thickness(13, 6, 13, 7)), 0, 0, 7, 7);
            b.ToolTip = c.Country;
            cityChips.Add((b, c));
            cities.Children.Add(b);
        }
        PaintCity();
        var search = Field("", 260, q =>
        {
            q = q.Trim();
            foreach (var (t, c) in cityChips) t.Visibility = q.Length == 0 || c.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || c.Country.Contains(q, StringComparison.OrdinalIgnoreCase) ? Visibility.Visible : Visibility.Collapsed;
        });
        Card(Block("Kota", "Ketik nama kota atau negara untuk menyaring. Zona waktu dan metode ikut kotanya.",
            Col(Across(search, At(Btn("Pakai lokasi saya", UseLoc, false, "target"), 10)), At(locStatus, 0, 6, 0, 8), cities)));

        var methods = new List<(string, string)> { ("auto", "Otomatis") };
        methods.AddRange(PrayerMethods.All.Select(m => (m.Key, m.Name)));
        Card(
            Block("Metode perhitungan", "Otomatis memakai metode yang umum di negara kota terpilih. Di Indonesia: Kemenag.", Chips(methods, () => _s.PrayerMethod, v => _s.PrayerMethod = v)),
            Switch("Ashar mazhab Hanafi", "Saat bayangan dua kali tinggi benda. Bawaan: satu kali (Syafi'i).", _s.AsrHanafi, v => _s.AsrHanafi = v));

        var file = T("", 12, "m", Dim);
        void ShowFile() => file.Text = _s.AdzanFile.Length == 0 ? "Tanpa suara, hanya notifikasi." : File.Exists(_s.AdzanFile) ? Path.GetFileName(_s.AdzanFile) : "File tidak ditemukan lagi: " + _s.AdzanFile;
        ShowFile();
        Card(
            Switch("Beri tahu saat waktu masuk", null, _s.PrayerAlerts, v => _s.PrayerAlerts = v),
            Row("Ingatkan sebelumnya", null, Stepper(() => _s.PrayerRemindMin, 0, 30, 5, " menit", v => _s.PrayerRemindMin = v)),
            Switch("Jeda musik saat adzan", null, _s.PrayerPauseMusic, v => _s.PrayerPauseMusic = v),
            Block("Suara adzan", "Pilih file MP3, WAV, atau M4A milikmu untuk diputar saat waktu masuk.",
                Col(Wrap(Btn("Pilih file", () =>
                {
                    var d = new Microsoft.Win32.OpenFileDialog { Filter = "Suara|*.mp3;*.wav;*.m4a;*.wma;*.aac|Semua file|*.*", Title = "Pilih suara adzan" };
                    if (d.ShowDialog(this) == true) { _s.AdzanFile = d.FileName; Commit(); ShowFile(); }
                }, false, "folder-open"), Btn("Tanpa suara", () => { _s.AdzanFile = ""; Commit(); ShowFile(); })), At(file, 0, 0, 0, 6))));
    }

    void BuildHealth()
    {
        Header("Kesehatan", "Pengingat kecil yang mudah diabaikan kalau sedang sibuk.");
        Card(Block("Istirahat mata", "Aturan 20-20-20: tiap 20 menit, lihat benda sejauh 6 meter selama 20 detik. Waktu dihitung hanya saat kamu aktif, dan ditunda saat mikrofon atau kamera dipakai.",
            Chips(new[] { ("0", "Mati"), ("20", "Tiap 20 menit"), ("30", "Tiap 30 menit"), ("45", "Tiap 45 menit"), ("60", "Tiap 1 jam") }, () => _s.EyeRestMin.ToString(), v => _s.EyeRestMin = int.Parse(v))));
        Card(
            Switch("Air minum", "Pencatat dan pengingat. Klik widget Air minum untuk menambah 250 ml.", _s.WaterEnabled, v => _s.WaterEnabled = v),
            Block("Target harian", null, Chips(new[] { ("1500", "1,5 L"), ("2000", "2 L"), ("2500", "2,5 L"), ("3000", "3 L") }, () => _s.WaterGoalMl.ToString(), v => _s.WaterGoalMl = int.Parse(v))),
            Block("Ingatkan setiap", null, Chips(new[] { ("30", "30 menit"), ("45", "45 menit"), ("60", "1 jam"), ("90", "1,5 jam"), ("120", "2 jam") }, () => _s.WaterIntervalMin.ToString(), v => _s.WaterIntervalMin = int.Parse(v))));
    }

    // =====================================================================
    //  AI
    // =====================================================================

    void BuildAi()
    {
        Header("AI dan terjemah", "Pakai API key milikmu sendiri. Pertanyaan dikirim langsung dari PC ini ke penyedianya, tanpa server perantara.");

        var status = T("", 12, "m", Dim);
        var keyHolder = new ContentControl { Focusable = false };
        var modelHolder = new ContentControl { Focusable = false };
        var hint = T("", 12, "m", Dim);
        var diag = T("", 12, "m", Dim);
        CancellationTokenSource? verifyCts = null;
        string Key() => Secrets.Unprotect(_s.AiKeys.TryGetValue(_s.AiProvider, out var enc) ? enc : "");

        async void Verify()
        {
            verifyCts?.Cancel();
            var cts = verifyCts = new CancellationTokenSource();
            string p = _s.AiProvider, key = Key();
            status.Foreground = Dim;
            if (key.Length == 0) { status.Text = "Belum ada API key."; return; }
            status.Text = "Menghubungkan...";
            try
            {
                var r = await AiClient.CheckAsync(p, _s.ModelFor(p), key, cts.Token);
                if (cts.IsCancellationRequested) return;
                status.Foreground = r.Ok ? Good : Bad;
                status.Text = r.Ok ? "Terhubung" + (AiClient.IsVertexKey(key) ? " lewat Vertex AI" : "") : r.Text;
            }
            catch (OperationCanceledException) { }
        }

        var debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
        debounce.Tick += (_, _) => { debounce.Stop(); Verify(); };

        void LoadFields()
        {
            string p = _s.AiProvider, key = Key();
            keyHolder.Content = Secret(key, 440, v =>
            {
                string k = v.Trim();
                if (k.Length == 0) _s.AiKeys.Remove(_s.AiProvider); else _s.AiKeys[_s.AiProvider] = Secrets.Protect(k);
                CommitSoon();
                debounce.Stop(); debounce.Start();
            });
            modelHolder.Content = Field(_s.ModelFor(p), 440, v =>
            {
                var def = new AppSettings();
                string m = v.Trim();
                switch (_s.AiProvider)
                {
                    case "openai": _s.AiModelOpenAi = m.Length > 0 ? m : def.AiModelOpenAi; break;
                    case "claude": _s.AiModelClaude = m.Length > 0 ? m : def.AiModelClaude; break;
                    default: _s.AiModelGemini = m.Length > 0 ? m : def.AiModelGemini; break;
                }
                CommitSoon();
            });
            hint.Text = p switch
            {
                "gemini" => "Punya paket gratis. Ambil kunci di aistudio.google.com/apikey. Kunci Vertex AI (berawalan AQ.) juga didukung.",
                "openai" => "Ambil kunci di platform.openai.com/api-keys. Berbayar, memakai saldo.",
                _ => "Ambil kunci di console.anthropic.com. Berbayar, memakai saldo."
            };
            status.Text = ""; diag.Text = "";
            if (key.Length > 0) Verify();
        }

        async void Diagnose()
        {
            string host = _s.AiProvider switch { "openai" => "api.openai.com", "claude" => "api.anthropic.com", _ => AiClient.IsVertexKey(Key()) ? "aiplatform.googleapis.com" : "generativelanguage.googleapis.com" };
            diag.Text = "Memeriksa " + host + "...";
            diag.Text = await Net.DiagnoseAsync(host);
        }

        Card(
            Block("Penyedia", null, Col(Chips(new[] { ("gemini", "Gemini"), ("openai", "OpenAI"), ("claude", "Claude") }, () => _s.AiProvider, v => { _s.AiProvider = v; LoadFields(); }), At(hint, 0, 0, 0, 6))),
            Block("API key", "Disimpan terenkripsi di PC ini.", Col(keyHolder,
                At(Across(Btn("Tempel", () => { try { if (keyHolder.Content is PasswordBox pb) pb.Password = Clipboard.GetText().Trim(); } catch { } }, false, "clipboard-text"), Btn("Tes koneksi", Verify, true)), 0, 10),
                At(status, 0, 0, 0, 6))),
            Block("Model", "Kosongkan untuk memakai model bawaan.", At(modelHolder, 0, 0, 0, 8)));
        Card(Block("Bahasa tujuan terjemahan", "Bahasa asal dikenali otomatis.", Chips(Languages.All.Select(l => (l.Code, l.Name)), () => _s.TranslateTo, v => _s.TranslateTo = v)));
        Card(Block("Sering gagal tersambung?", "Diagnosa menunjukkan bagian mana yang macet: DNS, koneksi, atau HTTPS.", Col(Wrap(Btn("Diagnosa jaringan", Diagnose, false, "wifi-high")), At(diag, 0, 0, 0, 6))));
        LoadFields();
    }

    // =====================================================================
    //  Alat, notifikasi, robot, tentang
    // =====================================================================

    void BuildTools()
    {
        Header("Alat", "Semua bekerja di PC ini, tanpa mengirim apa pun ke internet.");
        Card(
            Switch("Salin teks layar", "Ctrl+Alt+T, lalu seret area. Memakai pengenal teks bawaan Windows.", _s.OcrEnabled, v => _s.OcrEnabled = v, "scan"),
            Switch("Foto layar", "Ctrl+Alt+S. Hasilnya disalin, disimpan ke Gambar\\Screenshots, dan masuk shelf.", _s.ShotEnabled, v => _s.ShotEnabled = v, "camera"),
            Switch("Sembunyi cepat", "Ctrl+Alt+B menjeda musik, mengecilkan semua jendela, dan menyembunyikan pulau.", _s.QuickHideEnabled, v => _s.QuickHideEnabled = v, "sunglasses"),
            Switch("Riwayat clipboard", "12 teks terakhir di halaman Shelf. Hanya di memori, dan salinan dari pengelola kata sandi dilewati.", _s.ClipboardHistory, v => _s.ClipboardHistory = v, "clipboard-text"));
        Card(Row("Kirim ke HP", "Buka dari halaman Alat atau Shelf. HP memindai kode QR lalu mengunduh atau mengirim file lewat Wi-Fi yang sama. Tautannya acak dan mati sendiri setelah 10 menit tidak dipakai. Saat pertama kali, Windows bisa meminta izin firewall: pilih jaringan privat.", null, "qr-code"));
    }

    void BuildAlerts()
    {
        Header("Notifikasi", "Pilih apa saja yang boleh muncul di pulau.");
        Card(Switch("Jangan ganggu", "Hanya alarm, timer, waktu sholat, dan hal penting yang muncul.", _s.DoNotDisturb, v => _s.DoNotDisturb = v, "bell-slash"));
        Card(
            Switch("Volume", "Menggantikan tampilan volume saat diubah.", _s.OverlayVolume, v => _s.OverlayVolume = v, "speaker-high"),
            Switch("Kecerahan", "Untuk layar laptop.", _s.OverlayBrightness, v => _s.OverlayBrightness = v, "sun"),
            Switch("Caps Lock", null, _s.OverlayCaps, v => _s.OverlayCaps = v, "arrow-fat-up"),
            Switch("Bahasa keyboard", null, _s.OverlayLang, v => _s.OverlayLang = v, "keyboard"));
        Card(
            Switch("Baterai", "Charger dicolok atau dicabut, dan saat tinggal 20 persen.", _s.BatteryAlerts, v => _s.BatteryAlerts = v, "battery-low"),
            Switch("Unduhan", "Ukuran unduhan yang berjalan dan kabar saat selesai. Memantau folder Unduhan.", _s.DownloadAlerts, v => _s.DownloadAlerts = v, "download-simple"),
            Switch("Headphone dan speaker", "Saat suara berpindah perangkat.", _s.AudioAlerts, v => _s.AudioAlerts = v, "headphones"),
            Switch("Koneksi internet", "Saat terputus dan tersambung lagi.", _s.NetAlerts, v => _s.NetAlerts = v, "wifi-high"),
            Switch("Hujan", "Kalau diperkirakan turun dalam satu jam.", _s.RainAlerts, v => _s.RainAlerts = v, "umbrella"),
            Switch("Titik kamera dan mikrofon", "Hijau saat kamera dipakai, jingga saat mikrofon dipakai.", _s.PrivacyDots, v => _s.PrivacyDots = v, "video-camera"));
    }

    void BuildRobot()
    {
        Header("Robot", "Teman kecil di dalam pulau.");
        var preview = new RobotFace { ShowHat = true, ShowGrid = true, ShowGridOnDark = true, Width = 226, Height = 178, Robot = _robot };
        var box = new Border { Background = Brushes.Black, CornerRadius = new CornerRadius(18), Padding = new Thickness(10), VerticalAlignment = VerticalAlignment.Top, Child = preview };
        var wp = new WrapPanel();
        foreach (var (label, emo) in new[]
        {
            ("Senyum", Emo.Happy), ("Keren", Emo.Cool), ("Kucing", Emo.Cat), ("UwU", Emo.Uwu), ("Malu", Emo.Blush), ("Ketawa", Emo.Squint), ("Cinta", Emo.Love), ("Marah", Emo.Angry), ("Sedih", Emo.Sad),
            ("Kaget", Emo.Startled), ("Bingung", Emo.Confused), ("Mikir", Emo.Thinking), ("Semangat", Emo.Excited), ("Tidur", Emo.Sleeping)
        }) wp.Children.Add(Btn(label, () => _robot.Say(emo, emo == Emo.Sleeping ? 6 : 3)));
        var g = At(new Grid(), 18, 18, 18, 10);
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(wp, 1); wp.Margin = new Thickness(18, 0, 0, 0);
        g.Children.Add(box); g.Children.Add(wp);

        int level = Levels.Of(_data.Xp);
        var bar = new MeterBar { Height = 8, Thickness = 6, Fill = Blue, Track = Off, Value = Levels.Progress(_data.Xp), Width = 170 };
        Card(g, Row($"Level {level}, {Levels.Title(level)}", $"{Levels.XpFor(level + 1) - _data.Xp} poin lagi. Poin datang dari sesi fokus, tugas selesai, minum, dan istirahat mata.", bar, "trophy"));

        var hats = Chips(new[] { ("none", "Tanpa"), ("beanie", "Beanie"), ("party", "Topi pesta"), ("crown", "Mahkota"), ("catears", "Kuping kucing"), ("bow", "Pita"), ("headphone", "Headphone"), ("halo", "Halo"), ("grad", "Topi toga") }
                .Select(h => (h.Item1, Levels.Required(h.Item1) > level ? $"{h.Item2}, level {Levels.Required(h.Item1)}" : h.Item2)),
            () => _s.RobotHat, v => { if (Levels.Required(v) <= level) _s.RobotHat = v; }, v => Levels.Required(v) > level ? Pic("lock", 12, Dim) : null);
        Card(
            Block("Warna lampu", null, Chips(LedColors.All.Select(c => (c.Key, c.Label)), () => _s.RobotLed, v => _s.RobotLed = v, v => new Ellipse { Width = 11, Height = 11, Fill = Led(v) })),
            Block("Topi", "Tiga yang terkunci terbuka saat robot naik level.", hats),
            Switch("Kacamata", null, _s.RobotGlasses, v => _s.RobotGlasses = v));

        Card(
            Switch("Tampilkan robot", "Kalau dimatikan, pil yang sepi menampilkan jam.", _s.RobotEnabled, v => _s.RobotEnabled = v),
            Switch("Mata mengikuti kursor", null, _s.RobotFollowCursor, v => _s.RobotFollowCursor = v),
            Switch("Bereaksi saat menyalin dan menempel", "Hanya mengenali Ctrl+C, X, V, tombol foto layar, dan jumlah klik. Ketikanmu tidak dibaca.", _s.RobotReactKeys, v => _s.RobotReactKeys = v),
            Switch("Mengantuk dan tidur", "Kalau PC didiamkan beberapa menit, lebih cepat di malam hari.", _s.RobotSleepy, v => _s.RobotSleepy = v),
            Switch("Wajah lucu acak", null, _s.RobotCute, v => _s.RobotCute = v));
    }

    void BuildAbout()
    {
        Header("Paynamic Island 3.0", "Dynamic Island untuk Windows.");
        Card(
            Row("Data dari luar", "Lirik: LRCLIB. Cuaca: MET Norway. Kurs: open.er-api.com. Kalender: alamat iCal milikmu. AI: penyedia yang kamu pilih.", null, "globe"),
            Row("Yang tidak pernah keluar dari PC", "Catatan, tugas, riwayat clipboard, hasil OCR, foto layar, dan statistik fokus.", null, "lock"),
            Row("Font dan ikon", "Inter dan turunan Press Start 2P (SIL OFL), Phosphor Icons (MIT). Lisensinya ada di folder aplikasi.", null, "text-aa"));
    }
}
