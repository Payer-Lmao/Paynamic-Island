using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Paynamic.Services;

/// <summary>
/// HttpClient bersama. Mencoba alamat IPv4 lebih dulu dengan batas 6 detik per alamat: di jaringan yang IPv6-nya macet
/// .NET biasa menunggu puluhan detik sebelum pindah ke IPv4. Memakai proxy sistem (termasuk proxy kampus/kantor).
/// </summary>
public static class Net
{
    public static readonly HttpClient Http = Create();

    static HttpClient Create()
    {
        var h = new SocketsHttpHandler
        {
            ConnectCallback = ConnectIpv4First,
            UseProxy = true,
            DefaultProxyCredentials = CredentialCache.DefaultCredentials,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            AutomaticDecompression = DecompressionMethods.All,
        };
        return new HttpClient(h) { Timeout = Timeout.InfiniteTimeSpan };   // batas waktu diatur per permintaan
    }

    static async ValueTask<Stream> ConnectIpv4First(SocketsHttpConnectionContext ctx, CancellationToken ct)
    {
        string host = ctx.DnsEndPoint.Host;
        int port = ctx.DnsEndPoint.Port;
        var addrs = await Dns.GetHostAddressesAsync(host, ct);
        var ordered = addrs.OrderBy(a => a.AddressFamily == AddressFamily.InterNetwork ? 0 : 1).ToArray();

        Exception? last = null;
        foreach (var a in ordered)
        {
            var s = new Socket(a.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromSeconds(6));
                await s.ConnectAsync(new IPEndPoint(a, port), cts.Token);
                return new NetworkStream(s, ownsSocket: true);
            }
            catch (Exception ex)
            {
                s.Dispose();
                last = ex;
                if (ct.IsCancellationRequested) throw;
            }
        }
        throw new HttpRequestException($"Tidak bisa tersambung ke {host}:{port}" + (last != null ? $" ({last.Message})" : ""), last);
    }

    /// <summary>GET dengan batas waktu sendiri. Mengembalikan null jika gagal.</summary>
    public static async Task<string?> GetStringAsync(string url, int timeoutSec, string? userAgent = null, CancellationToken ct = default)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(timeoutSec));
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.UserAgent.ParseAdd(userAgent ?? "PaynamicIsland/3.0");
            using var resp = await Http.SendAsync(req, cts.Token);
            if (!resp.IsSuccessStatusCode) return null;
            return await resp.Content.ReadAsStringAsync(cts.Token);
        }
        catch { return null; }
    }

    /// <summary>Diagnosa koneksi ke satu host: DNS, TCP 443, HTTPS, dan proxy sistem.</summary>
    public static async Task<string> DiagnoseAsync(string host, CancellationToken ct = default)
    {
        var sb = new StringBuilder();
        try
        {
            var proxy = WebRequest.GetSystemWebProxy().GetProxy(new Uri("https://" + host));
            sb.AppendLine(proxy == null || proxy.Host == host ? "Proxy sistem: tidak dipakai" : "Proxy sistem: " + proxy);
        }
        catch { }

        var sw = Stopwatch.StartNew();
        IPAddress[] addrs;
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(8));
            addrs = await Dns.GetHostAddressesAsync(host, cts.Token);
            sb.AppendLine($"DNS OK ({sw.ElapsedMilliseconds} ms): {string.Join(", ", addrs.Take(4))}");
        }
        catch (Exception ex)
        {
            sb.AppendLine($"DNS GAGAL: {ex.Message}");
            sb.AppendLine($"Jaringan memblokir atau tidak bisa menemukan {host}. Coba ganti DNS Windows ke 8.8.8.8 atau 1.1.1.1, atau pakai jaringan lain (hotspot HP).");
            return sb.ToString();
        }

        bool anyTcp = false;
        foreach (var a in addrs.OrderBy(x => x.AddressFamily == AddressFamily.InterNetwork ? 0 : 1).Take(4))
        {
            sw.Restart();
            using var s = new Socket(a.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromSeconds(5));
                await s.ConnectAsync(new IPEndPoint(a, 443), cts.Token);
                sb.AppendLine($"TCP {a}:443 OK ({sw.ElapsedMilliseconds} ms)");
                anyTcp = true;
            }
            catch { sb.AppendLine($"TCP {a}:443 GAGAL atau lebih dari 5 detik"); }
        }
        if (!anyTcp)
        {
            sb.AppendLine("Tidak ada alamat yang bisa dihubungi: koneksi diblokir firewall, antivirus, atau jaringan kampus.");
            return sb.ToString();
        }

        sw.Restart();
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(12));
            using var r = await Http.GetAsync("https://" + host + "/", cts.Token);
            sb.AppendLine($"HTTPS OK: status {(int)r.StatusCode} ({sw.ElapsedMilliseconds} ms)");
            sb.AppendLine("Koneksi ke " + host + " sehat.");
        }
        catch (Exception ex) { sb.AppendLine($"HTTPS GAGAL: {ex.GetType().Name}: {ex.Message}"); }
        return sb.ToString();
    }
}
