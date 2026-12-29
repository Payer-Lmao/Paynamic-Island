using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Paynamic.Core;

namespace Paynamic.Services;

/// <summary>Lirik tersinkron dari LRCLIB (gratis, tanpa API key). Hasil di-cache di memori.</summary>
public sealed class LyricsService
{
    readonly Dictionary<string, List<LrcLine>?> _cache = new();

    static readonly Regex Brackets = new(@"\s*[\(\[][^\)\]]*[\)\]]", RegexOptions.Compiled);
    static readonly Regex Suffix = new(@"\s+-\s+(Remaster(ed)?|Live|Official|Lyric|Audio|Video|Topic).*$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    static readonly Regex ArtistSplit = new(@"\s*(,|&|;|\sfeat\.?\s|\sft\.?\s|\sx\s)\s*", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    static string CleanTitle(string t)
    {
        t = Brackets.Replace(t, "");
        t = Suffix.Replace(t, "");
        return t.Trim();
    }

    static string CleanArtist(string a)
    {
        a = Regex.Replace(a, @"\s*-\s*Topic$|VEVO$", "", RegexOptions.IgnoreCase).Trim();
        return ArtistSplit.Split(a)[0].Trim();
    }

    /// <summary>Kunci lagu yang stabil, dipakai juga untuk menyimpan geseran waktu lirik.</summary>
    public static string KeyOf(string title, string artist) => (CleanTitle(title) + "|" + CleanArtist(artist)).ToLowerInvariant();

    public async Task<List<LrcLine>?> GetAsync(string title, string artist, double durationSec, CancellationToken ct)
    {
        var t = CleanTitle(title);
        var a = CleanArtist(artist);
        if (t.Length == 0) return null;

        var key = KeyOf(title, artist);
        if (_cache.TryGetValue(key, out var hit)) return hit;

        try
        {
            var result =
                await Query($"track_name={Uri.EscapeDataString(t)}&artist_name={Uri.EscapeDataString(a)}", durationSec, ct)
                ?? await Query($"q={Uri.EscapeDataString((t + " " + a).Trim())}", durationSec, ct);

            if (_cache.Count > 60) _cache.Clear();
            _cache[key] = result; // juga menyimpan "tidak ditemukan" agar tidak query berulang
            return result;
        }
        catch { return null; } // gagal jaringan / dibatalkan: jangan di-cache
    }

    static async Task<List<LrcLine>?> Query(string qs, double dur, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(10));
        using var req = new HttpRequestMessage(HttpMethod.Get, "https://lrclib.net/api/search?" + qs);
        req.Headers.UserAgent.ParseAdd("PaynamicIsland/3.0");
        using var resp = await Net.Http.SendAsync(req, cts.Token);
        ct = cts.Token;
        resp.EnsureSuccessStatusCode();
        await using var s = await resp.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(s, cancellationToken: ct);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return null;

        string? best = null;
        double bestDiff = double.MaxValue;
        foreach (var el in doc.RootElement.EnumerateArray())
        {
            if (!el.TryGetProperty("syncedLyrics", out var sl) || sl.ValueKind != JsonValueKind.String) continue;
            var txt = sl.GetString();
            if (string.IsNullOrWhiteSpace(txt)) continue;

            double d = el.TryGetProperty("duration", out var du) && du.ValueKind == JsonValueKind.Number ? du.GetDouble() : 0;
            double diff = (dur > 0 && d > 0) ? Math.Abs(d - dur) : 5;
            if (dur > 0 && d > 0 && diff > 8) continue; // beda durasi terlalu jauh = lagu lain
            if (diff < bestDiff) { bestDiff = diff; best = txt; }
        }

        if (best == null) return null;
        var lines = LrcParser.Parse(best);
        return lines.Count > 0 ? lines : null;
    }
}
