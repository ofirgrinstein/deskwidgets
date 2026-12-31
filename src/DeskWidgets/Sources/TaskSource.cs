using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace DeskWidgets;

internal sealed record Assignment(DateTime Due, string Title, string Course);

/// <summary>
/// A service that tasks come from. To support another one: derive from this class (or from <see cref="IcsSource"/>
/// when it offers a calendar link) and add it to <see cref="Types"/>. It then appears in the Connect services window.
/// </summary>
internal abstract class TaskSource
{
    public sealed record Kind(string Type, string Label, string Help, Func<SourceConfig, TaskSource> Create);

    public static readonly Kind[] Types =
    {
        new("moodle", "Moodle", "In Moodle: Calendar > Import or export calendars > Export calendar. Choose \"All events\" and \"Recent and next 60 days\", press \"Get calendar URL\" and copy it.", c => new MoodleSource(c)),
        new("canvas", "Canvas", "In Canvas: Calendar > Calendar Feed (at the side of the page). Copy the link.", c => new CanvasSource(c)),
        new("ics", "Blackboard, Brightspace, Todoist or another ICS link", "Any service that offers a calendar link (ICS or iCal). Every event in it is shown as a task.", c => new IcsSource(c)),
        new("file", "JSON file on this computer", "Full path of a file that your own script writes: [{ \"title\": \"...\", \"due\": \"2026-03-01T23:59\", \"course\": \"...\" }]", c => new FileSource(c)),
    };

    protected readonly SourceConfig Source;
    protected TaskSource(SourceConfig source) => Source = source;

    public string Key => Source.Type + ":" + Source.Name;
    protected virtual double DefaultHours => 6;
    public TimeSpan Every => TimeSpan.FromHours(Source.Hours > 0 ? Source.Hours : DefaultHours);

    /// <summary>Returns the tasks, or throws <see cref="SourceException"/> with a reason that is safe to log.</summary>
    public abstract Task<List<Assignment>> Fetch(Web web, CancellationToken ct);

    /// <summary>Null for a type this version does not know, and for calendars, which are not task lists.</summary>
    public static TaskSource? Create(SourceConfig c) => Array.Find(Types, t => t.Type == c.Type)?.Create(c);
}

internal sealed class SourceException : Exception { public SourceException(string reason) : base(reason) { } }

/// <summary>Any calendar link: each event is a task, due when the event starts.</summary>
internal class IcsSource : TaskSource
{
    public IcsSource(SourceConfig source) : base(source) { }

    public override async Task<List<Assignment>> Fetch(Web web, CancellationToken ct)
    {
        string url = Source.Url.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase) ? "https" + Source.Url.Substring(6) : Source.Url;
        // The link itself is a secret: only https, and never part of an error message.
        if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) throw new SourceException("the link must start with https://");
        string text = await web.Text(url, ct).ConfigureAwait(false);
        if (!text.Contains("BEGIN:VCALENDAR", StringComparison.Ordinal)) throw new SourceException("the answer is not a calendar (wrong link, or refused by the site)");
        return Parse(text, DateTime.Now);
    }

    internal List<Assignment> Parse(string text, DateTime now)
    {
        var events = new List<CalEvent>();
        using (var r = new StringReader(text)) Ics.Read(r, now.AddDays(-1), now.AddDays(90), events);
        var list = new List<Assignment>();
        foreach (var e in events)
            if (Read(e) is { } a)
                // An all-day deadline is met at the end of the day, not at midnight before it.
                list.Add(e.AllDay ? a with { Due = e.Start.Date.AddHours(23).AddMinutes(59) } : a);
        list.Sort((a, b) => a.Due.CompareTo(b.Due));
        return list;
    }

    /// <summary>Turns an event into a task, or returns null when it is not one.</summary>
    protected virtual Assignment? Read(CalEvent e)
    {
        if (Source.Match.Length > 0 && !e.Title.Contains(Source.Match, StringComparison.OrdinalIgnoreCase)) return null;
        return Task(e, e.Title, e.Category);
    }

    /// <summary>Applies the course filter: by course code, then by name.</summary>
    protected Assignment? Task(CalEvent e, string title, string tag)
    {
        if (Source.Courses.Count == 0 || tag.Length == 0) return new Assignment(e.Start, title, tag);
        foreach (var (code, name) in Source.Courses)
            if (code.Length > 0 && tag.Contains(code, StringComparison.OrdinalIgnoreCase) || name.Length > 0 && tag.Contains(name, StringComparison.OrdinalIgnoreCase))
                return new Assignment(e.Start, title, name.Length > 0 ? name : tag);
        return null;
    }
}

/// <summary>
/// Moodle's calendar export. Lessons share the feed with deadlines, so deadlines are recognised by how Moodle words
/// them. Many sites sit behind bot protection: ask once a day, and take no for an answer.
/// </summary>
internal sealed class MoodleSource : IcsSource
{
    public MoodleSource(SourceConfig source) : base(source) { }
    protected override double DefaultHours => 24;

    private static readonly string[] Due = { "is due", "closes", "יש להגיש", "עומד להיסגר", "עומדת להיסגר", "נסגר" };
    private static readonly string[] Noise = { "is due to be graded", "is due", "closes", "בוחן נסגר", "עומד להיסגר", "עומדת להיסגר", "נסגר", "יש להגיש את", "יש להגיש" };

    protected override Assignment? Read(CalEvent e) => IsDeadline(e.Title, out string title) ? Task(e, title, e.Category) : null;

    internal static bool IsDeadline(string summary, out string title)
    {
        title = summary;
        if (!Due.Any(d => summary.Contains(d, StringComparison.OrdinalIgnoreCase))) return false;
        // יש להגיש את 'תרגיל 2' -> תרגיל 2. An apostrophe inside a word does not count as a quote.
        int a = summary.IndexOf('\''), b = summary.LastIndexOf('\'');
        if (a >= 0 && b > a && (a == 0 || summary[a - 1] == ' ')) title = summary.Substring(a + 1, b - a - 1);
        else foreach (var noise in Noise) title = title.Replace(noise, "", StringComparison.OrdinalIgnoreCase);
        title = title.Trim(' ', '-', ':');
        return title.Length > 0;
    }
}

/// <summary>Canvas puts the course in brackets after the title, and marks assignments in the event's id.</summary>
internal sealed class CanvasSource : IcsSource
{
    public CanvasSource(SourceConfig source) : base(source) { }

    protected override Assignment? Read(CalEvent e)
    {
        if (!e.Uid.Contains("assignment", StringComparison.OrdinalIgnoreCase)) return null;
        string title = e.Title, course = e.Category;
        int open = title.LastIndexOf('[');
        if (open > 0 && title.EndsWith(']')) { course = title.Substring(open + 1, title.Length - open - 2).Trim(); title = title.Substring(0, open).Trim(); }
        return Task(e, title, course);
    }
}

/// <summary>A JSON list written by the user's own script: the way to connect a service that has no calendar link.</summary>
internal sealed class FileSource : TaskSource
{
    public FileSource(SourceConfig source) : base(source) { }
    protected override double DefaultHours => 0.25;

    public override async Task<List<Assignment>> Fetch(Web web, CancellationToken ct)
    {
        string path = Environment.ExpandEnvironmentVariables(Source.Url.Trim('"'));
        if (!File.Exists(path)) throw new SourceException("file not found");
        return Parse(await File.ReadAllTextAsync(path, ct).ConfigureAwait(false));
    }

    internal static List<Assignment> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json, Config.Relaxed);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) throw new SourceException("the file must hold a JSON list");
        var list = new List<Assignment>();
        foreach (var e in doc.RootElement.EnumerateArray())
            if (Config.Str(e, "title") is { Length: > 0 } title && DateTime.TryParse(Config.Str(e, "due"), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var due))
                list.Add(new Assignment(due, title, Config.Str(e, "course")));
        return list;
    }
}
