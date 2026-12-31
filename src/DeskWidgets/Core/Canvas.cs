using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace DeskWidgets;

/// <summary>
/// Drawing tools for one widget. Coordinates are written for a right-to-left screen: "right" is where reading starts.
/// In a left-to-right language everything drawn through this class is mirrored inside the widget, so widgets are
/// written once. Code that draws on <see cref="G"/> directly passes its rectangles through <see cref="Mirror"/>.
/// </summary>
internal sealed class Canvas
{
    public static readonly Color Text = Color.FromArgb(0xE8, 0xEC, 0xF2), Muted = Color.FromArgb(0x8D, 0x97, 0xA8), Faint = Color.FromArgb(0x38, 0x40, 0x4E),
        Good = Color.FromArgb(0x5F, 0xD3, 0xA0), Warn = Color.FromArgb(0xF2, 0xC1, 0x4E), Bad = Color.FromArgb(0xF2, 0x70, 0x6A);

    private readonly float _scale;
    private readonly FontCache _fonts;

    public Graphics G { get; }
    /// <summary>The widget's own area, in the monitor's pixels.</summary>
    public Rectangle R { get; }
    public Config Cfg { get; }

    /// <param name="g">Null when only positions are needed (<see cref="Widget.Buttons"/>).</param>
    public Canvas(Graphics? g, Rectangle r, float scale, Config cfg, FontCache fonts) { G = g!; R = r; _scale = scale; Cfg = cfg; _fonts = fonts; }

    /// <summary>Units to pixels.</summary>
    public float S(float v) => v * _scale;
    public Font F(float size, string family = "Segoe UI", FontStyle style = FontStyle.Regular) => _fonts.Get(family, S(size), style);

    public RectangleF Mirror(RectangleF r) => Lang.Rtl ? r : new RectangleF(R.Left + R.Right - r.Right, r.Y, r.Width, r.Height);
    public Rectangle Mirror(Rectangle r) => Lang.Rtl ? r : new Rectangle(R.Left + R.Right - r.Right, r.Y, r.Width, r.Height);

    private static bool HasHebrew(string s)
    {
        foreach (char ch in s) if (ch is >= '\u0590' and <= '\u06FF') return true; // Hebrew and Arabic.
        return false;
    }

    /// <summary>Each text keeps its own direction, so punctuation stays put, whichever side it is aligned to.</summary>
    private static StringFormat Format(string text, bool toRight, bool wrap)
    {
        bool rtl = HasHebrew(text);
        var flags = (wrap ? StringFormatFlags.LineLimit : StringFormatFlags.NoWrap) | (rtl ? StringFormatFlags.DirectionRightToLeft : 0);
        return new StringFormat(flags) { Trimming = StringTrimming.EllipsisWord, Alignment = rtl == toRight ? StringAlignment.Near : StringAlignment.Far };
    }

    /// <summary>Text at the side where reading starts.</summary>
    public void Say(string text, Font font, Color color, float right, float y, float width, int lines = 1) =>
        Put(text, font, color, new RectangleF(right - width, y, width, font.GetHeight(G) * lines + 1), Lang.Rtl, lines > 1);

    /// <summary>Text at the opposite side.</summary>
    public void SayEnd(string text, Font font, Color color, float left, float y, float width) =>
        Put(text, font, color, new RectangleF(left, y, width, font.GetHeight(G) + 1), !Lang.Rtl, false);

    private void Put(string text, Font font, Color color, RectangleF box, bool toRight, bool wrap)
    {
        using var format = Format(text, toRight, wrap);
        using var brush = new SolidBrush(color);
        G.DrawString(text, font, brush, Mirror(box), format);
    }

    public void SayCentered(string text, Font font, Color color, RectangleF box)
    {
        using var format = new StringFormat(StringFormatFlags.NoWrap | (HasHebrew(text) ? StringFormatFlags.DirectionRightToLeft : 0))
        { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisWord };
        using var brush = new SolidBrush(color);
        G.DrawString(text, font, brush, Mirror(box), format);
    }

    /// <summary>How many of the allowed lines a text takes, so a short one leaves no gap under it.</summary>
    public int LinesOf(string text, Font font, float width, int max = 2)
    {
        using var format = Format(text, Lang.Rtl, true);
        G.MeasureString(text, font, new SizeF(width, font.GetHeight(G) * max + 1), format, out _, out int lines);
        return Math.Clamp(lines, 1, max);
    }

    /// <summary>Heading with a hairline. Returns the y at which the content starts.</summary>
    public float Header(string title, float y)
    {
        Say(title, F(16, "Segoe UI", FontStyle.Bold), Cfg.Accent, R.Right, y, R.Width);
        float line = y + S(30);
        using var pen = new Pen(Faint, Math.Max(1f, S(1)));
        G.DrawLine(pen, R.Left, line, R.Right, line);
        return line + S(14);
    }
    public float Header(string title) => Header(title, R.Top);

    public void Loading(float y) => Say(Lang.T("Loading…"), F(20), Muted, R.Right, y, R.Width);

    /// <summary>A label with its value at the other side.</summary>
    public void Row(ref float y, string label, string value, bool quiet = false)
    {
        Say(label, F(quiet ? 15 : 18), Muted, R.Right, y, S(130));
        SayEnd(value, F(quiet ? 15 : 18), quiet ? Muted : Text, R.Left, y, R.Width - S(100));
        y += S(29);
    }

    /// <param name="color">Null for a gauge that warns when it is nearly full.</param>
    public void Bar(ref float y, double percent, Color? color = null)
    {
        float h = Math.Max(2, S(4)), w = (float)(R.Width * Math.Clamp(percent, 0, 100) / 100);
        using var track = new SolidBrush(Faint);
        using var fill = new SolidBrush(color ?? (percent >= 90 ? Bad : percent >= 75 ? Warn : Cfg.Accent));
        G.FillRectangle(track, R.Left, y, R.Width, h);
        G.FillRectangle(fill, Mirror(new RectangleF(R.Right - w, y, w, h)));
        y += S(16);
    }

    public void Dot(Color color, float x, float y, float size)
    {
        using var b = new SolidBrush(color);
        G.FillEllipse(b, Mirror(new RectangleF(x, y, size, size)));
    }

    /// <summary>Draws a button exactly where <paramref name="b"/> says: give it the same rectangle as the hotspot.</summary>
    public void Button(Rectangle b, string text, float size, Color? fill, Color? border)
    {
        using var path = Rounded(b, S(10));
        if (fill is { } f) { using var brush = new SolidBrush(f); G.FillPath(brush, path); }
        if (border is { } e) { using var pen = new Pen(e, Math.Max(1f, S(1.5f))); G.DrawPath(pen, path); }
        SayCentered(text, F(size), Text, Mirror((RectangleF)b)); // Mirrored twice: b is final already.
    }

    /// <summary>Soft light around a shape, from a few wide and faint outlines.</summary>
    public static void Glow(Graphics g, RectangleF r, float radius, float unit, Color color, float strength)
    {
        using var path = Rounded(r, radius);
        for (int i = 1; i <= 6; i++)
        {
            using var pen = new Pen(Color.FromArgb((int)Math.Clamp(strength * (1 - i / 8f), 0, 255), color), unit * i) { LineJoin = LineJoin.Round };
            g.DrawPath(pen, path);
        }
    }

    public static GraphicsPath Rounded(RectangleF b, float radius)
    {
        var path = new GraphicsPath();
        float d = radius * 2;
        path.AddArc(b.Left, b.Top, d, d, 180, 90);
        path.AddArc(b.Right - d, b.Top, d, d, 270, 90);
        path.AddArc(b.Right - d, b.Bottom - d, d, d, 0, 90);
        path.AddArc(b.Left, b.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static string DayLabel(DateTime d)
    {
        int diff = (d.Date - DateTime.Today).Days;
        if (diff == 0) return Lang.T("Today");
        if (diff == 1) return Lang.T("Tomorrow");
        return d.ToString("dddd", Lang.Culture) + " " + ShortDate(d);
    }

    public static string ShortDate(DateTime d) => Lang.Code == "en" ? d.ToString("MMM d", Lang.Culture) : d.ToString("d.M", CultureInfo.InvariantCulture);
    public static string Time(DateTime d) => d.ToString("HH:mm", CultureInfo.InvariantCulture);
}

internal sealed class FontCache : IDisposable
{
    private readonly Dictionary<(string, float, FontStyle), Font> _fonts = new();

    public Font Get(string family, float pixels, FontStyle style)
    {
        var key = (family, pixels, style);
        if (!_fonts.TryGetValue(key, out var f)) _fonts[key] = f = new Font(family, pixels, style, GraphicsUnit.Pixel);
        return f;
    }

    public void Dispose() { foreach (var f in _fonts.Values) f.Dispose(); _fonts.Clear(); }
}
