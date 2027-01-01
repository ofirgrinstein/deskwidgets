using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace DeskWidgets;

/// <summary>
/// One widget on a screen. X, Y and Width are in units at 100% scale from the corner of the usable screen area, and
/// matter only on a screen that was arranged by hand. Scale is the widget's own size.
/// </summary>
internal sealed record Placement(string Id, float Scale = 1, float X = 0, float Y = 0, float Width = 0);

/// <summary>The widgets of one screen: in order and placed by the app (Auto), or exactly where the user put them.</summary>
internal sealed class ScreenLayout
{
    public bool Auto = true;
    /// <summary>Screen size the positions were made for. On another size they are adapted in proportion.</summary>
    public SizeF Size;
    public List<Placement> Items = new();

    public ScreenLayout() { }
    public ScreenLayout(params string[] ids) { Items = ids.Select(id => new Placement(id)).ToList(); }
    public ScreenLayout Clone() => new() { Auto = Auto, Size = Size, Items = new(Items) };
}

/// <summary>Saved in layout.json.</summary>
internal static class Layout
{
    public const int MaxScreens = 4;
    public const float MinScale = 0.2f, MaxScale = 2.5f;
    public static readonly string FilePath = Path.Combine(Config.Dir, "layout.json");

    public static List<ScreenLayout> Default() => new()
    {
        new("clock", "weather", "calendar", "tasks", "quote"),
        new("news", "ai", "currency", "notes", "system", "tools"),
    };

    public static List<ScreenLayout> Load()
    {
        try { if (File.Exists(FilePath)) return Parse(File.ReadAllText(FilePath)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { Log.Write("layout: " + ex.Message); }
        return Default();
    }

    internal static List<ScreenLayout> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json, Config.Relaxed);
        var screens = new List<ScreenLayout>();
        var seen = new HashSet<string>(); // A widget has one place: a repeated id is ignored.
        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("screens", out var list) || list.ValueKind != JsonValueKind.Array) return screens;
        foreach (var s in list.EnumerateArray().Take(MaxScreens))
        {
            var screen = new ScreenLayout();
            screens.Add(screen);
            var items = s; // A plain list of ids is an automatic screen.
            if (s.ValueKind == JsonValueKind.Object)
            {
                screen.Size = new SizeF((float)Config.Num(s, "width", 0, 0, 20000), (float)Config.Num(s, "height", 0, 0, 20000));
                screen.Auto = screen.Size.Width < 1 || screen.Size.Height < 1;
                if (!s.TryGetProperty("widgets", out items)) continue;
            }
            if (items.ValueKind != JsonValueKind.Array) continue;
            foreach (var e in items.EnumerateArray())
            {
                string id = e.ValueKind == JsonValueKind.String ? e.GetString()! : Config.Str(e, "id");
                if (id.Length == 0 || !seen.Add(id)) continue;
                float N(string name, double fallback, double min, double max) => e.ValueKind == JsonValueKind.Object ? (float)Config.Num(e, name, fallback, min, max) : (float)fallback;
                screen.Items.Add(new Placement(id, N("scale", 1, MinScale, MaxScale), N("x", 0, 0, 20000), N("y", 0, 0, 20000), N("width", 0, 0, 20000)));
            }
        }
        return screens;
    }

    internal static string ToJson(IEnumerable<ScreenLayout> screens) => Config.Json(w =>
    {
        void Number(string name, float value) => w.WriteNumber(name, Math.Round(value, 2));
        w.WriteStartObject();
        w.WriteStartArray("screens");
        foreach (var s in screens)
        {
            w.WriteStartObject();
            if (!s.Auto) { Number("width", s.Size.Width); Number("height", s.Size.Height); }
            w.WriteStartArray("widgets");
            foreach (var i in s.Items)
            {
                w.WriteStartObject();
                w.WriteString("id", i.Id);
                Number("scale", i.Scale);
                if (!s.Auto) { Number("x", i.X); Number("y", i.Y); Number("width", i.Width); }
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteEndObject();
    });

    public static void Save(IEnumerable<ScreenLayout> screens)
    {
        Directory.CreateDirectory(Config.Dir);
        File.WriteAllText(FilePath, ToJson(screens));
    }

    /// <summary>
    /// One layout per connected monitor. Widgets of a screen that is not connected join the last monitor when it is
    /// arranged automatically. A screen arranged by hand is left as it is, and they wait for their screen.
    /// </summary>
    public static List<ScreenLayout> ForMonitors(List<ScreenLayout> screens, int monitors)
    {
        var result = new List<ScreenLayout>();
        for (int i = 0; i < monitors; i++) result.Add(i < screens.Count ? screens[i].Clone() : new());
        if (monitors > 0 && result[^1].Auto)
            for (int i = monitors; i < screens.Count; i++) result[^1].Items.AddRange(screens[i].Items.Select(p => new Placement(p.Id, p.Scale)));
        return result;
    }
}
