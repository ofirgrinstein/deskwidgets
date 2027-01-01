using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using AppKit;

namespace DeskWidgets;

internal static class Program
{
    private static int Main(string[] args)
    {
        Log.Verbose = args.Contains("--trace");
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write("fatal: " + e.ExceptionObject);
        NSApplication.Init();
        if (Value(args, "--render") is { } path) return RenderToFile(args, path);

        var app = NSApplication.SharedApplication;
        app.ActivationPolicy = NSApplicationActivationPolicy.Accessory; // No icon in the Dock.
        using var controller = new Controller(args.Contains("--demo") ? Value(args, "--lang") ?? "en" : null, Value(args, "--background"));
        app.Run();
        return 0;
    }

    private static string? Value(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    /// <summary>
    /// Writes one screen with made-up data to a PNG: --render out.png [--size 1920x1080] [--scale 1] [--screen 1] [--lang en] [--background current]
    /// </summary>
    private static int RenderToFile(string[] args, string path)
    {
        var size = new Size(1920, 1080);
        if (Value(args, "--size")?.Split('x') is { Length: 2 } p) size = new Size(int.Parse(p[0], CultureInfo.InvariantCulture), int.Parse(p[1], CultureInfo.InvariantCulture));
        Preview.Save(path, size, float.Parse(Value(args, "--scale") ?? "1", CultureInfo.InvariantCulture), int.Parse(Value(args, "--screen") ?? "1", CultureInfo.InvariantCulture) - 1,
            Value(args, "--lang") ?? "en", Value(args, "--background") ?? "current");
        return 0;
    }
}
