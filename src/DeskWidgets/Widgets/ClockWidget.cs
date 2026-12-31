using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace DeskWidgets;

/// <summary>Time and date. Optionally the Hebrew date and Shabbat times ("shabbat" under "show").</summary>
internal sealed class ClockWidget : Widget
{
    private sealed record Shabbat(string Parasha, DateTime? Candles, DateTime? Havdalah, string Holiday);
    private static readonly CultureInfo HebrewCalendar = MakeHebrewCulture();
    private volatile Shabbat? _shabbat;

    public override string Id => "clock";
    public override string Name => Lang.T("Clock");
    public override string About => Lang.T("Time and date");
    public override int Width => 450;
    public override int Height => Cfg.Shabbat ? 420 : 290;
    public override bool EveryMinute => true;

    public override IEnumerable<Job> Jobs() { if (Cfg.Shabbat) yield return new("shabbat", TimeSpan.FromHours(6), Fetch); }

    public override void Draw(Canvas c)
    {
        var now = DateTime.Now;
        float y = c.R.Top - c.S(16), size = 168;
        string time = Canvas.Time(now);
        while (size > 90 && c.G.MeasureString(time, c.F(size, "Segoe UI Light")).Width > c.R.Width + c.S(22)) size -= 6; // When the font is missing, another is wider.
        var face = c.F(size, "Segoe UI Light");
        // Large text comes with a wide empty margin: move it out, so the digits line up with the lines below.
        float side = Math.Clamp((c.G.MeasureString(time, face).Width - c.G.MeasureString(time, face, PointF.Empty, StringFormat.GenericTypographic).Width) / 2, 0, c.S(22));
        c.Say(time, face, Canvas.Text, c.R.Right + side, y, c.R.Width + side);
        y += c.S(226);
        c.Say(now.ToString(Lang.Code == "he" ? "dddd, d בMMMM yyyy" : "dddd, MMMM d, yyyy", Lang.Culture), c.F(28), Canvas.Text, c.R.Right, y, c.R.Width);
        if (!Cfg.Shabbat) return;
        y += c.S(42);
        c.Say(now.ToString("d בMMMM yyyy", HebrewCalendar), c.F(22), Canvas.Muted, c.R.Right, y, c.R.Width);
        y += c.S(50);
        if (_shabbat is not { } sh) return;
        if (sh.Parasha.Length > 0) { c.Say(sh.Parasha, c.F(19), Canvas.Text, c.R.Right, y, c.R.Width); y += c.S(30); }
        var times = new List<string>();
        if (sh.Candles is { } a) times.Add(Lang.T("Candles {0}", Canvas.Time(a)));
        if (sh.Havdalah is { } b) times.Add(Lang.T("Havdalah {0}", Canvas.Time(b)));
        if (times.Count > 0) { c.Say(string.Join("  ·  ", times), c.F(19), Canvas.Muted, c.R.Right, y, c.R.Width); y += c.S(30); }
        if (sh.Holiday.Length > 0) c.Say(sh.Holiday, c.F(19), Canvas.Muted, c.R.Right, y, c.R.Width);
    }

    private async Task Fetch(CancellationToken ct)
    {
        await Host.Web.Locate(ct).ConfigureAwait(false);
        if (!TimeZoneInfo.TryConvertWindowsIdToIanaId(TimeZoneInfo.Local.Id, out string? tz)) tz = TimeZoneInfo.Local.Id;
        // The weekly Torah portion can differ between Israel and abroad; i=on selects the Israeli schedule.
        string israel = tz == "Asia/Jerusalem" ? "&i=on" : "", text = Lang.Code == "he" ? "hebrew" : "title";
        using var doc = await Host.Web.Json($"https://www.hebcal.com/shabbat?cfg=json&M=on{israel}&latitude={Host.Web.LatText}&longitude={Host.Web.LonText}&tzid={Uri.EscapeDataString(tz)}", ct).ConfigureAwait(false);
        string parasha = "", holiday = ""; DateTime? candles = null, havdalah = null;
        foreach (var it in doc.RootElement.GetProperty("items").EnumerateArray())
        {
            string kind = Config.Str(it, "category");
            DateTime? when = DateTimeOffset.TryParse(Config.Str(it, "date"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.DateTime : null;
            if (kind == "parashat") parasha = Config.Str(it, text);
            else if (kind == "holiday" && holiday.Length == 0) holiday = Config.Str(it, text);
            else if (kind == "candles") candles ??= when;
            else if (kind == "havdalah") havdalah ??= when;
        }
        _shabbat = new Shabbat(parasha, candles, havdalah, holiday);
    }

    private static CultureInfo MakeHebrewCulture()
    {
        var c = (CultureInfo)new CultureInfo("he-IL").Clone();
        c.DateTimeFormat.Calendar = new HebrewCalendar();
        return c;
    }

    public override void Demo() => _shabbat = new Shabbat(Lang.T("Weekly portion"), DateTime.Today.AddHours(16.3), DateTime.Today.AddDays(1).AddHours(17.4), "");
}
