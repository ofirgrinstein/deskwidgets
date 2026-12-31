using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;

namespace DeskWidgets;

/// <summary>Draws a screen to a file. Clicks and commands do nothing here.</summary>
internal sealed class Preview : IHost
{
    public Config Config { get; }
    public Web Web { get; }
    public Preview(Config cfg) { Config = cfg; Web = new Web(() => cfg); }
    public void Do(Command command) { }
    public void Redraw(Widget widget) { }

    /// <summary>Made-up data with the built-in settings and layout.</summary>
    public static void Save(string path, Size size, float scale, int screen, string language)
    {
        var cfg = new Config();
        cfg.Read(language == "he" ? DefaultConfig.He : DefaultConfig.En);
        cfg.Currency = language == "he" ? "ILS" : "CAD";
        cfg.ClaudeUsage = cfg.CodexUsage = true;
        Lang.Set(language);
        var all = WidgetCatalog.Create(new Preview(cfg));
        foreach (var w in all) w.Demo();
        var ids = Layout.Default[Math.Clamp(screen, 0, Layout.Default.Length - 1)];
        Draw(path, size, scale, cfg, ids.Select(id => all.Find(w => w.Id == id)!).ToList());
    }

    public static void Draw(string path, Size size, float scale, Config cfg, List<Widget> widgets)
    {
        using var bmp = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
        using (var r = new Renderer(size, new Rectangle(0, 0, size.Width, size.Height - (int)(48 * scale)), scale, cfg, widgets, 1f, 0))
            r.Paint(g, new Rectangle(Point.Empty, size));
        bmp.Save(path, ImageFormat.Png);
    }
}
