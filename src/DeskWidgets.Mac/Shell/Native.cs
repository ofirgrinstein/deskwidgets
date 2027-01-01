using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using AppKit;
using CoreGraphics;

namespace DeskWidgets;

/// <summary>A report of the Windows maintenance button, which the Mac does not have.</summary>
internal sealed record MaintenanceResult(DateTime When, long Freed, int Files, List<string> Notes);

/// <summary>
/// What the shared code asks the system for, under the same names as on Windows, and the few calls that have no
/// class in AppKit. Nothing here changes a system setting.
/// </summary>
internal static class Native
{
    private const string System = "/usr/lib/libSystem.dylib", IOKit = "/System/Library/Frameworks/IOKit.framework/IOKit",
        CF = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation", CG = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

    // ---- layers of the desktop -----------------------------------------------------------------------------------

    [DllImport(CG)] private static extern int CGWindowLevelForKey(int key);
    /// <summary>Above the wallpaper of the system and below the icons.</summary>
    public static NSWindowLevel BehindIcons => (NSWindowLevel)CGWindowLevelForKey(2 /* kCGDesktopWindowLevelKey */);
    /// <summary>Just above the icons and below every ordinary window.</summary>
    public static NSWindowLevel AboveIcons => (NSWindowLevel)(CGWindowLevelForKey(18 /* kCGDesktopIconWindowLevelKey */) + 1);

    // ---- screens -------------------------------------------------------------------------------------------------

    /// <param name="Bounds">In pixels, from the top left corner of the main screen.</param>
    /// <param name="Scale">Pixels per unit: 2 on a Retina screen.</param>
    public sealed record Monitor(Rectangle Bounds, Rectangle Work, float Scale, bool Primary, NSScreen Screen)
    {
        /// <summary>A part of this screen, in its pixels, as AppKit counts: in points, upwards from the main screen.</summary>
        public CGRect ToPoints(Rectangle r)
        {
            var f = Screen.Frame;
            return new CGRect(f.X + r.X / Scale, f.Y + f.Height - r.Bottom / Scale, r.Width / Scale, r.Height / Scale);
        }
    }

    public static List<Monitor> Monitors()
    {
        var list = new List<Monitor>();
        var screens = NSScreen.Screens;
        if (screens.Length == 0) return list;
        double top = screens[0].Frame.GetMaxY();
        foreach (var s in screens)
        {
            double scale = s.BackingScaleFactor;
            Rectangle Pixels(CGRect r) => new((int)Math.Round(r.X * scale), (int)Math.Round((top - r.GetMaxY()) * scale), (int)Math.Round(r.Width * scale), (int)Math.Round(r.Height * scale));
            list.Add(new Monitor(Pixels(s.Frame), Pixels(s.VisibleFrame), (float)scale, list.Count == 0, s));
        }
        return list;
    }

    // ---- processor and memory ------------------------------------------------------------------------------------

    [DllImport(System)] private static extern uint mach_host_self();
    [DllImport(System)] private static extern int host_statistics(uint host, int flavor, [Out] uint[] info, ref uint count);
    [DllImport(System)] private static extern int host_statistics64(uint host, int flavor, [Out] uint[] info, ref uint count);
    [DllImport(System)] private static extern int sysctlbyname(string name, out ulong value, ref nint size, IntPtr change, nint changeSize);
    private static readonly uint Host = mach_host_self();

    /// <summary>In ticks since the start. As on Windows, "kernel" includes the idle time.</summary>
    public static bool GetSystemTimes(out long idle, out long kernel, out long user)
    {
        var info = new uint[4]; // user, system, idle, nice
        uint count = 4;
        bool ok = host_statistics(Host, 3 /* HOST_CPU_LOAD_INFO */, info, ref count) == 0;
        idle = info[2]; kernel = (long)info[1] + info[2]; user = (long)info[0] + info[3];
        return ok;
    }

    public struct MEMORYSTATUSEX { public uint dwLength; public ulong ullTotalPhys, ullAvailPhys; }

    /// <summary>"Used" is what Activity Monitor calls so: of the apps, of the system, and compressed.</summary>
    public static bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m)
    {
        nint size = 8;
        if (sysctlbyname("hw.memsize", out m.ullTotalPhys, ref size, IntPtr.Zero, 0) != 0) return false;
        var info = new uint[64];
        uint count = 40; // vm_statistics64_data_t
        if (host_statistics64(Host, 4 /* HOST_VM_INFO64 */, info, ref count) != 0) { m.ullAvailPhys = m.ullTotalPhys; return false; }
        // Places in the structure, in units of four bytes: wired 3, purgeable 22, compressor 32, internal 35.
        ulong used = ((ulong)info[3] + info[32] + (info[35] > info[22] ? info[35] - info[22] : 0)) * (ulong)Environment.SystemPageSize;
        m.ullAvailPhys = m.ullTotalPhys > used ? m.ullTotalPhys - used : 0;
        return true;
    }

    // ---- battery -------------------------------------------------------------------------------------------------

    [DllImport(IOKit)] private static extern IntPtr IOPSCopyPowerSourcesInfo();
    [DllImport(IOKit)] private static extern IntPtr IOPSCopyPowerSourcesList(IntPtr info);
    [DllImport(IOKit)] private static extern IntPtr IOPSGetPowerSourceDescription(IntPtr info, IntPtr source);
    [DllImport(CF)] private static extern nint CFArrayGetCount(IntPtr array);
    [DllImport(CF)] private static extern IntPtr CFArrayGetValueAtIndex(IntPtr array, nint index);
    [DllImport(CF)] private static extern void CFRelease(IntPtr o);

    public struct SYSTEM_POWER_STATUS { public byte ACLineStatus, BatteryFlag, BatteryLifePercent; }

    public static bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s)
    {
        s = new SYSTEM_POWER_STATUS { ACLineStatus = 1, BatteryFlag = 128, BatteryLifePercent = 255 }; // No battery.
        IntPtr info = IOPSCopyPowerSourcesInfo();
        if (info == IntPtr.Zero) return false;
        IntPtr list = IOPSCopyPowerSourcesList(info);
        try
        {
            for (nint i = 0; list != IntPtr.Zero && i < CFArrayGetCount(list); i++)
            {
                IntPtr about = IOPSGetPowerSourceDescription(info, CFArrayGetValueAtIndex(list, i));
                if (about == IntPtr.Zero || ObjCRuntime.Runtime.GetNSObject<Foundation.NSDictionary>(about) is not { } d) continue;
                string Text(string key) => d[key]?.ToString() ?? "";
                if (Text("Type") != "InternalBattery" || !int.TryParse(Text("Current Capacity"), out int now) || !int.TryParse(Text("Max Capacity"), out int full) || full <= 0) continue;
                s.BatteryFlag = 0;
                s.BatteryLifePercent = (byte)Math.Clamp(now * 100 / full, 0, 100);
                s.ACLineStatus = (byte)(Text("Power Source State") == "AC Power" ? 1 : 0);
            }
            return true;
        }
        finally { if (list != IntPtr.Zero) CFRelease(list); CFRelease(info); }
    }

    /// <summary>macOS has no way for an app to ask about Focus.</summary>
    public static bool? DoNotDisturb() => null;
}
