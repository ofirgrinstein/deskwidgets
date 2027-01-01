using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace DeskWidgets;

/// <summary>Answers from the settings windows of widgets, in widgets.json: { "countdown:1": { "title": "..." } }.</summary>
internal static class WidgetSettings
{
    public static readonly string FilePath = Path.Combine(Config.Dir, "widgets.json");
    private static readonly Dictionary<string, string> Nothing = new();
    private static volatile Dictionary<string, Dictionary<string, string>> _all = Load();

    private static Dictionary<string, Dictionary<string, string>> Load()
    {
        try { if (File.Exists(FilePath)) return Parse(File.ReadAllText(FilePath)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { Log.Write("widgets: " + ex.Message); }
        return new();
    }

    internal static Dictionary<string, Dictionary<string, string>> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json, Config.Relaxed);
        var all = new Dictionary<string, Dictionary<string, string>>();
        if (doc.RootElement.ValueKind == JsonValueKind.Object)
            foreach (var w in doc.RootElement.EnumerateObject())
                if (w.Value.ValueKind == JsonValueKind.Object)
                    all[w.Name] = w.Value.EnumerateObject().Where(v => v.Value.ValueKind == JsonValueKind.String).GroupBy(v => v.Name).ToDictionary(g => g.Key, g => g.Last().Value.GetString()!);
        return all;
    }

    public static void Reload() => _all = Load();
    public static IEnumerable<string> Ids() => _all.Keys;
    public static Dictionary<string, string> Get(string id) => _all.TryGetValue(id, out var v) ? v : Nothing;

    /// <summary>The current answers, to go back to with <see cref="Restore"/>. Every change makes a new copy.</summary>
    public static object Snapshot() => _all;
    public static void Restore(object snapshot) => _all = (Dictionary<string, Dictionary<string, string>>)snapshot;

    /// <summary>In memory only, until <see cref="Save"/>.</summary>
    public static void Set(string id, Dictionary<string, string>? values)
    {
        var copy = new Dictionary<string, Dictionary<string, string>>(_all);
        if (values == null) copy.Remove(id); else copy[id] = values;
        _all = copy;
    }

    public static string NewId(string kind)
    {
        for (int i = 1; ; i++) if (!_all.ContainsKey(kind + ":" + i)) return kind + ":" + i;
    }

    public static void Save()
    {
        if (_all.Count == 0 && !File.Exists(FilePath)) return;
        Directory.CreateDirectory(Config.Dir);
        File.WriteAllText(FilePath, ToJson(_all));
    }

    internal static string ToJson(Dictionary<string, Dictionary<string, string>> all) => Config.Json(w =>
    {
        w.WriteStartObject();
        foreach (var (id, values) in all)
        {
            w.WriteStartObject(id);
            foreach (var (key, value) in values) w.WriteString(key, value);
            w.WriteEndObject();
        }
        w.WriteEndObject();
    });
}
