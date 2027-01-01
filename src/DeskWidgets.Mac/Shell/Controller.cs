using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using AppKit;
using Foundation;

namespace DeskWidgets;

/// <summary>Owns the walls, the click targets, the timers and the menu. The counterpart of the Windows controller.</summary>
internal sealed class Controller : IHost, IDisposable
{
    private readonly List<Wall> _walls = new();
    private readonly List<(Native.Monitor Monitor, Rectangle Rect, ClickTarget Window)> _targets = new();
    private List<Hotspot> _hotspots = new();
    private readonly Scheduler _jobs;
    private readonly List<Widget> _all;
    private readonly NSStatusItem _menu;
    private readonly List<ScreenLayout>? _demo;
    private readonly List<NSObject> _watching = new();
    private List<Widget> _shown = new();
    private NSTimer? _clock, _metrics, _pomodoro;
    private DateTime _shownDay = DateTime.Today;
    private int _tick;

    public Config Config { get; private set; }
    public Web Web { get; }

    /// <param name="demo">A language, to show made-up data instead of the user's. Nothing is fetched or saved then.</param>
    public Controller(string? demo, string? background)
    {
        if (demo != null)
        {
            (Config, _all, _demo) = Preview.Demo(demo);
            Config.UseBackground(background ?? "current", "");
            foreach (var w in _all) w.Host = this;
        }
        else
        {
            Config = Config.Load();
            _all = WidgetCatalog.Create(this);
            WidgetCatalog.Sync(_all, this);
        }
        Web = new Web(() => Config);
        _jobs = new Scheduler(Redraw);
        _menu = NSStatusBar.SystemStatusBar.CreateStatusItem(NSStatusItemLength.Square);
        if (_menu.Button is { } button) button.Image = NSImage.GetSystemSymbol("square.grid.2x2", "DeskWidgets");
        Attach(true);
        StartTimers();
        if (_demo == null) _jobs.Tick();
        Watch(NSNotificationCenter.DefaultCenter, NSApplication.DidChangeScreenParametersNotification, () => Attach(false));
        Watch(NSNotificationCenter.DefaultCenter, new NSString("NSWindowDidChangeOcclusionStateNotification"), () => AnyVisible());
        Watch(NSWorkspace.SharedWorkspace.NotificationCenter, NSWorkspace.DidWakeNotification, () => { Web.ForgetPlace(); _jobs.ForceAll(); ScheduleClock(); });
    }

    private void Watch(NSNotificationCenter center, NSString name, Action act) => _watching.Add(center.AddObserver(name, _ => Safely("event", act)));

    private static void Safely(string what, Action act) { try { act(); } catch (Exception ex) { Log.Write(what + ": " + ex); } }

    // ---- IHost ---------------------------------------------------------------------------------------------------

    /// <summary>Runs on the main thread, after the current event.</summary>
    private static void Post(Action action) => NSApplication.SharedApplication.BeginInvokeOnMainThread(() => Safely("action", action));

    public void Redraw(Widget widget) => Post(() => { Repaint(widget); SyncButtons(); });

    public void Do(Command command)
    {
        Log.Trace("command " + command);
        switch (command)
        {
            case Command.PomodoroChanged:
                _pomodoro?.Invalidate(); _pomodoro = null;
                // The one-second timer exists only while the countdown runs, so a stopped timer costs nothing.
                if (Pomodoro.Running) _pomodoro = Every(1, 0.1, OnPomodoroTick);
                Repaint(_all.OfType<PomodoroWidget>().First());
                break;
            case Command.FitScreens: Zoom.FitAll(); Attach(false); break;
        }
    }

    public void Open(string target)
    {
        try { Process.Start(new ProcessStartInfo("/usr/bin/open") { ArgumentList = { target }, UseShellExecute = false })?.Dispose(); }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { Log.Write("open: " + ex.Message); }
    }

    // ---- screens -------------------------------------------------------------------------------------------------

    /// <summary>Builds the walls again: at start, and after any change to screens, settings or layout.</summary>
    private void Attach(bool restartJobs)
    {
        ClearTargets();
        foreach (var w in _walls) w.Dispose();
        _walls.Clear();
        BuildMenu();
        var monitors = Native.Monitors();
        monitors.Sort((a, b) => (b.Bounds.Width * b.Bounds.Height / (b.Scale * b.Scale)).CompareTo(a.Bounds.Width * a.Bounds.Height / (a.Scale * a.Scale)));
        if (monitors.Count == 0) return;
        var screens = _demo != null ? Enumerable.Range(0, monitors.Count).Select(i => _demo[i % _demo.Count]).ToList() : Layout.ForMonitors(Layout.Load(), monitors.Count);
        _shown = new();
        for (int i = 0; i < monitors.Count; i++)
        {
            var m = monitors[i];
            // The icons of a Mac stand at the right.
            var spots = Arranger.Place(screens[i], id => _all.Find(w => w.Id == id) is { } w ? WidgetCatalog.ShapeOf(w) : null,
                new SizeF(m.Work.Width / m.Scale, m.Work.Height / m.Scale), 30, Zoom.Get(i), Lang.Rtl, IconColumn);
            var widgets = spots.ConvertAll(s => _all.Find(w => w.Id == s.Id)!);
            _shown.AddRange(widgets);
            _walls.Add(new Wall(m, widgets, spots, Config));
        }
        if (_demo == null) { _jobs.Use(_shown, restartJobs); foreach (var w in _shown) TickSafely(w); }
        SyncButtons();
    }

    /// <summary>One column of desktop icons and some air.</summary>
    private const float IconColumn = 130;

    private void Repaint(Widget widget)
    {
        foreach (var w in _walls) if (w.Stale || !w.Visible) w.Stale = true; else w.Invalidate(widget);
    }

    /// <summary>Repaints screens that were covered and show again. Returns false while no screen can be seen.</summary>
    private bool AnyVisible()
    {
        bool any = false;
        foreach (var w in _walls)
        {
            if (!w.Visible) continue;
            any = true;
            if (w.Stale) { w.Stale = false; w.InvalidateAll(); }
        }
        return any;
    }

    // ---- clicks --------------------------------------------------------------------------------------------------

    private void ClearTargets()
    {
        foreach (var t in _targets) t.Window.Dispose();
        _targets.Clear();
        _hotspots = new();
    }

    /// <summary>One small window per button. They are rebuilt only when a button moved, appeared or went away.</summary>
    private void SyncButtons()
    {
        var spots = new List<(Native.Monitor Monitor, Hotspot Spot)>();
        foreach (var wall in _walls) foreach (var s in wall.Renderer.Buttons()) spots.Add((wall.Monitor, s));
        bool same = spots.Count == _targets.Count;
        for (int i = 0; same && i < spots.Count; i++) same = spots[i].Spot.Rect == _targets[i].Rect && spots[i].Monitor == _targets[i].Monitor;
        if (!same)
        {
            ClearTargets();
            for (int i = 0; i < spots.Count; i++)
            {
                int index = i;
                // Posted, because the action may rebuild the very window that was clicked.
                _targets.Add((spots[i].Monitor, spots[i].Spot.Rect, new ClickTarget(spots[i].Monitor, spots[i].Spot.Rect, () => Post(() => { Log.Trace("click " + index); if (index < _hotspots.Count) _hotspots[index].Click(); }))));
            }
        }
        _hotspots = spots.ConvertAll(s => s.Spot);
    }

    // ---- timers --------------------------------------------------------------------------------------------------

    private static NSTimer Every(double seconds, double tolerance, Action act, bool repeat = true)
    {
        var timer = NSTimer.CreateTimer(seconds, repeat, _ => Safely("timer", act));
        timer.Tolerance = tolerance;
        NSRunLoop.Main.AddTimer(timer, NSRunLoopMode.Common);
        return timer;
    }

    private void StartTimers()
    {
        _metrics?.Invalidate();
        _metrics = Every(Config.MetricsSeconds, 0.5, OnMetricsTick);
        ScheduleClock();
    }

    /// <summary>Wakes exactly when the displayed minute changes, so the clock never needs a one-second timer.</summary>
    private void ScheduleClock()
    {
        _clock?.Invalidate();
        var now = DateTime.Now;
        _clock = Every(Math.Max(0.05, 60 - now.Second - now.Millisecond / 1000.0 + 0.03), 0, OnClockTick, false);
    }

    private void OnClockTick()
    {
        ScheduleClock();
        // A new day changes the month grid and every "today"/"tomorrow" label.
        if (_shownDay != DateTime.Today) { _shownDay = DateTime.Today; _jobs.ForceAll(); foreach (var w in _walls) w.Stale = true; }
        if (!AnyVisible()) return;
        foreach (var w in _shown) if (w.EveryMinute) Repaint(w);
        SyncButtons(); // A deadline that passed moves the rows and their buttons.
    }

    private void OnMetricsTick()
    {
        _tick++;
        if (_tick == 6) GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, true, true); // What starting up needed for a moment.
        if (_demo != null) return;
        ReloadIfChanged();
        if (!AnyVisible()) return;
        Native.GetSystemPowerStatus(out var power);
        if (power.ACLineStatus == 0 && _tick % 3 != 0) return; // A third of the work on battery.
        _jobs.Tick();
        if (WidgetCatalog.Sync(_all, this)) { Attach(false); return; }
        foreach (var w in _shown) if (TickSafely(w)) Repaint(w);
    }

    private readonly HashSet<string> _faulty = new();

    /// <summary>A faulty widget must not stop the others. Its error is logged once.</summary>
    private bool TickSafely(Widget w)
    {
        try { return w.Tick(); }
        catch (Exception ex) { if (_faulty.Add(w.Id)) Log.Write($"tick {w.Id}: {ex.GetType().Name}: {ex.Message}"); return false; }
    }

    private void ReloadIfChanged()
    {
        DateTime stamp;
        try { stamp = Config.StampOf(); } catch (IOException) { return; }
        if (stamp == Config.Stamp) return;
        Config = Config.Load();
        WidgetSettings.Reload();
        WidgetCatalog.Sync(_all, this);
        Attach(true);
        _jobs.Tick();
        StartTimers();
    }

    private void OnPomodoroTick()
    {
        if (Pomodoro.Tick(Config)) { _pomodoro?.Invalidate(); _pomodoro = null; NSSound.FromName("Glass")?.Play(); }
        Repaint(_all.OfType<PomodoroWidget>().First());
    }

    // ---- menu ----------------------------------------------------------------------------------------------------

    private void BuildMenu()
    {
        var menu = new NSMenu { UserInterfaceLayoutDirection = Lang.Rtl ? NSUserInterfaceLayoutDirection.RightToLeft : NSUserInterfaceLayoutDirection.LeftToRight };
        void Item(NSMenu to, string text, Action act, bool on = false) => to.AddItem(new NSMenuItem(text, (_, _) => Post(act)) { State = on ? NSCellStateValue.On : NSCellStateValue.Off });
        Item(menu, Lang.T("Refresh now"), () => { Web.ForgetPlace(); foreach (var w in _shown) w.OnUserRefresh(); _jobs.ForceAll(); _jobs.Tick(); });
        menu.AddItem(NSMenuItem.SeparatorItem);
        var languages = new NSMenu();
        foreach (var (code, name) in Lang.Choices) Item(languages, name, () => { Config.Save(("language", code)); ReloadIfChanged(); }, code == Lang.Code);
        menu.AddItem(new NSMenuItem(Lang.Code == "en" ? "Language" : Lang.T("Language") + " (Language)") { Submenu = languages });
        Item(menu, Lang.T("Edit settings"), () => Open(Config.ConfigPath));
        Item(menu, Lang.T("Open the settings folder"), () => Open(Config.Dir));
        menu.AddItem(NSMenuItem.SeparatorItem);
        Item(menu, Lang.T("Exit"), () => NSApplication.SharedApplication.Terminate(NSApplication.SharedApplication));
        _menu.Menu = menu;
    }

    public void Dispose()
    {
        foreach (var t in new[] { _clock, _metrics, _pomodoro }) t?.Invalidate();
        ClearTargets();
        foreach (var w in _walls) w.Dispose();
        _walls.Clear();
    }
}
