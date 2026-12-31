using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace DeskWidgets;

/// <summary>Which widgets are on which screen, and in what order. Saved in layout.json as lists of widget ids.</summary>
internal static class Layout
{
    public const int MaxScreens = 4;
    public static readonly string FilePath = Path.Combine(Config.Dir, "layout.json");

    public static readonly string[][] Default =
    {
        new[] { "clock", "weather", "calendar", "tasks", "quote" },
        new[] { "news", "ai", "currency", "notes", "system", "tools" },
    };

    public static List<List<string>> Load()
    {
        try
        {
            if (File.Exists(FilePath)) return Parse(File.ReadAllText(FilePath));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { Log.Write("layout: " + ex.Message); }
        return Default.Select(s => s.ToList()).ToList();
    }

    internal static List<List<string>> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json, Config.Relaxed);
        var screens = new List<List<string>>();
        var seen = new HashSet<string>(); // A widget has one place: a repeated id is ignored.
        if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("screens", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var s in list.EnumerateArray().Take(MaxScreens))
                screens.Add(s.ValueKind != JsonValueKind.Array ? new() : s.EnumerateArray()
                    .Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!).Where(seen.Add).ToList());
        return screens;
    }

    public static void Save(List<List<string>> screens)
    {
        Directory.CreateDirectory(Config.Dir);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(new Dictionary<string, List<List<string>>> { ["screens"] = screens }, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    }

    /// <summary>One list per connected monitor. Screens that are not connected move to the last monitor, so nothing is lost.</summary>
    public static List<List<string>> ForMonitors(List<List<string>> screens, int monitors)
    {
        var result = new List<List<string>>();
        for (int i = 0; i < monitors; i++) result.Add(i < screens.Count ? new(screens[i]) : new());
        for (int i = monitors; i < screens.Count; i++) result[monitors - 1].AddRange(screens[i]);
        return result;
    }
}

/// <summary>Places widgets: small neighbours share a column, columns fill a row, rows wrap.</summary>
internal static class Flow
{
    public const int ColumnHeight = 740, ColumnGap = 45, StackGap = 24, RowGap = 40;

    public sealed class Column { public readonly List<int> Items = new(); public int Width, Height; }

    public static List<List<Column>> Rows(IReadOnlyList<(int width, int height)> sizes, float available)
    {
        var columns = new List<Column>();
        for (int i = 0; i < sizes.Count; i++)
        {
            var (w, h) = sizes[i];
            var last = columns.Count > 0 ? columns[^1] : null;
            if (last == null || last.Height + StackGap + h > ColumnHeight) { columns.Add(last = new Column()); last.Height = h; }
            else last.Height += StackGap + h;
            last.Items.Add(i);
            last.Width = Math.Max(last.Width, w);
        }
        var rows = new List<List<Column>>();
        float used = 0;
        foreach (var c in columns)
        {
            if (rows.Count == 0 || used + ColumnGap + c.Width > available) { rows.Add(new()); used = c.Width; }
            else used += ColumnGap + c.Width;
            rows[^1].Add(c);
        }
        return rows;
    }

    public static int WidthOf(List<Column> row) => row.Sum(c => c.Width) + (row.Count - 1) * ColumnGap;
    public static int HeightOf(List<Column> row) => row.Max(c => c.Height);
}
