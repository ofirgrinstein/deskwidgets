using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DeskWidgets;

/// <summary>
/// Hidden top-level window: owns the walls, the click targets and the timers, and receives the broadcasts a child
/// window never sees (Explorer restart, display changes, sleep, session lock).
/// </summary>
internal sealed class Controller : NativeWindow, IHost, IDisposable
{
    public const int WM_QUIT_APP = Native.WM_APP + 9;
    private const int WM_RUN = Native.WM_APP + 1;
    private static readonly string SwapPath = Path.Combine(Config.Dir, "screens-swapped");
    private static readonly UIntPtr TimerMetrics = new(1), TimerClock = new(2), TimerPomodoro = new(3);

    private readonly int _taskbarCreated = Native.RegisterWindowMessage("TaskbarCreated");
    private readonly ConcurrentQueue<Action> _queue = new();
    private readonly List<Wall> _walls = new();
    private readonly List<(Rectangle Rect, ClickTarget Window)> _targets = new();
    private List<Hotspot> _hotspots = new();
    private readonly Scheduler _jobs;
    private readonly List<Widget> _all;
    private readonly NotifyIcon _tray;
    private List<Widget> _shown = new();
    private IntPtr _desktop;
    private bool _locked, _dndBusy, _asking;
    private int _tick, _returnAt = 6; // By then the first downloads are done.
    private DateTime _dndCheckAfter, _shownDay = DateTime.Today;
    private Alert? _alert;
    private Process? _maintenance;
    private readonly Dictionary<Command, Form> _dialogs = new();
    private Editor? _editor;

    public Config Config { get; private set; }
    public Web Web { get; }

    public Controller()
    {
        Config = Config.Load();
        Web = new Web(() => Config);
        _all = WidgetCatalog.Create(this);
        WidgetCatalog.Sync(_all, this);
        Pomodoro.DoNotDisturb = Native.DoNotDisturb();
        CreateHandle(new CreateParams { Caption = Program.ControllerTitle, Style = Native.WS_POPUP, ExStyle = Native.WS_EX_TOOLWINDOW });
        _jobs = new Scheduler(w => Post(() => { Repaint(w); SyncButtons(); }));
        Native.WTSRegisterSessionNotification(Handle, 0);
        _tray = new NotifyIcon { Icon = MakeIcon(), Visible = true };
        Tools.Result = Maintenance.Load();
        Attach(true);
        StartMetricsTimer();
        ScheduleClock();
        _jobs.Tick();
        if (!Welcome.Seen) Post(() => ShowWelcome(true));
    }

    private ToolsWidget Tools => _all.OfType<ToolsWidget>().First();
    private PomodoroWidget PomodoroWidget => _all.OfType<PomodoroWidget>().First();

    // ---- IHost ---------------------------------------------------------------------------------------------------

    /// <summary>Runs on the UI thread, after the current message.</summary>
    private void Post(Action action) { _queue.Enqueue(action); Native.PostMessage(Handle, WM_RUN, IntPtr.Zero, IntPtr.Zero); }

    public void Redraw(Widget widget) => Post(() => { Repaint(widget); SyncButtons(); });

    public void Do(Command command)
    {
        switch (command)
        {
            case Command.Arrange: StartEditor(); break;
            case Command.Background: StartEditor(); if (_editor is { BackgroundsOpen: false } e) e.ToggleBackgrounds(); break;
            case Command.Guide: ShowWelcome(false); break;
            case Command.Setup: ShowWelcome(true); break;
            case Command.Connect: Open(command, () => new SourcesDialog(Config.Accent)); break;
            case Command.NewEvent: Open(command, () => new EntryDialog(Config.Accent)); break;
            case Command.NewTask: Open(command, () => new EntryDialog(Config.Accent, true), () => { Repaint(_all.OfType<TasksWidget>().First()); SyncButtons(); }); break;
            case Command.SwapScreens:
                try { if (File.Exists(SwapPath)) File.Delete(SwapPath); else File.WriteAllText(SwapPath, "swapped"); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("swap: " + ex.Message); }
                Attach(false);
                break;
            case Command.FitScreens: Zoom.FitAll(); Attach(false); break;
            case Command.Maintain: StartMaintenance(); break;
            case Command.ToggleDoNotDisturb: ToggleDoNotDisturb(); break;
            case Command.PomodoroChanged:
                // The one-second timer exists only while the countdown runs, so a stopped timer costs nothing.
                if (Pomodoro.Running) Native.SetCoalescableTimer(Handle, TimerPomodoro, 1000, IntPtr.Zero, 100);
                else Native.KillTimer(Handle, TimerPomodoro);
                Repaint(PomodoroWidget);
                break;
        }
    }

    private void Open(Command command, Func<Form> make, Action? closed = null)
    {
        if (_dialogs.TryGetValue(command, out var open)) { open.Activate(); return; }
        var form = make();
        _dialogs[command] = form;
        form.FormClosed += (_, _) => { _dialogs.Remove(command); closed?.Invoke(); ReloadIfChanged(); };
        form.Show();
        form.Activate();
    }

    public void Open(string target) => Launch(target);

    /// <param name="setup">Asks about screens and widgets first. Otherwise only the short guide.</param>
    private void ShowWelcome(bool setup)
    {
        var monitors = SortedMonitors();
        if (_editor != null || monitors.Count == 0) return;
        // One window for both, under one key. "Arrange" is posted, so that the window is gone before the desktop opens for it.
        Open(Command.Guide, () => new Welcome(monitors, File.Exists(Layout.FilePath) ? Layout.Load() : null, setup, (Config.Background, Config.BackgroundFile),
            code => { SaveSettings(("language", code)); ReloadIfChanged(); },
            (id, file) => { SaveSettings(("background", id), ("backgroundFile", file)); ReloadIfChanged(); },
            SaveLayout, type => Open(Command.Connect, () => new SourcesDialog(Config.Accent, null, type)), () => Post(() => StartEditor())), () => _returnAt = _tick + 2);
    }

    private void SaveLayout(List<ScreenLayout> screens)
    {
        try { Layout.Save(screens); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("save layout: " + ex.Message); return; }
        Attach(false);
        _jobs.Tick();
    }

    // ---- arranging on the desktop --------------------------------------------------------------------------------

    private void StartEditor()
    {
        if (_editor != null) return;
        var monitors = SortedMonitors();
        if (monitors.Count == 0) return;
        _editor = new Editor(this, _all, monitors, Layout.Load(), EndEditor, widgets => { _jobs.Use(widgets, false); _jobs.Tick(); foreach (var w in widgets) TickSafely(w); });
    }

    private void EndEditor(List<ScreenLayout>? result, (string Key, string Value)[] values)
    {
        var editor = _editor;
        if (editor == null) return;
        _editor = null;
        bool saved = false;
        if (result != null)
            try { WidgetSettings.Save(); Layout.Save(result); saved = true; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("save layout: " + ex.Message); }
        if (!saved) WidgetSettings.Reload();
        if (values.Length > 0) SaveSettings(values);
        // The desktop is ready before the windows above it go away, so nothing flashes.
        Config = Config.Load();
        WidgetCatalog.Sync(_all, this);
        Attach(Array.Exists(values, v => v.Key == "language"));
        _jobs.Tick();
        editor.Dispose();
        _returnAt = _tick + 2;
    }

    private static void SaveSettings(params (string, string)[] values)
    {
        try { Config.Save(values); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("save settings: " + ex.Message); }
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
        _desktop = Native.FindWallpaperHost();
        if (_desktop == IntPtr.Zero) { Log.Write("wallpaper host not found"); return; }

        var monitors = SortedMonitors();
        if (_editor != null && !_editor.SameMonitors(monitors)) Post(() => _editor?.Abort());
        if (monitors.Count == 0) return;
        var screens = Layout.ForMonitors(Layout.Load(), monitors.Count);
        _shown = new();
        for (int i = 0; i < monitors.Count; i++)
        {
            var screen = Editor.ScreenFor(monitors[i], Zoom.Get(i), Config);
            var spots = Arranger.Place(screens[i], id => _all.Find(w => w.Id == id) is { } w ? WidgetCatalog.ShapeOf(w) : null, screen.Size, screen.IconSpace, screen.Zoom, Lang.Rtl, screen.IconSpaceRight);
            var widgets = spots.ConvertAll(s => _all.Find(w => w.Id == s.Id)!);
            _shown.AddRange(widgets);
            _walls.Add(new Wall(_desktop, monitors[i], widgets, spots, Config));
        }
        _jobs.Use(_shown, restartJobs);
        foreach (var w in _shown) TickSafely(w);
        SyncButtons();
    }

    private void Repaint(Widget widget)
    {
        _editor?.Refresh(widget);
        foreach (var w in _walls) if (w.Stale || Covered(w)) w.Stale = true; else w.Invalidate(widget);
    }

    /// <summary>
    /// True when the active window covers this whole monitor. SHQueryUserNotificationState is not usable here: it also
    /// reports "busy" for a full-screen window on another monitor and for overlays.
    /// </summary>
    private bool Covered(Wall wall)
    {
        if (_locked) return true;
        IntPtr top = Native.GetForegroundWindow();
        if (top == IntPtr.Zero || !Native.GetWindowRect(top, out var rc) || Native.ClassOf(top) is "Progman" or "WorkerW") return false;
        return rc.ToRect().Contains(wall.Monitor.Work);
    }

    /// <summary>Repaints screens that were covered and show again. Returns false while no screen can be seen.</summary>
    private bool AnyVisible()
    {
        bool any = false;
        foreach (var w in _walls)
        {
            if (Covered(w)) { w.Stale = true; continue; }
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
        var spots = new List<Hotspot>();
        foreach (var wall in _walls)
            foreach (var s in wall.Renderer.Buttons())
                spots.Add(s with { Rect = new Rectangle(s.Rect.Location + (Size)wall.Monitor.Bounds.Location, s.Rect.Size) });
        bool same = spots.Count == _targets.Count;
        for (int i = 0; same && i < spots.Count; i++) same = spots[i].Rect == _targets[i].Rect;
        if (same) { _hotspots = spots; return; }

        ClearTargets();
        _hotspots = spots;
        var progman = Native.FindWindow("Progman", null);
        for (int i = 0; i < spots.Count; i++)
        {
            int index = i;
            // Posted, because the action may rebuild the very window that was clicked.
            _targets.Add((spots[i].Rect, new ClickTarget(progman, spots[i].Rect, () => Post(() => { if (index < _hotspots.Count) _hotspots[index].Click(); }))));
        }
    }

    // ---- timers --------------------------------------------------------------------------------------------------

    private void StartMetricsTimer() => Native.SetCoalescableTimer(Handle, TimerMetrics, (uint)Config.MetricsSeconds * 1000, IntPtr.Zero, 500);

    /// <summary>Wakes exactly when the displayed minute changes, so the clock never needs a one-second timer.</summary>
    private void ScheduleClock()
    {
        var now = DateTime.Now;
        Native.SetCoalescableTimer(Handle, TimerClock, (uint)Math.Max(50, (60 - now.Second) * 1000 - now.Millisecond + 30), IntPtr.Zero, 0);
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

    /// <summary>With --trace: what the app itself uses, once a minute.</summary>
    private void TraceUsage()
    {
        if (!Log.Verbose || Environment.TickCount64 - _usageAt < 60_000) return;
        using var me = Process.GetCurrentProcess();
        double cpu = me.TotalProcessorTime.TotalMilliseconds, seconds = (Environment.TickCount64 - _usageAt) / 1000.0;
        Log.Trace(string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"usage: {(cpu - _usageCpu) / seconds / 10:0.00}% of one core, {me.PrivateMemorySize64 >> 20} MB private, {me.WorkingSet64 >> 20} MB in memory, {me.HandleCount} handles{(_editor != null ? ", arranging" : "")}"));
        _usageAt = Environment.TickCount64; _usageCpu = cpu;
    }
    private long _usageAt = Environment.TickCount64;
    private double _usageCpu;

    /// <summary>Gives back what starting up or arranging needed for a moment. Not done regularly: collecting costs work too.</summary>
    private static void ReturnMemory()
    {
        System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, true, true);
    }

    private void OnMetricsTick()
    {
        _tick++;
        if (_tick == _returnAt && _editor == null) ReturnMemory();
        TraceUsage();
        ShowReminders();
        RefreshDoNotDisturb();
        foreach (var t in _targets) t.Window.RestoreIfMinimized();
        // Explorer can drop the window behind the icons (restart, crash): rebuild instead of staying blank.
        if (_desktop == IntPtr.Zero || !Native.IsWindow(_desktop) || _walls.Exists(w => !w.Alive)) Attach(false);
        if (_editor != null) return; // Settings and new files are picked up when it closes.
        ReloadIfChanged();
        if (!AnyVisible()) return;
        if (OnBattery() && _tick % 3 != 0) return; // A third of the work on battery.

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

    private static bool OnBattery() { Native.GetSystemPowerStatus(out var p); return p.ACLineStatus == 0; }

    private void ReloadIfChanged()
    {
        if (_editor != null) return;
        DateTime stamp;
        try { stamp = Config.StampOf(); } catch (IOException) { return; }
        if (stamp == Config.Stamp) return;
        Log.Trace("settings reloaded");
        Config = Config.Load();
        WidgetSettings.Reload();
        WidgetCatalog.Sync(_all, this);
        Attach(true);
        _jobs.Tick();
        StartMetricsTimer();
    }

    // ---- timer, reminders, Do Not Disturb, maintenance -----------------------------------------------------------

    private Native.Monitor? AlertMonitor => _walls.Count > 0 ? _walls[0].Monitor : Native.Monitors().Find(m => m.Primary);

    private void ShowReminders()
    {
        foreach (var (start, title) in Reminders.Due())
            if (AlertMonitor is { } monitor) new Alert(monitor, start.ToString("dd/MM HH:mm", System.Globalization.CultureInfo.InvariantCulture) + "  ·  " + title, null, Config.Accent, null).Show();
    }

    private void OnPomodoroTick()
    {
        if (Pomodoro.Tick(Config))
        {
            Native.KillTimer(Handle, TimerPomodoro);
            System.Media.SystemSounds.Exclamation.Play();
            ShowPomodoroAlert();
        }
        Repaint(PomodoroWidget);
    }

    private void ShowPomodoroAlert()
    {
        if (AlertMonitor is not { } monitor) return;
        _alert?.Close();
        bool breakNext = Pomodoro.Mode != PomodoroMode.Focus;
        string next = Lang.T(!breakNext ? "Start focus" : Pomodoro.Mode == PomodoroMode.LongBreak ? "Start a long break" : "Start a break");
        var alert = new Alert(monitor, Lang.T(breakNext ? "Focus round complete" : "The break is over"), next, breakNext ? Canvas.Good : Config.Accent, () => { Pomodoro.Toggle(Config); Do(Command.PomodoroChanged); });
        alert.FormClosed += (_, _) => { if (_alert == alert) _alert = null; };
        _alert = alert;
        alert.Show();
    }

    private void ToggleDoNotDisturb()
    {
        if (_dndBusy) return;
        _dndBusy = true;
        bool want = Pomodoro.DoNotDisturb != true;
        Task.Run(() =>
        {
            int exit = -1;
            try
            {
                using var helper = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--dnd " + (want ? "on" : "off")) { UseShellExecute = false, CreateNoWindow = true });
                if (helper != null) { if (helper.WaitForExit(8000)) exit = helper.ExitCode; else helper.Kill(); }
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { Log.Write("do not disturb: " + ex.Message); }
            Post(() =>
            {
                _dndBusy = false;
                if (exit == 0) { Pomodoro.DoNotDisturb = want; _dndCheckAfter = DateTime.Now.AddSeconds(10); } // The shell's notification may lag behind.
                else
                {
                    // Never show a state Windows did not actually enter: hand over to the real switch instead.
                    Log.Write($"do not disturb: helper exit {exit}; opening settings");
                    Launch("ms-settings:notifications");
                }
                Repaint(PomodoroWidget);
            });
        });
    }

    private void RefreshDoNotDisturb()
    {
        if (_dndBusy || DateTime.Now < _dndCheckAfter || !_shown.Contains(PomodoroWidget)) return;
        var now = Native.DoNotDisturb();
        if (now == Pomodoro.DoNotDisturb) return;
        Pomodoro.DoNotDisturb = now;
        Repaint(PomodoroWidget);
    }

    /// <summary>Runs in its own background-priority process, so nothing competes with real work.</summary>
    private void StartMaintenance()
    {
        if (_maintenance != null || _asking || !Config.Maintenance) return;
        _asking = true;
        var options = Lang.Rtl ? MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign : 0;
        var answer = MessageBox.Show(Lang.T("This permanently deletes old temporary files, crash dumps and error reports. Continue?"), Lang.T("Computer maintenance"), MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2, options);
        _asking = false;
        if (answer != DialogResult.OK) return;
        try
        {
            var p = new Process { StartInfo = new ProcessStartInfo(Environment.ProcessPath!, "--maintain") { UseShellExecute = false, CreateNoWindow = true }, EnableRaisingEvents = true };
            p.Exited += (_, _) => Post(() =>
            {
                _maintenance?.Dispose(); _maintenance = null;
                Tools.Running = false; Tools.Result = Maintenance.Load();
                Repaint(Tools);
            });
            p.Start();
            _maintenance = p;
            Tools.Running = true;
            Repaint(Tools);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { Log.Write("maintenance: " + ex.Message); }
    }

    // ---- tray ----------------------------------------------------------------------------------------------------

    private Icon MakeIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var back = new SolidBrush(Color.FromArgb(0x15, 0x1A, 0x24));
            using var pen = new Pen(Config.Accent, 3);
            g.FillEllipse(back, 1, 1, 30, 30);
            g.DrawEllipse(pen, 3, 3, 26, 26);
            using var hands = new Pen(Color.FromArgb(0xF2, 0xF6, 0xFC), 3) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round };
            g.DrawLine(hands, 16, 16, 16, 9);
            g.DrawLine(hands, 16, 16, 21, 19);
        }
        IntPtr handle = bmp.GetHicon();
        var icon = (Icon)Icon.FromHandle(handle).Clone();
        Native.DestroyIcon(handle);
        return icon;
    }

    private void BuildMenu()
    {
        var menu = new ContextMenuStrip { RightToLeft = Lang.Rtl ? RightToLeft.Yes : RightToLeft.No };
        // Posted, because an action may rebuild this menu.
        void Item(ToolStripItemCollection to, string text, Action act) => to.Add(Lang.T(text), null, (_, _) => Post(act));
        Item(menu.Items, "Arrange widgets", () => Do(Command.Arrange));
        Item(menu.Items, "Background", () => Do(Command.Background));
        Item(menu.Items, "Connect services", () => Do(Command.Connect));
        Item(menu.Items, "Refresh now", () => { Web.ForgetPlace(); foreach (var w in _shown) w.OnUserRefresh(); _jobs.ForceAll(); _jobs.Tick(); });
        menu.Items.Add(new ToolStripSeparator());
        Item(menu.Items, "New task", () => Do(Command.NewTask));
        Item(menu.Items, "New calendar event", () => Do(Command.NewEvent));
        Item(menu.Items, "Edit the note", () => Launch("notepad.exe", Config.NotesPath));
        menu.Items.Add(new ToolStripSeparator());
        int screens = Math.Clamp(Native.Monitors().Count, 1, Layout.MaxScreens);
        var layouts = Layout.Load();
        for (int i = 0; i < screens; i++)
        {
            int screen = i;
            if (i < layouts.Count && !layouts[i].Auto) continue; // Arranged by hand: each widget has its own size there.
            var size = new ToolStripMenuItem(Lang.T("Text size, screen {0}", i + 1));
            Item(size.DropDownItems, "Larger", () => { Zoom.Change(screen, 0.1f); Attach(false); });
            Item(size.DropDownItems, "Smaller", () => { Zoom.Change(screen, -0.1f); Attach(false); });
            Item(size.DropDownItems, "Normal", () => { Zoom.Change(screen, 0); Attach(false); });
            menu.Items.Add(size);
        }
        Item(menu.Items, "Largest text that fits", () => Do(Command.FitScreens));
        if (screens > 1) Item(menu.Items, "Swap screens", () => Do(Command.SwapScreens));
        var languages = new ToolStripMenuItem(Lang.Code == "en" ? "Language" : Lang.T("Language") + " (Language)"); // Readable to someone who does not know the current one.
        foreach (var (code, name) in Lang.Choices)
            languages.DropDownItems.Add(new ToolStripMenuItem(name, null, (_, _) => Post(() => { if (_editor != null) return; SaveSettings(("language", code)); ReloadIfChanged(); })) { Checked = code == Lang.Code });
        menu.Items.Add(languages);
        Item(menu.Items, "Screens and widgets", () => Do(Command.Setup));
        Item(menu.Items, "Short guide", () => Do(Command.Guide));
        Item(menu.Items, "Edit settings", () => Launch("notepad.exe", Config.ConfigPath));
        Item(menu.Items, "Open the settings folder", () => Launch(Config.Dir));
        menu.Items.Add(new ToolStripSeparator());
        Item(menu.Items, "Exit", Application.ExitThread);

        var old = _tray.ContextMenuStrip;
        _tray.ContextMenuStrip = menu;
        _tray.Text = "DeskWidgets";
        old?.Dispose();
    }

    private static void Launch(string target, string? file = null)
    {
        try { Process.Start(new ProcessStartInfo(target, file == null ? "" : '"' + file + '"') { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { Log.Write("open: " + ex.Message); }
    }

    protected override void WndProc(ref Message m)
    {
        int msg = m.Msg;
        if (msg == _taskbarCreated && msg != 0) { Log.Write("explorer restarted, re-attaching"); Attach(false); return; }
        switch (msg)
        {
            case WM_RUN:
                while (_queue.TryDequeue(out var action))
                    try { action(); } catch (Exception ex) { Log.Write("action: " + ex); }
                return;
            case Native.WM_TIMER:
                if (m.WParam == (IntPtr)(nuint)TimerMetrics) OnMetricsTick();
                else if (m.WParam == (IntPtr)(nuint)TimerClock) OnClockTick();
                else if (m.WParam == (IntPtr)(nuint)TimerPomodoro) OnPomodoroTick();
                return;
            case Native.WM_DISPLAYCHANGE:
            case Native.WM_DPICHANGED:
                Attach(false);
                break;
            case Native.WM_POWERBROADCAST:
                if (m.WParam.ToInt32() == Native.PBT_APMRESUMEAUTOMATIC) { Web.ForgetPlace(); _jobs.ForceAll(); ScheduleClock(); }
                break;
            case Native.WM_WTSSESSION_CHANGE:
                if (m.WParam.ToInt32() == Native.WTS_SESSION_LOCK) _locked = true;
                else if (m.WParam.ToInt32() == Native.WTS_SESSION_UNLOCK) { _locked = false; foreach (var w in _walls) w.Stale = true; AnyVisible(); }
                break;
            case WM_QUIT_APP:
                Application.ExitThread();
                return;
        }
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        foreach (var t in new[] { TimerMetrics, TimerClock, TimerPomodoro }) Native.KillTimer(Handle, t);
        Native.WTSUnRegisterSessionNotification(Handle);
        _tray.Visible = false;
        _tray.Dispose();
        ClearTargets();
        foreach (var w in _walls) w.Dispose();
        _walls.Clear();
        // Ask Explorer's own wallpaper layer to repaint the area the walls covered.
        if (_desktop != IntPtr.Zero && Native.IsWindow(_desktop))
            Native.RedrawWindow(_desktop, IntPtr.Zero, IntPtr.Zero, 0x0001 | 0x0004 | 0x0080 /* RDW_INVALIDATE | RDW_ERASE | RDW_ALLCHILDREN */);
        DestroyHandle();
    }
}
