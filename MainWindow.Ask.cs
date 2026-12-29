using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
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

/// <summary>Panel Tanya: perintah cepat, kalkulator dan kurs yang terjawab sambil diketik, AI yang bisa menjalankan aksi, dan terjemahan.</summary>
public partial class MainWindow
{
    bool _askOpen, _asking;
    string _askMode = "ask";
    readonly List<ChatTurn> _history = new();
    CancellationTokenSource? _askCts, _trCts;
    DispatcherTimer? _typeTimer;
    string _typeFull = "";
    double _typePos;
    nint _prevForeground;

    static string ProviderName(string p) => p switch { "openai" => "OpenAI", "claude" => "Claude", _ => "Gemini" };

    (string provider, string key) ActiveKey()
    {
        string p = _set.AiProvider;
        return (p, Secrets.Unprotect(_set.AiKeys.TryGetValue(p, out var enc) ? enc : ""));
    }

    void RefreshAskProvider()
    {
        var (p, key) = ActiveKey();
        AskProvider.Text = key.Length == 0 ? "AI belum disambungkan" : $"{ProviderName(p)}, {_set.ModelFor(p)}";
    }

    void UpdateTranslateTarget() => TrTargetText.Text = "Ke " + Languages.Name(_set.TranslateTo);

    // =====================================================================
    //  Buka dan tutup
    // =====================================================================

    public void OpenAskPanel() { if (!_quickHidden) { if (_askOpen) CloseAsk(); else OpenAsk(); } }

    void OpenAsk(string? prefill = null)
    {
        if (!_askOpen)
        {
            _prevForeground = Native.GetForegroundWindow();
            _askOpen = true;
            _askIdleSince = DateTime.MinValue;
            RefreshAskProvider();
            UpdateTranslateTarget();
            if (AskChips.Children.Count == 0) BuildAskChips();
            Native.SetNoActivate(Hwnd, false);
            if (_parked) Enter();
            ApplyMode();
            AskLayer.Visibility = Visibility.Visible;
            Activate();
        }
        SetAskMode("ask");
        if (prefill != null) { AskBox.Text = prefill; AskBox.CaretIndex = AskBox.Text.Length; }
    }

    void CloseAsk(bool restoreFocus = true)
    {
        if (!_askOpen) return;
        _askOpen = false;
        StopTyping();
        Keyboard.ClearFocus();
        Native.SetNoActivate(Hwnd, true);
        ApplyMode();
        if (restoreFocus && _prevForeground != 0 && _prevForeground != Hwnd) Native.SetForegroundWindow(_prevForeground);
    }

    void AskClose_Click(object? sender, EventArgs e) => CloseAsk();
    void AskGear_Click(object? sender, EventArgs e) => App.Current.OpenSettings("ai");
    void AskSend_Click(object? sender, EventArgs e) => SendAsk();
    void AskMode_Click(object? sender, EventArgs e) => SetAskMode((string)((FrameworkElement)sender!).Tag);

    void SetAskMode(string mode)
    {
        _askMode = mode;
        bool tr = mode == "translate";
        ModeAsk.Selected = !tr;
        ModeTranslate.Selected = tr;
        FrameworkElement show = tr ? TranslatePanel : AskPanel, hide = tr ? AskPanel : TranslatePanel;
        if (show.Visibility != Visibility.Visible) { show.Visibility = Visibility.Visible; hide.Visibility = Visibility.Collapsed; SlideIn(show, tr ? 16 : -16); }
        Dispatcher.InvokeAsync(FocusInput, DispatcherPriority.Input);
    }

    /// <summary>
    /// Kotak ketik baru bisa menerima fokus setelah panelnya tampil dan jendelanya aktif, dan itu bisa terlambat satu dua
    /// frame. Dicoba lagi sebentar supaya huruf pertama tidak hilang.
    /// </summary>
    async void FocusInput()
    {
        for (int i = 0; i < 14 && _askOpen && !_closed; i++)
        {
            var t = _askMode == "translate" ? TrIn : AskBox;
            if (Native.GetForegroundWindow() != Hwnd) Activate();
            if (t.IsVisible) Keyboard.Focus(t);
            if (t.IsKeyboardFocused) return;
            await Task.Delay(i < 6 ? 12 : 45);
        }
    }

    void BuildAskChips()
    {
        AskChips.Children.Clear();
        void Chip(string icon, string label, string text, bool send = false)
        {
            var b = Button(Line(Pic(icon, 13, "FgDim"), At(Txt(label, "T.SemiBold", "S.12"), 7)), () =>
            {
                AskBox.Text = text; AskBox.CaretIndex = text.Length; AskBox.Focus();
                if (send) SendAsk();
            }, "Chip");
            b.Height = 28; b.Padding = new Thickness(11, 0, 13, 0); b.Margin = new Thickness(0, 0, 7, 7);
            b.SetResourceReference(Border.BackgroundProperty, "Fill1");
            AskChips.Children.Add(b);
        }
        Chip("alarm", "Alarm", "/alarm ");
        Chip("hourglass", "Timer 10 menit", "/timer 10", true);
        Chip("calendar-check", "Tugas baru", "/todo ");
        Chip("note-pencil", "Catatan", "/note ");
        Chip("timer", "Mulai fokus", "/fokus", true);
        Chip("globe", "100 USD ke IDR", "100 usd ke idr", true);
        Chip("list-checks", "Semua perintah", "/help", true);
    }

    // =====================================================================
    //  Kotak ketik, dengan jawaban langsung
    // =====================================================================

    void AskBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        AskHint.Visibility = AskBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        LivePreview(AskBox.Text);
    }

    async void LivePreview(string text)
    {
        if (text.Length is 0 or > 200) { AskLive.Text = ""; return; }
        if (QuickAnswer.TryCurrency(text, out var amt, out var from, out var to))
        {
            var rates = await RatesService.GetAsync();
            if (AskBox.Text != text) return;                                     // sudah diketik lagi
            string s = rates == null ? "" : QuickAnswer.Convert(amt, from, to, rates, out _);
            int eq = s.IndexOf("= ", StringComparison.Ordinal);
            AskLive.Text = eq < 0 ? "" : s[eq..];
        }
        else AskLive.Text = MathEval.TryEval(text, out var r) ? "= " + r : "";
    }

    void AskBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Tab) { SetAskMode("translate"); e.Handled = true; }
        else if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0) { SendAsk(); e.Handled = true; }
        else if (e.Key == Key.Up && AskBox.Text.Length == 0 && _lastAsked.Length > 0) { AskBox.Text = _lastAsked; AskBox.CaretIndex = _lastAsked.Length; e.Handled = true; }
    }

    string _lastAsked = "";

    // =====================================================================
    //  Terjemah
    // =====================================================================

    void TrIn_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Tab) { SetAskMode("ask"); e.Handled = true; }
        else if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0) { DoTranslate(); e.Handled = true; }
    }

    void TrIn_TextChanged(object sender, TextChangedEventArgs e) => TrCount.Text = $"{TrIn.Text.Length}/800";
    void TrGo_Click(object? sender, EventArgs e) => DoTranslate();

    void TrTarget_Click(object? sender, EventArgs e)
    {
        _set.TranslateTo = Languages.Next(_set.TranslateTo);
        _set.Save();
        UpdateTranslateTarget();
        if (TrIn.Text.Trim().Length > 0 && TrOut.Text.Length > 0) DoTranslate();
    }

    async void TrCopy_Click(object? sender, EventArgs e)
    {
        if (TrOut.Text.Length > 0 && await CopyText(TrOut.Text)) TrFromLabel.Text = "Terjemahan disalin";
    }

    async void DoTranslate()
    {
        try
        {
            string text = TrIn.Text.Trim();
            if (text.Length == 0) { TrOut.Text = ""; return; }
            var (provider, key) = ActiveKey();
            if (key.Length == 0) { TrOut.Text = "Terjemahan memakai AI. Klik ikon gerigi lalu tempel API key. Gemini punya paket gratis."; return; }

            _trCts?.Cancel();
            var cts = _trCts = new CancellationTokenSource();
            TrOut.Text = "Menerjemahkan...";
            _robot.Say(Emo.Thinking, 30);
            var (lang, res) = await AiClient.TranslateAsync(provider, _set.ModelFor(provider), key, text, Languages.Name(_set.TranslateTo), cts.Token);
            if (cts.IsCancellationRequested) return;
            _robot.Release();
            TrOut.Text = res.Text;
            TrFromLabel.Text = res.Ok && lang != null ? "Dari " + lang : "Bahasa otomatis";
            _robot.Say(res.Ok ? Emo.Happy : Emo.Sad, 2);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Log.Write(ex); _robot.Release(); TrOut.Text = "Gagal menerjemahkan: " + ex.Message; }
    }

    // =====================================================================
    //  Tanya
    // =====================================================================

    async void SendAsk()
    {
        try
        {
            string text = AskBox.Text.Trim();
            if (text.Length == 0 || _asking) return;
            AskBox.Text = "";
            _lastAsked = text;
            StopTyping();
            AskEmpty.Visibility = Visibility.Collapsed;
            AskBubble.Visibility = Visibility.Visible;
            AskQuestion.Text = text;
            AskAnswer.Text = "";
            SlideIn(AskBubble, 24);

            if (LocalCommands.TryHandle(text, out var action, out var reply))
            {
                if (action?.Type == "currency")
                {
                    ShowAnswer("Mengambil kurs...", false);
                    var rates = await RatesService.GetAsync();
                    if (rates == null) { ShowAnswer("Kurs belum bisa diambil. Cek koneksi internet.", false); return; }
                    string s = QuickAnswer.Convert(action.Amount ?? 0, action.From ?? "", action.To ?? "", rates, out bool ok);
                    ShowAnswer(ok ? s : $"Mata uang {action.From} atau {action.To} tidak dikenal.", false);
                    return;
                }
                var parts = new[] { reply ?? "", action != null ? RunAction(action) : "" };
                ShowAnswer(string.Join("\n", parts.Where(x => x.Length > 0)), false);
                return;
            }

            var (provider, key) = ActiveKey();
            if (key.Length == 0)
            {
                ShowAnswer("Untuk ngobrol aku butuh API key. Klik ikon gerigi di atas, pilih penyedia, lalu tempel kuncinya. Gemini punya paket gratis.\n\n" +
                           "Tanpa kunci pun perintah cepat, kalkulator, dan kurs tetap jalan. Ketik /help untuk daftarnya.", false);
                _robot.Say(Emo.Sad, 3);
                return;
            }

            _asking = true;
            _robot.Say(Emo.Thinking, 120);
            AskAnswer.Text = "Sebentar, lagi mikir...";
            AskAnswer.BeginAnimation(OpacityProperty, new DoubleAnimation(0.35, 0.8, TimeSpan.FromMilliseconds(700)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });

            _history.Add(new ChatTurn(true, text));
            while (_history.Count > 12) _history.RemoveAt(0);

            _askCts?.Dispose();
            _askCts = new CancellationTokenSource();
            var system = AiClient.BuildSystemPrompt(DateTime.Now, _set.ResolveCity().Name);
            var res = await AiClient.AskAsync(provider, _set.ModelFor(provider), key, system, _history, _askCts.Token);

            _asking = false;
            _robot.Release();

            if (!res.Ok)
            {
                if (_history.Count > 0) _history.RemoveAt(_history.Count - 1);
                ShowAnswer(res.Text, false);
                _robot.Say(Emo.Sad, 4);
                return;
            }

            var acts = new List<AiAction>();
            string clean = AiActionParser.Extract(res.Text, acts);
            var notes = new List<string>();
            Emo? face = null;
            foreach (var a in acts)
            {
                if (a.Type.Equals("face", StringComparison.OrdinalIgnoreCase)) { if (FaceLibrary.TryParse(a.Name ?? "", out var em)) face = em; continue; }
                var note = RunAction(a);
                if (note.Length > 0) notes.Add("\u2713 " + note);
            }

            _history.Add(new ChatTurn(false, clean));
            ShowAnswer(notes.Count > 0 ? clean + "\n\n" + string.Join("\n", notes) : clean, true);
            _robot.Say(face ?? Emo.Happy, 4);

            // panel sudah ditutup saat menunggu: kabari lewat notifikasi yang bisa diklik
            if (!_askOpen) Push(new ToastItem { Icon = "chat-circle-dots", Robot = true, Title = "Jawabannya sudah ada", Sub = Cut(clean, 160), Ms = 7000, Priority = 1, Key = "answer", Click = () => OpenAsk() });
        }
        catch (Exception ex)
        {
            _asking = false;
            _robot.Release();
            Log.Write(ex);
            ShowAnswer("Ada yang salah: " + ex.Message, false);
        }
    }

    void ShowAnswer(string text, bool typing)
    {
        StopTyping();
        AskAnswer.BeginAnimation(OpacityProperty, null);
        AskAnswer.Opacity = 1;
        _typeFull = text;
        AskScroll.ScrollToTop();
        if (!typing || text.Length < 6 || _set.BatterySaver || !_askOpen) { AskAnswer.Text = text; return; }

        _typePos = 0;
        AskAnswer.Text = "";
        _robot.Talk(true);
        if (_typeTimer == null)
        {
            _typeTimer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(24) };
            _typeTimer.Tick += (_, _) => TypeStep();
        }
        _typeTimer.Start();
    }

    void TypeStep()
    {
        _typePos = Math.Min(_typeFull.Length, _typePos + Math.Max(1.6, _typeFull.Length / 90.0));
        bool atEnd = AskScroll.VerticalOffset >= AskScroll.ScrollableHeight - 24;       // jangan menarik layar saat pengguna membaca ke atas
        AskAnswer.Text = _typeFull[..(int)_typePos];
        if (atEnd) AskScroll.ScrollToEnd();
        if ((int)_typePos >= _typeFull.Length) StopTyping();
    }

    void StopTyping()
    {
        if (_typeTimer is { IsEnabled: true }) { _typeTimer.Stop(); AskAnswer.Text = _typeFull; }
        _robot.Talk(false);
    }

    /// <summary>Menjalankan satu aksi (dari AI atau perintah cepat). Mengembalikan teks konfirmasi.</summary>
    string RunAction(AiAction a)
    {
        switch ((a.Type ?? "").ToLowerInvariant())
        {
            case "alarm":
            {
                if (!TimeParse.TryParse(a.Time ?? "", out var hhmm)) return "Jam alarm tidak valid";
                _data.Alarms.Add(new AlarmItem { Time = hhmm, Label = (a.Label ?? "").Trim() });
                _data.Save(); RefreshNotesUi();
                _robot.Say(Emo.Happy, 3);
                return $"Alarm {hhmm} dipasang" + (string.IsNullOrWhiteSpace(a.Label) ? "" : $" ({a.Label.Trim()})");
            }
            case "timer":
            {
                double min = a.Minutes ?? 0;
                if (min <= 0 || min > 1440 || double.IsNaN(min)) return "Durasi timer tidak valid";
                _data.Timers.Add(new TimerItem { Label = (a.Label ?? "").Trim(), EndsAt = DateTime.Now.AddMinutes(min) });
                _data.Save(); RefreshNotesUi();
                _robot.Say(Emo.Excited, 3);
                return $"Timer {min.ToString("0.#", Id)} menit berjalan";
            }
            case "todo":
            {
                if (string.IsNullOrWhiteSpace(a.Title)) return "Judul tugas kosong";
                DateTime day = DateTime.TryParseExact(a.Date ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dd) ? dd : DateTime.Today;
                string st = TimeParse.TryParse(a.Start ?? "", out var s1) ? s1 : "";
                string en = TimeParse.TryParse(a.End ?? "", out var e1) ? e1 : "";
                _data.Todos.Add(new TodoItem { Title = a.Title.Trim(), Date = day, Start = st, End = en });
                _data.Save();
                _calSel = day.Date; _calMonth = new DateTime(day.Year, day.Month, 1);
                RefreshToday();
                _robot.Say(Emo.Happy, 3);
                return $"Tugas ditambahkan ({(day.Date == DateTime.Today ? "hari ini" : day.ToString("d MMM", Id))}{(st.Length > 0 ? ", " + st : "")})";
            }
            case "note":
            {
                if (string.IsNullOrWhiteSpace(a.Text)) return "Catatan kosong";
                _data.Notes.Add(new NoteItem { Text = a.Text.Trim() });
                _data.Save(); RefreshNotesUi();
                _robot.Say(Emo.Happy, 3);
                return "Catatan disimpan";
            }
            case "focus":
            {
                if (_set.PageHidden.Contains("timer")) return "Halaman fokus sedang disembunyikan di Pengaturan";
                SetTimerMode("focus");
                if (_phase != "focus") { if (_tmRunning) PauseTimer(); _tmPaused = false; _phase = "focus"; _tmTotal = _tmRemain = PhaseSeconds(); }
                if (!_tmRunning) ToggleTimer();
                return $"Sesi fokus {_set.FocusMin} menit dimulai. Semangat!";
            }
            case "water":
            {
                if (!_set.WaterEnabled) return "Pencatat air minum belum aktif. Nyalakan di Pengaturan, bagian Kesehatan";
                int ml = Math.Clamp(a.Ml ?? 250, 10, 2000);
                AddWater(ml);
                return $"Tercatat minum {ml} ml, total {_data.WaterMl} ml hari ini";
            }
            case "face":
            {
                if (!FaceLibrary.TryParse(a.Name ?? "", out var emo)) return "Ekspresi tidak dikenal";
                _robot.Say(emo, 4);
                return $"Ini wajah {a.Name}";
            }
        }
        return "";
    }
}
