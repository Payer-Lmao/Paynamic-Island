using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace Paynamic.Services;

public sealed class PlaybackState
{
    public static readonly PlaybackState Empty = new();

    public bool HasTrack;
    public bool Playing;
    public string Title = "";
    public string Artist = "";
    public byte[]? ArtBytes;
    public int ArtVersion;
    public double DurationSec;
    public double PositionSec;
    public DateTimeOffset PositionAt = DateTimeOffset.UtcNow;
    public double Rate = 1.0;

    public string Key => $"{Title}|{Artist}";
    public bool CanSeek => DurationSec > 1;

    public double CurrentPosition()
    {
        double p = PositionSec;
        if (Playing) p += Math.Max(0, (DateTimeOffset.UtcNow - PositionAt).TotalSeconds) * Rate;
        if (DurationSec > 0) p = Math.Min(p, DurationSec);
        return Math.Max(0, p);
    }
}

/// <summary>
/// Membaca & mengontrol pemutar apa pun (Spotify, YouTube Music di browser, Apple Music, dll)
/// lewat System Media Transport Controls milik Windows. Tanpa polling: murni event.
/// </summary>
public sealed class MediaService : IDisposable
{
    public event Action<PlaybackState>? StateChanged;

    GlobalSystemMediaTransportControlsSessionManager? _mgr;
    GlobalSystemMediaTransportControlsSession? _session;
    readonly SemaphoreSlim _gate = new(1, 1);

    string _title = "", _artist = "";
    byte[]? _art;
    int _artVersion;
    string _artKey = "";

    readonly object _lock = new();
    string _app = "";

    public async Task StartAsync()
    {
        _mgr = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        _mgr.CurrentSessionChanged += (_, _) => Attach();
        _mgr.SessionsChanged += (_, _) => Attach();
        Attach();
    }

    static bool IsPlaying(GlobalSystemMediaTransportControlsSession s)
    {
        try { return s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing; }
        catch { return false; }
    }

    /// <summary>Utamakan pemutar yang benar-benar berbunyi; Windows kadang masih menunjuk tab yang sudah dijeda.</summary>
    GlobalSystemMediaTransportControlsSession? Pick()
    {
        var cur = _mgr?.GetCurrentSession();
        if (_mgr == null || (cur != null && IsPlaying(cur))) return cur;
        try { foreach (var s in _mgr.GetSessions()) if (IsPlaying(s)) return s; } catch { }
        return cur;
    }

    void Attach()
    {
        lock (_lock)
        {
            Detach();
            _session = Pick();
            string app = "";
            if (_session != null)
            {
                try { app = _session.SourceAppUserModelId ?? ""; } catch { }
                _session.MediaPropertiesChanged += OnProps;
                _session.PlaybackInfoChanged += OnPlayback;
                _session.TimelinePropertiesChanged += OnTimeline;
            }
            if (app != _app) _artKey = "";
            _app = app;
        }
        _ = RefreshAsync(true);
    }

    void Detach()
    {
        if (_session == null) return;
        _session.MediaPropertiesChanged -= OnProps;
        _session.PlaybackInfoChanged -= OnPlayback;
        _session.TimelinePropertiesChanged -= OnTimeline;
        _session = null;
    }

    void OnProps(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs a) => _ = RefreshAsync(true);
    void OnPlayback(GlobalSystemMediaTransportControlsSession s, PlaybackInfoChangedEventArgs a)
    {
        // yang ini berhenti; mungkin ada pemutar lain yang sedang berbunyi
        if (!IsPlaying(s) && Pick() is { } other && other.SourceAppUserModelId != _app) Attach();
        else _ = RefreshAsync(false);
    }

    void OnTimeline(GlobalSystemMediaTransportControlsSession s, TimelinePropertiesChangedEventArgs a) => _ = RefreshAsync(false);

    async Task RefreshAsync(bool reloadProps)
    {
        await _gate.WaitAsync();
        try
        {
            var s = _session;
            if (s == null) { StateChanged?.Invoke(PlaybackState.Empty); return; }

            if (reloadProps || _title.Length == 0)
            {
                var p = await s.TryGetMediaPropertiesAsync();
                _title = p.Title ?? "";
                _artist = p.Artist ?? "";

                string key = _title + "|" + _artist;
                if (key != _artKey)
                {
                    _artKey = key;
                    _art = await ReadThumbAsync(p.Thumbnail);
                    _artVersion++;
                }
                else if (_art == null && p.Thumbnail != null)
                {
                    // sampul kadang datang terlambat
                    var late = await ReadThumbAsync(p.Thumbnail);
                    if (late != null) { _art = late; _artVersion++; }
                }
            }

            var pb = s.GetPlaybackInfo();
            var tl = s.GetTimelineProperties();

            var at = tl.LastUpdatedTime;
            if (at.Year < 2000 || (DateTimeOffset.UtcNow - at).TotalHours > 6) at = DateTimeOffset.UtcNow;

            double dur = (tl.EndTime - tl.StartTime).TotalSeconds;
            double pos = (tl.Position - tl.StartTime).TotalSeconds;

            var st = new PlaybackState
            {
                HasTrack = _title.Length > 0 || _artist.Length > 0,
                Playing = pb.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                Title = _title,
                Artist = _artist,
                ArtBytes = _art,
                ArtVersion = _artVersion,
                DurationSec = dur > 0 ? dur : 0,
                PositionSec = Math.Max(0, pos),
                PositionAt = at,
                Rate = pb.PlaybackRate ?? 1.0,
            };
            _playing = st.Playing;
            StateChanged?.Invoke(st);
        }
        catch { /* sesi bisa hilang di tengah jalan; abaikan */ }
        finally { _gate.Release(); }
    }

    static async Task<byte[]?> ReadThumbAsync(IRandomAccessStreamReference? r)
    {
        if (r == null) return null;
        try
        {
            using var ras = await r.OpenReadAsync();
            using var ms = new MemoryStream();
            await ras.AsStreamForRead().CopyToAsync(ms);
            return ms.Length > 0 ? ms.ToArray() : null;
        }
        catch { return null; }
    }

    public void PlayPause() { try { _ = _session?.TryTogglePlayPauseAsync(); } catch { } }
    public void Pause() { try { if (_playing) _ = _session?.TryPauseAsync(); } catch { } }
    bool _playing;
    public void Next() { try { _ = _session?.TrySkipNextAsync(); } catch { } }
    public void Previous() { try { _ = _session?.TrySkipPreviousAsync(); } catch { } }
    public void Seek(double seconds)
    {
        try { _ = _session?.TryChangePlaybackPositionAsync((long)(seconds * 10_000_000)); } catch { }
    }

    public void Dispose() { lock (_lock) Detach(); }
}
