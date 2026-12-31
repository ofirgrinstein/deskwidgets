using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace DeskWidgets;

/// <summary>
/// The task list on disk: the last answer of every source, tasks added by hand, and which ones are ticked off.
/// Ticking is personal: no service is ever told.
/// </summary>
internal sealed class TaskStore
{
    public sealed class Answer { public DateTime Updated, LastTry; public List<Assignment> Items = new(); }

    private readonly string _cachePath, _donePath, _minePath, _coursesPath;
    private readonly object _gate = new();
    private readonly Dictionary<string, Answer> _answers = new();
    private readonly HashSet<string> _done = new();
    private readonly List<Assignment> _mine = new();

    public TaskStore(string dir)
    {
        _cachePath = Path.Combine(dir, "tasks-cache.json"); _donePath = Path.Combine(dir, "tasks-done.txt");
        _minePath = Path.Combine(dir, "my-assignments.txt"); _coursesPath = Path.Combine(dir, "course-names.txt");
        Guard("task cache", () => { if (File.Exists(_cachePath)) ReadCache(File.ReadAllText(_cachePath)); });
        Guard("done list", () =>
        {
            if (File.Exists(_donePath)) _done.UnionWith(File.ReadAllLines(_donePath));
        });
        Guard("my tasks", () =>
        {
            if (!File.Exists(_minePath)) return;
            foreach (var line in File.ReadAllLines(_minePath))
            {
                var p = line.Split('|', 3);
                if (p.Length == 3 && DateTime.TryParse(p[0], CultureInfo.InvariantCulture, DateTimeStyles.None, out var due)) _mine.Add(new Assignment(due, p[2], p[1]));
            }
        });
    }

    private static void Guard(string what, Action action)
    {
        try { action(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or FormatException or InvalidOperationException) { Log.Write(what + ": " + ex.Message); }
    }

    public Answer For(string source) { lock (_gate) return _answers.TryGetValue(source, out var a) ? a : new Answer(); }

    /// <summary>Remembers that a source was asked. With null items the saved list stays, and keeps its old date.</summary>
    public void Put(string source, List<Assignment>? items)
    {
        lock (_gate)
        {
            var old = For(source);
            var now = DateTime.Now;
            if (items == null) _answers[source] = new Answer { Updated = old.Updated, LastTry = now, Items = old.Items };
            else
            {
                // Some feeds carry no course: keep one already known for the same task.
                items = items.ConvertAll(a => a.Course.Length == 0 && old.Items.Find(o => o.Title == a.Title) is { } known ? a with { Course = known.Course } : a);
                _answers[source] = new Answer { Updated = now, LastTry = now, Items = items };
            }
            Guard("task cache", SaveCache);
        }
    }

    public List<Assignment> Upcoming(IEnumerable<string> sources, int days)
    {
        DateTime now = DateTime.Now, until = now.AddDays(days);
        var list = new List<Assignment>();
        lock (_gate)
        {
            foreach (var s in sources) list.AddRange(For(s).Items);
            list.AddRange(_mine);
        }
        list.RemoveAll(a => a.Due < now || a.Due > until);
        if (list.Exists(a => a.Course.Length == 0)) { var names = CourseNames(); list = list.ConvertAll(a => a.Course.Length > 0 ? a : a with { Course = names.Find(n => a.Title.Contains(n.words, StringComparison.OrdinalIgnoreCase)).course ?? "" }); }
        list.Sort((a, b) => a.Due.CompareTo(b.Due));
        return list;
    }

    /// <summary>course-names.txt fills in missing courses, one "words in the title|course" per line. The first match wins.</summary>
    private List<(string words, string course)> CourseNames()
    {
        var list = new List<(string, string)>();
        Guard("course names", () =>
        {
            if (!File.Exists(_coursesPath)) return;
            foreach (var line in File.ReadAllLines(_coursesPath))
            {
                var p = line.Split('|', 2);
                if (p.Length == 2 && p[0].Trim().Length > 0) list.Add((p[0].Trim(), p[1].Trim()));
            }
        });
        return list;
    }

    // Course names can appear later, so they are not part of a task's identity.
    private static string Key(Assignment a) => a.Title + "|" + a.Due.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

    public bool IsDone(Assignment a) => _done.Contains(Key(a));

    public void ToggleDone(Assignment a)
    {
        if (!_done.Remove(Key(a))) _done.Add(Key(a));
        Guard("done list", () => File.WriteAllLines(_donePath, _done));
    }

    public void Add(DateTime due, string title, string course)
    {
        static string Clean(string s) => s.Replace('|', ' ').Replace('\n', ' ').Replace('\r', ' ');
        lock (_gate)
        {
            _mine.Add(new Assignment(due, Clean(title), Clean(course)));
            _mine.RemoveAll(a => a.Due < DateTime.Now.AddDays(-30)); // Keeps the file small.
            Guard("my tasks", () => File.WriteAllLines(_minePath, _mine.Select(a => a.Due.ToString("s", CultureInfo.InvariantCulture) + "|" + a.Course + "|" + a.Title)));
        }
    }

    private void ReadCache(string json)
    {
        using var doc = JsonDocument.Parse(json);
        foreach (var s in doc.RootElement.EnumerateObject())
        {
            var a = new Answer { Updated = s.Value.GetProperty("updated").GetDateTime(), LastTry = s.Value.GetProperty("lastTry").GetDateTime() };
            foreach (var i in s.Value.GetProperty("items").EnumerateArray())
                a.Items.Add(new Assignment(i.GetProperty("due").GetDateTime(), Config.Str(i, "title"), Config.Str(i, "course")));
            _answers[s.Name] = a;
        }
    }

    private void SaveCache()
    {
        using var file = File.Create(_cachePath);
        using var w = new Utf8JsonWriter(file);
        w.WriteStartObject();
        foreach (var (name, a) in _answers)
        {
            w.WriteStartObject(name);
            w.WriteString("updated", a.Updated); w.WriteString("lastTry", a.LastTry);
            w.WriteStartArray("items");
            foreach (var i in a.Items) { w.WriteStartObject(); w.WriteString("due", i.Due); w.WriteString("title", i.Title); w.WriteString("course", i.Course); w.WriteEndObject(); }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        w.WriteEndObject();
    }
}
