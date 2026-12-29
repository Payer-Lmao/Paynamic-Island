using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Paynamic.Core;

/// <summary>Jawaban cepat: konversi mata uang seperti "100usd to idr=" atau "1 usd ke idr".</summary>
public static class QuickAnswer
{
    static readonly Regex Cur = new(@"^\s*([0-9][0-9.,]*)\s*([A-Za-z]{3})\s*(?:to|ke|in|->|=>|=)\s*([A-Za-z]{3})\s*=?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static bool TryCurrency(string input, out double amount, out string from, out string to)
    {
        amount = 0; from = to = "";
        var m = Cur.Match(input ?? "");
        if (!m.Success) return false;
        if (!TryNumber(m.Groups[1].Value, out amount)) return false;
        from = m.Groups[2].Value.ToUpperInvariant();
        to = m.Groups[3].Value.ToUpperInvariant();
        return from != to;
    }

    /// <summary>Angka bergaya Indonesia (1.500,25) atau Inggris (1,500.25).</summary>
    public static bool TryNumber(string s, out double v)
    {
        v = 0;
        s = s.Trim().TrimEnd('.', ',');
        int dot = s.LastIndexOf('.'), com = s.LastIndexOf(',');
        if (dot >= 0 && com >= 0)
        {
            bool commaDecimal = com > dot;
            s = commaDecimal ? s.Replace(".", "").Replace(',', '.') : s.Replace(",", "");
        }
        else if (com >= 0)
            s = s.Length - com - 1 == 3 && s.IndexOf(',') == com ? s.Replace(",", "") : s.Replace(',', '.');
        else if (dot >= 0 && (s.IndexOf('.') != dot || (s.Length - dot - 1 == 3 && dot is >= 1 and <= 3 && s[0] != '0'))) s = s.Replace(".", "");      // 1.500 = seribu lima ratus
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
    }

    public static string Money(double v, string cur)
    {
        bool whole = cur is "IDR" or "JPY" or "KRW" or "VND" or "CLP";
        var id = Local.Id;
        return v.ToString(whole ? "N0" : "N2", id) + " " + cur;
    }

    public static string Convert(double amount, string from, string to, System.Collections.Generic.IReadOnlyDictionary<string, double> usdRates, out bool ok)
    {
        ok = usdRates.TryGetValue(from, out var rf) && usdRates.TryGetValue(to, out var rt) && rf > 0;
        if (!ok) return "";
        double r = amount / usdRates[from] * usdRates[to];
        return $"{Money(amount, from)} = {Money(r, to)}";
    }
}
