using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Paynamic.Core;
using Paynamic.Services;

namespace Paynamic;

/// <summary>Daftar halaman, perpindahannya, dan isi header.</summary>
public partial class MainWindow
{
    sealed class PageDef
    {
        public string Key = "", Title = "", Icon = "";
        public FrameworkElement El = null!;
        public readonly TranslateTransform Tt = new();
        public readonly Spring X = new(0, 260, 30);
        public Fade A;
    }

    readonly List<PageDef> _defs = new();
    List<PageDef> _vis = new();
    PageDef _music = null!;
    string _pageKey = "";
    bool _tabAuto = true;

    void BuildPageDefs()
    {
        void Add(string key, string title, string icon, FrameworkElement el)
        {
            var d = new PageDef { Key = key, Title = title, Icon = icon, El = el };
            el.RenderTransform = d.Tt;
            el.Visibility = Visibility.Collapsed;
            _defs.Add(d);
        }
        Add("music", "Musik", "music-notes", PageMusic);
        Add("today", "Hari ini", "calendar-check", PageToday);
        Add("timer", "Fokus", "timer", PageTimer);
        Add("prayer", "Sholat", "mosque", PagePrayer);
        Add("widgets", "Widget", "squares-four", PageWidgets);
        Add("shelf", "Shelf", "tray", PageShelf);
        Add("tools", "Alat", "sliders-horizontal", PageTools);
        Add("robot", "Robot", "robot", PageRobot);
        Add("notes", "Catatan", "note-pencil", PageNotes);
        Add("share", "Ke HP", "device-mobile", PageShare);
        _music = _defs[0];
    }

    string _railKey = "";

    /// <summary>Susun ulang tab kalau urutan, halaman tersembunyi, atau tema berubah.</summary>
    void RefreshPageList(bool force)
    {
        string key = string.Join(",", _set.PageOrder) + "|" + string.Join(",", _set.PageHidden) + "|" + (_share?.Running ?? false);
        if (!force && key == _railKey) return;
        _railKey = key;
        _vis = _set.PageOrder.Where(k => !_set.PageHidden.Contains(k)).Select(k => _defs.FirstOrDefault(d => d.Key == k)).OfType<PageDef>().ToList();
        if (_vis.Count == 0) _vis = _defs.Where(d => d.Key != "share").ToList();
        if (_share?.Running ?? false) _vis.Add(_defs[^1]);
        Rail.Build(_vis.Select(d => (d.Key, d.Icon, d.Title)));
        if (_pageKey.Length > 0 && _vis.All(d => d.Key != _pageKey)) SelectPage(DefaultPageKey(), false, 0);
        else Rail.Select(_pageKey, false);
    }

    /// <summary>Halaman pertama saat dibuka: musik kalau ada lagu, fokus kalau timer berjalan, selain itu halaman pertama lain.</summary>
    string DefaultPageKey()
    {
        bool Has(string k) => _vis.Any(d => d.Key == k);
        if (_share?.Running ?? false) return "share";
        if (_state.HasTrack && Has("music")) return "music";
        if (_tmRunning && Has("timer")) return "timer";
        return (_vis.FirstOrDefault(d => d.Key != "music") ?? _vis[0]).Key;
    }

    void StepPage(int dir)
    {
        if (_vis.Count == 0) return;
        int i = Math.Max(0, _vis.FindIndex(d => d.Key == _pageKey));
        SelectPage(_vis[((i + dir) % _vis.Count + _vis.Count) % _vis.Count].Key, true, dir);
    }

    void GoPage(string key)
    {
        if (_vis.Any(d => d.Key == key)) { _tabAuto = false; SelectPage(key, true, 0); }
    }

    /// <summary>Buka pulau langsung di halaman tertentu (dari notifikasi atau pulau kecil).</summary>
    void OpenPage(string key)
    {
        if (_vis.All(d => d.Key != key)) return;
        _tabAuto = false;
        SelectPage(key, _mode == Mode.Expanded, 0);
        _hover = true;
        ApplyMode();
    }

    void SelectPage(string key, bool animate, int dir)
    {
        if (_vis.Count == 0) return;
        var def = _vis.FirstOrDefault(d => d.Key == key) ?? _vis[0];
        string was = _pageKey;
        _pageKey = def.Key;
        if (_set.BatterySaver || _mode != Mode.Expanded) animate = false;

        if (def.Key != was || !animate)
        {
            if (dir == 0) dir = _vis.IndexOf(def) >= _vis.FindIndex(d => d.Key == was) ? 1 : -1;
            UpdatePageContent();
            foreach (var d in _defs)
            {
                if (d == def)
                {
                    if (!animate) { d.X.Snap(0); d.A.Snap(1); }
                    else
                    {
                        if (d.A.V < 0.05) d.X.Snap(dir * 46);        // kalau masih terlihat, lanjut dari posisinya sekarang
                        d.X.Target = 0; d.A.T = 1;
                    }
                }
                else if (!animate) { d.X.Snap(0); d.A.Snap(0); }
                else if (d.A.V > 0 || d.A.T > 0) { d.X.Target = -dir * 40; d.A.T = 0; }
                d.El.IsHitTestVisible = d == def;
            }
            if (!animate) StepPages(0);
        }
        Rail.Select(_pageKey, animate);
        RefreshGlow();
        SyncClocks();
        UpdateTimeline(true);
        StartLoop();
    }

    bool StepPages(double dt)
    {
        bool busy = false;
        foreach (var d in _defs)
        {
            if (d.A.V <= 0 && d.A.T <= 0 && d.El.Visibility != Visibility.Visible) continue;
            d.X.Step(dt);
            busy |= d.A.Step(dt, 13, 30) | !d.X.IsSettled;
            d.Tt.X = d.X.Value;
            d.Tt.Y = _pageLift.Value;
            Show(d.El, d.A.V * d.A.V);        // kuadrat: isi lama sudah samar sebelum yang baru terbaca, jadi tidak saling tumpuk
        }
        return busy;
    }

    void UpdatePageContent()
    {
        switch (_pageKey)
        {
            case "today": RefreshToday(); break;
            case "timer": UpdateTimerUi(); break;
            case "prayer": UpdatePrayerUi(); break;
            case "widgets": RefreshWidgets(); break;
            case "shelf": RefreshShelf(); RefreshClipboardUi(); break;
            case "tools": RefreshTools(); break;
            case "robot": UpdateRobotPage(); break;
            case "notes": RefreshNotesUi(); break;
            case "share": RefreshShare(); break;
        }
    }

    void UpdateClock(DateTime now)
    {
        IdleClock.Text = now.ToString("HH:mm", Id);
        HeaderClock.Text = now.ToString(ThemeManager.Current.Pixel ? "HH:mm" : "ddd d MMM  HH:mm", Id);
    }

    /// <summary>Kabar singkat di header saat pulau terbuka, misalnya "Disalin".</summary>
    void Flash(string text)
    {
        HeaderFlash.Text = text;
        var show = new DoubleAnimationUsingKeyFrames();
        void Key(double v, int ms) => show.KeyFrames.Add(new LinearDoubleKeyFrame(v, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms))));
        Key(0, 0); Key(1, 130); Key(1, 1500); Key(0, 1800);
        var hide = new DoubleAnimationUsingKeyFrames();
        void Key2(double v, int ms) => hide.KeyFrames.Add(new LinearDoubleKeyFrame(v, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms))));
        Key2(1, 0); Key2(0, 110); Key2(0, 1650); Key2(1, 1900);
        HeaderFlash.BeginAnimation(OpacityProperty, show);
        HeaderClock.BeginAnimation(OpacityProperty, hide);
    }
}
