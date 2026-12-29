using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Paynamic.Services;

/// <summary>
/// Kirim file laptop ke HP dan sebaliknya lewat Wi-Fi yang sama. Server kecil yang hanya hidup selama halaman
/// "Kirim ke HP" dipakai, hanya melayani file yang kamu pilih, dan alamatnya berisi kunci acak 128-bit.
/// </summary>
public sealed class PhoneShare : IDisposable
{
    public event Action<string>? FileReceived;          // jalur file yang diterima
    public event Action<string>? TextReceived;
    public event Action<string, double>? Progress;      // nama, 0..1
    public event Action? Stopped;

    const long MaxUpload = 8L * 1024 * 1024 * 1024;
    readonly List<string> _files = new();
    readonly string _inbox;
    readonly TimeSpan _idle;
    TcpListener? _listener;
    CancellationTokenSource? _cts;
    long _lastUse;
    int _clients;

    public string Token { get; private set; } = "";
    public string Url { get; private set; } = "";
    public bool Running => _listener != null;

    public PhoneShare(string inbox, TimeSpan? idle = null) { _inbox = inbox; _idle = idle ?? TimeSpan.FromMinutes(10); }

    public void SetFiles(IEnumerable<string> files)
    {
        lock (_files) { _files.Clear(); _files.AddRange(files.Where(File.Exists)); }
    }

    public int FileCount { get { lock (_files) return _files.Count; } }

    public void Start(IPAddress? bind = null)
    {
        if (Running) return;
        var ip = bind ?? LanAddress() ?? throw new InvalidOperationException("Laptop belum tersambung ke Wi-Fi atau LAN.");
        Token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        TcpListener l;
        try { l = new TcpListener(ip, 47615); l.Start(16); }
        catch (SocketException) { l = new TcpListener(ip, 0); l.Start(16); }
        _listener = l;
        _cts = new CancellationTokenSource();
        Touch();
        Url = $"http://{ip}:{((IPEndPoint)l.LocalEndpoint).Port}/{Token}";
        _ = AcceptLoop(l, _cts.Token);
        _ = IdleWatch(_cts.Token);
    }

    public void Stop()
    {
        if (_listener == null) return;
        try { _cts?.Cancel(); } catch { }
        try { _listener.Stop(); } catch { }
        _listener = null; Token = ""; Url = "";
        Stopped?.Invoke();
    }

    public void Dispose() => Stop();

    void Touch() => Interlocked.Exchange(ref _lastUse, Environment.TickCount64);

    async Task IdleWatch(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(Math.Min(15, _idle.TotalSeconds / 2)), ct);
                if (Volatile.Read(ref _clients) == 0 && Environment.TickCount64 - Interlocked.Read(ref _lastUse) > _idle.TotalMilliseconds) { Stop(); return; }
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>Alamat LAN yang benar-benar dipakai: punya gateway, dan bukan adaptor VMware, VirtualBox, VPN, atau WSL.</summary>
    public static IPAddress? LanAddress()
    {
        string[] virt = { "virtual", "vmware", "vethernet", "hyper-v", "vpn", "tap-", "tun", "wireguard", "zerotier", "tailscale", "docker", "loopback", "bluetooth" };
        (int score, IPAddress ip)? best = null;
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            var props = ni.GetIPProperties();
            var ip = props.UnicastAddresses.Select(a => a.Address).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.ToString().StartsWith("169.254."));
            if (ip == null) continue;
            string name = (ni.Name + " " + ni.Description).ToLowerInvariant();
            int score = 0;
            if (props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any))) score += 10;
            if (virt.Any(name.Contains)) score -= 20;
            if (ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) score += 3;
            if (best == null || score > best.Value.score) best = (score, ip);
        }
        return best?.ip;
    }

    async Task AcceptLoop(TcpListener l, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient c;
            try { c = await l.AcceptTcpClientAsync(ct); }
            catch { return; }
            if (Volatile.Read(ref _clients) >= 12) { c.Dispose(); continue; }
            Interlocked.Increment(ref _clients);
            _ = Task.Run(async () =>
            {
                try { using (c) await Handle(c, ct); }
                catch { /* HP memutus sambungan di tengah jalan */ }
                finally { Interlocked.Decrement(ref _clients); }
            });
        }
    }

    async Task Handle(TcpClient c, CancellationToken stop)
    {
        c.NoDelay = true;
        using var s = c.GetStream();
        using var headCts = CancellationTokenSource.CreateLinkedTokenSource(stop);
        headCts.CancelAfter(TimeSpan.FromSeconds(10));

        var buf = new byte[16 * 1024];
        int n = 0, end = -1;
        while (end < 0)
        {
            if (n == buf.Length) { await Reply(s, 431, "text/plain", "Header terlalu besar", stop); return; }
            int r = await s.ReadAsync(buf.AsMemory(n), headCts.Token);
            if (r == 0) return;
            int from = Math.Max(0, n - 3);
            n += r;
            int i = buf.AsSpan(from, n - from).IndexOf("\r\n\r\n"u8);
            if (i >= 0) end = from + i;
        }
        var lines = Encoding.ASCII.GetString(buf, 0, end).Split("\r\n");
        var rl = lines[0].Split(' ');
        if (rl.Length < 3) { await Reply(s, 400, "text/plain", "Permintaan tidak dikenal", stop); return; }
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var h in lines.Skip(1)) { int k = h.IndexOf(':'); if (k > 0) headers[h[..k].Trim()] = h[(k + 1)..].Trim(); }

        string path = rl[1], query = "";
        int q = path.IndexOf('?');
        if (q >= 0) { query = path[(q + 1)..]; path = path[..q]; }
        var seg = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        // perbandingan waktu tetap, supaya kunci tidak bisa ditebak dari lamanya jawaban
        if (seg.Length == 0 || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(seg[0]), Encoding.ASCII.GetBytes(Token)))
        { await Reply(s, 404, "text/plain", "Tidak ada apa-apa di sini", stop); return; }
        Touch();

        if (rl[0] == "GET" && seg.Length == 1) { await Reply(s, 200, "text/html; charset=utf-8", Page(), stop); return; }
        if (rl[0] == "GET" && seg.Length == 3 && seg[1] == "f" && int.TryParse(seg[2], out int idx)) { await SendFile(s, idx, stop); return; }
        if (rl[0] == "POST" && seg.Length == 2 && seg[1] is "up" or "text")
        {
            if (!headers.TryGetValue("Content-Length", out var cl) || !long.TryParse(cl, out long len) || len < 0) { await Reply(s, 411, "text/plain", "Panjang isi tidak diketahui", stop); return; }
            var rest = buf.AsMemory(end + 4, n - end - 4);
            if (seg[1] == "text")
            {
                if (len > 64 * 1024) { await Reply(s, 413, "text/plain", "Teks terlalu panjang", stop); return; }
                var body = new byte[len];
                int have = (int)Math.Min(len, rest.Length);
                rest[..have].CopyTo(body);
                while (have < len) { int r = await s.ReadAsync(body.AsMemory(have), stop); if (r == 0) return; have += r; }
                await Reply(s, 200, "text/plain", "ok", stop);
                TextReceived?.Invoke(Encoding.UTF8.GetString(body));
                return;
            }
            if (len > MaxUpload) { await Reply(s, 413, "text/plain", "File terlalu besar", stop); return; }
            await Receive(s, query, rest, len, stop);
            return;
        }
        await Reply(s, 404, "text/plain", "Tidak ditemukan", stop);
    }

    /// <summary>Buang jalur folder dan karakter terlarang: HP tidak bisa menulis di luar folder penerima.</summary>
    public static string SafeName(string raw)
    {
        string name = raw.Replace('\\', '/');
        name = name[(name.LastIndexOf('/') + 1)..];
        var bad = "<>:\"/\\|?*".ToCharArray();
        name = new string(name.Select(ch => ch < 32 || bad.Contains(ch) ? '_' : ch).ToArray()).Trim(' ', '.');
        if (name.Length > 120) { string ext = Path.GetExtension(name); if (ext.Length > 12) ext = ""; name = name[..(120 - ext.Length)] + ext; }
        string stem = Path.GetFileNameWithoutExtension(name).ToUpperInvariant();
        if (stem is "CON" or "PRN" or "AUX" or "NUL" || (stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && char.IsDigit(stem[3]))) name = "_" + name;
        return name.Length == 0 ? "file" : name;
    }

    async Task Receive(NetworkStream s, string query, ReadOnlyMemory<byte> first, long len, CancellationToken ct)
    {
        string raw = query.Split('&').Select(p => p.Split('=', 2)).Where(p => p.Length == 2 && p[0] == "name").Select(p => Uri.UnescapeDataString(p[1])).FirstOrDefault() ?? "file";
        string name = SafeName(raw);
        Directory.CreateDirectory(_inbox);
        string dest = Path.Combine(_inbox, name);
        for (int i = 2; File.Exists(dest); i++) dest = Path.Combine(_inbox, $"{Path.GetFileNameWithoutExtension(name)} ({i}){Path.GetExtension(name)}");
        string tmp = Path.Combine(_inbox, "." + Guid.NewGuid().ToString("N")[..8] + ".paynamic");
        bool ok = false;
        try
        {
            await using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 128 * 1024, true))
            {
                long done = Math.Min(len, first.Length);
                await fs.WriteAsync(first[..(int)done], ct);
                var b = new byte[128 * 1024]; long mark = 0;
                while (done < len)
                {
                    int r = await s.ReadAsync(b.AsMemory(0, (int)Math.Min(b.Length, len - done)), ct);
                    if (r == 0) return;
                    await fs.WriteAsync(b.AsMemory(0, r), ct);
                    done += r; Touch();
                    if (Environment.TickCount64 - mark > 80) { mark = Environment.TickCount64; Progress?.Invoke(name, len == 0 ? 1 : done / (double)len); }
                }
            }
            File.Move(tmp, dest);
            ok = true;
        }
        finally { if (!ok) try { File.Delete(tmp); } catch { } }
        Progress?.Invoke(name, 1);
        await Reply(s, 200, "text/plain", "ok", ct);
        FileReceived?.Invoke(dest);
    }

    async Task SendFile(NetworkStream s, int idx, CancellationToken ct)
    {
        string? p;
        lock (_files) p = idx >= 0 && idx < _files.Count ? _files[idx] : null;
        if (p == null || !File.Exists(p)) { await Reply(s, 404, "text/plain", "File sudah tidak ada", ct); return; }
        await using var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 128 * 1024, true);
        string name = Path.GetFileName(p);
        await s.WriteAsync(Encoding.ASCII.GetBytes(
            $"HTTP/1.1 200 OK\r\nContent-Type: application/octet-stream\r\nContent-Length: {fs.Length}\r\n" +
            $"Content-Disposition: attachment; filename*=UTF-8''{Uri.EscapeDataString(name)}\r\nX-Content-Type-Options: nosniff\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n"), ct);
        var b = new byte[128 * 1024]; long done = 0, mark = 0; int r;
        while ((r = await fs.ReadAsync(b, ct)) > 0)
        {
            await s.WriteAsync(b.AsMemory(0, r), ct);
            done += r; Touch();
            if (Environment.TickCount64 - mark > 80) { mark = Environment.TickCount64; Progress?.Invoke(name, fs.Length == 0 ? 1 : done / (double)fs.Length); }
        }
        Progress?.Invoke(name, 1);
    }

    static async Task Reply(NetworkStream s, int code, string type, string body, CancellationToken ct)
    {
        var b = Encoding.UTF8.GetBytes(body);
        string reason = code switch { 200 => "OK", 400 => "Bad Request", 404 => "Not Found", 411 => "Length Required", 413 => "Payload Too Large", 431 => "Request Header Fields Too Large", _ => "Error" };
        await s.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {code} {reason}\r\nContent-Type: {type}\r\nContent-Length: {b.Length}\r\n" +
            "Cache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nX-Content-Type-Options: nosniff\r\nConnection: close\r\n\r\n"), ct);
        await s.WriteAsync(b, ct);
    }

    static string Size(long b) => b >= 1 << 30 ? (b / 1073741824.0).ToString("0.0", CultureInfo.InvariantCulture) + " GB"
        : b >= 1 << 20 ? (b / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB" : Math.Max(1, b / 1024) + " KB";

    string Page()
    {
        var sb = new StringBuilder();
        List<string> files; lock (_files) files = _files.ToList();
        for (int i = 0; i < files.Count; i++)
        {
            long len; try { len = new FileInfo(files[i]).Length; } catch { continue; }
            sb.Append($"<a class=row href=\"/{Token}/f/{i}\"><span>{WebUtility.HtmlEncode(Path.GetFileName(files[i]))}</span><b>{Size(len)}</b></a>");
        }
        string list = sb.Length > 0 ? sb.ToString() : "<p class=dim>Belum ada file dari laptop. Seret file ke Shelf, lalu muat ulang halaman ini.</p>";
        return Html.Replace("%LIST%", list).Replace("%T%", Token);
    }

    const string Html = """
<!doctype html><html lang=id><head><meta charset=utf-8><meta name=viewport content="width=device-width,initial-scale=1"><title>Paynamic</title>
<style>
:root{color-scheme:dark}*{box-sizing:border-box}body{margin:0;background:#0b0d10;color:#f2f5f7;font:16px/1.5 system-ui,sans-serif;padding:28px 18px 60px;max-width:560px;margin:auto}
h1{font-size:22px;margin:0 0 2px}h2{font-size:15px;margin:30px 0 10px;color:#9aa6b0;font-weight:600}.dim{color:#9aa6b0;margin:0}
.row{display:flex;gap:14px;align-items:center;justify-content:space-between;background:#171b20;border-radius:16px;padding:16px;margin:0 0 8px;color:inherit;text-decoration:none}
.row span{overflow-wrap:anywhere}.row b{color:#2ee6d6;white-space:nowrap;font-weight:600}.row:active{background:#20262d}
label,button{display:block;width:100%;background:#2ee6d6;color:#04211e;border:0;border-radius:16px;padding:16px;font:600 16px system-ui,sans-serif;text-align:center}
textarea{width:100%;background:#171b20;color:inherit;border:0;border-radius:16px;padding:14px;font:inherit;min-height:84px;margin:0 0 8px}
input[type=file]{position:absolute;opacity:0;width:1px;height:1px}input:focus-visible+label,button:focus-visible,.row:focus-visible,textarea:focus-visible{outline:3px solid #fff;outline-offset:2px}
progress{width:100%;height:8px;margin-top:12px;accent-color:#2ee6d6}#s{min-height:24px;margin-top:10px}
</style></head><body>
<h1>Paynamic</h1><p class=dim>Tersambung langsung ke laptopmu lewat Wi-Fi.</p>
<h2>Dari laptop</h2>%LIST%
<h2>Kirim ke laptop</h2><input type=file id=f multiple><label for=f>Pilih foto atau file</label><progress id=p max=1 value=0 hidden></progress><p id=s class=dim role=status></p>
<h2>Kirim teks</h2><textarea id=t placeholder="Tautan atau teks" aria-label="Teks untuk laptop"></textarea><button id=b>Kirim teks</button>
<script>
const f=document.getElementById('f'),p=document.getElementById('p'),s=document.getElementById('s'),t=document.getElementById('t');
const up=x=>new Promise((ok,no)=>{const r=new XMLHttpRequest();r.open('POST','/%T%/up?name='+encodeURIComponent(x.name));r.upload.onprogress=e=>{p.value=e.loaded/e.total};r.onload=()=>r.status==200?ok():no();r.onerror=no;r.send(x)});
f.onchange=async()=>{const a=[...f.files];p.hidden=false;try{for(let i=0;i<a.length;i++){s.textContent='Mengirim '+a[i].name+' ('+(i+1)+'/'+a.length+')';p.value=0;await up(a[i])}s.textContent=a.length+' file terkirim ke laptop.'}catch(e){s.textContent='Gagal mengirim. Pastikan pulau di laptop masih menampilkan kode QR.'}p.hidden=true;f.value=''};
document.getElementById('b').onclick=async()=>{if(!t.value.trim())return;try{const r=await fetch('/%T%/text',{method:'POST',body:t.value});if(!r.ok)throw 0;s.textContent='Teks terkirim.';t.value=''}catch(e){s.textContent='Gagal mengirim teks.'}};
</script></body></html>
""";
}
