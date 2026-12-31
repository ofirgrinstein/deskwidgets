using System;
using System.Globalization;

namespace DeskWidgets;

/// <summary>Days left until a date.</summary>
internal sealed class CountdownWidget : Widget
{
    public CountdownWidget(string id) => Id = id;

    public override string Id { get; }
    public override string Name => Setting("title", Lang.T("Countdown"));
    public override string About => Lang.T("Days left until an exam, a trip or a birthday");
    public override int Width => 320;
    public override int Height => 176;
    public override bool EveryMinute => true;
    public override Field[] Fields => new[] { new Field("title", Lang.T("What are you waiting for?"), FieldKind.Text, Lang.T("Holiday")), new Field("date", Lang.T("Date"), FieldKind.Date) };

    public override void Draw(Canvas c)
    {
        float y = c.Header(Name);
        if (!DateTime.TryParseExact(Setting("date"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) { c.Say(Lang.T("No date yet"), c.F(20), Canvas.Muted, c.R.Right, y, c.R.Width); return; }
        int days = (date - DateTime.Today).Days;
        if (days == 0) c.Say(Lang.T("Today!"), c.F(60, "Segoe UI Light"), Cfg.Accent, c.R.Right, y - c.S(8), c.R.Width);
        else
        {
            var big = c.F(72, "Segoe UI Light");
            string number = Math.Abs(days).ToString(CultureInfo.InvariantCulture);
            float width = c.G.MeasureString(number, big).Width + c.S(8);
            c.Say(number, big, days > 0 ? Canvas.Text : Canvas.Muted, c.R.Right, y - c.S(16), c.R.Width);
            c.Say(Lang.T(days > 0 ? "days left" : "days ago"), c.F(20), Canvas.Muted, c.R.Right - width, y + c.S(42), c.R.Width - width);
        }
        c.Say(date.ToString(Lang.Code == "he" ? "dddd, d בMMMM yyyy" : "dddd, MMMM d, yyyy", Lang.Culture), c.F(17), Canvas.Muted, c.R.Right, y + c.S(92), c.R.Width);
    }

    public override void Demo() => DemoSettings(("title", Lang.T("Holiday")), ("date", DateTime.Today.AddDays(24).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
}
