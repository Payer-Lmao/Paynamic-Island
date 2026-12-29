using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Paynamic.Core;

/// <summary>Format Indonesia dengan pemisah jam titik dua, sama dengan cara jam ditulis di seluruh aplikasi.</summary>
public static class Local
{
    public static readonly CultureInfo Id = Make();

    static CultureInfo Make()
    {
        var c = (CultureInfo)CultureInfo.GetCultureInfo("id-ID").Clone();
        c.DateTimeFormat.TimeSeparator = ":";
        return CultureInfo.ReadOnly(c);
    }
}

/// <summary>Satu aksi yang bisa dijalankan aplikasi (dari AI atau dari perintah lokal).</summary>
public sealed class AiAction
{
    public string Type { get; set; } = "";     // alarm | timer | note | water | face
    public string? Time { get; set; }          // alarm: "HH:mm"
    public double? Minutes { get; set; }       // timer
    public string? Label { get; set; }
    public string? Text { get; set; }          // note
    public int? Ml { get; set; }               // water
    public string? Name { get; set; }          // face
    public string? Title { get; set; }         // todo
    public string? Date { get; set; }          // todo: yyyy-MM-dd
    public string? Start { get; set; }         // todo: HH:mm
    public string? End { get; set; }
    public double? Amount { get; set; }        // currency
    public string? From { get; set; }
    public string? To { get; set; }
}

public static class AiActionParser
{
    static readonly Regex Tag = new(@"\[\[\s*ACTION\s*(\{.*?\})\s*\]\]", RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly JsonSerializerOptions Opt = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString
    };

    /// <summary>Mengambil semua [[ACTION {...}]] dari jawaban AI dan mengembalikan teks bersihnya.</summary>
    public static string Extract(string reply, List<AiAction> actions)
    {
        foreach (Match m in Tag.Matches(reply))
        {
            try
            {
                var a = JsonSerializer.Deserialize<AiAction>(m.Groups[1].Value, Opt);
                if (a != null && a.Type.Length > 0) actions.Add(a);
            }
            catch { /* JSON rusak: abaikan aksinya, jawaban tetap tampil */ }
        }
        var clean = Tag.Replace(reply, "");
        clean = Regex.Replace(clean, @"\[\[\s*ACTION.*?\]\]", "", RegexOptions.Singleline | RegexOptions.IgnoreCase).Trim();
        clean = Regex.Replace(clean, @"\*\*(.+?)\*\*", "$1");
        clean = Regex.Replace(clean, @"(?m)^\s*#{1,6}\s*", "");
        clean = clean.Replace("`", "");
        return Regex.Replace(clean, @"\n{3,}", "\n\n");
    }
}

public static class TimeParse
{
    /// <summary>Menerima "7:30", "07.30", "0730", "jam 7", "7". Hasil "HH:mm".</summary>
    public static bool TryParse(string s, out string hhmm)
    {
        hhmm = "";
        s = (s ?? "").Trim().ToLowerInvariant().Replace("jam", "").Trim();
        var m = Regex.Match(s, @"^(\d{1,2})[:.](\d{2})$");
        int h, min;
        if (m.Success) { h = int.Parse(m.Groups[1].Value); min = int.Parse(m.Groups[2].Value); }
        else if (Regex.IsMatch(s, @"^\d{3,4}$")) { int v = int.Parse(s); h = v / 100; min = v % 100; }
        else if (Regex.IsMatch(s, @"^\d{1,2}$")) { h = int.Parse(s); min = 0; }
        else return false;
        if (h < 0 || h > 23 || min < 0 || min > 59) return false;
        hhmm = $"{h:00}:{min:00}";
        return true;
    }
}

public static class LocalCommands
{
    public const string Help =
        "Pasang alarm:  /alarm 07:30 bangun\n" +
        "Timer 10 menit:  /timer 10 teh\n" +
        "Tugas:  /todo besok 14:00-15:00 rapat\n" +
        "Catatan:  /note beli susu\n" +
        "Sesi fokus:  /fokus\n" +
        "Catat minum 250 ml:  /water 250\n" +
        "Ganti wajah robot:  /face kucing\n" +
        "Hitungan seperti 12*8+4 atau 200+10%, dan kurs seperti 100 usd ke idr, terjawab sambil diketik.";

    /// <summary>
    /// true jika input ditangani secara lokal. action = aksi yang harus dijalankan (boleh null),
    /// reply = teks langsung untuk ditampilkan (boleh null).
    /// </summary>
    public static bool TryHandle(string input, out AiAction? action, out string? reply)
    {
        action = null; reply = null;
        input = (input ?? "").Trim();
        if (input.Length == 0) return false;

        if (QuickAnswer.TryCurrency(input, out var camt, out var cfrom, out var cto))
        {
            action = new AiAction { Type = "currency", Amount = camt, From = cfrom, To = cto };
            return true;
        }
        if (MathEval.TryEval(input, out var math)) { reply = "= " + math; return true; }
        if (!input.StartsWith("/")) return false;

        var parts = input.Substring(1).Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        string cmd = parts[0].ToLowerInvariant();
        string rest = parts.Length > 1 ? parts[1].Trim() : "";

        switch (cmd)
        {
            case "help": case "bantuan": case "?":
                reply = Help; return true;

            case "alarm":
            {
                var p = rest.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length == 0 || !TimeParse.TryParse(p[0], out var hhmm)) { reply = "Format: /alarm 07:30 label"; return true; }
                action = new AiAction { Type = "alarm", Time = hhmm, Label = p.Length > 1 ? p[1] : "" };
                return true;
            }
            case "timer":
            {
                var p = rest.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length == 0 || !double.TryParse(p[0].Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var min) || min <= 0 || min > 1440)
                { reply = "Format: /timer 10 label (menit)"; return true; }
                action = new AiAction { Type = "timer", Minutes = min, Label = p.Length > 1 ? p[1] : "" };
                return true;
            }
            case "fokus": case "focus":
                action = new AiAction { Type = "focus" }; return true;
            case "note": case "catat": case "catatan":
                if (rest.Length == 0) { reply = "Format: /note isi catatan"; return true; }
                action = new AiAction { Type = "note", Text = rest }; return true;

            case "todo": case "tugas":
            {
                var m = Regex.Match(rest, @"^(?:(besok|lusa|\d{4}-\d{2}-\d{2})\s+)?(?:(\d{1,2}[:.]\d{2})(?:\s*-\s*(\d{1,2}[:.]\d{2}))?\s+)?(.+)$", RegexOptions.IgnoreCase);
                if (!m.Success) { reply = "Format: /todo 14:00-15:00 rapat tim"; return true; }
                string? st = null, en = null;
                if (m.Groups[2].Success && TimeParse.TryParse(m.Groups[2].Value, out var h1)) st = h1;
                if (m.Groups[3].Success && TimeParse.TryParse(m.Groups[3].Value, out var h2)) en = h2;
                var day = DateTime.Today;
                if (m.Groups[1].Success)
                {
                    var tok = m.Groups[1].Value;
                    if (DateTime.TryParseExact(tok, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var pd)) day = pd;
                    else day = day.AddDays(tok.Equals("besok", StringComparison.OrdinalIgnoreCase) ? 1 : 2);
                }
                action = new AiAction { Type = "todo", Title = m.Groups[4].Value.Trim(), Date = day.ToString("yyyy-MM-dd"), Start = st, End = en };
                return true;
            }
            case "water": case "minum":
            {
                int ml = 250;
                if (rest.Length > 0 && !int.TryParse(rest.Replace("ml", "").Trim(), out ml)) { reply = "Format: /water 250"; return true; }
                action = new AiAction { Type = "water", Ml = Math.Clamp(ml, 10, 2000) }; return true;
            }
            case "face": case "muka": case "ekspresi":
                if (!FaceLibrary.TryParse(rest, out _)) { reply = "Ekspresi: senyum, kucing, uwu, malu, love, sedih, kaget, bingung, mikir, semangat, musik, marah, keren, tidur"; return true; }
                action = new AiAction { Type = "face", Name = rest }; return true;
        }
        reply = "Perintah tidak dikenal. Ketik /help";
        return true;
    }
}
