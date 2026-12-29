using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Paynamic.Core;

public sealed record CalEvent(string Title, DateTime Start, DateTime End, bool AllDay);

/// <summary>Parser iCal (.ics) untuk alamat rahasia Google Calendar. Mendukung RRULE dasar (DAILY/WEEKLY/MONTHLY/YEARLY, INTERVAL, COUNT, UNTIL, BYDAY), EXDATE, dan pengecualian per instance.</summary>
public static class IcsParser
{
    sealed class Raw
    {
        public string Uid = "", Title = "";
        public DateTime Start, End;
        public bool AllDay;
        public string? RRule;
        public List<DateTime> Ex = new();
        public DateTime? RecId;
    }

    public static List<CalEvent> Parse(string ics, DateTime from, DateTime to)
    {
        var raws = new List<Raw>();
        Raw? cur = null;
        foreach (var l in Regex.Replace(ics ?? "", @"\r?\n[ \t]", "").Split('\n'))
        {
            var line = l.TrimEnd('\r');
            if (line == "BEGIN:VEVENT") { cur = new Raw(); continue; }
            if (line == "END:VEVENT") { if (cur != null && cur.Start != default) raws.Add(cur); cur = null; continue; }
            if (cur == null) continue;

            int colon = line.IndexOf(':');
            if (colon < 0) continue;
            string head = line.Substring(0, colon), val = line.Substring(colon + 1);
            string name = head.Split(';')[0].ToUpperInvariant();
            string pars = head.Length > name.Length ? head.Substring(name.Length) : "";

            switch (name)
            {
                case "UID": cur.Uid = val; break;
                case "SUMMARY": cur.Title = Unescape(val); break;
                case "DTSTART": if (TryDate(val, pars, out var s, out var ad)) { cur.Start = s; cur.AllDay = ad; } break;
                case "DTEND": if (TryDate(val, pars, out var e, out _)) cur.End = e; break;
                case "RRULE": cur.RRule = val; break;
                case "EXDATE": foreach (var part in val.Split(',')) if (TryDate(part, pars, out var x, out _)) cur.Ex.Add(x); break;
                case "RECURRENCE-ID": if (TryDate(val, pars, out var rid, out _)) cur.RecId = rid; break;
            }
        }

        var res = new List<CalEvent>();
        void Add(Raw r, DateTime start, TimeSpan dur)
        {
            var end = start + dur;
            if (end >= from && start <= to) res.Add(new CalEvent(r.Title.Length > 0 ? r.Title : "(tanpa judul)", start, end, r.AllDay));
        }

        var overrides = raws.Where(r => r.RecId != null).ToList();
        foreach (var r in raws.Where(r => r.RecId == null))
        {
            var dur = r.End == default ? (r.AllDay ? TimeSpan.FromDays(1) : TimeSpan.FromHours(1)) : r.End - r.Start;
            if (r.RRule == null) { Add(r, r.Start, dur); continue; }
            foreach (var occ in Expand(r, from, to))
            {
                if (r.Ex.Contains(occ) || overrides.Any(o => o.Uid == r.Uid && o.RecId == occ)) continue;
                Add(r, occ, dur);
            }
        }
        foreach (var o in overrides)
            Add(o, o.Start, o.End == default ? TimeSpan.FromHours(1) : o.End - o.Start);

        return res.OrderBy(e => e.Start).ToList();
    }

    static IEnumerable<DateTime> Expand(Raw r, DateTime from, DateTime to)
    {
        var p = new Dictionary<string, string>();
        foreach (var kv in r.RRule!.Split(';'))
        {
            var a = kv.Split('=', 2);
            if (a.Length == 2) p[a[0].ToUpperInvariant()] = a[1];
        }
        string freq = p.TryGetValue("FREQ", out var f) ? f.ToUpperInvariant() : "";
        int interval = p.TryGetValue("INTERVAL", out var iv) && int.TryParse(iv, out var ivn) && ivn > 0 ? ivn : 1;
        int count = p.TryGetValue("COUNT", out var cs) && int.TryParse(cs, out var cn) ? cn : int.MaxValue;

        DateTime limit = to;
        if (p.TryGetValue("UNTIL", out var us) && TryDate(us, "", out var ud, out _))
        {
            if (us.Length == 8) ud = ud.AddDays(1);
            if (ud < limit) limit = ud;
        }

        int n = 0;
        if (freq == "WEEKLY")
        {
            var days = new List<int>();
            if (p.TryGetValue("BYDAY", out var bd))
                foreach (var d in bd.Split(','))
                {
                    int i = Array.IndexOf(new[] { "MO", "TU", "WE", "TH", "FR", "SA", "SU" }, d.Length >= 2 ? d.Substring(d.Length - 2).ToUpperInvariant() : "");
                    if (i >= 0) days.Add(i);
                }
            if (days.Count == 0) days.Add(((int)r.Start.DayOfWeek + 6) % 7);
            days.Sort();

            var ws0 = r.Start.Date.AddDays(-(((int)r.Start.DayOfWeek + 6) % 7));
            int w = 0;
            if (count == int.MaxValue && from > ws0) w = Math.Max(0, ((int)((from - ws0).TotalDays / 7) / interval - 1) * interval);
            for (; w < 2000 * interval; w += interval)
            {
                var ws = ws0.AddDays(7 * w);
                if (ws > limit) yield break;
                foreach (int d in days)
                {
                    var occ = ws.AddDays(d) + r.Start.TimeOfDay;
                    if (occ < r.Start) continue;
                    if (occ > limit) yield break;
                    if (++n > count) yield break;
                    yield return occ;
                }
            }
        }
        else if (freq == "DAILY" || freq == "MONTHLY" || freq == "YEARLY")
        {
            int k = 0;
            if (count == int.MaxValue && from > r.Start)
            {
                double per = freq == "DAILY" ? interval : freq == "MONTHLY" ? interval * 28.0 : interval * 365.0;
                k = Math.Max(0, (int)((from - r.Start).TotalDays / per) - 1);
            }
            for (; k < 5000; k++)
            {
                var occ = freq == "DAILY" ? r.Start.AddDays((double)k * interval)
                        : freq == "MONTHLY" ? r.Start.AddMonths(k * interval)
                        : r.Start.AddYears(k * interval);
                if (occ > limit) yield break;
                if (++n > count) yield break;
                yield return occ;
            }
        }
    }

    static bool TryDate(string val, string pars, out DateTime dt, out bool allDay)
    {
        dt = default; allDay = false;
        val = val.Trim();
        try
        {
            if (val.Length == 8 || pars.Contains("VALUE=DATE", StringComparison.OrdinalIgnoreCase) && val.Length <= 8)
            {
                dt = DateTime.ParseExact(val.Substring(0, 8), "yyyyMMdd", CultureInfo.InvariantCulture);
                allDay = true;
                return true;
            }
            if (val.EndsWith("Z"))
            {
                var u = DateTime.ParseExact(val, "yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
                dt = u.ToLocalTime();
                return true;
            }
            dt = DateTime.ParseExact(val, "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture);
            var m = Regex.Match(pars, @"TZID=([^;:]+)");
            if (m.Success)
            {
                try { dt = TimeZoneInfo.ConvertTime(dt, TimeZoneInfo.FindSystemTimeZoneById(m.Groups[1].Value.Trim('"')), TimeZoneInfo.Local); }
                catch { /* zona tidak dikenal: anggap waktu lokal */ }
            }
            return true;
        }
        catch { return false; }
    }

    static string Unescape(string s) =>
        s.Replace("\\n", " ").Replace("\\N", " ").Replace("\\,", ",").Replace("\\;", ";").Replace("\\\\", "\\");
}
