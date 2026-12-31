using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;

namespace DeskWidgets;

/// <summary>Shortcut buttons, and the optional maintenance button with its last report.</summary>
internal sealed class ToolsWidget : Widget
{
    private const int Step = 50, MaintenanceHeight = 146;
    private static readonly (string Label, Command Command, Color Color)[] Actions =
    {
        ("+  New task", Command.NewTask, Color.FromArgb(0x7A, 0x52, 0x14)),
        ("+  New calendar event", Command.NewEvent, Color.FromArgb(0x1E, 0x4D, 0x86)),
        ("Arrange widgets", Command.Arrange, Color.FromArgb(0x4A, 0x3A, 0x78)),
        ("Connect services", Command.Connect, Color.FromArgb(0x1C, 0x63, 0x55)),
        ("Swap screens", Command.SwapScreens, Color.FromArgb(0x2C, 0x3A, 0x52)),
    };

    /// <summary>Set by the app, on the UI thread.</summary>
    public MaintenanceResult? Result;
    public bool Running;

    public override string Id => "tools";
    public override string Name => Lang.T("Shortcuts");
    public override string About => Lang.T("Buttons for common actions");
    public override int Width => 300;
    public override int Height => (Cfg.Maintenance ? MaintenanceHeight : 0) + Actions.Length * Step;

    private static Rectangle Place(Canvas c, float top, float height) => Rectangle.Round(new RectangleF(c.R.Left, c.R.Top + c.S(top), c.R.Width, c.S(height)));
    private Rectangle ActionRect(Canvas c, int i) => Place(c, (Cfg.Maintenance ? MaintenanceHeight : 0) + i * Step, Step - 10);

    public override IEnumerable<Hotspot> Buttons(Canvas c)
    {
        if (Cfg.Maintenance) yield return new Hotspot(Place(c, 0, 50), () => Host.Do(Command.Maintain));
        for (int i = 0; i < Actions.Length; i++) { var command = Actions[i].Command; yield return new Hotspot(ActionRect(c, i), () => Host.Do(command)); }
    }

    public override void Draw(Canvas c)
    {
        for (int i = 0; i < Actions.Length; i++) c.Button(ActionRect(c, i), Lang.T(Actions[i].Label), 18, Actions[i].Color, null);
        if (!Cfg.Maintenance) return;

        c.Button(Place(c, 0, 50), Lang.T(Running ? "Cleaning up…" : "Computer maintenance"), 20, Color.FromArgb(Running ? 90 : 34, Cfg.Accent), Cfg.Accent);
        if (Running) return;
        float y = c.R.Top + c.S(60);
        var lines = new List<string>();
        if (Result is not { } m) lines.Add(Lang.T("Deletes old temporary files"));
        else
        {
            lines.Add(Canvas.DayLabel(m.When) + " " + Canvas.Time(m.When) + "  ·  " + (m.Freed > 0 ? Lang.T("freed {0}", Size(m.Freed)) : Lang.T("nothing old to delete")));
            lines.AddRange(m.Notes);
        }
        for (int i = 0; i < lines.Count && i < 3; i++) { c.Say(lines[i], c.F(15), i == 0 ? Canvas.Muted : Canvas.Text, c.R.Right, y, c.R.Width); y += c.S(24); }
    }

    private static string Size(long bytes) => bytes >= 1L << 30 ? (bytes / 1073741824.0).ToString("0.0", CultureInfo.InvariantCulture) + " GB" : (bytes / 1048576.0).ToString("0", CultureInfo.InvariantCulture) + " MB";

    public override void Demo() => Result = null;
}
