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
    public void Open(string target) { }

    /// <summary>Made-up data with the built-in settings. The third screen shows widgets that start out hidden.</summary>
    public static (Config Config, List<Widget> All, List<ScreenLayout> Screens) Demo(string language)
    {
        var cfg = new Config();
        cfg.Read(DefaultConfig.Text);
        cfg.Currency = language switch { "he" => "ILS", "zh" => "CNY", "hi" => "INR", "es" => "MXN", "ar" => "EGP", "fr" => "CHF", _ => "CAD" };
        cfg.ClaudeUsage = cfg.CodexUsage = true;
        Lang.Set(language);
        var host = new Preview(cfg);
        var all = WidgetCatalog.Create(host);
        foreach (var (kind, create) in WidgetCatalog.Templates) all.Add(create(kind + ":1"));
        foreach (var w in all) { w.Host = host; w.Demo(); }
        var screens = Layout.Default();
        screens.Add(new ScreenLayout("analog", "countdown:1", "sticky:1", "habits", "world", "links:1", "progress", "photo:1"));
        return (cfg, all, screens);
    }

    public static void Save(string path, Size size, float scale, int screen, string language, string background)
    {
        var (cfg, all, screens) = Demo(language);
        cfg.UseBackground(background, "");
        Draw(path, size, scale, cfg, all, screens[Math.Clamp(screen, 0, screens.Count - 1)]);
    }

    public static void Draw(string path, Size size, float scale, Config cfg, List<Widget> all, ScreenLayout layout)
    {
        using var picture = Picture(size, scale, cfg, all, layout, 90);
        picture.Save(path, ImageFormat.Png);
    }

    /// <param name="icons">Room at the left, in units, where desktop icons would be.</param>
    public static Bitmap Picture(Size size, float scale, Config cfg, List<Widget> all, ScreenLayout layout, float icons)
    {
        var work = new Rectangle(0, 0, size.Width, size.Height - (int)(48 * scale));
        var spots = Arranger.Place(layout, id => all.Find(w => w.Id == id) is { } w ? WidgetCatalog.ShapeOf(w) : null, new SizeF(work.Width / scale, work.Height / scale), Renderer.IconSpace((int)(icons * scale), scale, cfg), 1, Lang.Rtl);
        var picture = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(picture);
        using var r = new Renderer(size, work, scale, cfg, all, spots);
        r.Paint(g, new Rectangle(Point.Empty, size));
        return picture;
    }
}
