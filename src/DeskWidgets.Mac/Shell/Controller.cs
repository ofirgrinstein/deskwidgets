using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using AppKit;
using Foundation;
using ServiceManagement;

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
    private long _collectedAt;
    private int _tick, _returnAt = 6; // By then the first downloads are done.
    private Alert? _alert;
    private Editor? _editor;
    private readonly Dictionary<Command, (Action Front, IDisposable Window)> _dialogs = new();
    private static readonly string SwapPath = Path.Combine(Config.Dir, "screens-swapped");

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
            Config = Load();
            _all = WidgetCatalog.Create(this);
            WidgetCatalog.Sync(_all, this);
        }
        Web = new Web(() => Config);
        _jobs = new Scheduler(Redraw);
        _menu = NSStatusBar.SystemStatusBar.CreateStatusItem(NSStatusItemLength.Square);
        if (_menu.Button is { } button) button.Image = NSImage.GetSystemSymbol(AppIcon.Symbol, "DeskWidgets");
        Attach(true);
        StartTimers();
        if (_demo == null) { _jobs.Tick(); if (!Welcome.Seen) Post(() => ShowWelcome(true)); }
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

    /// <summary>The settings of this computer. The cleaning of temporary files is made for Windows, so there is no button for it here.</summary>
    private static Config Load() { var cfg = Config.Load(); cfg.Maintenance = false; return cfg; }

    public void Do(Command command)
    {
        Log.Trace("command " + command);
        switch (command)
        {
            case Command.Arrange: StartEditor(); break;
            case Command.Background: StartEditor(); if (_editor is { BackgroundsOpen: false } e) e.ToggleBackgrounds(); break;
            case Command.Guide: ShowWelcome(false); break;
            case Command.Setup: ShowWelcome(true); break;
            case Command.Connect: OpenDialog(command, () => new SourcesDialog(Config.Accent)); break;
            case Command.NewEvent: OpenDialog(command, () => new EntryDialog(Config.Accent, Open)); break;
            case Command.NewTask: OpenDialog(command, () => new EntryDialog(Config.Accent, Open, true), () => { Repaint(_all.OfType<TasksWidget>().First()); SyncButtons(); }); break;
            case Command.SwapScreens:
                try { if (File.Exists(SwapPath)) File.Delete(SwapPath); else File.WriteAllText(SwapPath, "swapped"); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("swap: " + ex.Message); }
                Attach(false);
                break;
            case Command.FitScreens: Zoom.FitAll(); Attach(false); break;
            // A Mac lets no app read or change this, so the real switch opens.
            case Command.ToggleDoNotDisturb: Open("x-apple.systempreferences:com.apple.Focus-Settings.extension"); break;
            case Command.PomodoroChanged:
                _pomodoro?.Invalidate(); _pomodoro = null;
                // The one-second timer exists only while the countdown runs, so a stopped timer costs nothing.
                if (Pomodoro.Running) _pomodoro = Every(1, 0.1, OnPomodoroTick);
                Repaint(PomodoroWidget);
                break;
        }
    }

    /// <summary>Opens something right after the start (--open), to try it without a hand on the menu.</summary>
    public void Redirect(Command command) => Post(() => Do(command));

    /// <summary>Paints everything twenty times a second (--busy), to see within a minute whether long use would eat memory.</summary>
    public void Busy() => Every(0.05, 0, () => { foreach (var w in _walls) w.InvalidateAll(); });

    private PomodoroWidget PomodoroWidget => _all.OfType<PomodoroWidget>().First();

    private void OpenDialog(Command command, Func<Dialog> make, Action? closed = null)
    {
        if (_dialogs.TryGetValue(command, out var open)) { open.Front(); return; }
        var window = make();
        _dialogs[command] = (window.Activate, window);
        window.Closed += () => { _dialogs.Remove(command); closed?.Invoke(); ReloadIfChanged(); };
        window.Show();
    }

    /// <param name="setup">Asks about screens and widgets first. Otherwise only the short guide.</param>
    private void ShowWelcome(bool setup)
    {
        var monitors = SortedMonitors();
        if (_editor != null || monitors.Count == 0) return;
        // One window for both, under one key. "Arrange" is posted, so that the window is gone before the desktop opens for it.
        if (_dialogs.TryGetValue(Command.Guide, out var open)) { open.Front(); return; }
        var window = new Welcome(monitors, File.Exists(Layout.FilePath) ? Layout.Load() : null, setup, (Config.Background, Config.BackgroundFile),
            code => { SaveSettings(("language", code)); ReloadIfChanged(); },
            (id, file) => { SaveSettings(("background", id), ("backgroundFile", file)); ReloadIfChanged(); },
            SaveLayout, type => OpenDialog(Command.Connect, () => new SourcesDialog(Config.Accent, type)), () => Post(StartEditor));
        _dialogs[Command.Guide] = (window.Activate, window);
        window.FormClosed += (_, _) => { _dialogs.Remove(Command.Guide); _returnAt = _tick + 2; ReloadIfChanged(); };
        window.Show();
        window.Activate();
    }

    private void SaveLayout(List<ScreenLayout> screens)
    {
        try { Layout.Save(screens); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("save layout: " + ex.Message); return; }
        Attach(false);
        _jobs.Tick();
    }

    private static void SaveSettings(params (string, string)[] values)
    {
        try { Config.Save(values); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("save settings: " + ex.Message); }
    }

    // ---- arranging on the desktop --------------------------------------------------------------------------------

    private void StartEditor()
    {
        if (_editor != null) return;
        var monitors = SortedMonitors();
        if (monitors.Count == 0) return;
        NSApplication.SharedApplication.ActivateIgnoringOtherApps(true);
        _editor = new Editor(this, _all, monitors, _demo ?? Layout.Load(), EndEditor, widgets => { if (_demo != null) return; _jobs.Use(widgets, false); _jobs.Tick(); foreach (var w in widgets) TickSafely(w); });
    }

    private void EndEditor(List<ScreenLayout>? result, (string Key, string Value)[] values)
    {
        var editor = _editor;
        if (editor == null) return;
        _editor = null;
        if (_demo != null) { if (result != null) { _demo.Clear(); _demo.AddRange(result); } }
        else
        {
            bool saved = false;
            if (result != null)
                try { WidgetSettings.Save(); Layout.Save(result); saved = true; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("save layout: " + ex.Message); }
            if (!saved) WidgetSettings.Reload();
            if (values.Length > 0) SaveSettings(values);
            Config = Load();
            WidgetCatalog.Sync(_all, this);
        }
        // The desktop is ready before the windows above it go away, so nothing flashes.
        Attach(Array.Exists(values, v => v.Key == "language"));
        if (_demo == null) _jobs.Tick();
        editor.Dispose();
        _returnAt = _tick + 2;
    }

    public void Open(string target) => Run(target);
    /// <summary>In the text editor, whatever usually opens such a file.</summary>
    private static void OpenText(string file) => Run("-t", file);

    private static void Run(params string[] args)
    {
        try { Process.Start(new ProcessStartInfo("/usr/bin/open", args) { UseShellExecute = false })?.Dispose(); }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { Log.Write("open: " + ex.Message); }
    }

    // ---- screens -------------------------------------------------------------------------------------------------

    /// <summary>The first list goes to the largest screen as seen after scaling; "swap" turns the order around.</summary>
    private static List<Native.Monitor> SortedMonitors()
    {
        var monitors = Native.Monitors();
        monitors.Sort((a, b) => (b.Bounds.Width * b.Bounds.Height / (b.Scale * b.Scale)).CompareTo(a.Bounds.Width * a.Bounds.Height / (a.Scale * a.Scale)));
        if (monitors.Count > 1 && File.Exists(SwapPath)) monitors.Reverse();
        return monitors;
    }

    /// <summary>Builds the walls again: at start, and after any change to screens, settings or layout.</summary>
    private void Attach(bool restartJobs)
    {
        ClearTargets();
        foreach (var w in _walls) w.Dispose();
        _walls.Clear();
        BuildMenu();
        var monitors = SortedMonitors();
        if (_editor != null && !_editor.SameMonitors(monitors)) Post(() => _editor?.Abort());
        if (monitors.Count == 0) return;
        var screens = _demo != null ? Enumerable.Range(0, monitors.Count).Select(i => _demo[i % _demo.Count]).ToList() : Layout.ForMonitors(Layout.Load(), monitors.Count);
        _shown = new();
        for (int i = 0; i < monitors.Count; i++)
        {
            var screen = Editor.ScreenFor(monitors[i], Zoom.Get(i), Config);
            var spots = Arranger.Place(screens[i], id => _all.Find(w => w.Id == id) is { } w ? WidgetCatalog.ShapeOf(w) : null, screen.Size, screen.IconSpace, screen.Zoom, Lang.Rtl, screen.IconSpaceRight);
            var widgets = spots.ConvertAll(s => _all.Find(w => w.Id == s.Id)!);
            _shown.AddRange(widgets);
            _walls.Add(new Wall(monitors[i], widgets, spots, Config));
        }
        if (_demo == null) { _jobs.Use(_shown, restartJobs); foreach (var w in _shown) TickSafely(w); }
        SyncButtons();
    }

    private void Repaint(Widget widget)
    {
        _editor?.Refresh(widget);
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
        if (!same && Log.Verbose) foreach (var (monitor, spot) in spots) { var at = monitor.ToPoints(spot.Rect); Log.Trace(FormattableString.Invariant($"button at {at.X + at.Width / 2:0} {NSScreen.Screens[0].Frame.Height - at.Y - at.Height / 2:0}")); }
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
        if (!AnyVisible() && _editor == null) return;
        foreach (var w in _editor?.Session.Screens.SelectMany(s => s.Items).Select(i => i.Widget).ToList() ?? _shown) if (w.EveryMinute) Repaint(w);
        SyncButtons(); // A deadline that passed moves the rows and their buttons.
    }

    private void OnMetricsTick()
    {
        _tick++;
        if (_tick == _returnAt && _editor == null) // What starting up or arranging needed for a moment.
        {
            System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, true, true);
        }
        // Small objects of .NET hold larger ones of the Mac, which it does not count. So it is told when to look.
        else if (GC.GetTotalAllocatedBytes() - _collectedAt > 4 << 20) { _collectedAt = GC.GetTotalAllocatedBytes(); GC.Collect(1); }
        if (_demo != null) return;
        ShowReminders();
        if (_editor != null) return; // Settings and new files are picked up when it closes.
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
        if (_editor != null || _demo != null) return;
        DateTime stamp;
        try { stamp = Config.StampOf(); } catch (IOException) { return; }
        if (stamp == Config.Stamp) return;
        Config = Load();
        WidgetSettings.Reload();
        WidgetCatalog.Sync(_all, this);
        Attach(true);
        _jobs.Tick();
        StartTimers();
    }

    // ---- alerts --------------------------------------------------------------------------------------------------

    private void ShowReminders()
    {
        foreach (var (start, title) in Reminders.Due())
            if (_walls.Count > 0) new Alert(_walls[0].Monitor, start.ToString("dd/MM HH:mm", System.Globalization.CultureInfo.InvariantCulture) + "  ·  " + title, null, Config.Accent, null).Show();
    }

    private void OnPomodoroTick()
    {
        if (Pomodoro.Tick(Config))
        {
            _pomodoro?.Invalidate(); _pomodoro = null;
            NSSound.FromName("Glass")?.Play();
            ShowPomodoroAlert();
        }
        Repaint(PomodoroWidget);
    }

    private void ShowPomodoroAlert()
    {
        if (_walls.Count == 0) return;
        _alert?.Close();
        bool breakNext = Pomodoro.Mode != PomodoroMode.Focus;
        string next = Lang.T(!breakNext ? "Start focus" : Pomodoro.Mode == PomodoroMode.LongBreak ? "Start a long break" : "Start a break");
        var alert = new Alert(_walls[0].Monitor, Lang.T(breakNext ? "Focus round complete" : "The break is over"), next, breakNext ? Canvas.Good : Config.Accent, () => { Pomodoro.Toggle(Config); Do(Command.PomodoroChanged); });
        alert.FormClosed += (_, _) => { if (_alert == alert) _alert = null; };
        _alert = alert;
        alert.Show();
    }

    // ---- menu ----------------------------------------------------------------------------------------------------

    private static void OpenAtLogin(bool on)
    {
        NSError? problem;
        bool done = on ? SMAppService.MainApp.Register(out problem) : SMAppService.MainApp.Unregister(out problem);
        if (done && SMAppService.MainApp.Status != SMAppServiceStatus.RequiresApproval) return;
        Log.Write("open at login: " + (problem?.LocalizedDescription ?? "needs approval"));
        SMAppService.OpenSystemSettingsLoginItems(); // The user can settle it there.
    }

    private void BuildMenu()
    {
        NSMenu New() => new() { UserInterfaceLayoutDirection = Lang.Rtl ? NSUserInterfaceLayoutDirection.RightToLeft : NSUserInterfaceLayoutDirection.LeftToRight };
        var menu = New();
        // Posted, because an action may rebuild this menu.
        void Named(NSMenu to, string text, Action act, bool on = false) => to.AddItem(new NSMenuItem(text, (_, _) => Post(act)) { State = on ? NSCellStateValue.On : NSCellStateValue.Off });
        void Item(NSMenu to, string text, Action act) => Named(to, Lang.T(text), act);
        void Line() => menu.AddItem(NSMenuItem.SeparatorItem);
        Item(menu, "Arrange widgets", () => Do(Command.Arrange));
        Item(menu, "Background", () => Do(Command.Background));
        Item(menu, "Connect services", () => Do(Command.Connect));
        Item(menu, "Refresh now", () => { if (_demo != null) return; Web.ForgetPlace(); foreach (var w in _shown) w.OnUserRefresh(); _jobs.ForceAll(); _jobs.Tick(); });
        Line();
        Item(menu, "New task", () => Do(Command.NewTask));
        Item(menu, "New calendar event", () => Do(Command.NewEvent));
        Item(menu, "Edit the note", () => OpenText(Config.NotesPath));
        Line();
        int screens = Math.Clamp(Native.Monitors().Count, 1, Layout.MaxScreens);
        var layouts = _demo ?? Layout.Load();
        for (int i = 0; i < screens; i++)
        {
            int screen = i;
            if (i < layouts.Count && !layouts[i].Auto) continue; // Arranged by hand: each widget has its own size there.
            var size = New();
            Item(size, "Larger", () => { Zoom.Change(screen, 0.1f); Attach(false); });
            Item(size, "Smaller", () => { Zoom.Change(screen, -0.1f); Attach(false); });
            Item(size, "Normal", () => { Zoom.Change(screen, 0); Attach(false); });
            menu.AddItem(new NSMenuItem(Lang.T("Text size, screen {0}", i + 1)) { Submenu = size });
        }
        Item(menu, "Largest text that fits", () => Do(Command.FitScreens));
        if (screens > 1) Item(menu, "Swap screens", () => Do(Command.SwapScreens));
        var languages = New();
        foreach (var (code, name) in Lang.Choices) Named(languages, name, () => { if (_editor != null) return; SaveSettings(("language", code)); ReloadIfChanged(); }, code == Lang.Code);
        menu.AddItem(new NSMenuItem(Lang.Code == "en" ? "Language" : Lang.T("Language") + " (Language)") { Submenu = languages }); // Readable to someone who does not know the current one.
        bool starts = SMAppService.MainApp.Status == SMAppServiceStatus.Enabled;
        Named(menu, Lang.T("Open at login"), () => { OpenAtLogin(!starts); BuildMenu(); }, starts);
        Item(menu, "Screens and widgets", () => Do(Command.Setup));
        Item(menu, "Short guide", () => Do(Command.Guide));
        Item(menu, "Edit settings", () => OpenText(Config.ConfigPath));
        Item(menu, "Open the settings folder", () => Open(Config.Dir));
        Line();
        Item(menu, "Exit", () => NSApplication.SharedApplication.Terminate(NSApplication.SharedApplication));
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
