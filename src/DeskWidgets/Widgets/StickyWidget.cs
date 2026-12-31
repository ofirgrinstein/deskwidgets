using System;
using System.Drawing;

namespace DeskWidgets;

/// <summary>A coloured note with free text.</summary>
internal sealed class StickyWidget : Widget
{
    public StickyWidget(string id) => Id = id;

    public override string Id { get; }
    public override string Name => Setting("title", Lang.T("Sticky note"));
    public override string About => Lang.T("Free text on a coloured note");
    public override int Width => 300;
    public override int Height => 220;
    public override Field[] Fields => new[] { new Field("title", Lang.T("Title"), FieldKind.Text, Lang.T("Optional")), new Field("text", Lang.T("Text"), FieldKind.Lines, Lang.T("Remember to smile")) };

    public override void Draw(Canvas c)
    {
        using (var path = Canvas.Rounded(c.R, c.S(16)))
        using (var fill = new SolidBrush(Color.FromArgb(0xF6, 0xD9, 0x7A))) c.G.FillPath(fill, path);
        Color ink = Color.FromArgb(0x3A, 0x2E, 0x0C);
        float pad = c.S(18), y = c.R.Top + pad, width = c.R.Width - pad * 2;
        if (Setting("title") is { Length: > 0 } title) { c.Say(title, c.F(20, "Segoe UI", FontStyle.Bold), ink, c.R.Right - pad, y, width); y += c.S(34); }
        var font = c.F(19);
        float bottom = c.R.Bottom - pad + 1;
        foreach (var line in SettingLines("text"))
        {
            int room = (int)((bottom - y) / font.GetHeight(c.G)), lines = room < 1 ? 0 : c.LinesOf(line, font, width, room);
            if (lines == 0) break;
            c.Say(line, font, ink, c.R.Right - pad, y, width, lines);
            y += font.GetHeight(c.G) * lines + c.S(2);
        }
    }

    public override void Demo() => DemoSettings(("title", Lang.T("Shopping")), ("text", Lang.T("Milk") + "\n" + Lang.T("Bread") + "\n" + Lang.T("Coffee")));
}
