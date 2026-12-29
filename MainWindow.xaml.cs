using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Paynamic.Controls;
using Paynamic.Core;
using Paynamic.Services;
using Forms = System.Windows.Forms;
using Glyph = Paynamic.Controls.Icon;

namespace Paynamic;

/// <summary>
/// Jendela pulau. Dibagi per urusan: Motion (gerak), Toast (notifikasi, HUD, pulau kecil), Checks (pemeriksaan berkala),
/// Music, Lyrics, Pages, Todo, Timer, Prayer, Widgets, Shelf, Tools, Notes, Ask.
/// </summary>
public partial class MainWindow : Window
{
    const double StageW = 680, StageH = 350;

    static readonly CultureInfo Id = Local.Id;

    readonly AppSettings _set;
    readonly UserData _data;
    readonly RobotService _robot;
    readonly MediaService _media = new();
    readonly LyricsService _lyricsSvc = new();
    readonly AudioService _audio = new();
    readonly SolidColorBrush _accent = new(Colors.White);

    readonly DispatcherTimer _enterTimer, _leaveTimer, _toastTimer, _hudTimer, _tick, _sys, _eqTimer, _posTimer, _throughTimer;

    bool _hover, _clipListening, _closed, _ready;
    string _appliedTheme = "", _appliedPlace = "", _appliedLyric = "", _appliedCal = "";

    nint Hwnd => new WindowInteropHelper(this).Handle;
    bool Fx => _set.LyricEffects && !_set.BatterySaver;

    public MainWindow(AppSettings settings, UserData data, RobotService robot)
    {
        _set = settings;
        _data = data;
        _robot = robot;
        InitializeComponent();
        Resources["Accent"] = _accent;
        Eq.Fill = _accent;

        PillFace.Robot = BigFace.Robot = AskFace.Robot = ToastFace.Robot = robot;

        _data.RolloverDay(DateTime.Now);
        BuildPageDefs();
        BuildPrayerGrid();
        BuildAskChips();
        RecomputePrayer();
        PollBattery();

        DispatcherTimer Make(double ms, EventHandler tick, DispatcherPriority p = DispatcherPriority.Normal)
        {
            var t = new DispatcherTimer(p) { Interval = TimeSpan.FromMilliseconds(ms) };
            t.Tick += tick;
            return t;
        }

        _enterTimer = Make(90, (_, _) => { _enterTimer!.Stop(); if (CursorOverPill()) { _hover = true; ApplyMode(); } });
        _leaveTimer = Make(240, (_, _) => { _leaveTimer!.Stop(); if (CursorOverPill() || _seeking) return; _hover = false; ReleaseToast(); ApplyMode(); });
        _toastTimer = Make(3000, (_, _) => NextToast());
        _hudTimer = Make(1500, (_, _) => { _hudTimer!.Stop(); _hudOn = false; ApplyMode(); });
        _eqTimer = Make(33, (_, _) => EqTick(), DispatcherPriority.Render);
        _posTimer = Make(100, (_, _) => UpdateTimeline(false));
        _throughTimer = Make(40, (_, _) => ThroughTick());
        _tick = Make(1000, OnTick, DispatcherPriority.Background);
        _sys = Make(2000, (_, _) => PollSystem(), DispatcherPriority.Background);

        Rail.Picked += key => { _tabAuto = false; SelectPage(key, true, 0); };

        SourceInitialized += (_, _) =>
        {
            Native.MakeOverlay(Hwnd);
            HwndSource.FromHwnd(Hwnd)?.AddHook(WndProc);
            Place();
            RegisterHotkeys();
            UpdateClipboardListener();
        };
        Loaded += async (_, _) =>
        {
            Place();
            _ready = true;
            Enter();
            WireServices();
            await StartMediaAsync();
        };
        Deactivated += (_, _) => { if (_mode == Mode.Ask && !_asking) CloseAsk(false); };
        PreviewKeyDown += OnWindowKeyDown;
        Closed += OnClosedCleanup;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        Microsoft.Win32.SystemEvents.PowerModeChanged += OnPower;

        ApplySettings();
        SelectPage(DefaultPageKey(), false, 0);
        _tick.Start();
        _sys.Start();
    }

    // =====================================================================
    //  Posisi layar
    // =====================================================================

    Forms.Screen HomeScreen()
    {
        var all = Forms.Screen.AllScreens;
        if (_set.Monitor == "cursor" && Native.GetCursorPos(out var p)) return Forms.Screen.FromPoint(new System.Drawing.Point(p.X, p.Y));
        return all.FirstOrDefault(s => s.DeviceName == _set.Monitor) ?? Forms.Screen.PrimaryScreen ?? all[0];
    }

    System.Drawing.Rectangle _screen;

    /// <summary>Taruh jendela di tengah atas layar yang dipilih dan sesuaikan ukurannya dengan skala.</summary>
    void Place()
    {
        double sc = _set.ScalePct / 100.0;
        StageScale.ScaleX = StageScale.ScaleY = sc;
        if (Math.Abs(Width - StageW * sc) > 0.5) { Width = StageW * sc; Height = StageH * sc; }

        nint h = Hwnd;
        if (h == 0) return;
        _screen = HomeScreen().Bounds;
        var dpi = VisualTreeHelper.GetDpi(this);
        // huruf pas piksel di layar 100 persen, huruf proporsional di layar yang lebih rapat
        TextOptions.SetTextFormattingMode(this, dpi.DpiScaleX * sc < 1.2 && _set.ScalePct == 100 ? TextFormattingMode.Display : TextFormattingMode.Ideal);
        Native.MoveTo(h, _screen.Left + (_screen.Width - (int)Math.Round(Width * dpi.DpiScaleX)) / 2, _screen.Top + (int)Math.Round(_set.OffsetY * dpi.DpiScaleY));
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Dispatcher.InvokeAsync(Place);
    }

    void OnDisplayChanged(object? sender, EventArgs e) => Dispatcher.InvokeAsync(Place);

    void OnPower(object sender, Microsoft.Win32.PowerModeChangedEventArgs e)
    {
        if (e.Mode != Microsoft.Win32.PowerModes.Resume) return;
        // bangun dari tidur: data luar sudah basi, layar mungkin berganti
        Dispatcher.InvokeAsync(() => { _lastWeatherTry = _lastCalTry = DateTime.MinValue; Place(); });
    }

    // =====================================================================
    //  Hotkey, pesan jendela, dan klik tembus
    // =====================================================================

    void RegisterHotkeys()
    {
        const uint mod = Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT;
        bool ok = Native.RegisterHotKey(Hwnd, 1, mod, Native.VK_SPACE);
        Native.RegisterHotKey(Hwnd, 2, mod, Native.VK_T);
        Native.RegisterHotKey(Hwnd, 3, mod, Native.VK_S);
        Native.RegisterHotKey(Hwnd, 4, mod, Native.VK_B);
        if (!ok) Dispatcher.InvokeAsync(() => ShowToast("warning", "Hotkey dipakai aplikasi lain", "Ctrl+Alt+Spasi tidak bisa dipakai. Buka Tanya Paynamic dari halaman Robot.", 5000, 1));
    }

    nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        switch (msg)
        {
            case Native.WM_HOTKEY:
                handled = true;
                if (wParam == 4) { ToggleQuickHide(); return 0; }
                if (_quickHidden) return 0;
                if (wParam == 1) { if (_mode == Mode.Ask) CloseAsk(); else OpenAsk(); }
                else if (wParam == 2) RunOcr();
                else if (wParam == 3) RunShot();
                break;

            case Native.WM_CLIPBOARDUPDATE:
                OnClipboardChanged();
                break;

            case Native.WM_NCHITTEST:
                // di luar bentuk pulau (area bayangan) klik harus sampai ke aplikasi di bawahnya
                int x = unchecked((short)((long)lParam & 0xFFFF)), y = unchecked((short)(((long)lParam >> 16) & 0xFFFF));
                if (!OverIsland(ToStage(x, y)))
                {
                    handled = true;
                    SetThrough(true);
                    return Native.HTTRANSPARENT;
                }
                break;
        }
        return 0;
    }

    bool _through;

    void SetThrough(bool on)
    {
        if (on == _through) return;
        _through = on;
        Native.SetClickThrough(Hwnd, on);
        if (on) _throughTimer.Start(); else _throughTimer.Stop();
    }

    void ThroughTick()
    {
        if (!Native.GetCursorPos(out var p)) return;
        var s = ToStage(p.X, p.Y);
        if (OverIsland(s) || s.X < 0 || s.Y < 0 || s.X > StageW || s.Y > StageH) SetThrough(false);
        // selama tembus klik, gerakan kursor sampai ke jendela lain. Kalau kursornya sudah berhenti di atas pulau,
        // tidak akan ada kabar gerakan lagi, jadi tanggapi sekarang juga
        if (!_through && OverPill(s)) PointerOver();
    }

    /// <summary>Titik layar (piksel) ke koordinat panggung.</summary>
    Point ToStage(int px, int py)
    {
        if (!Native.GetWindowRect(Hwnd, out var r)) return new Point(-1, -1);
        double k = VisualTreeHelper.GetDpi(this).DpiScaleX * _set.ScalePct / 100.0;
        return new Point((px - r.Left) / k, (py - r.Top) / k);
    }

    /// <summary>Di atas pulau utama. Celah antara tepi layar dan pulau ikut dihitung, jadi kursor cukup dilempar ke atas.</summary>
    bool OverPill(Point p)
    {
        var s = _shape;
        return p.Y >= 0 && p.Y <= s.Top + s.H && Math.Abs(p.X - s.Cx) <= s.W / 2;
    }

    bool OverBubble(Point p) => _shape.BubbleA > 0.5 && p.X >= _shape.BubbleX && p.X <= _shape.BubbleX + _shape.BubbleW && p.Y >= _shape.Top && p.Y <= _shape.Top + 36 && !OverPill(p);
    bool OverIsland(Point p) => OverPill(p) || OverBubble(p);
    bool CursorOverPill() => Native.GetCursorPos(out var p) && OverPill(ToStage(p.X, p.Y));

    // =====================================================================
    //  Mouse dan keyboard
    // =====================================================================

    readonly Gate.WheelStep _wheel = new();

    void Stage_MouseMove(object sender, MouseEventArgs e)
    {
        if (!OverPill(e.GetPosition(Stage)))
        {
            _enterTimer.Stop();
            if (_hover && !_leaveTimer.IsEnabled) _leaveTimer.Start();
            return;
        }
        PointerOver();
    }

    /// <summary>Kursor berada di atas pulau: tahan notifikasi yang penting, atau buka pulaunya.</summary>
    void PointerOver()
    {
        _leaveTimer.Stop();
        if (_hover) return;
        if (_mode == Mode.Toast && _toasts.Current is { Holds: true }) { HoldToast(); return; }
        if (_set.HoverDelayMs >= 0 && !_enterTimer.IsEnabled) { _enterTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(1, _set.HoverDelayMs)); _enterTimer.Start(); }
    }

    void Stage_MouseLeave(object sender, MouseEventArgs e)
    {
        _enterTimer.Stop();
        if (_hover || _toastHeld) _leaveTimer.Start();
    }

    void Stage_Click(object sender, MouseButtonEventArgs e)
    {
        if (!OverPill(e.GetPosition(Stage))) return;
        if (_mode == Mode.Toast && _toasts.Current is { } t)
        {
            var click = t.Click;
            NextToast();
            if (click != null) { click(); return; }
        }
        if (_mode is Mode.Ask or Mode.Expanded) return;
        _enterTimer.Stop();
        _hover = true;
        ApplyMode();
    }

    void Stage_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        bool overArt = _mode == Mode.Expanded && _pageKey == "music" && e.GetPosition(PagesHost).X < 312;
        if (_set.WheelVolume && (_mode is Mode.Compact or Mode.Hud || overArt)) { _audio.Nudge(e.Delta / 120f * 0.03f); return; }
        if (_mode != Mode.Expanded || _pageKey == "share") return;
        int dir = _wheel.Add(e.Delta, Environment.TickCount64);
        if (dir == 0) return;
        _tabAuto = false;
        StepPage(dir);
    }

    void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _mode == Mode.Ask) { CloseAsk(); e.Handled = true; }
    }

    void Gear_Click(object? sender, EventArgs e) => App.Current.OpenSettings(null);

    // =====================================================================
    //  Siklus hidup
    // =====================================================================

    async Task StartMediaAsync()
    {
        try
        {
            // tampilan "tidak ada musik" sejak awal, juga kalau kontrol media Windows tidak tersedia
            ApplyMedia(PlaybackState.Empty); _started = false;
            _media.StateChanged += st => Dispatcher.InvokeAsync(() => ApplyMedia(st));
            await _media.StartAsync();
        }
        catch (Exception ex) { Log.Write(ex); }
    }

    /// <summary>Simpan waktu fokus yang sedang berjalan (dipanggil saat aplikasi atau Windows ditutup).</summary>
    public void SaveProgress() { if (_closed) return; BankFocus(DateTime.Now); _data.Save(); }

    /// <summary>Disembunyikan sendiri oleh pengguna lewat menu tray.</summary>
    public bool ParkedByUser { get; private set; }

    public void TogglePark()
    {
        if (_quickHidden) return;
        ParkedByUser = !ParkedByUser;
        if (ParkedByUser) { if (_askOpen) CloseAsk(false); Leave(); } else Enter();
    }

    void OnClosedCleanup(object? sender, EventArgs e)
    {
        _closed = true;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        Microsoft.Win32.SystemEvents.PowerModeChanged -= OnPower;
        foreach (var t in new[] { _enterTimer, _leaveTimer, _toastTimer, _hudTimer, _tick, _sys, _eqTimer, _posTimer, _throughTimer }) t.Stop();
        try { for (int i = 1; i <= 4; i++) Native.UnregisterHotKey(Hwnd, i); } catch { }
        try { if (_clipListening) Native.RemoveClipboardFormatListener(Hwnd); } catch { }
        if (_tmRunning) PauseTimer();
        DisposeTools();
        StopLoop();
        _media.Dispose();
        _audio.Dispose();
    }

    /// <summary>Dipanggil setiap pengaturan berubah. Hanya bagian yang benar-benar berubah yang dibangun ulang.</summary>
    public void ApplySettings()
    {
        var th = ThemeManager.Current;
        Tap.Calm = _set.BatterySaver;

        string theme = $"{_set.Theme}|{_set.LiquidGlass}|{_set.GlassLevel}|{_set.RobotLed}|{_set.Accent}";
        bool themed = theme != _appliedTheme;
        if (themed)
        {
            _appliedTheme = theme;
            Shape.Fill = Res("IslandBg"); Shape.Edge = Res("IslandBorder"); Shape.Sheen = Res("Sheen");
            Shape.EdgeWidth = th.BorderThickness; Shape.ShadowAmount = th.Shadow; Shape.Pixel = th.Pixel;
            Art.Empty = Res("Fill2"); Art.EmptyIcon = Res("FgDim");
            ShelfDrop.RadiusX = ShelfDrop.RadiusY = th.Pixel ? 0 : 16;
            RefreshAccent(false);
        }

        string place = $"{_set.ScalePct}|{_set.OffsetY}|{_set.Monitor}";
        if (place != _appliedPlace) { _appliedPlace = place; Place(); }

        PillFace.Visibility = _set.RobotEnabled ? Visibility.Visible : Visibility.Collapsed;
        IdleClock.Visibility = _set.ShowClock || !_set.RobotEnabled ? Visibility.Visible : Visibility.Collapsed;
        IdleClock.Margin = new Thickness(_set.RobotEnabled ? 9 : 0, 0, 0, 0);
        HeaderClock.Visibility = _set.ShowClock ? Visibility.Visible : Visibility.Collapsed;
        BigFace.Visibility = _set.RobotEnabled ? Visibility.Visible : Visibility.Hidden;
        AskFace.Visibility = _set.RobotEnabled ? Visibility.Visible : Visibility.Collapsed;
        UpdateClock(DateTime.Now);

        RecomputePrayer();
        RefreshPageList(themed);

        string lyric = $"{_set.ShowLyrics}|{_set.LyricEffects}|{_set.BatterySaver}|{_set.Theme}";
        if (lyric != _appliedLyric)
        {
            _appliedLyric = lyric;
            if (_set.ShowLyrics && _lyrics == null && _state.HasTrack) LoadLyrics(_state);
            BuildLyricsView();
        }
        if (_set.BatterySaver) Eq.Still();

        ApplyTools();
        UpdateClipboardListener();
        RefreshAskProvider();
        UpdateTranslateTarget();

        var c = _set.ResolveCity();
        string cal = $"{c.Lat:0.00}|{c.Lon:0.00}|{_set.IcsUrlEnc}";
        if (cal != _appliedCal)
        {
            if (_appliedCal.Length > 0) _lastWeatherTry = _lastCalTry = DateTime.MinValue;
            _appliedCal = cal;
            _ = RefreshExternalAsync();
        }

        SyncTimerToSettings();
        UpdatePageContent();
        UpdateTimerUi();
        ApplyMode();
        StartLoop();
    }

    // ---------- pembantu elemen bertema ----------

    Brush Res(string key) => TryFindResource(key) as Brush ?? Brushes.White;

    TextBlock Txt(string text, string style, string size, string fg = "Fg")
    {
        var t = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center };
        t.SetResourceReference(StyleProperty, style);
        t.SetResourceReference(TextBlock.FontSizeProperty, size);
        t.SetResourceReference(TextBlock.ForegroundProperty, fg);
        return t;
    }

    static Glyph Pic(string kind, double size, string fg = "Fg")
    {
        var i = new Glyph { Kind = kind, Width = size, Height = size };
        i.SetResourceReference(Glyph.ForegroundProperty, fg);
        return i;
    }

    static StackPanel Stack(params UIElement[] items) { var s = new StackPanel(); foreach (var i in items) s.Children.Add(i); return s; }
    static StackPanel Line(params UIElement[] items) { var s = Stack(items); s.Orientation = Orientation.Horizontal; return s; }

    static T At<T>(T el, double l = 0, double t = 0, double r = 0, double b = 0) where T : FrameworkElement { el.Margin = new Thickness(l, t, r, b); return el; }

    static Tap Button(UIElement child, Action click, string style, string? tip = null)
    {
        var t = new Tap { Child = child, ToolTip = tip };
        t.SetResourceReference(StyleProperty, style);
        t.Click += (_, _) => click();
        return t;
    }

    static Tap MiniX(Action click, string tip = "Hapus")
    {
        var t = Button(Pic("x", 9, "FgFaint"), click, "Round", tip);
        t.Width = t.Height = 20;
        return t;
    }

    static string Cut(string s, int n)
    {
        s = s.Replace("\r", " ").Replace("\n", " ").Trim();
        return s.Length > n ? s[..n].TrimEnd() + "..." : s;
    }
}
