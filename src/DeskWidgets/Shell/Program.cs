using System.Diagnostics;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DeskWidgets;

internal static class Program
{
    public const string ControllerTitle = "DeskWidgetsController";

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Contains("--stop")) return Stop();
        if (args.Contains("--locate")) return Locate();
        if (args.Contains("--maintain")) return Maintenance.Run(args.Contains("--dry"));
        if (Value(args, "--dnd") is { } dnd) return DndSwitch.Run(dnd == "on");
        Log.Verbose = args.Contains("--trace");
        if (Value(args, "--timer-seconds") is { } seconds) Pomodoro.TestSeconds = double.Parse(seconds, CultureInfo.InvariantCulture);
        if (Value(args, "--check-news") is { } report) { Task.Run(() => NewsWidget.Check(new Web(() => new Config()), report, Value(args, "--feeds"))).Wait(); return 0; }
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Log.Write("ui: " + e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write("fatal: " + e.ExceptionObject);
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        if (Value(args, "--render") is { } path) return RenderToFile(args, path);

        using var single = new Mutex(true, @"Local\DeskWidgets", out bool first);
        if (!first) return 0;
        using var controller = new Controller();
        if (args.Contains("--arrange")) controller.Do(Command.Arrange);
        Application.Run();
        return 0;
    }

    /// <summary>
    /// Closes the running copy and returns once it has really ended: until then its files are locked, and a new copy
    /// would close at once. A helper it started, such as one still waiting for the location prompt, ends too.
    /// </summary>
    private static int Stop()
    {
        IntPtr h = Native.FindWindow(null, ControllerTitle);
        string? path = Environment.ProcessPath;
        int result = 1;
        if (h != IntPtr.Zero)
        {
            Native.GetWindowThreadProcessId(h, out int pid);
            result = 0;
            try
            {
                using var running = Process.GetProcessById(pid);
                path = running.MainModule?.FileName ?? path;
                Native.PostMessage(h, Controller.WM_QUIT_APP, IntPtr.Zero, IntPtr.Zero);
                if (!running.WaitForExit(20000)) result = 2;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            { Native.PostMessage(h, Controller.WM_QUIT_APP, IntPtr.Zero, IntPtr.Zero); } // Ended meanwhile, or not ours to look into.
        }
        if (result == 2) return result;
        foreach (var p in Process.GetProcessesByName("DeskWidgets"))
            using (p)
                try
                {
                    if (p.Id == Environment.ProcessId || !string.Equals(p.MainModule?.FileName, path, StringComparison.OrdinalIgnoreCase)) continue;
                    p.Kill(); p.WaitForExit(5000);
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        return result;
    }

    private static string? Value(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    /// <summary>
    /// Helper run: prints "lat,lon" from the Windows location service and exits. It is a separate process so the
    /// wallpaper itself never loads the Windows Runtime layer. Fails quietly when location is turned off.
    /// </summary>
    private static int Locate()
    {
        try
        {
            var task = Task.Run(async () =>
            {
                // An unpackaged app must ask first. Windows shows its own consent prompt the first time.
                var access = await Windows.Devices.Geolocation.Geolocator.RequestAccessAsync();
                if (access != Windows.Devices.Geolocation.GeolocationAccessStatus.Allowed) throw new UnauthorizedAccessException("location access: " + access);
                return await new Windows.Devices.Geolocation.Geolocator().GetGeopositionAsync();
            });
            if (!task.Wait(TimeSpan.FromSeconds(60))) return 2;
            var p = task.Result.Coordinate.Point.Position;
            Console.Out.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{p.Latitude},{p.Longitude}"));
            Console.Out.Flush();
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex.GetBaseException().GetType().Name + ": " + ex.GetBaseException().Message); return 1; }
    }

    /// <summary>
    /// Writes one screen to a PNG without touching the desktop.
    /// --render out.png [--size 1920x1080] [--scale 1.25] [--screen 1] [--lang en] [--demo [--arrange move|add|background] [--welcome 1..6 --screens 1..3] [--connect]]
    /// --demo uses made-up data and the built-in settings: nothing personal can appear, and nothing is fetched.
    /// </summary>
    private static int RenderToFile(string[] args, string path)
    {
        var size = new Size(1920, 1080);
        if (Value(args, "--size")?.Split('x') is { Length: 2 } p) size = new Size(int.Parse(p[0], CultureInfo.InvariantCulture), int.Parse(p[1], CultureInfo.InvariantCulture));
        float scale = float.Parse(Value(args, "--scale") ?? "1", CultureInfo.InvariantCulture);
        int screen = int.Parse(Value(args, "--screen") ?? "1", CultureInfo.InvariantCulture) - 1;

        if (args.Contains("--demo"))
        {
            if (Value(args, "--arrange") is { } pose) { Editor.SavePicture(path, size, scale, screen, Value(args, "--lang") ?? "en", pose); return 0; }
            if (args.Contains("--connect")) { SourcesDialog.SavePicture(path, Value(args, "--lang") ?? "en", Backdrop.Find("current")!.Accent); return 0; }
            if (Value(args, "--welcome") is { } page)
            {
                Welcome.SavePicture(path, scale, Value(args, "--lang") ?? "en", int.Parse(Value(args, "--screens") ?? "1", CultureInfo.InvariantCulture), int.Parse(page, CultureInfo.InvariantCulture) - 1, screen, Value(args, "--background") ?? "current");
                return 0;
            }
            Preview.Save(path, size, scale, screen, Value(args, "--lang") ?? "en", Value(args, "--background") ?? Backdrop.First);
            return 0;
        }
        var cfg = Config.Load();
        var host = new Preview(cfg);
        var all = WidgetCatalog.Create(host);
        WidgetCatalog.Sync(all, host);
        var layout = Layout.Load().ElementAtOrDefault(screen) ?? new ScreenLayout();
        var shown = layout.Items.Select(i => all.Find(w => w.Id == i.Id)).OfType<Widget>().ToList();
        var jobs = new Scheduler(_ => { });
        jobs.Use(shown, true);
        jobs.RunAllOnce().GetAwaiter().GetResult();
        foreach (var w in shown) w.Tick();
        Thread.Sleep(600);
        foreach (var w in shown) w.Tick();
        Preview.Draw(path, size, scale, cfg, all, layout);
        return 0;
    }
}
