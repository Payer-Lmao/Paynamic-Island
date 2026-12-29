using System;
using System.Threading;
using System.Windows;
using Paynamic.Core;
using Paynamic.Services;
using Forms = System.Windows.Forms;

namespace Paynamic;

public partial class App : Application
{
    static Mutex? _mutex;
    bool _owner;
    MainWindow? _win;
    SettingsWindow? _settingsWin;
    Forms.NotifyIcon? _tray;

    public static new App Current => (App)Application.Current;
    public AppSettings Settings { get; private set; } = new();
    public UserData Data { get; private set; } = new();
    public RobotService Robot { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        _mutex = new Mutex(true, "Paynamic.Island.SingleInstance", out _owner);
        if (!_owner) { Shutdown(); return; }

        base.OnStartup(e);
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.DefaultThreadCurrentCulture = Local.Id;

        DispatcherUnhandledException += (_, a) => { Log.Write(a.Exception); a.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, a) => { if (a.ExceptionObject is Exception ex) Log.Write(ex); };
        System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, a) => { Log.Write(a.Exception); a.SetObserved(); };

        bool firstRun = !System.IO.Directory.Exists(SafeFile.DataDir);
        Settings = AppSettings.Load();
        Data = UserData.Load();
        ThemeManager.Apply(Settings);

        Robot = new RobotService();
        _win = new MainWindow(Settings, Data, Robot);
        _win.Show();
        Robot.ApplySettings(Settings);
        BuildTray();

        if (firstRun)
            _win.Push(new ToastItem
            {
                Icon = "sparkle", Robot = true, Title = "Halo, aku Paynamic!", Sub = "Arahkan kursor ke sini untuk membuka.\nCtrl+Alt+Spasi untuk bertanya.", Ms = 9000, Priority = 1, HoverOpens = true
            });
        else _win.ShowToast("sparkle", "Paynamic siap", "Arahkan kursor ke atas layar untuk membuka", 2400);
    }

    /// <summary>Menerapkan ulang semua pengaturan (tema, robot, pulau).</summary>
    public void SettingsChanged()
    {
        ThemeManager.Apply(Settings);
        Robot.ApplySettings(Settings);
        _win?.ApplySettings();
    }

    public void OpenSettings(string? section)
    {
        if (_settingsWin == null)
        {
            _settingsWin = new SettingsWindow(Settings, Data, Robot, SettingsChanged);
            _settingsWin.Closed += (_, _) => _settingsWin = null;
            _settingsWin.Show();
        }
        if (_settingsWin.WindowState == WindowState.Minimized) _settingsWin.WindowState = WindowState.Normal;
        if (section != null) _settingsWin.ShowSection(section);
        _settingsWin.Activate();
    }

    void BuildTray()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(new Forms.ToolStripMenuItem("Paynamic Island") { Enabled = false });
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Tanya Paynamic", null, (_, _) => _win?.OpenAskPanel());
        menu.Items.Add("Salin teks dari layar", null, (_, _) => _win?.StartOcr());
        menu.Items.Add("Foto layar", null, (_, _) => _win?.StartShot());
        menu.Items.Add("Kirim ke HP", null, (_, _) => _win?.StartShare());
        menu.Items.Add(new Forms.ToolStripSeparator());
        var dnd = new Forms.ToolStripMenuItem("Jangan ganggu");
        dnd.Click += (_, _) => { Settings.DoNotDisturb = !Settings.DoNotDisturb; Settings.Save(); SettingsChanged(); };
        menu.Items.Add(dnd);
        var hide = new Forms.ToolStripMenuItem("Sembunyikan pulau");
        hide.Click += (_, _) => _win?.TogglePark();
        menu.Items.Add(hide);
        menu.Opening += (_, _) => { dnd.Checked = Settings.DoNotDisturb; hide.Checked = _win?.ParkedByUser ?? false; };
        menu.Items.Add("Pengaturan", null, (_, _) => OpenSettings(null));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Keluar", null, (_, _) => ExitApp());

        _tray = new Forms.NotifyIcon { Icon = MakeTrayIcon(), Text = "Paynamic Island", Visible = true, ContextMenuStrip = menu };
        _tray.DoubleClick += (_, _) => OpenSettings(null);
    }

    void ExitApp()
    {
        if (_tray != null) { _tray.Visible = false; _tray.Dispose(); _tray = null; }
        _settingsWin?.Close();
        _win?.Close();
        Robot?.Dispose();
        SafeFile.Flush();
        Shutdown();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        _win?.SaveProgress();
        SafeFile.Flush();                    // Windows dimatikan: jangan sampai data terakhir hilang
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_owner)
        {
            _win?.SaveProgress();
            SafeFile.Flush();
            _tray?.Dispose();
            try { _mutex?.ReleaseMutex(); } catch { }
        }
        base.OnExit(e);
    }

    /// <summary>Ikon tray: pil hitam bertepi terang dengan dua mata robot, terbaca di taskbar gelap maupun terang.</summary>
    static System.Drawing.Icon MakeTrayIcon()
    {
        using var bmp = new System.Drawing.Bitmap(32, 32);
        using (var g = System.Drawing.Graphics.FromImage(bmp))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(System.Drawing.Color.Transparent);
            using var path = new System.Drawing.Drawing2D.GraphicsPath();
            path.AddArc(1, 7, 18, 18, 90, 180); path.AddArc(13, 7, 18, 18, 270, 180); path.CloseFigure();
            using var body = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(255, 14, 14, 18));
            using var edge = new System.Drawing.Pen(System.Drawing.Color.FromArgb(255, 210, 214, 222), 2f);
            using var eye = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(255, 46, 230, 214));
            g.FillPath(body, path); g.DrawPath(edge, path);
            g.FillRectangle(eye, 9, 12, 4, 8); g.FillRectangle(eye, 19, 12, 4, 8);
        }
        nint h = bmp.GetHicon();
        var icon = (System.Drawing.Icon)System.Drawing.Icon.FromHandle(h).Clone();
        Native.DestroyIcon(h);
        return icon;
    }
}
