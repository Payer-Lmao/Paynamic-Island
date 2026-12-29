using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Paynamic.Core;

public sealed record LrcLine(double Time, string Text);

/// <summary>Parser format LRC (lirik tersinkron), mis. "[01:23.45] teks lirik".</summary>
public static class LrcParser
{
    static readonly Regex TimeTag =
        new(@"\[(\d{1,3}):(\d{2})(?:[.:](\d{1,3}))?\]", RegexOptions.Compiled);

    public static List<LrcLine> Parse(string lrc)
    {
        var list = new List<LrcLine>();
        if (string.IsNullOrWhiteSpace(lrc)) return list;

        foreach (var raw in lrc.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            var matches = TimeTag.Matches(line);
            if (matches.Count == 0) continue;

            var text = TimeTag.Replace(line, "").Trim();
            foreach (Match m in matches)
            {
                double t = int.Parse(m.Groups[1].Value) * 60 + int.Parse(m.Groups[2].Value);
                if (m.Groups[3].Success)
                {
                    var f = m.Groups[3].Value;
                    t += int.Parse(f) / Math.Pow(10, f.Length);
                }
                list.Add(new LrcLine(t, text));
            }
        }

        list.Sort((a, b) => a.Time.CompareTo(b.Time));
        return list;
    }

    /// <summary>Indeks baris terakhir yang waktunya &lt;= pos. -1 jika belum ada.</summary>
    public static int IndexAt(IReadOnlyList<LrcLine> lines, double pos)
    {
        int lo = 0, hi = lines.Count - 1, ans = -1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1;
            if (lines[mid].Time <= pos) { ans = mid; lo = mid + 1; }
            else hi = mid - 1;
        }
        return ans;
    }
}
