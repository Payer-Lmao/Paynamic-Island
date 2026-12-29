using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Paynamic.Controls;
using Paynamic.Core;
using Paynamic.Services;

namespace Paynamic;

/// <summary>Shelf (seret file masuk dan keluar), riwayat clipboard di memori, dan kirim-terima file dengan HP lewat Wi-Fi.</summary>
public partial class MainWindow
{
    bool _dragging, _dragFromShelf;
    readonly List<string> _clips = new();
    readonly Dictionary<string, ImageSource?> _iconCache = new();

    // =====================================================================
    //  Seret file
    // =====================================================================

    static bool HasFiles(DragEventArgs e) => e.Data.GetDataPresent(DataFormats.FileDrop);

    void Island_DragEnter(object sender, DragEventArgs e) => Island_DragOver(sender, e);

    void Island_DragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (_dragFromShelf || !HasFiles(e) || (!_dragging && !OverPill(e.GetPosition(Stage)))) { e.Effects = DragDropEffects.None; return; }
        e.Effects = DragDropEffects.Copy;
        _leaveTimer.Stop();
        if (_dragging) return;
        _dragging = true;
        if (_vis.Any(d => d.Key == "shelf")) { _tabAuto = false; SelectPage("shelf", _mode == Mode.Expanded, 0); }
        ShelfDrop.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Accent");
        ShelfDrop.StrokeThickness = 2;
        ApplyMode();
    }

    void EndDrag()
    {
        _dragging = false;
        ShelfDrop.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "FgFaint");
        ShelfDrop.StrokeThickness = 1;
    }

    void Island_DragLeave(object sender, DragEventArgs e)
    {
        if (!_dragging || OverPill(e.GetPosition(Stage))) return;       // berpindah antarelemen di dalam pulau juga memicu DragLeave
        EndDrag();
        _hover = true;
        _leaveTimer.Start();
    }

    void Island_Drop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (_dragFromShelf || !HasFiles(e)) return;
        EndDrag();
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files) AddToShelf(files);
        _hover = true;
        ApplyMode();
    }

    void AddToShelf(IEnumerable<string> files)
    {
        int added = 0;
        foreach (var f in files)
        {
            if (!File.Exists(f) && !Directory.Exists(f)) continue;
            _data.Shelf.Remove(f);
            _data.Shelf.Insert(0, f);
            added++;
        }
        if (_data.Shelf.Count > 24) _data.Shelf.RemoveRange(24, _data.Shelf.Count - 24);
        if (added == 0) return;
        _data.Save();
        _share?.SetFiles(_data.Shelf);
        RefreshShelf();
        _robot.Say(Emo.Happy, 2);
    }

    void OpenPath(string p)
    {
        try { Process.Start(new ProcessStartInfo(p) { UseShellExecute = true }); }
        catch (Exception ex) { Log.Write(ex); ShowToast("warning", "Tidak bisa dibuka", Path.GetFileName(p)); }
    }

    static void ShowInFolder(string p)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{p}\"") { UseShellExecute = true }); } catch (Exception ex) { Log.Write(ex); }
    }

    // =====================================================================
    //  Tampilan shelf
    // =====================================================================

    static readonly HashSet<string> Pictures = new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp" };

    /// <summary>Gambar kecil untuk foto, ikon program untuk yang lain. Dimuat di latar belakang.</summary>
    async void LoadThumb(Image target, UIElement fallback, string path)
    {
        string ext = Path.GetExtension(path);
        bool pic = Pictures.Contains(ext);
        string key = Directory.Exists(path) ? "<dir>" : pic || ext.ToLowerInvariant() is ".exe" or ".lnk" or ".ico" or "" ? path : ext.ToLowerInvariant();
        if (_iconCache.TryGetValue(key, out var hit)) { Put(hit); return; }
        void Put(ImageSource? s) { target.Source = s; fallback.Visibility = s == null ? Visibility.Visible : Visibility.Collapsed; }
        var src = await Task.Run(() =>
        {
            try
            {
                if (pic && new FileInfo(path).Length < 40 << 20)
                {
                    var b = new BitmapImage();
                    b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile; b.DecodePixelHeight = 72; b.UriSource = new Uri(path); b.EndInit(); b.Freeze();
                    return (ImageSource)b;
                }
                using var ic = System.Drawing.Icon.ExtractAssociatedIcon(path);
                if (ic == null) return null;
                var s = Imaging.CreateBitmapSourceFromHIcon(ic.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                s.Freeze();
                return s;
            }
            catch { return null; }
        });
        if (_iconCache.Count > 120) _iconCache.Clear();
        _iconCache[key] = src;
        Put(src);
    }

    void RefreshShelf()
    {
        ShelfList.Children.Clear();
        ShelfCount.Text = _data.Shelf.Count == 0 ? "" : $"{_data.Shelf.Count} item";
        ShelfHint.Visibility = _data.Shelf.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ShelfClear.Visibility = _data.Shelf.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var p in _data.Shelf) ShelfList.Children.Add(ShelfTile(p));
        PruneShelf();
    }

    /// <summary>Buang file yang sudah tidak ada. Drive jaringan yang lambat tidak boleh membekukan pulau.</summary>
    async void PruneShelf()
    {
        var all = _data.Shelf.ToList();
        var gone = await Task.Run(() => all.Where(p => !p.StartsWith(@"\\") && !File.Exists(p) && !Directory.Exists(p)).ToList());
        if (gone.Count == 0) return;
        _data.Shelf.RemoveAll(gone.Contains);
        _data.Save();
        RefreshShelf();
    }

    Tap ShelfTile(string p)
    {
        var img = new Image { Height = 32, MaxWidth = 60, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        var plain = Pic(Directory.Exists(p) ? "folder-open" : Pictures.Contains(Path.GetExtension(p)) ? "image" : "file-text", 28, "FgDim");
        var art = new Grid { Height = 32 };
        art.Children.Add(plain); art.Children.Add(img);
        LoadThumb(img, plain, p);
        var name = Txt(Path.GetFileName(p.TrimEnd('\\')), "T.Medium", "S.10");
        name.TextTrimming = TextTrimming.CharacterEllipsis; name.HorizontalAlignment = HorizontalAlignment.Center;

        var inner = new Grid();
        inner.Children.Add(Stack(At(art, 0, 5), At(name, 0, 3)));
        var x = MiniX(() => { _data.Shelf.Remove(p); _data.Save(); _share?.SetFiles(_data.Shelf); RefreshShelf(); }, "Lepas dari shelf");
        x.HorizontalAlignment = HorizontalAlignment.Right; x.VerticalAlignment = VerticalAlignment.Top; x.Margin = new Thickness(0, 1, 1, 0); x.Opacity = 0;
        inner.Children.Add(x);

        var tile = new Tap { Width = 73, Height = 58, Padding = new Thickness(3, 0, 3, 0), Child = inner, ToolTip = p, PressScale = 0.96 };
        tile.SetResourceReference(Border.CornerRadiusProperty, "R.12");
        tile.MouseEnter += (_, _) => x.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(120)));
        tile.MouseLeave += (_, _) => x.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(160)));

        Point? down = null; bool dragged = false;
        tile.PreviewMouseLeftButtonDown += (_, e) => { down = e.GetPosition(tile); dragged = false; };
        tile.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || down == null || dragged) return;
            var d = e.GetPosition(tile) - down.Value;
            if (Math.Abs(d.X) + Math.Abs(d.Y) < 7) return;
            dragged = true; _dragFromShelf = true;
            try { DragDrop.DoDragDrop(tile, new DataObject(DataFormats.FileDrop, new[] { p }), DragDropEffects.Copy | DragDropEffects.Move); }
            catch (Exception ex) { Log.Write(ex); }
            finally { _dragFromShelf = false; }
        };
        tile.Click += (_, _) => { if (!dragged) OpenPath(p); };
        return tile;
    }

    void ShelfClear_Click(object? sender, EventArgs e)
    {
        _data.Shelf.Clear();                 // hanya melepas dari shelf, file aslinya tidak disentuh
        _data.Save();
        _share?.SetFiles(_data.Shelf);
        RefreshShelf();
        Flash("Shelf dikosongkan");
    }

    // =====================================================================
    //  Clipboard
    // =====================================================================

    void UpdateClipboardListener()
    {
        nint h = Hwnd;
        if (h == 0) return;
        if (_set.ClipboardHistory && !_clipListening) _clipListening = Native.AddClipboardFormatListener(h);
        else if (!_set.ClipboardHistory && _clipListening) { Native.RemoveClipboardFormatListener(h); _clipListening = false; }
        if (!_set.ClipboardHistory) _clips.Clear();
    }

    int _clipTry;

    /// <summary>Clipboard sering masih dikunci aplikasi yang baru menyalin, jadi dicoba lagi beberapa kali.</summary>
    async void OnClipboardChanged()
    {
        if (!_set.ClipboardHistory) return;
        int mine = ++_clipTry;
        for (int i = 0; i < 5; i++)
        {
            await Task.Delay(40 + i * 60);
            if (mine != _clipTry || _closed) return;
            try { ReadClipboard(); return; }
            catch (System.Runtime.InteropServices.COMException) { }
            catch { return; }
        }
    }

    void ReadClipboard()
    {
        // hormati pengelola kata sandi: konten yang ditandai "jangan simpan" dilewati
        if (Clipboard.ContainsData("ExcludeClipboardContentFromMonitorProcessing")) return;
        if (Clipboard.ContainsData("CanIncludeInClipboardHistory") && Clipboard.GetData("CanIncludeInClipboardHistory") is MemoryStream ms
            && ms.Length >= 4 && BitConverter.ToInt32(ms.ToArray(), 0) == 0) return;
        if (!Clipboard.ContainsText()) return;
        string t = Clipboard.GetText().Trim();
        if (t.Length == 0) return;
        if (t.Length > 20000) t = t[..20000];
        _clips.Remove(t);
        _clips.Insert(0, t);
        if (_clips.Count > 12) _clips.RemoveAt(12);
        if (_pageKey == "shelf" && _mode == Mode.Expanded) RefreshClipboardUi();
    }

    /// <summary>Salin teks dengan beberapa percobaan. true jika berhasil.</summary>
    async Task<bool> CopyText(string text)
    {
        for (int i = 0; i < 6; i++)
        {
            try { Clipboard.SetDataObject(text, true); return true; }
            catch (System.Runtime.InteropServices.COMException) { await Task.Delay(60); }
            catch (Exception ex) { Log.Write(ex); return false; }
        }
        return false;
    }

    void RefreshClipboardUi()
    {
        ClipList.Children.Clear();
        ClipClear.Visibility = _clips.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_clips.Count == 0)
        {
            ClipList.Children.Add(Empty("clipboard-text", _set.ClipboardHistory ? "Teks yang kamu salin muncul di sini. Hanya di memori." : "Dimatikan di Pengaturan"));
            return;
        }
        foreach (var text in _clips)
        {
            string line = Cut(text, 80);
            var tb = Txt(line, "T.Medium", "S.11"); tb.TextTrimming = TextTrimming.CharacterEllipsis;
            var b = new Tap { Height = 27, Padding = new Thickness(10, 0, 8, 0), Margin = new Thickness(0, 0, 6, 5), Child = tb, ToolTip = text.Length > 400 ? text[..400] + "..." : text, PressScale = 0.97 };
            b.SetResourceReference(Border.CornerRadiusProperty, "R.10");
            b.SetResourceReference(Border.BackgroundProperty, "Fill1");
            b.Click += async (_, _) => { if (await CopyText(text)) Flash("Disalin"); };
            ClipList.Children.Add(b);
        }
    }

    void ClipClear_Click(object? sender, EventArgs e) { _clips.Clear(); RefreshClipboardUi(); }

    // =====================================================================
    //  Kirim ke HP
    // =====================================================================

    PhoneShare? _share;
    string _shareNote = "";
    int _shareGot;

    static string Inbox => Path.Combine(DownloadWatcher.DownloadsDir(), "Dari HP");

    void PhoneShare_Click(object? sender, EventArgs e) => StartShare();

    public void StartShare()
    {
        if (_quickHidden) return;
        try
        {
            if (_share == null)
            {
                _share = new PhoneShare(Inbox);
                _share.FileReceived += p => Dispatcher.InvokeAsync(() => OnPhoneFile(p));
                _share.TextReceived += t => Dispatcher.InvokeAsync(async () =>
                {
                    bool ok = await CopyText(t);
                    _shareNote = "Teks diterima" + (ok ? " dan sudah disalin" : "");
                    RefreshShare();
                    Push(new ToastItem { Icon = "clipboard-text", Title = ok ? "Teks dari HP disalin" : "Teks dari HP", Sub = Cut(t, 200), Ms = 5000, Priority = 1 });
                });
                _share.Progress += (name, f) => Dispatcher.InvokeAsync(() =>
                {
                    ShareBar.Opacity = f >= 1 ? 0 : 1;
                    ShareBar.Jump(f);
                    if (f < 1) { _shareNote = $"Menerima {Cut(name, 30)}"; RefreshShare(); }
                });
                _share.Stopped += () => Dispatcher.InvokeAsync(OnShareStopped);
            }
            _share.SetFiles(_data.Shelf);
            _shareNote = ""; _shareGot = 0;
            _share.Start();
            ShareQr.Set(QrCode.Encode(_share.Url));
            RefreshPageList(true);
            OpenPage("share");
        }
        catch (Exception ex)
        {
            Log.Write(ex);
            string msg = ex is InvalidOperationException ? ex.Message : "Port tidak bisa dibuka. Cek firewall atau koneksi Wi-Fi.";
            if (_mode == Mode.Expanded) Flash("Butuh Wi-Fi atau LAN");
            Push(new ToastItem { Icon = "wifi-slash", Title = "Belum bisa kirim ke HP", Sub = msg, Ms = 5000, Priority = 1 });
        }
    }

    void OnPhoneFile(string path)
    {
        _shareGot++;
        _shareNote = $"{_shareGot} file diterima. Terakhir: {Cut(Path.GetFileName(path), 28)}";
        AddToShelf(new[] { path });
        RefreshShare();
        Push(new ToastItem
        {
            Icon = "device-mobile", Title = "File dari HP", Sub = Path.GetFileName(path), Ms = 6000, Priority = 1, Key = "phonefile",
            Actions = { ("Buka", () => OpenPath(path)), ("Lihat folder", () => ShowInFolder(path)) }
        });
    }

    void RefreshShare()
    {
        if (_share == null) return;
        int n = _share.FileCount;
        ShareInfo.Text = _shareNote.Length > 0 ? _shareNote
            : (n == 0 ? "HP dan laptop harus di Wi-Fi yang sama. Shelf masih kosong, tapi kamu bisa mengirim foto dan file dari HP ke sini."
                      : $"{n} file di shelf siap diunduh, dan kamu bisa mengirim file dari HP ke sini. HP harus di Wi-Fi yang sama.");
    }

    void ShareStop_Click(object? sender, EventArgs e) => _share?.Stop();
    async void ShareCopy_Click(object? sender, EventArgs e) { if (_share is { Running: true } s && await CopyText(s.Url)) Flash("Alamat disalin"); }

    void ShareInbox_Click(object? sender, EventArgs e)
    {
        try { Directory.CreateDirectory(Inbox); OpenPath(Inbox); } catch (Exception ex) { Log.Write(ex); }
    }

    void OnShareStopped()
    {
        if (_closed) return;
        ShareBar.Opacity = 0;
        bool here = _pageKey == "share";
        _vis.RemoveAll(d => d.Key == "share");
        if (here) SelectPage(_vis.Any(d => d.Key == "shelf") ? "shelf" : _vis[0].Key, true, -1);
        RefreshPageList(true);
        if (!here || _mode != Mode.Expanded) ShowToast("device-mobile", "Kirim ke HP ditutup", _shareGot > 0 ? $"{_shareGot} file diterima" : "Tautannya sudah tidak berlaku", 2500);
    }
}
