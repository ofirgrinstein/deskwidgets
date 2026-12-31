using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace DeskWidgets;

internal sealed record CalEvent(DateTime Start, DateTime End, bool AllDay, string Title, string Category = "", string Uid = "");

/// <summary>Small ICS reader: enough of RFC 5545 for Google, Outlook and Apple calendar feeds, without a dependency.</summary>
internal static class Ics
{
    private sealed class Raw
    {
        public string Uid = "", Summary = "", Rrule = "", Status = "", Category = "";
        public (DateTime dt, bool allDay)? Start, End, RecurrenceId;
        public readonly HashSet<DateTime> ExDates = new();
    }

    public static void Read(TextReader reader, DateTime from, DateTime to, List<CalEvent> output)
    {
        var events = new List<Raw>();
        Raw? cur = null;
        string? pending = null;
        while (true)
        {
            string? line = reader.ReadLine();
            // Lines folded per RFC 5545 continue with a leading space or tab.
            if (line != null && line.Length > 0 && (line[0] == ' ' || line[0] == '\t') && pending != null) { pending += line.Substring(1); continue; }
            if (pending != null) Handle(pending, ref cur, events);
            if (line == null) break;
            pending = line;
        }

        var overridden = new HashSet<(string, DateTime)>();
        foreach (var e in events)
            if (e.RecurrenceId != null) overridden.Add((e.Uid, e.RecurrenceId.Value.dt));

        foreach (var e in events)
        {
            if (e.Start == null || e.Status.Equals("CANCELLED", StringComparison.OrdinalIgnoreCase)) continue;
            var (start, allDay) = e.Start.Value;
            TimeSpan length = e.End != null ? e.End.Value.dt - start : (allDay ? TimeSpan.FromDays(1) : TimeSpan.Zero);
            string title = string.IsNullOrWhiteSpace(e.Summary) ? Lang.T("(no title)") : e.Summary;

            if (string.IsNullOrEmpty(e.Rrule) || e.RecurrenceId != null)
            {
                if (start + length >= from && start <= to) output.Add(new CalEvent(start, start + length, allDay, title, e.Category, e.Uid));
                continue;
            }
            foreach (var occ in Expand(start, e.Rrule, from - length, to))
                if (!e.ExDates.Contains(occ) && !overridden.Contains((e.Uid, occ)) && occ + length >= from)
                    output.Add(new CalEvent(occ, occ + length, allDay, title, e.Category, e.Uid));
        }
    }

    private static void Handle(string line, ref Raw? cur, List<Raw> events)
    {
        if (line == "BEGIN:VEVENT") { cur = new Raw(); return; }
        if (line == "END:VEVENT") { if (cur != null) events.Add(cur); cur = null; return; }
        if (cur == null) return;
        int colon = line.IndexOf(':');
        if (colon <= 0) return;
        string head = line.Substring(0, colon), value = line.Substring(colon + 1);
        int semi = head.IndexOf(';');
        string name = semi < 0 ? head : head.Substring(0, semi);
        string prms = semi < 0 ? "" : head.Substring(semi + 1);
        switch (name)
        {
            case "UID": cur.Uid = value; break;
            case "STATUS": cur.Status = value; break;
            case "CATEGORIES": cur.Category = value.Replace("\\,", ",").Replace("\\;", ";"); break;
            case "RRULE": cur.Rrule = value; break;
            case "SUMMARY": cur.Summary = value.Replace("\\,", ",").Replace("\\;", ";").Replace("\\n", " ").Replace("\\\\", "\\").Trim(); break;
            case "DTSTART": cur.Start = ParseDate(value, prms); break;
            case "DTEND": cur.End = ParseDate(value, prms); break;
            case "RECURRENCE-ID": cur.RecurrenceId = ParseDate(value, prms); break;
            case "EXDATE":
                foreach (var v in value.Split(',')) { var d = ParseDate(v, prms); if (d != null) cur.ExDates.Add(d.Value.dt); }
                break;
        }
    }

    private static (DateTime dt, bool allDay)? ParseDate(string value, string prms)
    {
        value = value.Trim();
        if (value.Length == 8 && DateTime.TryParseExact(value, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            return (day, true);
        bool utc = value.EndsWith("Z", StringComparison.Ordinal);
        if (!DateTime.TryParseExact(value.TrimEnd('Z'), "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
            return null;
        if (utc) return (DateTime.SpecifyKind(DateTime.SpecifyKind(dt, DateTimeKind.Utc).ToLocalTime(), DateTimeKind.Unspecified), false);

        foreach (var p in prms.Split(';'))
        {
            if (!p.StartsWith("TZID=", StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                var tz = TimeZoneInfo.FindSystemTimeZoneById(p.Substring(5).Trim('"'));
                return (TimeZoneInfo.ConvertTime(DateTime.SpecifyKind(dt, DateTimeKind.Unspecified), tz, TimeZoneInfo.Local), false);
            }
            catch (Exception) { /* Unknown zone: treat as local time. */ }
        }
        return (dt, false);
    }

    private static readonly string[] Days = { "SU", "MO", "TU", "WE", "TH", "FR", "SA" };

    /// <summary>Yields occurrences that start in [from, to], honouring FREQ/INTERVAL/COUNT/UNTIL/BYDAY/BYMONTHDAY/BYMONTH.</summary>
    internal static IEnumerable<DateTime> Expand(DateTime start, string rule, DateTime from, DateTime to)
    {
        string freq = ""; int interval = 1, count = 0; DateTime until = DateTime.MaxValue;
        string[] byDay = Array.Empty<string>(); int byMonthDay = 0, byMonth = 0;
        foreach (var part in rule.Split(';'))
        {
            int eq = part.IndexOf('=');
            if (eq <= 0) continue;
            string k = part.Substring(0, eq), v = part.Substring(eq + 1);
            switch (k)
            {
                case "FREQ": freq = v; break;
                case "INTERVAL": int.TryParse(v, out interval); break;
                case "COUNT": int.TryParse(v, out count); break;
                case "BYDAY": byDay = v.Split(','); break;
                case "BYMONTHDAY": int.TryParse(v.Split(',')[0], out byMonthDay); break;
                case "BYMONTH": int.TryParse(v.Split(',')[0], out byMonth); break;
                case "UNTIL": var u = ParseDate(v, ""); if (u != null) until = u.Value.allDay ? u.Value.dt.AddDays(1).AddTicks(-1) : u.Value.dt; break;
            }
        }
        if (interval < 1) interval = 1;
        if (freq is not ("DAILY" or "WEEKLY" or "MONTHLY" or "YEARLY")) yield break;

        // Without COUNT there is no need to walk from the first occurrence, which may be years back.
        DateTime day = start.Date;
        if (count == 0 && from.Date > day) day = from.Date;
        TimeSpan time = start.TimeOfDay;
        DateTime monday = start.Date.AddDays(-(((int)start.DayOfWeek + 6) % 7));
        int seen = 0;
        DateTime last = to < until ? to : until;
        for (; day + time <= last; day = day.AddDays(1))
        {
            if (!Matches(day, start, freq, interval, byDay, byMonthDay, byMonth, monday)) continue;
            seen++;
            if (count > 0 && seen > count) yield break;
            DateTime occ = day + time;
            if (occ >= from) yield return occ;
        }
    }

    private static bool Matches(DateTime d, DateTime s, string freq, int interval, string[] byDay, int byMonthDay, int byMonth, DateTime monday)
    {
        if (d < s.Date) return false;
        int months = (d.Year - s.Year) * 12 + d.Month - s.Month;
        switch (freq)
        {
            case "DAILY":
                return (d - s.Date).Days % interval == 0 && (byDay.Length == 0 || HasDay(d, byDay));
            case "WEEKLY":
                if ((d - monday).Days / 7 % interval != 0) return false;
                return byDay.Length == 0 ? d.DayOfWeek == s.DayOfWeek : HasDay(d, byDay);
            case "MONTHLY":
                return months % interval == 0 && DayInMonth(d, s, byDay, byMonthDay);
            default: // YEARLY
                if ((d.Year - s.Year) % interval != 0 || d.Month != (byMonth > 0 ? byMonth : s.Month)) return false;
                return DayInMonth(d, s, byDay, byMonthDay);
        }
    }

    private static bool DayInMonth(DateTime d, DateTime s, string[] byDay, int byMonthDay)
    {
        if (byMonthDay != 0)
            return byMonthDay > 0 ? d.Day == byMonthDay : d.Day == DateTime.DaysInMonth(d.Year, d.Month) + byMonthDay + 1;
        return byDay.Length > 0 ? HasDay(d, byDay) : d.Day == s.Day;
    }

    private static bool HasDay(DateTime d, string[] byDay)
    {
        foreach (var b in byDay)
        {
            string code = b.Length >= 2 ? b.Substring(b.Length - 2) : b;
            if (Days[(int)d.DayOfWeek] != code) continue;
            if (b.Length == 2) return true;
            if (!int.TryParse(b.Substring(0, b.Length - 2), out int n)) continue; // e.g. 2TU, -1FR
            int index = n > 0 ? (d.Day - 1) / 7 + 1 : -((DateTime.DaysInMonth(d.Year, d.Month) - d.Day) / 7 + 1);
            if (index == n) return true;
        }
        return false;
    }
}
