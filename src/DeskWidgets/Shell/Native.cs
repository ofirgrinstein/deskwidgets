using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;

namespace DeskWidgets;

/// <summary>Win32 surface used by the app. Nothing here changes a system setting.</summary>
internal static class Native
{
    public const int WM_DESTROY = 0x0002, WM_PAINT = 0x000F, WM_ERASEBKGND = 0x0014, WM_NCHITTEST = 0x0084,
        WM_TIMER = 0x0113, WM_DISPLAYCHANGE = 0x007E, WM_SETTINGCHANGE = 0x001A, WM_DPICHANGED = 0x02E0,
        WM_POWERBROADCAST = 0x0218, WM_WTSSESSION_CHANGE = 0x02B1, WM_CLOSE = 0x0010, WM_APP = 0x8000;
    public const int HTTRANSPARENT = -1;
    public const int WS_CHILD = 0x40000000, WS_VISIBLE = 0x10000000, WS_CLIPSIBLINGS = 0x04000000, WS_POPUP = unchecked((int)0x80000000);
    public const int WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TRANSPARENT = 0x20;
    public const int WS_EX_LAYERED = 0x00080000, LWA_ALPHA = 0x2;
    [DllImport("user32")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32")] public static extern bool ShowWindow(IntPtr h, int cmd);
    public const int WM_LBUTTONUP = 0x0202, WM_SETCURSOR = 0x0020, WM_MOUSEACTIVATE = 0x0021, MA_NOACTIVATE = 3;
    [DllImport("user32")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int ht, int flags);
    [DllImport("user32")] public static extern IntPtr LoadCursor(IntPtr instance, IntPtr id);
    [DllImport("user32")] public static extern IntPtr SetCursor(IntPtr cursor);
    [DllImport("gdi32")] public static extern bool PatBlt(IntPtr dc, int x, int y, int w, int h, int rop);
    [DllImport("user32")] public static extern bool SetLayeredWindowAttributes(IntPtr h, int key, byte alpha, int flags);
    public const int PBT_APMRESUMEAUTOMATIC = 0x12, PBT_APMSUSPEND = 0x4;
    public const int WTS_SESSION_LOCK = 7, WTS_SESSION_UNLOCK = 8;

    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; public Rectangle ToRect() => Rectangle.FromLTRB(L, T, R, B); }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    public struct PAINTSTRUCT
    {
        public IntPtr hdc; public bool fErase; public RECT rc; public bool fRestore; public bool fIncUpdate;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] rgbReserved;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct MONITORINFOEX
    {
        public int cbSize; public RECT rcMonitor; public RECT rcWork; public int dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MEMORYSTATUSEX
    {
        public uint dwLength, dwMemoryLoad; public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public int BatteryLifeTime, BatteryFullLifeTime;
    }

    public delegate bool EnumWindowsProc(IntPtr h, IntPtr l);
    public delegate bool MonitorEnumProc(IntPtr h, IntPtr dc, ref RECT r, IntPtr d);

    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string? c, string? n);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr p, IntPtr after, string? c, string? n);
    [DllImport("user32")] public static extern bool EnumWindows(EnumWindowsProc p, IntPtr l);
    [DllImport("user32")] public static extern IntPtr SendMessageTimeout(IntPtr h, int msg, IntPtr w, IntPtr l, int flags, int timeout, out IntPtr result);
    [DllImport("user32")] public static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    [DllImport("user32")] public static extern bool IsWindow(IntPtr h);
    [DllImport("user32")] public static extern IntPtr GetParent(IntPtr h);
    [DllImport("user32")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32")] public static extern int MapWindowPoints(IntPtr from, IntPtr to, ref POINT p, int n);
    [DllImport("user32")] public static extern int MapWindowPoints(IntPtr from, IntPtr to, ref RECT r, int n);
    [DllImport("user32", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32", EntryPoint = "SetWindowLongW")] private static extern int SetWindowLong(IntPtr h, int index, int value);
    [DllImport("user32")] public static extern IntPtr BeginPaint(IntPtr h, out PAINTSTRUCT ps);
    [DllImport("user32")] public static extern bool EndPaint(IntPtr h, ref PAINTSTRUCT ps);
    [DllImport("user32")] public static extern bool InvalidateRect(IntPtr h, ref RECT r, bool erase);
    [DllImport("user32")] public static extern bool RedrawWindow(IntPtr h, IntPtr r, IntPtr rgn, int flags);
    [DllImport("user32")] public static extern UIntPtr SetCoalescableTimer(IntPtr h, UIntPtr id, uint ms, IntPtr fn, uint tolerance);
    [DllImport("user32")] public static extern bool KillTimer(IntPtr h, UIntPtr id);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int RegisterWindowMessage(string s);
    [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);
    [DllImport("user32")] public static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorEnumProc p, IntPtr d);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern bool GetMonitorInfo(IntPtr h, ref MONITORINFOEX i);
    [DllImport("shcore")] public static extern int GetDpiForMonitor(IntPtr m, int type, out uint x, out uint y);
    [DllImport("wtsapi32")] public static extern bool WTSRegisterSessionNotification(IntPtr h, int flags);
    [DllImport("wtsapi32")] public static extern bool WTSUnRegisterSessionNotification(IntPtr h);
    [DllImport("kernel32")] public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32")] public static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
    [DllImport("kernel32")] public static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);
    [DllImport("user32")] public static extern bool DestroyIcon(IntPtr h);

    // Windows has no public API for Do Not Disturb. This is the shell's change notification: 0 is off, anything else
    // is on. It is only for reading, and a cheap call for the five-second timer. Writing to it changes nothing in
    // Windows: the real switch is in DndSwitch.
    private const ulong WnfQuietHoursProfile = 0x0D83063EA3BF1C75UL;
    [DllImport("ntdll")] private static extern int NtQueryWnfStateData(ref ulong name, IntPtr type, IntPtr scope, out uint stamp, byte[] buffer, ref uint size);

    /// <summary>True or false for Do Not Disturb, or null when this build of Windows does not answer.</summary>
    public static bool? DoNotDisturb()
    {
        try
        {
            ulong name = WnfQuietHoursProfile;
            var buffer = new byte[4];
            uint size = 4;
            if (NtQueryWnfStateData(ref name, IntPtr.Zero, IntPtr.Zero, out _, buffer, ref size) != 0) return null;
            return BitConverter.ToInt32(buffer, 0) != 0;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return null; }
    }

    /// <summary>
    /// Shows a child window exactly over a part of the screen, given in screen pixels. On a right-to-left Windows the
    /// desktop is mirrored: positions in it count from its right edge, and a new child is mirrored as well.
    /// </summary>
    public static void PlaceChild(IntPtr child, IntPtr parent, Rectangle screen)
    {
        const int ExStyle = -20, LayoutRtl = 0x00400000;
        // Everything drawn in it counts from the left.
        int style = GetWindowLong(child, ExStyle);
        if ((style & LayoutRtl) != 0) SetWindowLong(child, ExStyle, style & ~LayoutRtl);
        // Both corners, never one alone: only then does Windows swap left and right where it has to.
        var r = new RECT { L = screen.Left, T = screen.Top, R = screen.Right, B = screen.Bottom };
        MapWindowPoints(IntPtr.Zero, parent, ref r, 2);
        SetWindowPos(child, IntPtr.Zero, r.L, r.T, screen.Width, screen.Height, 0x0004 | 0x0010 | 0x0040 /* SWP_NOZORDER | SWP_NOACTIVATE | SWP_SHOWWINDOW */);
    }

    public sealed record Monitor(Rectangle Bounds, Rectangle Work, float Scale, bool Primary);

    public static List<Monitor> Monitors()
    {
        var list = new List<Monitor>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr dc, ref RECT r, IntPtr d) =>
        {
            var i = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
            if (GetMonitorInfo(h, ref i))
            {
                GetDpiForMonitor(h, 0, out uint x, out _);
                list.Add(new Monitor(i.rcMonitor.ToRect(), i.rcWork.ToRect(), x / 96f, (i.dwFlags & 1) != 0));
            }
            return true;
        }, IntPtr.Zero);
        return list;
    }

    /// <summary>
    /// Finds the window that sits behind the desktop icons. Covers both shell layouts:
    /// Windows 11 24H2 and later (WorkerW is a child of Progman) and older builds (WorkerW is a sibling
    /// following the window that hosts SHELLDLL_DefView).
    /// </summary>
    public static IntPtr FindWallpaperHost()
    {
        IntPtr progman = FindWindow("Progman", null);
        if (progman == IntPtr.Zero) return IntPtr.Zero;

        // Ask Explorer to create the WorkerW layer. It is what wallpaper transitions use; no setting changes.
        SendMessageTimeout(progman, 0x052C, new IntPtr(0xD), new IntPtr(1), 0, 1000, out _);
        SendMessageTimeout(progman, 0x052C, IntPtr.Zero, IntPtr.Zero, 0, 1000, out _);

        IntPtr worker = FindWindowEx(progman, IntPtr.Zero, "WorkerW", null);
        if (worker != IntPtr.Zero) return worker;

        IntPtr found = IntPtr.Zero;
        EnumWindows((h, _) =>
        {
            if (FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
            {
                found = FindWindowEx(IntPtr.Zero, h, "WorkerW", null);
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    [DllImport("user32")] public static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("kernel32")] private static extern IntPtr OpenProcess(int access, bool inherit, int pid);
    [DllImport("kernel32")] private static extern IntPtr VirtualAllocEx(IntPtr p, IntPtr addr, IntPtr size, int type, int protect);
    [DllImport("kernel32")] private static extern bool VirtualFreeEx(IntPtr p, IntPtr addr, IntPtr size, int type);
    [DllImport("kernel32")] private static extern bool ReadProcessMemory(IntPtr p, IntPtr addr, out POINT buffer, IntPtr size, out IntPtr read);
    [DllImport("kernel32")] private static extern bool CloseHandle(IntPtr h);
    [DllImport("user32")] private static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

    /// <summary>The cells of the desktop icons on this monitor, relative to it, in pixels. Null when they cannot be read.</summary>
    public static List<Rectangle>? Icons(Monitor mon)
    {
        IntPtr list = IntPtr.Zero;
        EnumWindows((h, _) =>
        {
            var view = FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (view == IntPtr.Zero) return true;
            list = FindWindowEx(view, IntPtr.Zero, "SysListView32", null);
            return false;
        }, IntPtr.Zero);
        var progman = FindWindow("Progman", null);
        if (list == IntPtr.Zero && progman != IntPtr.Zero)
            list = FindWindowEx(FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null), IntPtr.Zero, "SysListView32", null);
        if (list == IntPtr.Zero) return null;

        int count = (int)SendMessage(list, 0x1004 /* LVM_GETITEMCOUNT */, IntPtr.Zero, IntPtr.Zero);
        int spacing = (int)SendMessage(list, 0x1033 /* LVM_GETITEMSPACING */, IntPtr.Zero, IntPtr.Zero);
        var cell = new Size(spacing & 0xFFFF, spacing >> 16 & 0xFFFF);
        GetWindowThreadProcessId(list, out int pid);
        IntPtr proc = OpenProcess(0x0008 | 0x0010 | 0x0020 /* VM_OPERATION | VM_READ | VM_WRITE */, false, pid);
        if (proc == IntPtr.Zero) return null;
        IntPtr mem = VirtualAllocEx(proc, IntPtr.Zero, (IntPtr)8, 0x3000, 0x04);
        var cells = new List<Rectangle>();
        try
        {
            if (mem == IntPtr.Zero) return null;
            for (int i = 0; i < count; i++)
            {
                if (SendMessage(list, 0x1010 /* LVM_GETITEMPOSITION */, (IntPtr)i, mem) == IntPtr.Zero) continue;
                if (!ReadProcessMemory(proc, mem, out POINT p, (IntPtr)8, out _)) continue;
                // Both corners, because the list is mirrored on a right-to-left Windows (see PlaceChild).
                var r = new RECT { L = p.X, T = p.Y, R = p.X + cell.Width, B = p.Y + cell.Height };
                MapWindowPoints(list, IntPtr.Zero, ref r, 2);
                if (!mon.Bounds.Contains((r.L + r.R) / 2, (r.T + r.B) / 2)) continue;
                cells.Add(new Rectangle(new Point(r.L - mon.Bounds.Left, r.T - mon.Bounds.Top), cell));
            }
        }
        finally
        {
            if (mem != IntPtr.Zero) VirtualFreeEx(proc, mem, IntPtr.Zero, 0x8000);
            CloseHandle(proc);
        }
        return cells;
    }

    public static string ClassOf(IntPtr h)
    {
        var s = new System.Text.StringBuilder(64);
        GetClassName(h, s, 64);
        return s.ToString();
    }
}
