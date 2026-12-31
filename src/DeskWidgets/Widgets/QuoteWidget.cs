using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;

namespace DeskWidgets;

/// <summary>One sentence a day, the same all day. The built-in ones are English in every language.
/// A quotes.txt with one sentence per line replaces them.</summary>
internal sealed class QuoteWidget : Widget
{
    private static readonly string CustomPath = Path.Combine(Config.Dir, "quotes.txt");
    private static readonly string[] BuiltIn =
    {
        "Start small. Start now.", "One step today is enough.", "Progress, not perfection.", "Finish one thing before starting the next.",
        "Hard now, easy later.", "A short break is part of the work.", "Make it work, then make it better.", "Ask. It is faster than guessing.",
        "What gets written down gets done.", "Slow is fine. Stopping is optional.", "Today's draft beats tomorrow's masterpiece.", "Practice makes it feel easy.",
        "Do the difficult part first.", "Small habits, big results.",
    };
    private DateTime _day;
    private string _today = "";

    public override string Id => "quote";
    public override string Name => Lang.T("Sentence of the day");
    public override string About => Lang.T("One line a day");
    public override bool Strip => true;
    public override int Width => 1000;
    public override int Height => 76;

    private string Today()
    {
        if (_day == DateTime.Today) return _today;
        _day = DateTime.Today;
        var list = BuiltIn;
        try
        {
            if (File.Exists(CustomPath) && File.ReadAllLines(CustomPath).Where(l => !string.IsNullOrWhiteSpace(l)).ToArray() is { Length: > 0 } own) list = own;
        }
        catch (IOException ex) { Log.Write("quotes: " + ex.Message); }
        // Days since a fixed date: walks the whole list before repeating, also across new years.
        int day = (_day - new DateTime(2024, 1, 1)).Days;
        return _today = list[(day % list.Length + list.Length) % list.Length].Trim();
    }

    /// <summary>The direction of the sentence itself, not of the app: its first letter decides.</summary>
    internal static bool IsRtl(string text) => text.FirstOrDefault(char.IsLetter) is >= '\u0590' and <= '\u08FF';

    public override void OnUserRefresh() => _day = default;

    public override void Draw(Canvas c)
    {
        string text = Today();
        var r = c.R;
        // Sized by the strip, not by the columns above. Shrinks a long sentence instead of cutting it.
        float size = r.Height * 0.62f / c.S(1), width;
        Font font;
        do { font = c.F(size, Cfg.QuoteFont); width = c.G.MeasureString(text, font).Width; size *= 0.94f; }
        while (width > r.Width && size * c.S(1) > r.Height * 0.28f);

        float x = r.Left + Math.Max(0, (r.Width - width) / 2), span = Math.Min(width, r.Width);
        bool rtl = IsRtl(text);
        using var format = new StringFormat(StringFormatFlags.NoWrap | (rtl ? StringFormatFlags.DirectionRightToLeft : 0)) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisWord };
        Color white = Color.FromArgb(0xE3, 0xEC, 0xF6);
        // From the accent colour, where reading starts, to a soft white.
        using var brush = new LinearGradientBrush(new RectangleF(x - 1, r.Top, span + 2, r.Height), rtl ? white : Cfg.Accent, rtl ? Cfg.Accent : white, LinearGradientMode.Horizontal);
        c.G.DrawString(text, font, brush, r, format);
    }
}
