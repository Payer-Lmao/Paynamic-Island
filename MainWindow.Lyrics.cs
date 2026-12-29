using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Paynamic.Controls;
using Paynamic.Core;
using Paynamic.Services;

namespace Paynamic;

/// <summary>
/// Panel lirik: bergulir halus, baris aktif disapu mengikuti nyanyian, baris lain meredup. Klik baris untuk melompat ke
/// sana. Geseran waktu dan tanda "lirik salah" diingat per lagu.
/// </summary>
public partial class MainWindow
{
    sealed class LyricLine
    {
        public TextBlock Tb = null!;
        public double Top, Height, TextW;
        public bool Wrapped;
    }

    const double LyricW = 226, LyricGap = 9, LyricFocusY = 62;

    List<LrcLine>? _lyrics;
    int _lyricIdx = -2, _lyricFocus = -1, _lyricGen;
    readonly List<LyricLine> _lv = new();
    readonly LinearGradientBrush _wipe = new() { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };

    string SongKey => LyricsService.KeyOf(_state.Title, _state.Artist);
    double LyricShiftSec => _state.HasTrack && _data.LyricOffset.TryGetValue(SongKey, out var v) ? v : 0;

    void BuildLyricsView()
    {
        int gen = ++_lyricGen;
        LyricCanvas.Children.Clear();
        _lv.Clear();
        _lyricFocus = -1;
        LyricShift.BeginAnimation(TranslateTransform.YProperty, null);
        LyricShift.Y = 0;

        bool has = _lyrics is { Count: > 0 }, hidden = _state.HasTrack && _data.LyricHidden.Contains(SongKey);
        LyricEmpty.Visibility = has ? Visibility.Collapsed : Visibility.Visible;
        LyricEmptyIcon.Kind = hidden || !_set.ShowLyrics ? "eye-slash" : "music-notes";
        LyricEmptyText.Text = !_set.ShowLyrics ? "Lirik dimatikan"
                            : hidden ? "Lirik disembunyikan\nuntuk lagu ini"
                            : _state.HasTrack ? "Belum ada lirik\nuntuk lagu ini"
                            : "Lirik akan muncul di sini";
        LyricHide.ToolTip = hidden ? "Tampilkan lirik lagi" : "Lirik ini salah, sembunyikan untuk lagu ini";
        LyricHideIcon.Kind = hidden ? "eye" : "eye-slash";
        LyricOffsetText.Text = OffsetText();
        if (has) AddLyricLines(gen, 0, 0);
    }

    /// <summary>Baris dibuat bertahap saat UI senggang, jadi lagu berlirik panjang tidak membuat animasi tersendat.</summary>
    void AddLyricLines(int gen, int from, double y)
    {
        if (gen != _lyricGen || _lyrics == null) return;
        int n = Math.Min(_lyrics.Count, 400), to = Math.Min(n, from + 14);
        for (int i = from; i < to; i++)
        {
            string text = string.IsNullOrWhiteSpace(_lyrics[i].Text) ? "\u2022  \u2022  \u2022" : _lyrics[i].Text.Trim();
            var tb = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Width = LyricW, Opacity = 0.3, Cursor = Cursors.Hand, RenderTransformOrigin = new Point(0, 0.5), RenderTransform = new ScaleTransform(0.95, 0.95) };
            tb.SetResourceReference(StyleProperty, "T.Bold");
            tb.SetResourceReference(TextBlock.FontSizeProperty, "S.15");
            tb.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
            double at = _lyrics[i].Time;
            tb.MouseLeftButtonUp += (_, e) => { if (_state.CanSeek) SeekTo(at - LyricShiftSec + 0.02); e.Handled = true; };
            tb.Measure(new Size(LyricW, double.PositiveInfinity));
            double h = tb.DesiredSize.Height;
            Canvas.SetTop(tb, y);
            LyricCanvas.Children.Add(tb);
            _lv.Add(new LyricLine { Tb = tb, Top = y, Height = h, Wrapped = h > tb.FontSize * 1.9 });
            y += h + LyricGap;
        }
        if (_lyricIdx >= from - 6 && _lyricIdx < to + 6 || from == 0) FocusLyric(_lyricIdx, false);
        if (to < n) Dispatcher.InvokeAsync(() => AddLyricLines(gen, to, y), DispatcherPriority.Background);
    }

    /// <summary>Gulir ke baris idx (-1 = belum mulai) dan perbarui gaya baris di sekitarnya.</summary>
    void FocusLyric(int idx, bool animate)
    {
        if (_lv.Count == 0) return;
        if (_set.BatterySaver) animate = false;
        int f = Math.Clamp(idx, -1, _lv.Count - 1), pos = Math.Max(0, f);
        double shift = LyricFocusY - (_lv[pos].Top + _lv[pos].Height / 2);

        if (animate) LyricShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(shift, TimeSpan.FromMilliseconds(620)) { EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut } });
        else { LyricShift.BeginAnimation(TranslateTransform.YProperty, null); LyricShift.Y = shift; }

        int old = _lyricFocus;
        _lyricFocus = f;
        if (old >= 0 && Math.Abs(old - f) > 5) StyleLyricRange(old, f, animate);
        StyleLyricRange(pos, f, animate);
    }

    void StyleLyricRange(int center, int focus, bool animate)
    {
        for (int i = Math.Max(0, center - 6); i <= Math.Min(_lv.Count - 1, center + 6); i++) StyleLyricLine(i, focus, animate);
    }

    void StyleLyricLine(int i, int focus, bool animate)
    {
        var l = _lv[i];
        int d = focus < 0 ? 99 : Math.Abs(i - focus);
        double opacity = focus < 0 ? 0.55 : d == 0 ? 1.0 : d == 1 ? 0.5 : d == 2 ? 0.34 : 0.22;
        double scale = d == 0 || !Fx ? 1.0 : 0.95;
        var st = (ScaleTransform)l.Tb.RenderTransform;

        if (animate)
        {
            var dur = TimeSpan.FromMilliseconds(420);
            l.Tb.BeginAnimation(OpacityProperty, new DoubleAnimation(opacity, dur));
            var a = new DoubleAnimation(scale, dur) { EasingFunction = Out };
            st.BeginAnimation(ScaleTransform.ScaleXProperty, a);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        }
        else
        {
            l.Tb.BeginAnimation(OpacityProperty, null);
            st.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            l.Tb.Opacity = opacity; st.ScaleX = st.ScaleY = scale;
        }

        if (d == 0 && Fx && !l.Wrapped)
        {
            if (l.TextW <= 0)
            {
                var m = new TextBlock { Text = l.Tb.Text, FontFamily = l.Tb.FontFamily, FontSize = l.Tb.FontSize, FontWeight = l.Tb.FontWeight };
                m.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                l.TextW = Math.Clamp(m.DesiredSize.Width, 1, LyricW);
            }
            var c = ThemeManager.Current.Text;
            var rest = Color.FromArgb(0x78, c.R, c.G, c.B);
            _wipe.GradientStops.Clear();
            foreach (var (col, at) in new[] { (c, 0.0), (c, 0.0), (rest, 0.02), (rest, 1.0) }) _wipe.GradientStops.Add(new GradientStop(col, at));
            l.Tb.Foreground = _wipe;
        }
        else l.Tb.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
    }

    /// <summary>Sapuan mengikuti nyanyian: bagian yang sudah dinyanyikan terang, sisanya redup.</summary>
    void UpdateWipe()
    {
        int idx = _lyricIdx;
        if (_lyrics == null || idx < 0 || idx >= _lv.Count || _lv[idx].Wrapped || _wipe.GradientStops.Count < 4) return;
        var l = _lv[idx];
        double pos = _state.CurrentPosition() + LyricShiftSec;
        double t0 = _lyrics[idx].Time, t1 = idx + 1 < _lyrics.Count ? _lyrics[idx + 1].Time : t0 + 4;
        double p = Math.Clamp((pos - t0 + 0.1) / (Math.Clamp(t1 - t0, 0.8, 7) * 0.88), 0, 1);
        double edge = Math.Clamp(p * (l.TextW + 18) / LyricW, 0, 1);
        if (Math.Abs(_wipe.GradientStops[2].Offset - edge) < 0.0008) return;
        _wipe.GradientStops[1].Offset = Math.Max(0, edge - 0.08);          // tepi lembut
        _wipe.GradientStops[2].Offset = edge;
    }

    // ---------- alat lirik ----------

    string OffsetText()
    {
        double v = LyricShiftSec;
        return v == 0 ? "pas" : (v > 0 ? "+" : "-") + Math.Abs(v).ToString("0.0", Id) + " d";
    }

    void Lyric_Enter(object sender, MouseEventArgs e)
    {
        bool can = _state.HasTrack && _set.ShowLyrics && (_lyrics != null || _data.LyricHidden.Contains(SongKey));
        LyricTools.IsHitTestVisible = can;
        LyricTools.BeginAnimation(OpacityProperty, new DoubleAnimation(can ? 1 : 0, TimeSpan.FromMilliseconds(160)));
    }

    void Lyric_Leave(object sender, MouseEventArgs e) => LyricTools.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(260)));

    void ShiftLyric(double by)
    {
        if (!_state.HasTrack || _lyrics == null) return;
        double v = Math.Clamp(Math.Round((LyricShiftSec + by) * 2) / 2, -15, 15);
        if (v == 0) _data.LyricOffset.Remove(SongKey); else _data.LyricOffset[SongKey] = v;
        _data.Save();
        LyricOffsetText.Text = OffsetText();
        UpdateTimeline(true);
    }

    void LyricEarlier_Click(object? sender, EventArgs e) => ShiftLyric(0.5);
    void LyricLater_Click(object? sender, EventArgs e) => ShiftLyric(-0.5);

    void LyricHide_Click(object? sender, EventArgs e)
    {
        if (!_state.HasTrack) return;
        if (!_data.LyricHidden.Remove(SongKey)) { _data.LyricHidden.Add(SongKey); _lyrics = null; _lyricIdx = -2; Flash("Lirik disembunyikan"); }
        if (_data.LyricHidden.Count > 300) _data.LyricHidden.RemoveAt(0);
        _data.Save();
        BuildLyricsView();
        LoadLyrics(_state);
        ApplyMode();
    }
}
