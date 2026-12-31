using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;

namespace DeskWidgets;

/// <summary>Up to six daily habits: a tick for today and a dot for each of the last seven days.</summary>
internal sealed class HabitsWidget : Widget
{
    private const int Row = 56, Most = 6;
    private static readonly string FilePath = Path.Combine(Config.Dir, "habits.txt");
    private readonly HashSet<string> _done = Load();
    private bool _demo;

    public override string Id => "habits";
    public override string Name => Lang.T("Habits");
    public override string About => Lang.T("Tick a small habit every day");
    public override int Width => 340;
    public override int Height => 44 + Math.Max(1, Names().Count) * Row;
    public override bool EveryMinute => true; // A new day clears the ticks.
    public override Field[] Fields => new[] { new Field("names", Lang.T("Habits, one on each line (up to 6)"), FieldKind.Lines, "", null, Usual) };
    private static string Usual => Lang.T("Drink water") + "\n" + Lang.T("Walk") + "\n" + Lang.T("Read");

    private List<string> Names() => SettingLines("names", Usual).Distinct().Take(Most).ToList();

    private static HashSet<string> Load()
    {
        try { return File.Exists(FilePath) ? new(File.ReadAllLines(FilePath)) : new(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return new(); }
    }

    private static string Key(string name, DateTime day) => day.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + "|" + name;
    private bool Done(string name, DateTime day) => _demo ? (name.Length + day.DayOfYear) % 4 != 0 : _done.Contains(Key(name, day));

    private static RectangleF Box(Canvas c, int i) => c.Mirror(new RectangleF(c.R.Left, c.R.Top + c.S(48 + i * Row), c.S(40), c.S(36)));

    public override IEnumerable<Hotspot> Buttons(Canvas c)
    {
        int i = 0;
        foreach (var name in Names()) yield return new Hotspot(Rectangle.Round(Box(c, i++)), () => Toggle(name));
    }

    private void Toggle(string name)
    {
        string key = Key(name, DateTime.Today);
        if (!_done.Remove(key)) _done.Add(key);
        string oldest = DateTime.Today.AddDays(-60).ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        _done.RemoveWhere(k => string.CompareOrdinal(k, oldest) < 0);
        try { File.WriteAllLines(FilePath, _done); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("habits: " + ex.Message); }
        Host.Redraw(this);
    }

    public override void Draw(Canvas c)
    {
        c.Header(Name);
        var names = Names();
        for (int i = 0; i < names.Count; i++)
        {
            float y = c.R.Top + c.S(44 + i * Row);
            bool today = Done(names[i], DateTime.Today);
            c.Say(names[i], c.F(20), today ? Canvas.Muted : Canvas.Text, c.R.Right, y, c.R.Width - c.S(56));
            for (int d = 0; d < 7; d++) // Today is the dot nearest to the tick.
                c.Dot(Done(names[i], DateTime.Today.AddDays(d - 6)) ? Canvas.Good : Canvas.Faint, c.R.Right - c.S(12 + d * 18), y + c.S(32), c.S(9));
            c.Button(Rectangle.Round(Box(c, i)), today ? "✓" : "", 18, today ? Color.FromArgb(70, Canvas.Good) : null, today ? null : Canvas.Muted);
        }
    }

    public override void Demo() => _demo = true;
}
