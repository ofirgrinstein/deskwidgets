using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;

namespace DeskWidgets;

/// <summary>Things a widget may ask the app to do.</summary>
internal enum Command { Arrange, Connect, SwapScreens, FitScreens, NewEvent, NewTask, Maintain, ToggleDoNotDisturb, PomodoroChanged }

/// <summary>What a widget sees of the app.</summary>
internal interface IHost
{
    Config Config { get; }
    Web Web { get; }
    void Do(Command command);
    /// <summary>Repaints one widget. Safe from any thread.</summary>
    void Redraw(Widget widget);
}

/// <summary>A clickable area, in the monitor's pixels.</summary>
internal readonly record struct Hotspot(Rectangle Rect, Action Click);

/// <summary>Background work of a widget: it runs only while the widget is on a screen, and failures are retried.</summary>
internal sealed record Job(string Name, TimeSpan Every, Func<CancellationToken, Task> Run);

/// <summary>
/// One building block of the wallpaper. A widget owns its data, how to fetch it and how to draw it, so adding one
/// means adding a class here and a line in <see cref="WidgetCatalog"/>. Fetchers run on the thread pool and replace
/// whole references; drawing happens on the UI thread and only reads them.
/// </summary>
internal abstract class Widget
{
    public IHost Host = null!;
    protected Config Cfg => Host.Config;

    /// <summary>Stable name used in layout.json.</summary>
    public abstract string Id { get; }
    /// <summary>Name shown to people, already translated.</summary>
    public abstract string Name { get; }

    /// <summary>Size in units at 100% scale. Small widgets are stacked in one column of 740.</summary>
    public virtual int Width => 320;
    public virtual int Height => Flow.ColumnHeight;
    /// <summary>A strip along the bottom of the screen instead of a place among the columns.</summary>
    public virtual bool Strip => false;

    public abstract void Draw(Canvas c);
    /// <summary>Places that react to a click. Computed without drawing: use only sizes, never measured text.</summary>
    public virtual IEnumerable<Hotspot> Buttons(Canvas c) => Array.Empty<Hotspot>();
    public virtual IEnumerable<Job> Jobs() => Array.Empty<Job>();

    /// <summary>Cheap check every few seconds. Return true to be repainted.</summary>
    public virtual bool Tick() => false;
    /// <summary>Repaint whenever the displayed minute changes.</summary>
    public virtual bool EveryMinute => false;
    /// <summary>"Refresh now" was chosen.</summary>
    public virtual void OnUserRefresh() { }
    /// <summary>Fills in made-up data, for screenshots.</summary>
    public virtual void Demo() { }
}

internal static class WidgetCatalog
{
    /// <summary>Every widget that exists, whether or not it is on a screen. Instances live as long as the app.</summary>
    public static List<Widget> Create(IHost host)
    {
        var all = new List<Widget>
        {
            new ClockWidget(), new WeatherWidget(), new CalendarWidget(), new TasksWidget(), new NewsWidget(), new AiWidget(), new CurrencyWidget(),
            new NotesWidget(), new SystemWidget(), new ToolsWidget(), new PomodoroWidget(), new QuoteWidget(),
        };
        foreach (var w in all) w.Host = host;
        return all;
    }

    /// <summary>Adds a widget for every new file in the cards folder and drops those whose file is gone. Returns true on a change.</summary>
    public static bool SyncCards(List<Widget> all, IHost host)
    {
        var files = CardWidget.Files();
        int removed = all.RemoveAll(w => w is CardWidget c && !files.Contains(c.FilePath));
        bool added = false;
        foreach (var path in files)
            if (!all.Exists(w => w is CardWidget c && c.FilePath == path)) { all.Add(new CardWidget(path) { Host = host }); added = true; }
        return added || removed > 0;
    }
}
