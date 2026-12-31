using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace DeskWidgets;

/// <summary>Month grid, and the coming two weeks from connected calendars (private ICS links).</summary>
internal sealed class CalendarWidget : Widget
{
    private volatile List<CalEvent>? _events;

    public override string Id => "calendar";
    public override string Name => Lang.T("Calendar");
    public override string About => Lang.T("The month and your coming events");
    public override int Width => 420;
    public override int Height => 620;

    public override IEnumerable<Job> Jobs() { yield return new("calendar", TimeSpan.FromMinutes(15), Fetch); }

    private List<SourceConfig> Calendars => SourceList.Load().FindAll(s => s.Type == "calendar");
    private volatile bool _connected;

    private async Task Fetch(CancellationToken ct)
    {
        var calendars = Calendars;
        _connected = calendars.Count > 0;
        DateTime from = DateTime.Now, to = from.AddDays(14);
        var all = new List<CalEvent>();
        foreach (var s in calendars)
        {
            string url = s.Url.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase) ? "https" + s.Url.Substring(6) : s.Url;
            using var reader = url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                ? new StreamReader(await Host.Web.Stream(url, ct).ConfigureAwait(false)) : new StreamReader(Environment.ExpandEnvironmentVariables(url));
            Ics.Read(reader, from, to, all);
        }
        all.Sort((a, b) => a.Start.CompareTo(b.Start));
        _events = all.Take(12).ToList();
    }

    public override void Draw(Canvas c)
    {
        var r = c.R;
        float y = DrawMonth(c);
        y = c.Header(Lang.T("Coming up"), y + c.S(14));
        var events = _events;
        if (events == null) { c.Loading(y); return; }
        if (!_connected)
        {
            c.Say(Lang.T("No calendar connected yet"), c.F(20), Canvas.Text, r.Right, y, r.Width);
            c.Say(Lang.T("Tray icon > Connect services"), c.F(17), Canvas.Muted, r.Right, y + c.S(34), r.Width, 2);
            return;
        }
        if (events.Count == 0) { c.Say(Lang.T("Nothing in the next 14 days"), c.F(20), Canvas.Muted, r.Right, y, r.Width); return; }

        DateTime? lastDay = null;
        var font = c.F(19);
        foreach (var e in events)
        {
            // An event already under way belongs to today, not to the day it began.
            DateTime day = e.Start.Date < DateTime.Today ? DateTime.Today : e.Start.Date;
            if (lastDay != day)
            {
                if (y + c.S(62) > r.Bottom) break;
                if (lastDay != null) y += c.S(8);
                c.Say(Canvas.DayLabel(day), c.F(17, "Segoe UI", FontStyle.Bold), Canvas.Muted, r.Right, y, r.Width);
                y += c.S(27);
                lastDay = day;
            }
            if (y + c.S(30) > r.Bottom) break;
            float time = e.AllDay ? 0 : c.S(66);
            if (!e.AllDay) c.Say(Canvas.Time(e.Start), font, Canvas.Muted, r.Right, y, time);
            string title = e.Title;
            // An all-day event's end date is exclusive: the last day is the one before it.
            if (e.AllDay && (e.End.Date - e.Start.Date).Days > 1) title += "  ·  " + Lang.T("until {0}", Canvas.ShortDate(e.End.AddDays(-1)));
            int lines = Math.Min(c.LinesOf(title, font, r.Width - time), y + font.GetHeight(c.G) * 2 > r.Bottom ? 1 : 2);
            c.Say(title, font, Canvas.Text, r.Right - time, y, r.Width - time, lines);
            y += font.GetHeight(c.G) * lines + c.S(5);
        }
    }

    /// <summary>Returns the y just below the grid.</summary>
    private float DrawMonth(Canvas c)
    {
        var today = DateTime.Today;
        var r = c.R;
        float y = c.Header(today.ToString("MMMM yyyy", Lang.Culture)), cell = r.Width / 7f, row = c.S(38);
        var first = Lang.Code == "he" ? DayOfWeek.Sunday : Lang.Culture.DateTimeFormat.FirstDayOfWeek;
        bool Weekend(DayOfWeek d) => d == DayOfWeek.Saturday || d == (Lang.Code == "he" ? DayOfWeek.Friday : DayOfWeek.Sunday);

        for (int i = 0; i < 7; i++)
        {
            string name = Lang.Code == "he" ? "אבגדהוש"[i] + "׳" : Lang.Culture.DateTimeFormat.GetAbbreviatedDayName((DayOfWeek)(((int)first + i) % 7));
            c.SayCentered(name, c.F(16), Canvas.Muted, new RectangleF(r.Right - cell * (i + 1), y, cell, c.S(28)));
        }
        y += c.S(30);

        var busy = new HashSet<DateTime>((_events ?? new()).Select(e => e.Start.Date));
        var start = new DateTime(today.Year, today.Month, 1);
        int column = ((int)start.DayOfWeek - (int)first + 7) % 7, total = DateTime.DaysInMonth(today.Year, today.Month);
        for (int day = 1; day <= total; day++)
        {
            var date = start.AddDays(day - 1);
            var box = new RectangleF(r.Right - cell * (column + 1), y, cell, row);
            if (date == today) c.Dot(Cfg.Accent, box.X + (box.Width - c.S(32)) / 2, box.Y + (box.Height - c.S(32)) / 2, c.S(32));
            else if (busy.Contains(date)) c.Dot(Cfg.Accent, box.X + (box.Width - c.S(4)) / 2, box.Bottom - c.S(4), Math.Max(3, c.S(4)));
            c.SayCentered(day.ToString(CultureInfo.InvariantCulture), date == today ? c.F(18, "Segoe UI", FontStyle.Bold) : c.F(18),
                date == today ? Cfg.BgFrom : Weekend(date.DayOfWeek) ? Canvas.Muted : Canvas.Text, box);
            if (++column == 7 && day < total) { column = 0; y += row; }
        }
        return y + row;
    }

    public override void Demo()
    {
        _connected = true;
        var t = DateTime.Today;
        CalEvent At(int day, double hour, string title) => new(t.AddDays(day).AddHours(hour), t.AddDays(day).AddHours(hour + 1), false, Lang.T(title));
        _events = new() { At(0, 18, "Study group"), At(1, 10, "Project meeting"), At(1, 19.5, "Dinner with friends"), At(3, 12, "Dentist") };
    }
}
