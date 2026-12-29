using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Paynamic.Controls;
using Paynamic.Core;
using Paynamic.Services;

namespace Paynamic;

/// <summary>To-do dengan rentang waktu, kalender minggu/bulan, dan acara Google Calendar (iCal).</summary>
public partial class MainWindow
{
    DateTime _calSel = DateTime.Today;
    DateTime _calMonth = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    bool _calWeek = true;
    static readonly string[] DayLetters = { "S", "S", "R", "K", "J", "S", "M" };

    void RefreshToday()
    {
        TodoTitle.Text = _calSel.Date == DateTime.Today ? Greeting() : _calSel.ToString("dddd, d MMM", Id);
        BuildTodoList();
        BuildCalendar();
    }

    static string Greeting()
    {
        int h = DateTime.Now.Hour;
        return h < 4 ? "Masih begadang?" : h < 11 ? "Selamat pagi" : h < 15 ? "Selamat siang" : h < 18 ? "Selamat sore" : "Selamat malam";
    }

    void BuildTodoList()
    {
        var todos = _data.Todos.Where(t => t.Date.Date == _calSel.Date).ToList();
        var rows = new List<(string sort, UIElement el)>();
        foreach (var t in todos) rows.Add(((t.Done ? "z" : "") + (t.Start.Length == 0 ? "99:99" : t.Start), TodoRow(t)));
        foreach (var ev in CalendarService.On(_calSel)) rows.Add((ev.AllDay ? "00:00" : ev.Start.ToString("HH:mm"), EventRow(ev)));

        int done = todos.Count(t => t.Done);
        TodoCount.Text = todos.Count == 0 ? "" : done == todos.Count ? "semua beres" : $"{done} dari {todos.Count} selesai";

        TodoList.Children.Clear();
        foreach (var r in rows.OrderBy(x => x.sort, StringComparer.Ordinal)) TodoList.Children.Add(r.el);
        if (rows.Count == 0) TodoList.Children.Add(Empty("sparkle", "Belum ada tugas. Hari yang lapang!"));
    }

    /// <summary>Tampilan kosong yang ramah: ikon dan satu kalimat.</summary>
    StackPanel Empty(string icon, string text)
    {
        var t = Txt(text, "T.Medium", "S.11", "FgFaint");
        t.TextWrapping = TextWrapping.Wrap; t.TextAlignment = TextAlignment.Center; t.HorizontalAlignment = HorizontalAlignment.Center;
        return At(Stack(Pic(icon, 24, "FgFaint"), At(t, 10, 7, 10)), 0, 22);
    }

    /// <summary>Baris daftar: [depan] teks [kanan] [x].</summary>
    Border Row(UIElement? lead, TextBlock text, string right, Action? remove)
    {
        var g = new Grid { MinHeight = 28 };
        foreach (var w in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
        if (lead != null) g.Children.Add(lead);
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        Grid.SetColumn(text, 1); g.Children.Add(text);
        if (right.Length > 0) { var r = At(Txt(right, "T.Medium", "S.11", "FgDim"), 8, 0, 4); Grid.SetColumn(r, 2); g.Children.Add(r); }
        if (remove != null) { var x = MiniX(remove); Grid.SetColumn(x, 3); g.Children.Add(x); }
        var b = new Border { Padding = new Thickness(10, 1, 5, 1), Margin = new Thickness(0, 0, 6, 5), Child = g };
        b.SetResourceReference(Border.CornerRadiusProperty, "R.12");
        b.SetResourceReference(Border.BackgroundProperty, "Fill1");
        return b;
    }

    Border TodoRow(TodoItem t)
    {
        var tick = Pic("check", 10, "SelFg");
        tick.Visibility = t.Done ? Visibility.Visible : Visibility.Collapsed;
        var check = new Tap { Width = 18, Height = 18, BorderThickness = new Thickness(t.Done ? 0 : 1.5), Margin = new Thickness(-1, 0, 9, 0), Child = tick, VerticalAlignment = VerticalAlignment.Center };
        check.SetResourceReference(Border.CornerRadiusProperty, "R.10");
        check.SetResourceReference(Border.BorderBrushProperty, "FgDim");
        check.SetResourceReference(Border.BackgroundProperty, t.Done ? "Accent" : "Clear");
        var title = Txt(t.Title, "T.SemiBold", "S.12", t.Done ? "FgDim" : "Fg");
        title.ToolTip = t.Title.Length > 30 ? t.Title : null;
        if (t.Done) title.TextDecorations = TextDecorations.Strikethrough;

        var row = Row(check, title, t.TimeText.Replace("-", " - "), () => { _data.Todos.Remove(t); _data.Save(); RefreshToday(); });
        check.Click += (_, _) =>
        {
            t.Done = !t.Done;
            AddXp(t.Done ? Levels.Todo : -Levels.Todo);
            _data.Save();
            if (t.Done) _robot.Say(_data.Todos.Where(x => x.Date.Date == t.Date.Date).All(x => x.Done) ? Emo.Cool : Emo.Happy, 2.5);
            RefreshToday();
        };
        return row;
    }

    static readonly Brush EventBlue = Frozen(0x4F, 0xA3, 0xFF);

    Border EventRow(CalEvent ev)
    {
        var icon = Pic("calendar-check", 15); icon.Foreground = EventBlue; icon.Margin = new Thickness(0, 0, 10, 0);
        bool now = !ev.AllDay && ev.Start <= DateTime.Now && ev.End > DateTime.Now;
        return Row(icon, Txt(ev.Title, "T.SemiBold", "S.12"), ev.AllDay ? "seharian" : now ? "sekarang" : $"{ev.Start:HH:mm} - {ev.End:HH:mm}", null);
    }

    // ---------- kalender ----------

    bool DayHasItems(DateTime d) => _data.Todos.Any(t => t.Date.Date == d.Date && !t.Done) || CalendarService.On(d).Count > 0;

    Tap DayCell(DateTime d, bool inMonth, double height)
    {
        bool today = d.Date == DateTime.Today, sel = d.Date == _calSel.Date, tall = height > 24;
        var num = Txt(d.Day.ToString(CultureInfo.InvariantCulture), today || sel ? "T.Bold" : "T.Medium", tall ? "S.13" : "S.10", sel ? "SelFg" : !inMonth ? "FgFaint" : today ? "Accent" : "Fg");
        num.HorizontalAlignment = HorizontalAlignment.Center;
        var g = new Grid();
        g.Children.Add(tall ? At(num, 0, 0, 0, 5) : num);
        if (DayHasItems(d))
        {
            var dot = new Ellipse { Width = tall ? 4 : 3, Height = tall ? 4 : 3, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, tall ? 6 : 0) };
            dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, sel ? "SelFg" : "Accent");
            g.Children.Add(dot);
        }
        var b = new Tap { Height = height, Margin = new Thickness(1, 0.5, 1, 0.5), Child = g };
        b.SetResourceReference(Border.CornerRadiusProperty, tall ? "R.12" : "R.8");
        b.SetResourceReference(Border.BackgroundProperty, sel ? "SelBg" : tall ? "Fill1" : "Clear");
        var day = d.Date;
        b.Click += (_, _) =>
        {
            _calSel = day;
            if (!_calWeek) _calMonth = new DateTime(day.Year, day.Month, 1);
            RefreshToday();
        };
        return b;
    }

    void BuildCalendar()
    {
        CalGrid.Children.Clear();
        CalEvents.Children.Clear();
        CalModeText.Text = _calWeek ? "Pekan" : "Bulan";
        foreach (var l in DayLetters)
        {
            var t = Txt(l, "T.Medium", "S.10", "FgDim"); t.HorizontalAlignment = HorizontalAlignment.Center;
            CalGrid.Children.Add(new Border { Height = 15, Child = t });
        }

        if (_calWeek)
        {
            var monday = Monday(_calSel);
            CalTitle.Text = _calSel.ToString("MMMM yyyy", Id);
            for (int i = 0; i < 7; i++) CalGrid.Children.Add(DayCell(monday.AddDays(i), true, 40));

            var next = CalendarService.Events.Where(e => e.End >= DateTime.Now).OrderBy(e => e.Start).Take(2).ToList();
            foreach (var ev in next)
            {
                var when = Txt(ev.Start.Date == DateTime.Today ? (ev.AllDay ? "hari ini" : ev.Start.ToString("HH:mm")) : ev.Start.ToString("ddd HH:mm", Id), "T.SemiBold", "S.11", "Accent");
                var name = At(Txt(ev.Title, "T.Medium", "S.11"), 7);
                name.TextTrimming = TextTrimming.CharacterEllipsis; name.MaxWidth = 160;
                CalEvents.Children.Add(At(Line(when, name), 0, 0, 0, 4));
            }
            if (next.Count == 0)
            {
                var t = Txt(CalendarService.Configured ? "Tidak ada acara terjadwal" : "Sambungkan Google Calendar", "T.Medium", "S.11", "FgDim");
                if (CalendarService.Configured) CalEvents.Children.Add(t);
                else
                {
                    var link = Button(Line(Pic("link", 11, "FgDim"), At(t, 6)), () => App.Current.OpenSettings("todo"), "Chip");
                    link.HorizontalAlignment = HorizontalAlignment.Left; link.Margin = new Thickness(-4, 4, 0, 0);
                    CalEvents.Children.Add(link);
                }
            }
        }
        else
        {
            CalTitle.Text = _calMonth.ToString("MMMM yyyy", Id);
            var start = Monday(_calMonth);
            int weeks = (int)Math.Ceiling((_calMonth.AddMonths(1) - start).TotalDays / 7);
            for (int i = 0; i < weeks * 7; i++) { var d = start.AddDays(i); CalGrid.Children.Add(DayCell(d, d.Month == _calMonth.Month, weeks > 5 ? 15.5 : 18.5)); }
        }
    }

    static DateTime Monday(DateTime d) => d.Date.AddDays(-(((int)d.DayOfWeek + 6) % 7));

    void CalNav_Click(object? sender, EventArgs e)
    {
        int dir = int.Parse((string)((FrameworkElement)sender!).Tag, CultureInfo.InvariantCulture);
        if (_calWeek) _calSel = _calSel.AddDays(7 * dir);
        else
        {
            _calMonth = _calMonth.AddMonths(dir);
            _calSel = _calMonth.Year == DateTime.Today.Year && _calMonth.Month == DateTime.Today.Month ? DateTime.Today : _calMonth;
        }
        RefreshToday();
        SlideIn(CalGrid, dir * 14);
    }

    void CalMode_Click(object? sender, EventArgs e)
    {
        _calWeek = !_calWeek;
        _calMonth = new DateTime(_calSel.Year, _calSel.Month, 1);
        RefreshToday();
        SlideIn(CalGrid, 0);
    }

    /// <summary>Isi yang baru diganti masuk dari samping dengan halus.</summary>
    void SlideIn(FrameworkElement el, double from)
    {
        if (_set.BatterySaver) return;
        if (el.RenderTransform is not TranslateTransform t || t.IsFrozen) el.RenderTransform = t = new TranslateTransform();
        t.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(from, 0, TimeSpan.FromMilliseconds(300)) { EasingFunction = Out });
        el.BeginAnimation(OpacityProperty, new DoubleAnimation(0.1, 1, TimeSpan.FromMilliseconds(220)));
    }

    void TodoAdd_Click(object? sender, EventArgs e) =>
        OpenAsk("/todo " + (_calSel.Date == DateTime.Today ? "" : _calSel.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " "));

    void CheckTodos(DateTime now)
    {
        if (_set.TodoRemindMin <= 0) return;
        bool changed = false;
        void Remind(double mins, string title) => Push(new ToastItem
        {
            Icon = "calendar-check", Title = title, Sub = mins > 1 ? $"Mulai {(int)Math.Ceiling(mins)} menit lagi" : "Mulai sekarang", Ms = 8000, Priority = 1, Click = () => OpenPage("today")
        });
        foreach (var t in _data.Todos)
        {
            if (t.Done || t.Reminded || t.StartAt is not DateTime at) continue;
            double mins = (at - now).TotalMinutes;
            if (mins > _set.TodoRemindMin || mins < -5) continue;
            t.Reminded = true; changed = true;
            Remind(mins, t.Title);
            _robot.Say(Emo.Happy, 4);
        }
        foreach (var ev in CalendarService.Events)
        {
            if (ev.AllDay) continue;
            double mins = (ev.Start - now).TotalMinutes;
            if (mins > _set.TodoRemindMin || mins < -5 || !_reminded.Add("ev" + ev.Start.Ticks + ev.Title)) continue;
            Remind(mins, ev.Title);
        }
        if (changed) { _data.Save(); if (_pageKey == "today") RefreshToday(); }
    }
}
