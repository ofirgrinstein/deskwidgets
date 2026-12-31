using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text.Json;

namespace DeskWidgets;

internal sealed record NewsSectionConfig(string Title, string Popular, List<(string name, string url)> Feeds, int Items);

/// <summary>
/// Settings from config.json, which people edit by hand. What the app itself writes lives in files of its own
/// (layout.json, sources.json), so the comments in config.json are never lost.
/// </summary>
internal sealed class Config
{
    /// <summary>DESKWIDGETS_HOME moves all files elsewhere, e.g. to try a build next to an installed copy.</summary>
    public static readonly string Dir = Environment.GetEnvironmentVariable("DESKWIDGETS_HOME") is { Length: > 0 } home
        ? home : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeskWidgets");
    public static readonly string ConfigPath = Path.Combine(Dir, "config.json");
    public static readonly string NotesPath = Path.Combine(Dir, "notes.txt");
    public static readonly string LogPath = Path.Combine(Dir, "log.txt");

    public static readonly JsonDocumentOptions Relaxed = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    public string Language = "auto";
    public string City = "auto";
    public double? Latitude, Longitude;
    public string Currency = "auto";
    public int TaskDays = 30;
    public readonly List<NewsSectionConfig> Sections = new();
    public double PomodoroFocus = 25, PomodoroShort = 5, PomodoroLong = 15;
    public string QuoteFont = "Segoe UI Semilight";
    public int MetricsSeconds = 5;
    public int IconMargin = 240;
    /// <summary>A design from <see cref="Backdrop"/>, or "picture" for the file in BackgroundFile.</summary>
    public string Background = Backdrop.First, BackgroundFile = "";
    public bool Shabbat, ClaudeUsage = true, CodexUsage = true, Maintenance;
    public Color BgFrom = ColorTranslator.FromHtml("#0B0E13"), BgTo = ColorTranslator.FromHtml("#151A24"), Accent = ColorTranslator.FromHtml("#7CC4FF");
    private Color _ownFrom, _ownTo, _ownAccent;


    public DateTime Stamp;

    public static Config Load()
    {
        var c = new Config();
        try
        {
            Directory.CreateDirectory(Dir);
            if (!File.Exists(ConfigPath)) { Lang.Set("auto"); File.WriteAllText(ConfigPath, Lang.Code == "he" ? DefaultConfig.He : DefaultConfig.En); }
            c.Stamp = StampOf();
            c.Read(File.ReadAllText(ConfigPath));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { Log.Write("config: " + ex.Message); }
        Lang.Set(c.Language);
        c.TranslateNews();
        c.UseBackground(c.Background, c.BackgroundFile);
        try { if (!File.Exists(NotesPath)) File.WriteAllText(NotesPath, Lang.T("Edit this note from the tray icon") + "\n"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("notes: " + ex.Message); }
        return c;
    }

    /// <summary>Feeds that were never changed follow the language. A list of the user's own stays as it is.</summary>
    internal void TranslateNews()
    {
        static string Print(Config c) => string.Join('\n', System.Linq.Enumerable.Select(c.Sections, s => s.Title + "|" + s.Popular + "|" + s.Items + "|" + string.Join('|', s.Feeds)));
        Config wanted = new(), other = new();
        wanted.Read(Lang.Code == "he" ? DefaultConfig.He : DefaultConfig.En);
        other.Read(Lang.Code == "he" ? DefaultConfig.En : DefaultConfig.He);
        if (Print(this) != Print(other)) return;
        Sections.Clear();
        Sections.AddRange(wanted.Sections);
    }

    /// <summary>Each design has colours that fit it. Plain and the user's picture take them from "colors" in the file.</summary>
    public void UseBackground(string id, string file)
    {
        if (_ownAccent.IsEmpty) (_ownFrom, _ownTo, _ownAccent) = (BgFrom, BgTo, Accent);
        Background = id == Backdrop.Own || Backdrop.Find(id) != null ? id : Backdrop.First;
        BackgroundFile = file;
        (BgFrom, BgTo, Accent) = Backdrop.Find(Background) is { } b && b.Id != Backdrop.First ? (b.From, b.To, b.Accent) : (_ownFrom, _ownTo, _ownAccent);
    }

    /// <summary>Changes only these values in config.json, so the user's comments stay.</summary>
    public static void Save(params (string Key, string Value)[] values)
    {
        string json = File.Exists(ConfigPath) ? File.ReadAllText(ConfigPath) : "{ }";
        foreach (var (key, value) in values) json = With(json, key, value);
        File.WriteAllText(ConfigPath, json);
    }

    internal static string With(string json, string key, string value)
    {
        value = JsonSerializer.Serialize(value, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        // Not inside a comment: only when the line starts with it, or right after the opening brace.
        var known = new System.Text.RegularExpressions.Regex("(?m)^(\\s*\\{?\\s*\"" + key + "\"\\s*:\\s*)\"(?:[^\"\\\\]|\\\\.)*\"");
        if (known.IsMatch(json)) return known.Replace(json, m => m.Groups[1].Value + value, 1);
        int brace = json.IndexOf('{');
        bool empty = json[(brace + 1)..].Trim() == "}";
        return json[..(brace + 1)] + "\n  \"" + key + "\": " + value + (empty ? "\n" : ",") + json[(brace + 1)..];
    }

    /// <summary>Latest change to any settings file.</summary>
    public static DateTime StampOf()
    {
        var last = default(DateTime);
        foreach (var path in new[] { ConfigPath, Layout.FilePath, SourceList.FilePath, WidgetSettings.FilePath })
        {
            var t = File.GetLastWriteTimeUtc(path); // A missing file gives a fixed old date, not an error.
            if (t > last) last = t;
        }
        return last;
    }

    internal void Read(string json)
    {
        using var doc = JsonDocument.Parse(json, Relaxed);
        var r = doc.RootElement;
        Language = Str(r, "language", Language);
        City = Str(r, "city", City);
        Background = Str(r, "background", Background);
        BackgroundFile = Str(r, "backgroundFile", BackgroundFile);
        Currency = Str(r, "currency", Currency);
        if (r.TryGetProperty("latitude", out var v) && v.ValueKind == JsonValueKind.Number) Latitude = v.GetDouble();
        if (r.TryGetProperty("longitude", out v) && v.ValueKind == JsonValueKind.Number) Longitude = v.GetDouble();
        MetricsSeconds = (int)Num(r, "metricsSeconds", MetricsSeconds, 2, 600);
        IconMargin = (int)Num(r, "iconMargin", IconMargin, 0, 1000);
        TaskDays = (int)Num(r, "taskDays", TaskDays, 1, 90);
        QuoteFont = Str(r, "quoteFont", QuoteFont);
        PomodoroFocus = Num(r, "pomodoroFocus", PomodoroFocus, 0.1, 240);
        PomodoroShort = Num(r, "pomodoroShort", PomodoroShort, 0.1, 240);
        PomodoroLong = Num(r, "pomodoroLong", PomodoroLong, 0.1, 240);

        if (r.TryGetProperty("newsSections", out v) && v.ValueKind == JsonValueKind.Array)
            foreach (var e in v.EnumerateArray())
            {
                var section = new NewsSectionConfig(Str(e, "title"), Str(e, "popular"), new List<(string, string)>(), (int)Num(e, "items", 3, 1, 6));
                if (e.TryGetProperty("feeds", out var fs) && fs.ValueKind == JsonValueKind.Array)
                    foreach (var f in fs.EnumerateArray()) section.Feeds.Add((Str(f, "name"), Str(f, "url")));
                Sections.Add(section);
            }
        if (r.TryGetProperty("show", out v) && v.ValueKind == JsonValueKind.Object)
        {
            Shabbat = Flag(v, "shabbat", Shabbat); ClaudeUsage = Flag(v, "claudeUsage", ClaudeUsage);
            CodexUsage = Flag(v, "codexUsage", CodexUsage); Maintenance = Flag(v, "maintenance", Maintenance);
        }
        if (r.TryGetProperty("colors", out v) && v.ValueKind == JsonValueKind.Object)
        {
            BgFrom = Col(v, "from", BgFrom); BgTo = Col(v, "to", BgTo); Accent = Col(v, "accent", Accent);
        }
    }

    internal static string Str(JsonElement o, string name, string fallback = "") =>
        o.ValueKind == JsonValueKind.Object && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? fallback : fallback;

    internal static double Num(JsonElement o, string name, double fallback, double min, double max) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? Math.Clamp(v.GetDouble(), min, max) : fallback;

    private static bool Flag(JsonElement o, string name, bool fallback) =>
        o.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : fallback;

    private static Color Col(JsonElement o, string name, Color fallback)
    {
        try { return Str(o, name) is { Length: > 0 } s ? ColorTranslator.FromHtml(s) : fallback; }
        catch (Exception) { return fallback; }
    }
}
