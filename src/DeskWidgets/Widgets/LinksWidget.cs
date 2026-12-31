using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace DeskWidgets;

/// <summary>Buttons that open sites, files or folders.</summary>
internal sealed class LinksWidget : Widget
{
    private const int Step = 50, Most = 8;
    public LinksWidget(string id) => Id = id;

    public override string Id { get; }
    public override string Name => Setting("title", Lang.T("Links"));
    public override string About => Lang.T("One click to your sites and folders");
    public override int Width => 280;
    public override int Height => 44 + Math.Max(1, Links().Count) * Step;
    public override Field[] Fields => new[]
    {
        new Field("title", Lang.T("Title"), FieldKind.Text, Lang.T("Links")),
        new Field("links", Lang.T("One on each line: name | address or folder"), FieldKind.Lines, "GitHub | https://github.com"),
    };

    private List<(string Name, string Target)> Links() => SettingLines("links").Select(l => l.Split('|', 2, StringSplitOptions.TrimEntries))
        .Where(p => p[^1].Length > 0).Select(p => (p[0].Length > 0 ? p[0] : p[^1], p[^1])).Take(Most).ToList();

    private static Rectangle Place(Canvas c, int i) => Rectangle.Round(new RectangleF(c.R.Left, c.R.Top + c.S(46 + i * Step), c.R.Width, c.S(Step - 10)));

    public override IEnumerable<Hotspot> Buttons(Canvas c)
    {
        int i = 0;
        foreach (var (_, target) in Links()) yield return new Hotspot(Place(c, i++), () => Host.Open(target));
    }

    public override void Draw(Canvas c)
    {
        float y = c.Header(Name);
        var links = Links();
        if (links.Count == 0) c.Say(Lang.T("No links yet"), c.F(20), Canvas.Muted, c.R.Right, y, c.R.Width);
        for (int i = 0; i < links.Count; i++) c.Button(Place(c, i), links[i].Name, 18, Color.FromArgb(34, Cfg.Accent), null);
    }

    public override void Demo() => DemoSettings(("links", "GitHub | x\n" + Lang.T("My courses") + " | x\n" + Lang.T("Downloads") + " | x"));
}
