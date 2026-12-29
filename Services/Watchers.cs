using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using Windows.Networking.Connectivity;

namespace Paynamic.Services;

/// <summary>Tahu kapan kamera atau mikrofon sedang dipakai, dari catatan privasi Windows (tidak menyentuh perangkatnya).</summary>
public static class PrivacyMonitor
{
    const string Root = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\";

    public static Task<(bool Mic, bool Cam, string App)> CheckAsync() => Task.Run(() =>
    {
        string? mic = Using("microphone"), cam = Using("webcam");
        return (mic != null, cam != null, cam ?? mic ?? "");
    });

    static string? Using(string cap)
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(Root + cap);
            if (k == null) return null;
            foreach (var n in k.GetSubKeyNames())
            {
                using var a = k.OpenSubKey(n);
                if (a == null) continue;
                if (n == "NonPackaged")
                {
                    foreach (var m in a.GetSubKeyNames())
                    {
                        using var b = a.OpenSubKey(m);
                        if (b != null && Live(b)) return Path.GetFileNameWithoutExtension(m.Replace('#', '\\'));
                    }
                }
                else if (Live(a)) return n.Split('_')[0].Split('.').Last();
            }
        }
        catch { }
        return null;
    }

    static bool Live(RegistryKey k) => k.GetValue("LastUsedTimeStop") is long stop && stop == 0 && k.GetValue("LastUsedTimeStart") is long start && start > 0;
}

/// <summary>Kabar internet putus dan tersambung lagi. Ditahan 2,5 detik supaya kedipan singkat tidak dilaporkan.</summary>
public sealed class NetMonitor : IDisposable
{
    public event Action<bool>? Changed;
    readonly Timer _t;
    bool? _online;
    bool _hooked;

    public NetMonitor() { _t = new Timer(_ => Check()); }

    public void Apply(bool on)
    {
        if (on == _hooked) return;
        try
        {
            if (on) { NetworkInformation.NetworkStatusChanged += OnStatus; _t.Change(100, Timeout.Infinite); }
            else { NetworkInformation.NetworkStatusChanged -= OnStatus; _online = null; }
            _hooked = on;
        }
        catch (Exception ex) { Log.Write(ex); }
    }

    void OnStatus(object sender) => _t.Change(2500, Timeout.Infinite);

    void Check()
    {
        try
        {
            bool now = NetworkInformation.GetInternetConnectionProfile()?.GetNetworkConnectivityLevel() == NetworkConnectivityLevel.InternetAccess;
            bool? before = _online;
            _online = now;
            if (before != null && before != now) Changed?.Invoke(now);
        }
        catch { }
    }

    public void Dispose() { Apply(false); _t.Dispose(); }
}

/// <summary>Memantau folder Unduhan: ada unduhan berjalan (Chrome, Edge, Firefox, Opera) dan kapan selesai.</summary>
public sealed class DownloadWatcher : IDisposable
{
    public event Action<int, long>? Active;      // jumlah unduhan, total byte sejauh ini
    public event Action<string>? Finished;       // jalur file jadi

    static readonly string[] Temp = { ".crdownload", ".part", ".opdownload", ".partial" };
    readonly string _dir;
    readonly Dictionary<string, long> _live = new(StringComparer.OrdinalIgnoreCase);
    FileSystemWatcher? _w;
    Timer? _poll;

    public DownloadWatcher(string? dir = null) { _dir = dir ?? DownloadsDir(); }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, nint token, out nint path);

    public static string DownloadsDir()
    {
        try
        {
            if (SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, 0, out var p) == 0)
            {
                string s = Marshal.PtrToStringUni(p) ?? "";
                Marshal.FreeCoTaskMem(p);
                if (s.Length > 0) return s;
            }
        }
        catch { }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }

    static bool IsTemp(string p) => Temp.Contains(Path.GetExtension(p).ToLowerInvariant());

    public void Apply(bool on)
    {
        if (on == (_w != null)) return;
        if (!on) { Dispose(); return; }
        try
        {
            if (!Directory.Exists(_dir)) return;
            _poll = new Timer(_ => Poll());
            _w = new FileSystemWatcher(_dir) { NotifyFilter = NotifyFilters.FileName, IncludeSubdirectories = false };
            _w.Created += (_, e) => { if (IsTemp(e.FullPath)) Track(e.FullPath); };
            _w.Renamed += (_, e) =>
            {
                if (IsTemp(e.OldFullPath) && !IsTemp(e.FullPath)) { Drop(e.OldFullPath); Finished?.Invoke(e.FullPath); }
                else if (IsTemp(e.FullPath)) { Drop(e.OldFullPath); Track(e.FullPath); }
            };
            _w.Deleted += (_, e) => Drop(e.FullPath);
            _w.EnableRaisingEvents = true;
        }
        catch (Exception ex) { Log.Write(ex); Dispose(); }
    }

    void Track(string p)
    {
        lock (_live) _live[p] = 0;
        _poll?.Change(300, 1000);
    }

    void Drop(string p)
    {
        bool gone;
        lock (_live) gone = _live.Remove(p);
        if (gone) Poll();
    }

    void Poll()
    {
        int n; long sum = 0;
        lock (_live)
        {
            foreach (var p in _live.Keys.ToList())
            {
                try { var fi = new FileInfo(p); if (fi.Exists) _live[p] = fi.Length; else _live.Remove(p); } catch { }
            }
            n = _live.Count;
            foreach (var v in _live.Values) sum += v;
        }
        if (n == 0) { try { _poll?.Change(Timeout.Infinite, Timeout.Infinite); } catch { } }
        Active?.Invoke(n, sum);
    }

    public void Dispose()
    {
        _w?.Dispose(); _w = null;
        _poll?.Dispose(); _poll = null;
        lock (_live) _live.Clear();
    }
}
