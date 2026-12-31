using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace DeskWidgets;

/// <summary>Current weather and the next four days, from Open-Meteo.</summary>
internal sealed class WeatherWidget : Widget
{
    private sealed record Day(DateTime Date, int Code, double Max, double Min, int Rain);
    private sealed record Data(string Place, double Temp, double Feels, int Code, bool IsDay, int Humidity, double Wind, DateTime Sunrise, DateTime Sunset, List<Day> Days);
    private volatile Data? _data;

    public override string Id => "weather";
    public override string Name => Lang.T("Weather");
    public override string About => Lang.T("Now and the next four days");
    public override int Width => 370;
    public override int Height => 410;

    public override IEnumerable<Job> Jobs() { yield return new("weather", TimeSpan.FromMinutes(30), Fetch); }

    public override void Draw(Canvas c)
    {
        var w = _data;
        var r = c.R;
        float y = c.Header(w?.Place is { Length: > 0 } place ? place : Name);
        if (w == null) { c.Loading(y); return; }

        float icon = c.S(70);
        DrawIcon(c, w.Code, w.IsDay, new RectangleF(r.Right - icon, y + c.S(6), icon, icon), Canvas.Text);
        c.Say(Degrees(w.Temp), c.F(70, "Segoe UI Light"), Canvas.Text, r.Right - icon - c.S(16), y - c.S(10), r.Width - icon - c.S(16));
        y += c.S(98);
        c.Say(Lang.T(Describe(w.Code)), c.F(22), Canvas.Text, r.Right, y, r.Width);
        y += c.S(36);
        c.Say(Lang.T("Feels {0}  ·  Humidity {1}%  ·  Wind {2} km/h", Degrees(w.Feels), w.Humidity, Math.Round(w.Wind)), c.F(17), Canvas.Muted, r.Right, y, r.Width);
        y += c.S(28);
        c.Say(Lang.T("Sunrise {0}  ·  Sunset {1}", Canvas.Time(w.Sunrise), Canvas.Time(w.Sunset)), c.F(17), Canvas.Muted, r.Right, y, r.Width);
        y += c.S(44);

        for (int i = 1; i < w.Days.Count; i++)
        {
            var d = w.Days[i];
            c.Say(i == 1 ? Lang.T("Tomorrow") : d.Date.ToString("dddd", Lang.Culture), c.F(19), Canvas.Text, r.Right, y, c.S(140));
            float small = c.S(24);
            DrawIcon(c, d.Code, true, new RectangleF(r.Left + c.S(190), y + c.S(1), small, small), Canvas.Muted);
            if (d.Rain >= 20) c.SayEnd(d.Rain + "%", c.F(15), Cfg.Accent, r.Left + c.S(130), y + c.S(3), c.S(56));
            c.SayEnd(Degrees(d.Max), c.F(19), Canvas.Text, r.Left + c.S(62), y, c.S(60));
            c.SayEnd(Degrees(d.Min), c.F(19), Canvas.Muted, r.Left, y, c.S(60));
            y += c.S(36);
        }
    }

    private static string Degrees(double t) => Math.Round(t).ToString("0", CultureInfo.InvariantCulture) + "°";

    private async Task Fetch(CancellationToken ct)
    {
        await Host.Web.Locate(ct).ConfigureAwait(false);
        using var doc = await Host.Web.Json($"https://api.open-meteo.com/v1/forecast?latitude={Host.Web.LatText}&longitude={Host.Web.LonText}&timezone=auto&forecast_days=5" +
            "&current=temperature_2m,apparent_temperature,relative_humidity_2m,wind_speed_10m,weather_code,is_day" +
            "&daily=weather_code,temperature_2m_max,temperature_2m_min,sunrise,sunset,precipitation_probability_max", ct).ConfigureAwait(false);
        JsonElement now = doc.RootElement.GetProperty("current"), d = doc.RootElement.GetProperty("daily");
        DateTime At(string name, int i) => DateTime.Parse(d.GetProperty(name)[i].GetString()!, CultureInfo.InvariantCulture);
        var days = new List<Day>();
        for (int i = 0; i < d.GetProperty("time").GetArrayLength(); i++)
        {
            var rain = d.GetProperty("precipitation_probability_max")[i];
            days.Add(new Day(At("time", i), d.GetProperty("weather_code")[i].GetInt32(), d.GetProperty("temperature_2m_max")[i].GetDouble(),
                d.GetProperty("temperature_2m_min")[i].GetDouble(), rain.ValueKind == JsonValueKind.Number ? rain.GetInt32() : 0));
        }
        _data = new Data(Host.Web.Place, now.GetProperty("temperature_2m").GetDouble(), now.GetProperty("apparent_temperature").GetDouble(), now.GetProperty("weather_code").GetInt32(),
            now.GetProperty("is_day").GetInt32() == 1, (int)now.GetProperty("relative_humidity_2m").GetDouble(), now.GetProperty("wind_speed_10m").GetDouble(), At("sunrise", 0), At("sunset", 0), days);
    }

    internal static string Describe(int code) => code switch
    {
        0 => "Clear", 1 => "Mostly clear", 2 => "Partly cloudy", 3 => "Cloudy", 45 or 48 => "Fog",
        51 or 53 or 55 => "Drizzle", 56 or 57 => "Freezing drizzle", 61 => "Light rain", 63 => "Rain", 65 => "Heavy rain",
        66 or 67 => "Freezing rain", 71 or 73 or 75 or 77 => "Snow", 80 => "Light showers", 81 => "Showers", 82 => "Heavy showers",
        85 or 86 => "Snow showers", 95 => "Thunderstorm", 96 or 99 => "Thunderstorm with hail", _ => "",
    };

    /// <summary>Line icons drawn in code, so they need no image files and match the text colour.</summary>
    private static void DrawIcon(Canvas c, int code, bool day, RectangleF box, Color color)
    {
        box = c.Mirror(box);
        var g = c.G;
        float x = box.X, y = box.Y, s = box.Width;
        using var pen = new Pen(color, Math.Max(1.2f, s * 0.06f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        bool clear = code <= 1, partly = code == 2, fog = code is 45 or 48, storm = code >= 95;
        bool rain = code is (>= 51 and <= 67) or (>= 80 and <= 82), snow = code is (>= 71 and <= 77) or 85 or 86;

        if (clear) { Celestial(g, pen, x + s * 0.5f, y + s * 0.5f, s * 0.22f, day); return; }
        float cy = y + s * (rain || snow || storm ? 0.42f : 0.55f);
        using (var cloud = new GraphicsPath())
        {
            cloud.StartFigure();
            cloud.AddArc(x + s * 0.10f, cy - s * 0.10f, s * 0.26f, s * 0.26f, 90, 180);
            cloud.AddArc(x + s * 0.26f, cy - s * 0.26f, s * 0.34f, s * 0.34f, 180, 170);
            cloud.AddArc(x + s * 0.60f, cy - s * 0.10f, s * 0.26f, s * 0.26f, 270, 180);
            cloud.CloseFigure();
            if (partly)
            {
                // Behind the cloud: drawn only outside it, because the background may have a pattern.
                var state = g.Save();
                g.SetClip(cloud, CombineMode.Exclude);
                Celestial(g, pen, x + s * 0.68f, y + s * 0.32f, s * 0.14f, day);
                g.Restore(state);
            }
            g.DrawPath(pen, cloud);
        }

        float by = cy + s * 0.26f;
        if (rain)
            for (int i = 0; i < 3; i++) g.DrawLine(pen, x + s * (0.30f + i * 0.2f), by, x + s * (0.26f + i * 0.2f), by + s * 0.16f);
        else if (snow)
            for (int i = 0; i < 3; i++) g.DrawEllipse(pen, x + s * (0.28f + i * 0.2f), by + s * 0.04f, s * 0.04f, s * 0.04f);
        else if (storm)
            g.DrawLines(pen, new[] { new PointF(x + s * 0.54f, by - s * 0.04f), new PointF(x + s * 0.42f, by + s * 0.13f), new PointF(x + s * 0.56f, by + s * 0.13f), new PointF(x + s * 0.44f, by + s * 0.30f) });
        else if (fog)
            for (int i = 0; i < 2; i++) g.DrawLine(pen, x + s * 0.2f, by + i * s * 0.11f - s * 0.05f, x + s * 0.8f, by + i * s * 0.11f - s * 0.05f);
    }

    private static void Celestial(Graphics g, Pen pen, float cx, float cy, float rad, bool day)
    {
        if (day)
        {
            g.DrawEllipse(pen, cx - rad, cy - rad, rad * 2, rad * 2);
            for (int i = 0; i < 8; i++)
            {
                double a = i * Math.PI / 4;
                g.DrawLine(pen, cx + (float)Math.Cos(a) * rad * 1.45f, cy + (float)Math.Sin(a) * rad * 1.45f, cx + (float)Math.Cos(a) * rad * 1.95f, cy + (float)Math.Sin(a) * rad * 1.95f);
            }
            return;
        }
        using var moon = new GraphicsPath();
        moon.AddArc(cx - rad, cy - rad, rad * 2, rad * 2, -60, 280);
        moon.AddArc(cx - rad * 0.55f, cy - rad * 1.15f, rad * 1.7f, rad * 1.7f, 130, -190);
        moon.CloseFigure();
        g.DrawPath(pen, moon);
    }

    public override void Demo()
    {
        var t = DateTime.Today;
        _data = new Data(Lang.T("Your city"), 19, 18, 2, true, 58, 11, t.AddHours(6.6), t.AddHours(16.8), new()
        { new(t, 2, 21, 12, 0), new(t.AddDays(1), 0, 22, 12, 0), new(t.AddDays(2), 3, 20, 13, 10), new(t.AddDays(3), 61, 17, 11, 70), new(t.AddDays(4), 1, 18, 10, 20) });
    }
}
