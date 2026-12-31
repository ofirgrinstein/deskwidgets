using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace DeskWidgets;

/// <summary>Reminders for events made with the form, kept in reminders.txt as "due|start|title", one per line.</summary>
internal static class Reminders
{
    private static readonly string FilePath = Path.Combine(Config.Dir, "reminders.txt");
    private static List<(DateTime Due, DateTime Start, string Title)>? _list;

    private static List<(DateTime, DateTime, string)> List
    {
        get
        {
            if (_list != null) return _list;
            _list = new();
            try
            {
                if (File.Exists(FilePath))
                    foreach (var line in File.ReadAllLines(FilePath))
                    {
                        var p = line.Split('|', 3);
                        if (p.Length == 3 && DateTime.TryParse(p[0], CultureInfo.InvariantCulture, DateTimeStyles.None, out var due)
                            && DateTime.TryParse(p[1], CultureInfo.InvariantCulture, DateTimeStyles.None, out var start)) _list.Add((due, start, p[2]));
                    }
            }
            catch (IOException ex) { Log.Write("reminders: " + ex.Message); }
            return _list;
        }
    }

    public static void Add(DateTime due, string title, DateTime start)
    {
        List.Add((due, start, title.Replace('\n', ' ')));
        Save();
    }

    /// <summary>Reminders whose time has come, removed from the list. Ones missed by more than a day are dropped silently.</summary>
    public static List<(DateTime Start, string Title)> Due()
    {
        var now = DateTime.Now;
        var due = List.Where(r => r.Item1 <= now).ToList();
        if (due.Count == 0) return new();
        List.RemoveAll(r => r.Item1 <= now);
        Save();
        return due.Where(r => now - r.Item1 < TimeSpan.FromDays(1)).Select(r => (r.Item2, r.Item3)).ToList();
    }

    private static void Save()
    {
        try { File.WriteAllLines(FilePath, List.Select(r => r.Item1.ToString("s", CultureInfo.InvariantCulture) + "|" + r.Item2.ToString("s", CultureInfo.InvariantCulture) + "|" + r.Item3)); }
        catch (IOException ex) { Log.Write("reminders: " + ex.Message); }
    }
}
