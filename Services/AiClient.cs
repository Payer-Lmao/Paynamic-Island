using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Paynamic.Services;

public sealed record ChatTurn(bool IsUser, string Text);
public sealed record AiResult(bool Ok, string Text);

/// <summary>Klien untuk Gemini (kunci AIza... dan kunci Vertex AI AQ...), OpenAI, dan Claude. Dikirim langsung dari PC ke penyedia.</summary>
public static class AiClient
{
    public const int TimeoutSec = 45;

    public static string BuildSystemPrompt(DateTime now, string city)
    {
        var id = CultureInfo.GetCultureInfo("id-ID");
        return
"Kamu adalah Paynamic, robot pixel mungil yang tinggal di notch layar Windows pengguna. " +
"Kepribadian: hangat, ceria, sedikit lucu, ringkas. Jawab dalam bahasa yang dipakai pengguna (default Indonesia), " +
"maksimal 3 sampai 4 kalimat kecuali diminta detail. Jangan pakai markdown tebal atau heading.\n" +
$"Sekarang: {now.ToString("dddd, d MMMM yyyy HH:mm", id)}. Kota pengguna: {city}.\n" +
"Kamu bisa menjalankan aksi di aplikasi. Jika pengguna memintanya, tambahkan satu baris per aksi di AKHIR jawaban, " +
"persis format berikut (JSON satu baris):\n" +
"[[ACTION {\"type\":\"alarm\",\"time\":\"HH:mm\",\"label\":\"...\"}]]\n" +
"[[ACTION {\"type\":\"timer\",\"minutes\":10,\"label\":\"...\"}]]\n" +
"[[ACTION {\"type\":\"todo\",\"title\":\"...\",\"date\":\"yyyy-MM-dd\",\"start\":\"HH:mm\",\"end\":\"HH:mm\"}]]  (start dan end boleh dikosongkan)\n" +
"[[ACTION {\"type\":\"note\",\"text\":\"...\"}]]\n" +
"[[ACTION {\"type\":\"focus\"}]]  (mulai sesi fokus pomodoro)\n" +
"[[ACTION {\"type\":\"water\",\"ml\":250}]]\n" +
"[[ACTION {\"type\":\"face\",\"name\":\"happy|cat|uwu|blush|love|sad|sleepy|excited|thinking|music|squint|cool|angry\"}]]\n" +
"Gunakan aksi hanya jika diminta jelas dan konfirmasikan dalam kalimat biasa. Alarm memakai format 24 jam " +
"(\"besok pagi jam 7\" menjadi 07:00). Kamu tidak bisa membuka web atau file. " +
"Boleh menambahkan satu aksi face yang cocok dengan suasana jawabanmu.";
    }

    public static bool IsVertexKey(string key) => key.StartsWith("AQ.", StringComparison.Ordinal);

    public static async Task<AiResult> AskAsync(string provider, string model, string apiKey, string system,
        IReadOnlyList<ChatTurn> turns, CancellationToken ct, int maxTokens = 2048)
    {
        apiKey = (apiKey ?? "").Trim();
        if (apiKey.Length == 0) return new(false, "API key belum diisi.");
        var t = Normalize(turns);
        string host = provider switch { "openai" => "api.openai.com", "claude" => "api.anthropic.com", _ => IsVertexKey(apiKey) ? "aiplatform.googleapis.com" : "generativelanguage.googleapis.com" };

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(TimeoutSec));
        try
        {
            return provider switch
            {
                "openai" => await OpenAi(model, apiKey, system, t, timeout.Token, maxTokens),
                "claude" => await Claude(model, apiKey, system, t, timeout.Token, maxTokens),
                _ => await Gemini(model, apiKey, system, t, timeout.Token, maxTokens),
            };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { return new(false, "Dibatalkan."); }
        catch (OperationCanceledException)
        {
            return new(false, $"{host} tidak menjawab dalam {TimeoutSec} detik. Buka Pengaturan > AI dan klik \"Diagnosa koneksi\" untuk melihat di mana macetnya.");
        }
        catch (HttpRequestException ex)
        {
            return new(false, $"Tidak bisa tersambung ke {host}.\n{ex.Message}\nKlik \"Diagnosa koneksi\" di Pengaturan > AI untuk detailnya.");
        }
        catch (Exception ex) { return new(false, "Error: " + ex.Message); }
    }

    /// <summary>Tes cepat: dipakai untuk memverifikasi API key begitu ditempel.</summary>
    public static Task<AiResult> CheckAsync(string provider, string model, string apiKey, CancellationToken ct) =>
        AskAsync(provider, model, apiKey, "Balas hanya dengan kata: ok", new[] { new ChatTurn(true, "ping") }, ct, 64);

    /// <summary>Terjemahan: mendeteksi bahasa sumber otomatis. Hasil: (bahasa terdeteksi, terjemahan).</summary>
    public static async Task<(string? lang, AiResult res)> TranslateAsync(string provider, string model, string apiKey,
        string text, string targetName, CancellationToken ct)
    {
        string sys = $"Kamu mesin penerjemah. Deteksi bahasa teks pengguna lalu terjemahkan ke {targetName}. " +
                     "Balas PERSIS dengan format:\nLANG: <nama bahasa sumber dalam bahasa Indonesia>\n<hasil terjemahan saja, tanpa penjelasan>";
        var r = await AskAsync(provider, model, apiKey, sys, new[] { new ChatTurn(true, text) }, ct, 2048);
        if (!r.Ok) return (null, r);

        string body = r.Text.Trim(), lang = "";
        if (body.StartsWith("LANG:", StringComparison.OrdinalIgnoreCase))
        {
            int nl = body.IndexOf('\n');
            lang = (nl < 0 ? body.Substring(5) : body.Substring(5, nl - 5)).Trim();
            body = nl < 0 ? "" : body.Substring(nl + 1).Trim();
        }
        return (lang.Length > 0 ? lang : null, new AiResult(true, body));
    }

    static List<ChatTurn> Normalize(IReadOnlyList<ChatTurn> turns)
    {
        var r = new List<ChatTurn>();
        foreach (var t in turns)
        {
            if (string.IsNullOrWhiteSpace(t.Text)) continue;
            if (r.Count == 0 && !t.IsUser) continue;
            if (r.Count > 0 && r[^1].IsUser == t.IsUser) r[^1] = new ChatTurn(t.IsUser, r[^1].Text + "\n" + t.Text);
            else r.Add(t);
        }
        return r;
    }

    static async Task<AiResult> Send(HttpRequestMessage req, string model, Func<JsonElement, string> extract, CancellationToken ct)
    {
        using var resp = await Net.Http.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode) return new(false, FriendlyError((int)resp.StatusCode, body, model));
        using var doc = JsonDocument.Parse(body);
        var text = extract(doc.RootElement).Trim();
        return text.Length == 0 ? new(false, "AI tidak mengembalikan jawaban (mungkin diblokir filter).") : new(true, text);
    }

    static StringContent Json(JsonNode n) => new(n.ToJsonString(), Encoding.UTF8, "application/json");

    static async Task<AiResult> Gemini(string model, string key, string system, List<ChatTurn> turns, CancellationToken ct, int maxTokens)
    {
        var contents = new JsonArray();
        foreach (var t in turns)
            contents.Add(new JsonObject { ["role"] = t.IsUser ? "user" : "model", ["parts"] = new JsonArray(new JsonObject { ["text"] = t.Text }) });
        var body = new JsonObject
        {
            ["systemInstruction"] = new JsonObject { ["parts"] = new JsonArray(new JsonObject { ["text"] = system }) },
            ["contents"] = contents,
            ["generationConfig"] = new JsonObject { ["maxOutputTokens"] = maxTokens }
        };

        bool vertex = IsVertexKey(key);
        // kunci Vertex AI (AQ...) memakai endpoint global Vertex; alias "-latest" hanya ada di Gemini API biasa
        string m = vertex && model == "gemini-flash-latest" ? "gemini-3.8-flash" : model;
        string url = vertex
            ? $"https://aiplatform.googleapis.com/v1/publishers/google/models/{Uri.EscapeDataString(m)}:generateContent"
            : $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(m)}:generateContent";

        var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = Json(body) };
        req.Headers.Add("x-goog-api-key", key);

        return await Send(req, m, root =>
        {
            var sb = new StringBuilder();
            if (root.TryGetProperty("candidates", out var c) && c.GetArrayLength() > 0 &&
                c[0].TryGetProperty("content", out var content) && content.TryGetProperty("parts", out var parts))
                foreach (var p in parts.EnumerateArray())
                    if (p.TryGetProperty("text", out var tx) && tx.ValueKind == JsonValueKind.String) sb.Append(tx.GetString());
            return sb.ToString();
        }, ct);
    }

    static async Task<AiResult> OpenAi(string model, string key, string system, List<ChatTurn> turns, CancellationToken ct, int maxTokens)
    {
        var msgs = new JsonArray(new JsonObject { ["role"] = "system", ["content"] = system });
        foreach (var t in turns)
            msgs.Add(new JsonObject { ["role"] = t.IsUser ? "user" : "assistant", ["content"] = t.Text });
        var body = new JsonObject { ["model"] = model, ["messages"] = msgs, ["max_completion_tokens"] = Math.Max(maxTokens, 256) };
        var req = new HttpRequestMessage(HttpMethod.Post, "https://api.openai.com/v1/chat/completions") { Content = Json(body) };
        req.Headers.Add("Authorization", "Bearer " + key);

        return await Send(req, model, root =>
        {
            if (root.TryGetProperty("choices", out var ch) && ch.GetArrayLength() > 0 &&
                ch[0].TryGetProperty("message", out var m) && m.TryGetProperty("content", out var c) &&
                c.ValueKind == JsonValueKind.String) return c.GetString() ?? "";
            return "";
        }, ct);
    }

    static async Task<AiResult> Claude(string model, string key, string system, List<ChatTurn> turns, CancellationToken ct, int maxTokens)
    {
        var msgs = new JsonArray();
        foreach (var t in turns)
            msgs.Add(new JsonObject { ["role"] = t.IsUser ? "user" : "assistant", ["content"] = t.Text });
        var body = new JsonObject { ["model"] = model, ["max_tokens"] = Math.Min(maxTokens, 1024), ["system"] = system, ["messages"] = msgs };
        var req = new HttpRequestMessage(HttpMethod.Post, "https://api.anthropic.com/v1/messages") { Content = Json(body) };
        req.Headers.Add("x-api-key", key);
        req.Headers.Add("anthropic-version", "2023-06-01");

        return await Send(req, model, root =>
        {
            var sb = new StringBuilder();
            if (root.TryGetProperty("content", out var arr) && arr.ValueKind == JsonValueKind.Array)
                foreach (var b in arr.EnumerateArray())
                    if (b.TryGetProperty("type", out var ty) && ty.GetString() == "text" &&
                        b.TryGetProperty("text", out var tx)) sb.Append(tx.GetString());
            return sb.ToString();
        }, ct);
    }

    static string FriendlyError(int code, string body, string model)
    {
        string msg = "";
        try
        {
            using var d = JsonDocument.Parse(body);
            if (d.RootElement.TryGetProperty("error", out var e))
                msg = e.ValueKind == JsonValueKind.Object && e.TryGetProperty("message", out var m) ? m.GetString() ?? "" : e.ToString();
        }
        catch { }
        string hint = code switch
        {
            400 when msg.Contains("API key", StringComparison.OrdinalIgnoreCase) => "API key tidak valid. Cek lagi di Pengaturan > AI.",
            401 or 403 => "API key ditolak. Cek lagi di Pengaturan > AI.",
            404 => $"Model '{model}' tidak ditemukan. Ubah nama model di Pengaturan > AI.",
            429 => "Kuota atau limit habis. Coba lagi sebentar.",
            >= 500 => "Server AI sedang bermasalah. Coba lagi nanti.",
            _ => "Permintaan ditolak."
        };
        return msg.Length > 0 ? $"{hint}\n({code}) {(msg.Length <= 220 ? msg : msg.Substring(0, 220) + "…")}" : $"{hint} ({code})";
    }
}
