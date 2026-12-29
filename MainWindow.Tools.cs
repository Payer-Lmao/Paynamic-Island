using System;
using System.Collections.Generic;
using System.IO;
using System.Media;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Paynamic.Controls;
using Paynamic.Core;
using Paynamic.Services;

namespace Paynamic;

/// <summary>Halaman alat: OCR, foto layar, kirim ke HP, mikrofon, tanya, jangan ganggu, sembunyi cepat, istirahat mata. Juga penyambung layanan sistem.</summary>
public partial class MainWindow
{
    SystemOverlays? _overlays;
    readonly NetMonitor _net = new();
    readonly DownloadWatcher _downloads = new();

    // =====================================================================
    //  Layanan sistem
    // =====================================================================

    void WireServices()
    {
        _overlays = new SystemOverlays(Dispatcher);
        _overlays.Brightness += b => Hud("sun", $"{b}%", b / 100.0);
        _overlays.Caps += on => Hud("arrow-fat-up", on ? "Caps Lock aktif" : "Caps Lock mati", null);
        _overlays.Language += l => Hud("keyboard", "Bahasa " + l, null);

        _audio.VolumeChanged += (v, mute) => Dispatcher.InvokeAsync(() =>
        {
            if (_set.OverlayVolume) Hud(mute || v < 0.005 ? "speaker-slash" : v < 0.5 ? "speaker-low" : "speaker-high", mute ? "Bisu" : $"{Math.Round(v * 100)}%", mute ? 0 : v);
        });
        _audio.DeviceChanged += name => Dispatcher.InvokeAsync(() =>
        {
            if (!_set.AudioAlerts) return;
            string n = name.ToLowerInvariant();
            bool head = n.Contains("head") || n.Contains("ear") || n.Contains("buds") || n.Contains("airpods") || n.Contains("bluetooth");
            ShowToast(head ? "headphones" : "speaker-high", head ? "Headphone tersambung" : "Suara pindah ke", name, 2800);
            if (head) _robot.Say(Emo.Music, 3);
        });
        _audio.Start();

        _net.Changed += on => Dispatcher.InvokeAsync(() =>
        {
            if (!_set.NetAlerts) return;
            ShowToast(on ? "wifi-high" : "wifi-slash", on ? "Internet kembali" : "Internet terputus", on ? "Sudah tersambung lagi" : "Lirik, cuaca, dan AI menunggu koneksi", 3500, on ? 0 : 1);
            if (on) { _lastWeatherTry = _lastCalTry = DateTime.MinValue; _ = RefreshExternalAsync(); if (_lyrics == null && _state.HasTrack) LoadLyrics(_state); }
        });

        _downloads.Active += (n, bytes) => Dispatcher.InvokeAsync(() => { _dlCount = n; _dlBytes = bytes; UpdateBubble(); });
        _downloads.Finished += path => Dispatcher.InvokeAsync(() =>
        {
            string ext = Path.GetExtension(path).ToLowerInvariant(), size = "";
            try { size = ", " + Size(new FileInfo(path).Length); } catch { }
            var t = new ToastItem { Icon = "download-simple", Title = "Unduhan selesai", Sub = Path.GetFileName(path) + size, Ms = 6500, Priority = 1 };
            // program tidak ditawari tombol "Buka" supaya tidak terpasang karena salah klik
            if (ext is not (".exe" or ".msi" or ".bat" or ".cmd" or ".scr" or ".ps1" or ".vbs" or ".js")) t.Actions.Add(("Buka", () => OpenPath(path)));
            t.Actions.Add(("Lihat folder", () => ShowInFolder(path)));
            t.Actions.Add(("Ke shelf", () => AddToShelf(new[] { path })));
            Push(t);
        });

        _ = Task.Run(async () => { bool? m = await _audio.MicMutedAsync(); _ = Dispatcher.InvokeAsync(() => { _micMuted = m ?? false; UpdateBubble(); }); });
        ApplyTools();
    }

    void ApplyTools()
    {
        if (_overlays == null) return;
        _overlays.Apply(_set.OverlayBrightness, _set.OverlayCaps, _set.OverlayLang);
        _net.Apply(_set.NetAlerts);
        _downloads.Apply(_set.DownloadAlerts);
        if (!_set.DownloadAlerts) _dlCount = 0;
        RefreshTools();
    }

    void DisposeTools()
    {
        _overlays?.Dispose();
        _net.Dispose();
        _downloads.Dispose();
        _share?.Dispose();
        StopSound();
    }

    // =====================================================================
    //  Bunyi
    // =====================================================================

    SoundPlayer? _chime;
    MediaPlayer? _player;

    void Chime(bool alarm)
    {
        try
        {
            _chime?.Stop();
            _chime = new SoundPlayer(new MemoryStream(alarm ? Tone.Alarm() : Tone.Soft()));
            _chime.Play();
        }
        catch (Exception ex) { Log.Write(ex); }
    }

    /// <summary>Putar berkas suara pilihan pengguna (adzan). Mengembalikan false kalau berkasnya tidak ada.</summary>
    bool PlaySound(string path)
    {
        try
        {
            if (!File.Exists(path)) return false;
            StopSound();
            _player = new MediaPlayer();
            _player.MediaEnded += (_, _) => StopSound();
            _player.Open(new Uri(path));
            _player.Play();
            return true;
        }
        catch (Exception ex) { Log.Write(ex); return false; }
    }

    void StopSound()
    {
        try { _chime?.Stop(); _player?.Stop(); _player?.Close(); } catch { }
        _player = null;
    }

    // =====================================================================
    //  Halaman alat
    // =====================================================================

    sealed class Tile { public Tap Box = null!; public Controls.Icon Ic = null!; public TextBlock Sub = null!; public Func<(string Icon, string Sub, bool On)> State = null!; }
    readonly List<Tile> _tiles = new();

    void BuildTools()
    {
        void Add(string label, Func<(string, string, bool)> state, Action run, string tip)
        {
            var ic = Pic("scan", 21);
            var sub = Txt("", "T.Medium", "S.10", "FgDim"); sub.TextTrimming = TextTrimming.CharacterEllipsis;
            var name = Txt(label, "T.SemiBold", "S.12"); name.TextTrimming = TextTrimming.CharacterEllipsis;
            var g = new Grid();
            ic.HorizontalAlignment = HorizontalAlignment.Left; ic.VerticalAlignment = VerticalAlignment.Top;
            var text = Stack(name, sub); text.VerticalAlignment = VerticalAlignment.Bottom;
            g.Children.Add(ic); g.Children.Add(text);
            var box = new Tap { Child = g, Margin = new Thickness(4), Padding = new Thickness(12, 9, 8, 7), PressScale = 0.96, ToolTip = tip };
            box.SetResourceReference(Border.CornerRadiusProperty, "R.16");
            box.SetResourceReference(Border.BackgroundProperty, "Fill1");
            box.Click += (_, _) => { run(); RefreshTools(); };
            _tiles.Add(new Tile { Box = box, Ic = ic, Sub = sub, State = state });
            PageTools.Children.Add(box);
        }
        Add("Salin teks layar", () => ("scan", "Ctrl+Alt+T", false), RunOcr, "Pilih area layar, teks di dalamnya disalin (offline)");
        Add("Foto layar", () => ("camera", "Ctrl+Alt+S", false), RunShot, "Pilih area. Gambar disalin, disimpan, dan masuk ke shelf");
        Add("Kirim ke HP", () => ("qr-code", _share?.Running ?? false ? "Sedang terbuka" : "Lewat Wi-Fi", _share?.Running ?? false), StartShare, "Pindai kode QR untuk ambil atau kirim file dari HP");
        Add("Tanya Paynamic", () => ("sparkle", "Ctrl+Alt+Spasi", false), () => OpenAsk(), "AI, kalkulator, kurs, perintah cepat, dan terjemahan");
        Add("Mikrofon", () => (_micMuted ? "microphone-slash" : "microphone", _micMuted ? "Dibisukan" : "Menyala", _micMuted), ToggleMic, "Bisukan mikrofon untuk semua aplikasi");
        Add("Jangan ganggu", () => ("bell-slash", _set.DoNotDisturb ? "Hanya yang penting" : "Mati", _set.DoNotDisturb), () => { _set.DoNotDisturb = !_set.DoNotDisturb; _set.Save(); }, "Hanya alarm, timer, dan waktu sholat yang muncul");
        Add("Istirahat mata", () => ("eye", _set.EyeRestMin > 0 ? $"Tiap {_set.EyeRestMin} menit" : "Mulai sekarang", false), () => { _hover = false; ApplyMode(); StartEyes(); }, "20 detik melihat jauh bersama robot");
        Add("Sembunyi cepat", () => ("sunglasses", "Ctrl+Alt+B", false), ToggleQuickHide, "Jeda musik dan kecilkan semua jendela. Tekan Ctrl+Alt+B lagi untuk kembali");
    }

    void RefreshTools()
    {
        if (_tiles.Count == 0) BuildTools();
        foreach (var t in _tiles)
        {
            var (icon, sub, on) = t.State();
            t.Ic.Morph(icon);
            t.Ic.SetResourceReference(Controls.Icon.ForegroundProperty, on ? "Accent" : "Fg");
            t.Sub.Text = sub;
            t.Sub.SetResourceReference(TextBlock.ForegroundProperty, on ? "Accent" : "FgDim");
            t.Box.Selected = on;
        }
    }

    async void ToggleMic()
    {
        bool? now = await _audio.ToggleMicAsync();
        if (now == null) { ShowToast("microphone-slash", "Mikrofon tidak ditemukan", "", 2200); return; }
        _micMuted = now.Value;
        Hud(_micMuted ? "microphone-slash" : "microphone", _micMuted ? "Mikrofon dibisukan" : "Mikrofon menyala", null);
        RefreshTools();
        UpdateBubble();
    }

    // =====================================================================
    //  Sembunyi cepat
    // =====================================================================

    bool _quickHidden, _quickPaused;

    public void ToggleQuickHide()
    {
        if (!_quickHidden && !_set.QuickHideEnabled) return;
        _quickHidden = !_quickHidden;
        if (_quickHidden)
        {
            if (_askOpen) CloseAsk(false);
            _quickPaused = _state.Playing;
            if (_quickPaused) _media.Pause();
            Shell("MinimizeAll");
            Leave();
        }
        else
        {
            Shell("UndoMinimizeAll");
            if (_quickPaused && !_state.Playing) _media.PlayPause();
            Enter();
        }
    }

    static void Shell(string verb)
    {
        try
        {
            var t = Type.GetTypeFromProgID("Shell.Application");
            if (t == null) return;
            object? o = Activator.CreateInstance(t);
            t.InvokeMember(verb, System.Reflection.BindingFlags.InvokeMethod, null, o, null);
            if (o != null) System.Runtime.InteropServices.Marshal.FinalReleaseComObject(o);
        }
        catch (Exception ex) { Log.Write(ex); }
    }

    // =====================================================================
    //  Istirahat mata (aturan 20-20-20)
    // =====================================================================

    const int EyeSec = 20;
    double _eyeActive;
    DateTime? _eyeEnd;

    void CheckEyes(DateTime now)
    {
        if (_eyeEnd is { } end)
        {
            if (now < end) return;
            _eyeEnd = null;
            _robot.StopExercise();
            AddXp(Levels.Eyes);
            _data.Save();
            _robot.Say(Emo.Happy, 3);
            ShowToast("eye", "Mata segar lagi", $"+{Levels.Eyes} poin untuk robot", 2500);
            return;
        }
        if (_set.EyeRestMin <= 0) { _eyeActive = 0; return; }
        if (Native.IdleMs() > 3 * 60000) { _eyeActive = 0; return; }              // sudah istirahat sendiri
        _eyeActive += Math.Min(5, Math.Max(0, (now - _lastTickAt).TotalSeconds));
        if (_eyeActive >= _set.EyeRestMin * 60 && !_parked && !_mic && !_cam && _mode is not (Mode.Expanded or Mode.Ask or Mode.Toast)) StartEyes();
    }

    void StartEyes()
    {
        _eyeActive = 0;
        _eyeEnd = DateTime.Now.AddSeconds(EyeSec);
        _robot.Exercise(EyeSec);
        void Cancel() { _eyeEnd = null; _robot.StopExercise(); }
        Push(new ToastItem
        {
            Icon = "eye", Robot = true, Countdown = true, Key = "eyes", Priority = 1, Ms = EyeSec * 1000,
            Title = "Istirahatkan mata", Sub = "Lihat benda berjarak 6 meter, ikuti robot sampai lampunya habis.",
            Actions = { ("Lewati", Cancel), ("Nanti 5 menit", () => { Cancel(); _eyeActive = Math.Max(0, (_set.EyeRestMin - 5) * 60); }) }
        });
    }

    // =====================================================================
    //  OCR dan foto layar
    // =====================================================================

    bool _picking;

    public void StartOcr() { if (!_quickHidden) RunOcr(); }
    public void StartShot() { if (!_quickHidden) RunShot(); }

    void Pick(string hint, bool clickIsAll, Func<System.Drawing.Bitmap, Task> done)
    {
        if (_picking) return;
        _picking = true;
        try
        {
            var shot = OcrService.CaptureScreen(out var bounds);
            new AreaPicker(shot, bounds, hint, clickIsAll, async crop =>
            {
                _picking = false;
                try { if (crop != null) await done(crop); }
                catch (Exception ex) { Log.Write(ex); ShowToast("warning", "Gagal", Cut(ex.Message, 90), 4000, 1); }
                finally { crop?.Dispose(); shot.Dispose(); }
            }).Show();
        }
        catch (Exception ex) { _picking = false; Log.Write(ex); }
    }

    /// <summary>Ctrl+Alt+T: teks di area terpilih dikenali offline lalu disalin.</summary>
    void RunOcr()
    {
        if (!_set.OcrEnabled) { ShowToast("scan", "OCR dimatikan", "Nyalakan di Pengaturan, bagian Alat.", 2500, 1); return; }
        Pick("Seret area berisi teks yang mau disalin.  Esc untuk batal", false, async crop =>
        {
            string text = await OcrService.RecognizeAsync(crop);
            if (text.Length == 0) { ShowToast("text-aa", "Tidak ada teks di situ", "Coba pilih area yang lebih jelas.", 3000, 1); return; }
            bool ok = await CopyText(text);
            _robot.Say(Emo.Excited, 3);
            Push(new ToastItem
            {
                Icon = "text-aa", Title = ok ? "Teks disalin" : "Teks dikenali", Sub = Cut(text, 220), Ms = 6000, Priority = 1, Key = "ocr",
                Actions = { ("Terjemahkan", () => { OpenAsk(); SetAskMode("translate"); TrIn.Text = text.Length > 800 ? text[..800] : text; DoTranslate(); }), ("Tanya AI", () => OpenAsk(Cut(text, 1500) + "\n")) }
            });
        });
    }

    /// <summary>Ctrl+Alt+S: area terpilih disalin, disimpan sebagai PNG, dan masuk shelf.</summary>
    void RunShot()
    {
        if (!_set.ShotEnabled) { ShowToast("camera", "Foto layar dimatikan", "Nyalakan di Pengaturan, bagian Alat.", 2500, 1); return; }
        Pick("Seret area untuk difoto, atau klik sekali untuk seluruh layar.  Esc untuk batal", true, async crop =>
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");
            string path = Path.Combine(dir, $"Paynamic {DateTime.Now:yyyy-MM-dd HH.mm.ss}.png");
            BitmapSource img = OcrService.ToSource(crop);
            img.Freeze();
            await Task.Run(() => { Directory.CreateDirectory(dir); crop.Save(path, System.Drawing.Imaging.ImageFormat.Png); });
            bool copied = false;
            for (int i = 0; i < 5 && !copied; i++)
            {
                try { var d = new DataObject(); d.SetImage(img); Clipboard.SetDataObject(d, true); copied = true; }
                catch (System.Runtime.InteropServices.COMException) { await Task.Delay(70); }
            }
            _robot.Say(Emo.Snap, 2);
            AddToShelf(new[] { path });
            Push(new ToastItem
            {
                Icon = "camera", Image = img, Title = copied ? "Foto layar disalin" : "Foto layar disimpan", Sub = $"{img.PixelWidth} x {img.PixelHeight}, ada di shelf", Ms = 5000, Priority = 1, Key = "shot",
                Click = () => OpenPath(path), Actions = { ("Buka", () => OpenPath(path)), ("Lihat folder", () => ShowInFolder(path)) }
            });
        });
    }
}
