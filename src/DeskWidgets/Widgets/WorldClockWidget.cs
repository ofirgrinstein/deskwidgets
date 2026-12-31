using System;
using System.Collections.Generic;
using System.Linq;

namespace DeskWidgets;

/// <summary>The time in up to five other cities.</summary>
internal sealed class WorldClockWidget : Widget
{
    private const int Row = 44, Most = 5;
    private const string Usual = "New York\nLondon\nTokyo";

    internal static readonly (string City, string Zone)[] Cities =
    {
        ("New York", "America/New_York"), ("Los Angeles", "America/Los_Angeles"), ("Chicago", "America/Chicago"), ("Toronto", "America/Toronto"), ("Mexico City", "America/Mexico_City"),
        ("São Paulo", "America/Sao_Paulo"), ("London", "Europe/London"), ("Paris", "Europe/Paris"), ("Berlin", "Europe/Berlin"), ("Madrid", "Europe/Madrid"), ("Rome", "Europe/Rome"),
        ("Athens", "Europe/Athens"), ("Istanbul", "Europe/Istanbul"), ("Jerusalem", "Asia/Jerusalem"), ("Dubai", "Asia/Dubai"), ("Delhi", "Asia/Kolkata"), ("Bangkok", "Asia/Bangkok"),
        ("Singapore", "Asia/Singapore"), ("Hong Kong", "Asia/Hong_Kong"), ("Tokyo", "Asia/Tokyo"), ("Seoul", "Asia/Seoul"), ("Sydney", "Australia/Sydney"),
    };

    public override string Id => "world";
    public override string Name => Lang.T("World clock");
    public override string About => Lang.T("The time in other cities");
    public override int Width => 300;
    public override int Height => 44 + Math.Max(1, Chosen().Count) * Row;
    public override bool EveryMinute => true;
    public override Field[] Fields => new[] { new Field("cities", Lang.T("Cities (up to 5)"), FieldKind.Choices, "", Cities.Select(c => c.City).ToArray(), Usual) };

    private List<(string City, string Zone)> Chosen()
    {
        var names = SettingLines("cities", Usual);
        return Cities.Where(c => names.Contains(c.City)).Take(Most).ToList();
    }

    public override void Draw(Canvas c)
    {
        float y = c.Header(Name);
        foreach (var (city, id) in Chosen())
        {
            if (!TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone)) continue;
            var there = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone);
            int days = (there.Date - DateTime.Today).Days;
            c.Say(Lang.T(city), c.F(20), Canvas.Text, c.R.Right, y + c.S(4), c.S(190));
            c.SayEnd(Canvas.Time(there), c.F(26, "Segoe UI Light"), days == 0 ? Canvas.Text : Canvas.Muted, c.R.Left, y - c.S(2), c.S(90));
            if (days != 0) c.SayEnd(days > 0 ? "+1" : "-1", c.F(14), Cfg.Accent, c.R.Left + c.S(82), y + c.S(9), c.S(30));
            y += c.S(Row);
        }
    }
}
