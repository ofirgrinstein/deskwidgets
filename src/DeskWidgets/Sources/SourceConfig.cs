using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace DeskWidgets;

/// <summary>One connected service, as saved in sources.json. The link is private, like a password.</summary>
internal sealed class SourceConfig
{
    public string Type = "", Name = "", Url = "";
    /// <summary>For "ics": keep only events whose title contains this text.</summary>
    public string Match = "";
    /// <summary>Hours between requests; 0 uses the type's own default.</summary>
    public double Hours;
    /// <summary>When not empty, only these courses are shown. The code is matched against the feed's course tag.</summary>
    public readonly List<(string code, string name)> Courses = new();

    public void ReadCourses(JsonElement list)
    {
        if (list.ValueKind != JsonValueKind.Array) return;
        foreach (var e in list.EnumerateArray()) Courses.Add((Config.Str(e, "code"), Config.Str(e, "name")));
    }
}

/// <summary>Reads and writes sources.json.</summary>
internal static class SourceList
{
    public static readonly string FilePath = Path.Combine(Config.Dir, "sources.json");

    /// <summary>Everything connected.</summary>
    public static List<SourceConfig> Load()
    {
        var list = new List<SourceConfig>();
        try { if (File.Exists(FilePath)) list = Parse(File.ReadAllText(FilePath)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { Log.Write("sources: " + ex.Message); }
        return list;
    }

    internal static List<SourceConfig> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json, Config.Relaxed);
        var list = new List<SourceConfig>();
        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("sources", out var all) || all.ValueKind != JsonValueKind.Array) return list;
        foreach (var e in all.EnumerateArray())
        {
            if (e.ValueKind != JsonValueKind.Object) continue;
            var s = new SourceConfig { Type = Config.Str(e, "type").Trim().ToLowerInvariant(), Name = Config.Str(e, "name").Trim(), Url = Config.Str(e, "url").Trim(), Match = Config.Str(e, "match"), Hours = Config.Num(e, "hours", 0, 0.25, 168) };
            if (e.TryGetProperty("courses", out var courses)) s.ReadCourses(courses);
            if (s.Url.Length > 0) list.Add(s);
        }
        return list;
    }

    public static void Save(IEnumerable<SourceConfig> list)
    {
        Directory.CreateDirectory(Config.Dir);
        File.WriteAllText(FilePath, ToJson(list));
    }

    internal static string ToJson(IEnumerable<SourceConfig> list)
    {
        using var buffer = new MemoryStream();
        using (var w = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            w.WriteStartObject();
            w.WriteStartArray("sources");
            foreach (var s in list)
            {
                w.WriteStartObject();
                w.WriteString("type", s.Type); w.WriteString("name", s.Name); w.WriteString("url", s.Url);
                if (s.Match.Length > 0) w.WriteString("match", s.Match);
                if (s.Hours > 0) w.WriteNumber("hours", s.Hours);
                if (s.Courses.Count > 0)
                {
                    w.WriteStartArray("courses");
                    foreach (var (code, name) in s.Courses) { w.WriteStartObject(); w.WriteString("code", code); w.WriteString("name", name); w.WriteEndObject(); }
                    w.WriteEndArray();
                }
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
    }
}
