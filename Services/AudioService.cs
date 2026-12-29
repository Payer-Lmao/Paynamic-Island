using System;
using System.Threading;
using System.Threading.Tasks;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace Paynamic.Services;

/// <summary>
/// Satu pintu untuk audio Windows: volume utama (baca, ubah, kabar perubahan), tingkat suara untuk ekualiser,
/// bisukan mikrofon, dan pergantian perangkat. Berpindah sendiri saat headset dicolok atau dicabut.
/// Semua panggilan COM ada di thread latar supaya UI tidak pernah menunggu driver audio.
/// </summary>
public sealed class AudioService : IMMNotificationClient, IDisposable
{
    public event Action<float, bool>? VolumeChanged;
    public event Action<string>? DeviceChanged;

    readonly object _gate = new();
    MMDeviceEnumerator? _enum;
    MMDevice? _dev;
    string _devId = "";
    float _last = -1; bool _lastMute;
    long _quietUntil;
    float _peak;
    int _polling;
    bool _disposed, _started;

    public bool Available => _dev != null;
    public float Peak => Volatile.Read(ref _peak);
    public float Volume { get; private set; } = -1;

    public void Start()
    {
        if (_started) return;
        _started = true;
        Task.Run(() =>
        {
            try
            {
                lock (_gate)
                {
                    if (_disposed) return;
                    _enum = new MMDeviceEnumerator();
                    _enum.RegisterEndpointNotificationCallback(this);
                }
                Bind(false);
            }
            catch (Exception ex) { Log.Write(ex); }
        });
    }

    void Bind(bool announce)
    {
        string? name = null;
        lock (_gate)
        {
            if (_disposed || _enum == null) return;
            try
            {
                var d = _enum.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                if (d.ID == _devId) { d.Dispose(); return; }
                Unbind();
                _dev = d; _devId = d.ID;
                _quietUntil = Environment.TickCount64 + 900;
                _last = Volume = d.AudioEndpointVolume.MasterVolumeLevelScalar;
                _lastMute = d.AudioEndpointVolume.Mute;
                d.AudioEndpointVolume.OnVolumeNotification += OnVol;
                name = d.DeviceFriendlyName is { Length: > 0 } n ? n : d.FriendlyName;
            }
            catch { Unbind(); }
        }
        if (announce && name != null) DeviceChanged?.Invoke(name);
    }

    void Unbind()
    {
        if (_dev == null) return;
        try { _dev.AudioEndpointVolume.OnVolumeNotification -= OnVol; } catch { }
        try { _dev.Dispose(); } catch { }
        _dev = null; _devId = "";
    }

    void OnVol(AudioVolumeNotificationData d)
    {
        Volume = d.MasterVolume;
        if (Environment.TickCount64 < _quietUntil) { _last = d.MasterVolume; _lastMute = d.Muted; return; }
        if (Math.Abs(d.MasterVolume - _last) < 0.004f && d.Muted == _lastMute) return;
        _last = d.MasterVolume; _lastMute = d.Muted;
        VolumeChanged?.Invoke(d.MasterVolume, d.Muted);
    }

    /// <summary>Naik atau turunkan volume. Kabar perubahannya datang lewat VolumeChanged.</summary>
    public void Nudge(float delta) => Task.Run(() =>
    {
        lock (_gate)
        {
            try
            {
                if (_dev == null) return;
                var v = _dev.AudioEndpointVolume;
                if (v.Mute && delta > 0) v.Mute = false;
                v.MasterVolumeLevelScalar = Math.Clamp(v.MasterVolumeLevelScalar + delta, 0f, 1f);
            }
            catch { }
        }
    });

    /// <summary>Ambil tingkat suara terbaru di latar belakang; hasilnya dibaca lewat Peak.</summary>
    public void PollPeak()
    {
        if (_dev == null || Interlocked.Exchange(ref _polling, 1) == 1) return;
        Task.Run(() =>
        {
            try { lock (_gate) if (_dev != null) Volatile.Write(ref _peak, _dev.AudioMeterInformation.MasterPeakValue); }
            catch { }
            finally { Interlocked.Exchange(ref _polling, 0); }
        });
    }

    // ---------- mikrofon ----------

    /// <summary>Balik bisu mikrofon. Mengembalikan keadaan baru, atau null kalau tidak ada mikrofon.</summary>
    public Task<bool?> ToggleMicAsync() => Task.Run<bool?>(() =>
    {
        try
        {
            using var e = new MMDeviceEnumerator();
            using var m = e.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications);
            bool now = !m.AudioEndpointVolume.Mute;
            m.AudioEndpointVolume.Mute = now;
            return now;
        }
        catch { return null; }
    });

    public Task<bool?> MicMutedAsync() => Task.Run<bool?>(() =>
    {
        try
        {
            using var e = new MMDeviceEnumerator();
            using var m = e.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications);
            return m.AudioEndpointVolume.Mute;
        }
        catch { return null; }
    });

    // ---------- pergantian perangkat ----------

    void IMMNotificationClient.OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId)
    {
        if (flow == DataFlow.Render && role == Role.Multimedia) Task.Run(() => Bind(true));
    }
    void IMMNotificationClient.OnDeviceStateChanged(string deviceId, DeviceState newState) { }
    void IMMNotificationClient.OnDeviceAdded(string pwstrDeviceId) { }
    void IMMNotificationClient.OnDeviceRemoved(string deviceId) { }
    void IMMNotificationClient.OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key) { }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            Unbind();
            try { _enum?.UnregisterEndpointNotificationCallback(this); } catch { }
            try { _enum?.Dispose(); } catch { }
            _enum = null;
        }
    }
}
