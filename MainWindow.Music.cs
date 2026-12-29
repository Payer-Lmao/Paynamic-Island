using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Paynamic.Controls;
using Paynamic.Core;
using Paynamic.Services;

namespace Paynamic;

/// <summary>Pemutar: keadaan lagu, sampul, kontrol, dan geser posisi.</summary>
public partial class MainWindow
{
    PlaybackState _state = PlaybackState.Empty;
    DateTime _pausedAt = DateTime.MinValue;
    int _artVer = -1;
    bool _started, _seeking;
    double _titleW = 120;

    async void ApplyMedia(PlaybackState st)
    {
        if (_closed) return;
        try
        {
            var prev = _state;
            _state = st;
            bool changed = st.HasTrack != prev.HasTrack || st.Key != prev.Key, first = !_started;
            _started = true;

            string title = st.HasTrack ? (st.Title.Length > 0 ? st.Title : "Tanpa judul") : "Tidak ada musik";
            TitleText.Text = title;
            ArtistText.Text = st.HasTrack ? st.Artist : "Putar lagu untuk mulai";
            PlayIcon.Morph(st.Playing ? "pause" : "play");
            CtlPanel.Opacity = st.HasTrack ? 1 : 0.35;
            CtlPanel.IsHitTestVisible = ArtTap.IsHitTestVisible = st.HasTrack;
            SeekHit.Opacity = st.CanSeek ? 1 : 0.4;
            if (prev.Playing && !st.Playing) _pausedAt = DateTime.Now;

            if (changed)
            {
                var m = Txt(title, "T.SemiBold", "S.13");
                m.Measure(new Size(double.PositiveInfinity, 40));
                _titleW = m.DesiredSize.Width;
                _lyrics = null; _lyricIdx = -2;
                BuildLyricsView();
                CompactText.Set(st.HasTrack ? title : "", true);
                if (st.HasTrack) LoadLyrics(st);
            }
            ApplyMode();
            UpdateTimeline(true);
            SyncClocks();

            if (st.ArtVersion != _artVer)
            {
                _artVer = st.ArtVersion;
                var bytes = st.ArtBytes;
                var (img, acc) = await Task.Run(() => DecodeArt(bytes));        // di thread latar supaya animasi tidak tersendat
                if (_closed || _artVer != st.ArtVersion) return;
                _hasArt = img != null;
                if (img != null) _artAccent = acc;
                Art.Set(img);
                RefreshAccent(true);
            }
            bool calm = _mode is Mode.Idle or Mode.Tiny or Mode.Compact or Mode.Toast;
            if (changed && !first && calm && st.HasTrack && st.Playing && _state.Key == st.Key)
                Push(new ToastItem { Icon = "music-notes", Title = title, Sub = st.Artist, Ms = 2800, UseArt = true, Key = "track" });
        }
        catch (Exception ex) { Log.Write(ex); }
    }

    static (BitmapSource?, Color) DecodeArt(byte[]? bytes)
    {
        if (bytes is not { Length: > 0 }) return (null, Colors.White);
        try { var b = ImageUtil.Decode(bytes, 256); return (b, ImageUtil.Accent(b)); }
        catch { return (null, Colors.White); }
    }

    /// <summary>Sesuaikan lebar teks pil dengan lebar pil yang dituju.</summary>
    void FitCompact()
    {
        double w = Math.Max(60, CompactW - 40 - 23 - 13 - 10);
        if (Math.Abs(CompactText.Width - w) > 0.5) CompactText.Width = w;
        if (_lyrics == null || !_state.Playing) CompactText.Set(TitleText.Text, true);
    }

    async void LoadLyrics(PlaybackState st)
    {
        _lyricCts?.Cancel();
        var cts = _lyricCts = new CancellationTokenSource();
        if (!_set.ShowLyrics) return;
        try
        {
            var lines = _data.LyricHidden.Contains(SongKey) ? null : await _lyricsSvc.GetAsync(st.Title, st.Artist, st.DurationSec, cts.Token);
            if (cts.IsCancellationRequested || _closed) return;
            _lyrics = lines;
            _lyricIdx = -2;
            BuildLyricsView();
            ApplyMode();
            UpdateTimeline(true);
            StartLoop();
        }
        catch (Exception ex) { Log.Write(ex); }
    }

    CancellationTokenSource? _lyricCts;

    /// <summary>Perbarui baris lirik aktif, waktu, dan batang posisi.</summary>
    void UpdateTimeline(bool force)
    {
        if (!_state.HasTrack)
        {
            TimeLeft.Text = "0:00"; TimeRight.Text = ""; SeekBar.Jump(0);
            return;
        }
        double pos = _state.CurrentPosition();

        if (_lyrics != null)
        {
            int idx = LrcParser.IndexAt(_lyrics, pos + LyricShiftSec + 0.25);
            if (idx != _lyricIdx || force)
            {
                bool moved = idx != _lyricIdx;
                _lyricIdx = idx;
                if (_mode == Mode.Compact || force)
                {
                    string line = idx >= 0 ? _lyrics[idx].Text.Trim() : "";
                    CompactText.Set(!_state.Playing || idx < 0 ? TitleText.Text : line.Length > 0 ? line : "\u2022  \u2022  \u2022", !force);
                }
                FocusLyric(idx, moved && !force && _mode == Mode.Expanded);
            }
        }

        if ((_mode == Mode.Expanded || force) && !_seeking)
        {
            double dur = _state.DurationSec;
            TimeLeft.Text = Fmt(pos);
            TimeRight.Text = dur > 0 ? "-" + Fmt(dur - pos) : "";
            SeekBar.Jump(dur > 0 ? pos / dur : 0);
        }
    }

    static string Fmt(double s)
    {
        int t = (int)Math.Max(0, s);
        return t >= 3600 ? $"{t / 3600}:{t % 3600 / 60:00}:{t % 60:00}" : $"{t / 60}:{t % 60:00}";
    }

    // =====================================================================
    //  Kontrol
    // =====================================================================

    void Prev_Click(object? sender, EventArgs e) => _media.Previous();
    void Next_Click(object? sender, EventArgs e) => _media.Next();

    void Play_Click(object? sender, EventArgs e)
    {
        if (!_state.HasTrack) return;
        _media.PlayPause();
        PlayIcon.Morph(PlayIcon.Kind == "pause" ? "play" : "pause");       // langsung terasa, tanpa menunggu kabar dari pemutar
    }

    void SeekTo(double pos)
    {
        _state.PositionSec = Math.Clamp(pos, 0, _state.DurationSec);
        _state.PositionAt = DateTimeOffset.UtcNow;
        _media.Seek(_state.PositionSec);
        UpdateTimeline(true);
    }

    double SeekRatio(MouseEventArgs e) => Math.Clamp(e.GetPosition(SeekHit).X / Math.Max(1, SeekHit.ActualWidth), 0, 1);

    void Seek_Down(object sender, MouseButtonEventArgs e)
    {
        if (!_state.CanSeek) return;
        _seeking = true;
        SeekHit.CaptureMouse();
        ShowSeek(SeekRatio(e));
        e.Handled = true;
    }

    void Seek_Move(object sender, MouseEventArgs e) { if (_seeking) ShowSeek(SeekRatio(e)); }

    void ShowSeek(double r)
    {
        SeekBar.Jump(r);
        TimeLeft.Text = Fmt(r * _state.DurationSec);
        TimeRight.Text = "-" + Fmt((1 - r) * _state.DurationSec);
    }

    void Seek_Up(object sender, MouseButtonEventArgs e)
    {
        if (!_seeking) return;
        double r = SeekRatio(e);
        _seeking = false;
        SeekHit.ReleaseMouseCapture();
        SeekTo(r * _state.DurationSec);
        if (!SeekHit.IsMouseOver) GrowHead(0);
        e.Handled = true;
    }

    void Seek_Enter(object sender, MouseEventArgs e) { if (_state.CanSeek) GrowHead(1); }
    void Seek_Leave(object sender, MouseEventArgs e) { if (!_seeking) GrowHead(0); }
    void GrowHead(double to) => SeekBar.BeginAnimation(MeterBar.HeadProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(170)) { EasingFunction = Out });
}
