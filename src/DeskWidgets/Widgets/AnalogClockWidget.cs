using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DeskWidgets;

/// <summary>A round clock without a second hand, so it wakes only once a minute.</summary>
internal sealed class AnalogClockWidget : Widget
{
    public override string Id => "analog";
    public override string Name => Lang.T("Round clock");
    public override string About => Lang.T("A classic clock face");
    public override int Width => 280;
    public override int Height => 280;
    public override bool EveryMinute => true;

    public override void Draw(Canvas c)
    {
        var now = DateTime.Now;
        float radius = Math.Min(c.R.Width, c.R.Height) / 2f - c.S(4);
        var center = new PointF(c.R.Left + c.R.Width / 2f, c.R.Top + c.R.Height / 2f);
        PointF At(double turn, float length) => new(center.X + (float)Math.Sin(turn * 2 * Math.PI) * length, center.Y - (float)Math.Cos(turn * 2 * Math.PI) * length);

        using (var ring = new Pen(Canvas.Faint, Math.Max(1.5f, c.S(2)))) c.G.DrawEllipse(ring, center.X - radius, center.Y - radius, radius * 2, radius * 2);
        for (int i = 0; i < 12; i++)
        {
            bool quarter = i % 3 == 0;
            using var mark = Hand(quarter ? Canvas.Text : Canvas.Muted, c.S(quarter ? 4 : 2));
            c.G.DrawLine(mark, At(i / 12.0, radius - c.S(quarter ? 24 : 18)), At(i / 12.0, radius - c.S(12)));
        }
        using (var hour = Hand(Canvas.Text, c.S(8))) c.G.DrawLine(hour, center, At((now.Hour % 12 + now.Minute / 60.0) / 12, radius * 0.5f));
        using (var minute = Hand(Cfg.Accent, c.S(5))) c.G.DrawLine(minute, center, At(now.Minute / 60.0, radius * 0.76f));
        c.Dot(Canvas.Text, center.X - c.S(7), center.Y - c.S(7), c.S(14));
    }

    private static Pen Hand(Color color, float width) => new(color, Math.Max(1.2f, width)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
}
