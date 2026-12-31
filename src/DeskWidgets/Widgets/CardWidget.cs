using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace DeskWidgets;

/// <summary>
/// A free card. Every .txt or .json file in the cards folder becomes a widget, so any script can feed the wallpaper.
/// Text: the first line is the title. JSON: { "title": "...", "rows": [ "text", { "label": "...", "value": "..." } ] }.
/// </summary>
internal sealed class CardWidget : Widget
{
    private const int MaxRows = 8;
    internal sealed record Content(string Title, List<(string Label, string Value)> Rows);

    public static readonly string Folder = Path.Combine(Config.Dir, "cards");
    public readonly string FilePath;
    private Content _content = new("", new());
    private DateTime _stamp;

    public CardWidget(string path) { FilePath = path; Tick(); }

    public override string Id => "card:" + Path.GetFileNameWithoutExtension(FilePath);
    public override string Name => Lang.T("Card: {0}", Path.GetFileNameWithoutExtension(FilePath));
    public override string About => Lang.T("Text from a file in the cards folder");
    public override int Height => 44 + MaxRows * 28;

    /// <summary>One file for each name, in a fixed order.</summary>
    public static List<string> Files()
    {
        try
        {
            return !Directory.Exists(Folder) ? new() : Directory.EnumerateFiles(Folder)
                .Where(f => Path.GetExtension(f).ToLowerInvariant() is ".txt" or ".json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .DistinctBy(Path.GetFileNameWithoutExtension, StringComparer.OrdinalIgnoreCase).Take(30).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return new(); }
    }

    public override bool Tick()
    {
        try
        {
            var stamp = File.GetLastWriteTimeUtc(FilePath);
            if (stamp == _stamp) return false;
            var info = new FileInfo(FilePath);
            if (info.Length > 64 * 1024) { _stamp = stamp; _content = new(Name, new() { (Lang.T("The file is too large"), "") }); return true; }
            string text = File.ReadAllText(FilePath);
            _stamp = stamp;
            _content = Parse(text, FilePath.EndsWith(".json", StringComparison.OrdinalIgnoreCase));
            return true;
        }
        catch (JsonException) { return false; } // Often a file caught half-written: the last good content stays.
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    internal static Content Parse(string text, bool json)
    {
        var rows = new List<(string, string)>();
        if (!json)
        {
            var lines = text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            foreach (var line in lines.Skip(1).Take(MaxRows)) rows.Add((line, ""));
            return new(lines.FirstOrDefault() ?? "", rows);
        }
        using var doc = JsonDocument.Parse(text, Config.Relaxed);
        if (doc.RootElement.ValueKind != JsonValueKind.Object) return new("", rows);
        if (doc.RootElement.TryGetProperty("rows", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var e in list.EnumerateArray().Take(MaxRows))
                rows.Add(e.ValueKind == JsonValueKind.String ? (e.GetString() ?? "", "") : (Config.Str(e, "label"), e.ValueKind == JsonValueKind.Object && e.TryGetProperty("value", out var v) ? v.ToString() : ""));
        return new(Config.Str(doc.RootElement, "title"), rows);
    }

    public override void Draw(Canvas c)
    {
        float y = c.Header(_content.Title.Length > 0 ? _content.Title : Name);
        foreach (var (label, value) in _content.Rows)
        {
            if (value.Length == 0) c.Say(label, c.F(18), Canvas.Text, c.R.Right, y, c.R.Width);
            else
            {
                c.Say(label, c.F(18), Canvas.Muted, c.R.Right, y, c.R.Width * 0.6f);
                c.SayEnd(value, c.F(18), Canvas.Text, c.R.Left, y, c.R.Width * 0.4f);
            }
            y += c.S(28);
        }
    }
}
