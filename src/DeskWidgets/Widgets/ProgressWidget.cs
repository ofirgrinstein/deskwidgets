using System;
using System.Globalization;

namespace DeskWidgets;

/// <summary>How much of the day, week, month and year has passed.</summary>
internal sealed class ProgressWidget : Widget
{
    public override string Id => "progress";
    public override string Name => Lang.T("Time progress");
    public override string About => Lang.T("How much of the day and year has passed");
    public override int Width => 300;
    public override int Height => 226;
    public override bool EveryMinute => true;

    public override void Draw(Canvas c)
    {
        var now = DateTime.Now;
        float y = c.Header(Name);
        var first = Lang.Code == "he" ? DayOfWeek.Sunday : Lang.Culture.DateTimeFormat.FirstDayOfWeek;
        double day = now.TimeOfDay.TotalDays, week = (((int)now.DayOfWeek - (int)first + 7) % 7 + day) / 7;
        Line(c, ref y, "Day", day);
        Line(c, ref y, "Week", week);
        Line(c, ref y, "Month", (now.Day - 1 + day) / DateTime.DaysInMonth(now.Year, now.Month));
        Line(c, ref y, "Year", (now.DayOfYear - 1 + day) / (DateTime.IsLeapYear(now.Year) ? 366 : 365));
    }

    private void Line(Canvas c, ref float y, string label, double part)
    {
        c.Row(ref y, Lang.T(label), Math.Floor(part * 100).ToString("0", CultureInfo.InvariantCulture) + "%");
        c.Bar(ref y, part * 100, Cfg.Accent);
    }
}
