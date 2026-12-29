using System;
using System.Management;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace Paynamic.Services;

/// <summary>Kabar kecerahan, Caps Lock, dan bahasa keyboard. Volume ditangani AudioService.</summary>
internal sealed class SystemOverlays : IDisposable
{
    public event Action<int>? Brightness;
    public event Action<bool>? Caps;
    public event Action<string>? Language;

    readonly Dispatcher _ui;
    ManagementEventWatcher? _bw;
    volatile bool _bwWanted;
    DispatcherTimer? _poll;
    bool? _caps;
    string? _lang;
    bool _wantCaps, _wantLang;

    public SystemOverlays(Dispatcher ui) { _ui = ui; }

    public void Apply(bool brightness, bool caps, bool lang)
    {
        if (brightness) StartBrightness(); else StopBrightness();
        _wantCaps = caps; _wantLang = lang;
        if (caps || lang)
        {
            _poll ??= CreatePoll();
            if (!_poll.IsEnabled) { _caps = null; _lang = null; _poll.Start(); }
        }
        else _poll?.Stop();
    }

    DispatcherTimer CreatePoll()
    {
        var t = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(350) };
        t.Tick += (_, _) =>
        {
            if (_wantCaps)
            {
                bool c = Forms.Control.IsKeyLocked(Forms.Keys.CapsLock);
                if (_caps is bool prev && prev != c) Caps?.Invoke(c);
                _caps = c;
            }
            if (_wantLang)
            {
                string l = Native.CurrentLayout();
                if (l.Length > 0)
                {
                    if (_lang != null && l != _lang) Language?.Invoke(l);
                    _lang = l;
                }
            }
        };
        return t;
    }

    void StartBrightness()
    {
        if (_bwWanted) return;
        _bwWanted = true;
        System.Threading.Tasks.Task.Run(() =>
        {
            try
            {
                var w = new ManagementEventWatcher(new ManagementScope(@"\\.\root\wmi"), new WqlEventQuery("SELECT * FROM WmiMonitorBrightnessEvent"));
                w.EventArrived += (_, e) =>
                {
                    try { int b = Convert.ToInt32(e.NewEvent["Brightness"]); _ui.InvokeAsync(() => Brightness?.Invoke(b)); } catch { }
                };
                w.Start();
                if (_bwWanted) _bw = w; else { w.Stop(); w.Dispose(); }
            }
            catch { /* PC desktop atau driver yang tidak melaporkan kecerahan */ }
        });
    }

    void StopBrightness()
    {
        _bwWanted = false;
        try { _bw?.Stop(); _bw?.Dispose(); } catch { }
        _bw = null;
    }

    public void Dispose()
    {
        StopBrightness(); _poll?.Stop();
    }
}
