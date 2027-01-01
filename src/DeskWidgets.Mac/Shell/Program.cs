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
        Lang.Local = Words.Find;
        if (args.Contains("--locate")) return Location.Print();
        if (Value(args, "--render") is { } path) return RenderToFile(args, path);

        var app = NSApplication.SharedApplication;
        app.ActivationPolicy = NSApplicationActivationPolicy.Accessory; // No icon in the Dock.
        app.MainMenu = EditKeys();
        using var controller = new Controller(args.Contains("--demo") ? Value(args, "--lang") ?? "en" : null, Value(args, "--background"));
        if (Value(args, "--open") is { } first && Enum.TryParse<Command>(first, true, out var command)) controller.Redirect(command);
        if (args.Contains("--busy")) controller.Busy();
        app.Run();
        return 0;
    }

    /// <summary>Never seen, because the app has no place in the menu bar. But without it Command-V does nothing in a text field.</summary>
    private static NSMenu EditKeys()
    {
        var edit = new NSMenu("Edit");
        foreach (var (name, action, key) in new[] { ("Undo", "undo:", "z"), ("Redo", "redo:", "Z"), ("Cut", "cut:", "x"), ("Copy", "copy:", "c"), ("Paste", "paste:", "v"), ("Select All", "selectAll:", "a") })
            edit.AddItem(new NSMenuItem(name, new ObjCRuntime.Selector(action), key));
        var menu = new NSMenu();
        menu.AddItem(new NSMenuItem("DeskWidgets") { Submenu = new NSMenu() });
        menu.AddItem(new NSMenuItem("Edit") { Submenu = edit });
        return menu;
    }

    private static string? Value(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    /// <summary>
    /// Writes one screen with made-up data to a PNG:
    /// --render out.png [--size 1920x1080] [--scale 1] [--screen 1] [--lang en] [--background current] [--arrange move|add|background] [--welcome 1..6 --screens 1..3]
    /// </summary>
    private static int RenderToFile(string[] args, string path)
    {
        var size = new Size(1920, 1080);
        if (Value(args, "--size")?.Split('x') is { Length: 2 } p) size = new Size(int.Parse(p[0], CultureInfo.InvariantCulture), int.Parse(p[1], CultureInfo.InvariantCulture));
        float scale = float.Parse(Value(args, "--scale") ?? "1", CultureInfo.InvariantCulture);
        int screen = int.Parse(Value(args, "--screen") ?? "1", CultureInfo.InvariantCulture) - 1;
        string language = Value(args, "--lang") ?? "en", background = Value(args, "--background") ?? "current";
        if (Value(args, "--arrange") is { } pose) Editor.SavePicture(path, size, scale, screen, language, pose);
        else if (Value(args, "--welcome") is { } page) Welcome.SavePicture(path, scale, language, int.Parse(Value(args, "--screens") ?? "1", CultureInfo.InvariantCulture), int.Parse(page, CultureInfo.InvariantCulture) - 1, screen, background);
        else Preview.Save(path, size, scale, screen, language, background);
        return 0;
    }
}
