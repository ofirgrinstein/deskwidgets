using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace DeskWidgets;

/// <summary>Deadlines from all connected services in one list, with a tick box for each.</summary>
internal sealed class TasksWidget : Widget
{
    private const int MaxRows = 6, RowHeight = 112, DoneWidth = 64;

    public static readonly TaskStore Store = new(Config.Dir);
    private volatile List<TaskSource> _sources = new();
    private volatile bool _force;
    private List<Assignment>? _demo;

    public override string Id => "tasks";
    public override string Name => Lang.T("Tasks");
    public override string About => Lang.T("Deadlines from connected services");
    public override int Width => 360;
    public override int Height => 44 + MaxRows * RowHeight;
    public override bool EveryMinute => true; // A deadline that has passed leaves the list.

    private List<Assignment> Shown() => (_demo ?? Store.Upcoming(_sources.Select(s => s.Key), Cfg.TaskDays)).Take(MaxRows).ToList();

    public override IEnumerable<Job> Jobs()
    {
        _sources = SourceList.Load().Select(TaskSource.Create).OfType<TaskSource>().ToList();
        yield return new("tasks", TimeSpan.FromMinutes(5), Fetch);
    }

    public override void OnUserRefresh() => _force = true;

    /// <summary>Runs often, but asks each service only when its own interval has passed, counted across restarts.</summary>
    private async Task Fetch(CancellationToken ct)
    {
        bool force = _force; _force = false;
        foreach (var s in _sources)
        {
            if (!force && DateTime.Now - Store.For(s.Key).LastTry < s.Every) continue;
            List<Assignment>? items = null;
            // A refusal is final until the next interval: it is never retried quickly or disguised as something else.
            try { items = await s.Fetch(Host.Web, ct).ConfigureAwait(false); }
            catch (Exception ex) when (ex is SourceException or HttpRequestException or JsonException or System.IO.IOException or TaskCanceledException or UriFormatException)
            { Log.Write($"tasks {s.Key.Split(':')[0]}: {(ex is SourceException ? ex.Message : ex.GetBaseException().GetType().Name)}; keeping the saved list"); }
            Store.Put(s.Key, items);
        }
    }

    public override void Draw(Canvas c)
    {
        var r = c.R;
        float y = c.Header(Lang.T("Tasks  ·  {0} days", Cfg.TaskDays));
        var list = Shown();
        // The date of the oldest answer stays visible, so an outdated list can be recognised as one.
        var dates = _demo != null ? new() : _sources.Select(s => Store.For(s.Key).Updated).ToList();
        if (dates.Count > 0)
            c.SayEnd(dates.Min() == default ? Lang.T("not updated yet") : Lang.T("updated {0}", Canvas.DayLabel(dates.Min()) + " " + Canvas.Time(dates.Min())), c.F(12), Canvas.Muted, r.Left, r.Top + c.S(5), c.S(170));
        if (list.Count == 0)
        {
            bool connected = _sources.Count > 0;
            c.Say(Lang.T(connected ? "Nothing due in this period" : "No service connected yet"), c.F(20), connected ? Canvas.Muted : Canvas.Text, r.Right, y, r.Width);
            if (!connected) c.Say(Lang.T("Tray icon > Connect services"), c.F(17), Canvas.Muted, r.Right, y + c.S(34), r.Width, 2);
            return;
        }
        for (int i = 0; i < list.Count; i++)
        {
            var a = list[i];
            float row = y + i * c.S(RowHeight), width = r.Width - c.S(DoneWidth + 12);
            bool done = IsDone(a), soon = !done && (a.Due - DateTime.Now).TotalHours < 48;
            c.Say(Canvas.DayLabel(a.Due) + "  ·  " + Canvas.Time(a.Due), c.F(17, "Segoe UI", FontStyle.Bold), soon ? Canvas.Warn : Canvas.Muted, r.Right, row, width);
            float line = row + c.S(26);
            // A finished task keeps its place, crossed out and with a tick beside it.
            var font = done ? c.F(20, "Segoe UI", FontStyle.Strikeout) : c.F(20);
            int lines = c.LinesOf(a.Title, font, width);
            c.Say(a.Title, font, done ? Canvas.Muted : Canvas.Text, r.Right, line, width, lines);
            c.Say(a.Course, c.F(16), Canvas.Muted, r.Right, line + font.GetHeight(c.G) * lines, width);
            c.Button(DoneRect(c, i), done ? "✓" : Lang.T("Done"), 15, done ? Color.FromArgb(60, Canvas.Good) : null, done ? null : Canvas.Muted);
        }
    }

    /// <summary>Rows have a fixed height, so the buttons never depend on the text.</summary>
    private static Rectangle DoneRect(Canvas c, int i) =>
        Rectangle.Round(c.Mirror(new RectangleF(c.R.Left, c.R.Top + c.S(44) + i * c.S(RowHeight) + c.S(26), c.S(DoneWidth), c.S(36))));

    public override IEnumerable<Hotspot> Buttons(Canvas c)
    {
        int i = 0;
        foreach (var a in Shown()) yield return new Hotspot(DoneRect(c, i++), () => { Store.ToggleDone(a); Host.Redraw(this); });
    }

    private bool IsDone(Assignment a) => _demo != null ? a == _demo[0] : Store.IsDone(a);

    public override void Demo()
    {
        var t = DateTime.Today;
        _demo = new()
        {
            new(t.AddDays(1).AddMinutes(1439), Lang.T("Homework 2"), Lang.T("Linear Algebra")), new(t.AddDays(2).AddHours(12), Lang.T("Lab report"), Lang.T("Physics")),
            new(t.AddDays(5).AddMinutes(1439), Lang.T("Essay draft"), Lang.T("Academic Writing")), new(t.AddDays(9).AddHours(20), Lang.T("Quiz 3"), Lang.T("Statistics")),
        };
    }
}
