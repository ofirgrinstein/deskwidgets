using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net.NetworkInformation;

namespace DeskWidgets;

/// <summary>Processor, memory, disk, network and battery, from cheap kernel calls. No WMI or counter session stays open.</summary>
internal sealed class SystemWidget : Widget
{
    private const double GB = 1073741824.0;
    private sealed record Data(float Cpu, ulong MemUsed, ulong MemTotal, ulong DiskFree, ulong DiskTotal, double Down, double Up, int Battery, bool Charging, long Self);

    private Data? _data;
    private readonly float[] _history = new float[60];
    private int _head;
    private long _idle, _kernel, _user, _rx, _tx, _time;
    private bool _primed;

    public override string Id => "system";
    public override string Name => Lang.T("System");
    public override string About => Lang.T("Processor, memory, disk and network");
    public override int Width => 300;
    public override int Height => 316;

    public override bool Tick() { Sample(); return true; }

    public override void Draw(Canvas c)
    {
        float y = c.Header(Name);
        if (_data is not { } s) { c.Loading(y); return; }
        c.Row(ref y, Lang.T("Processor"), s.Cpu.ToString("0", CultureInfo.InvariantCulture) + "%");
        Graph(c, new RectangleF(c.R.Left, y, c.R.Width, c.S(44)));
        y += c.S(58);
        c.Row(ref y, Lang.T("Memory"), string.Create(CultureInfo.InvariantCulture, $"{s.MemUsed / GB:0.0} / {s.MemTotal / GB:0.0} GB"));
        c.Bar(ref y, 100.0 * s.MemUsed / Math.Max(1, s.MemTotal));
        c.Row(ref y, Lang.T("Free on C:"), string.Create(CultureInfo.InvariantCulture, $"{s.DiskFree / GB:0} GB"));
        c.Bar(ref y, 100.0 * (s.DiskTotal - s.DiskFree) / Math.Max(1, s.DiskTotal));
        c.Row(ref y, Lang.T("Network"), $"↓ {Rate(s.Down)}  ↑ {Rate(s.Up)}");
        if (s.Battery >= 0) c.Row(ref y, Lang.T("Battery"), s.Battery + "%" + (s.Charging ? " ⚡" : ""));
        c.Row(ref y, Lang.T("This wallpaper"), (s.Self / 1048576.0).ToString("0", CultureInfo.InvariantCulture) + " MB", true);
    }

    /// <summary>Newest sample at the right edge in every language, as on every system monitor.</summary>
    private void Graph(Canvas c, RectangleF area)
    {
        int n = _history.Length;
        var points = new PointF[n + 2];
        for (int i = 0; i < n; i++)
            points[i] = new PointF(area.Left + area.Width * i / (n - 1), area.Bottom - area.Height * Math.Clamp(_history[(_head + i) % n], 0, 100) / 100f);
        points[n] = new PointF(area.Right, area.Bottom);
        points[n + 1] = new PointF(area.Left, area.Bottom);
        using var fill = new SolidBrush(Color.FromArgb(46, Cfg.Accent));
        c.G.FillPolygon(fill, points);
        using var pen = new Pen(Cfg.Accent, Math.Max(1f, c.S(1.5f)));
        c.G.DrawLines(pen, points[..n]);
    }

    private static string Rate(double bytesPerSecond)
    {
        double k = bytesPerSecond * 8 / 1000;
        return k >= 1000 ? (k / 1000).ToString("0.0", CultureInfo.InvariantCulture) + " Mb" : k.ToString("0", CultureInfo.InvariantCulture) + " Kb";
    }

    private NetworkInterface[] _interfaces = Array.Empty<NetworkInterface>();
    private long _listed = -60_000;

    /// <summary>Listing the adapters is by far the costliest part of a sample, and they rarely change. Reading a known one is cheap.</summary>
    private NetworkInterface[] Interfaces()
    {
        if (Environment.TickCount64 - _listed < 60_000) return _interfaces;
        _listed = Environment.TickCount64;
        try
        {
            _interfaces = Array.FindAll(NetworkInterface.GetAllNetworkInterfaces(), n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel));
        }
        catch (NetworkInformationException) { _interfaces = Array.Empty<NetworkInterface>(); } // The other figures are still worth showing.
        return _interfaces;
    }

    private void Sample()
    {
        Native.GetSystemTimes(out long idle, out long kernel, out long user);
        long total = (kernel - _kernel) + (user - _user);
        float cpu = _primed && total > 0 ? Math.Clamp(100f * (total - (idle - _idle)) / total, 0, 100) : 0;
        _idle = idle; _kernel = kernel; _user = user;

        var m = new Native.MEMORYSTATUSEX { dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Native.MEMORYSTATUSEX>() };
        Native.GlobalMemoryStatusEx(ref m);

        long rx = 0, tx = 0;
        foreach (var nic in Interfaces())
        {
            try { var st = nic.GetIPStatistics(); rx += st.BytesReceived; tx += st.BytesSent; }
            catch (NetworkInformationException) { _listed = -60_000; } // Unplugged since: list again next time.
        }
        long time = Environment.TickCount64;
        double seconds = (time - _time) / 1000.0, down = 0, up = 0;
        if (_primed && seconds > 0) { down = Math.Max(0, rx - _rx) / seconds; up = Math.Max(0, tx - _tx) / seconds; }
        _rx = rx; _tx = tx; _time = time;

        Native.GetSystemPowerStatus(out var p);
        int battery = (p.BatteryFlag & 128) != 0 || p.BatteryLifePercent > 100 ? -1 : p.BatteryLifePercent;
        if (_primed) { _history[_head] = cpu; _head = (_head + 1) % _history.Length; }
        var drive = new DriveInfo(OperatingSystem.IsWindows() ? "C" : "/");
        _data = new Data(cpu, m.ullTotalPhys - m.ullAvailPhys, m.ullTotalPhys, (ulong)drive.AvailableFreeSpace, (ulong)drive.TotalSize, down, up, battery, p.ACLineStatus == 1, Environment.WorkingSet);
        _primed = true;
    }

    public override void Demo()
    {
        for (int i = 0; i < _history.Length; i++) _history[i] = (float)(22 + 12 * Math.Sin(i / 4.0) + 8 * Math.Sin(i / 1.7));
        _data = new Data(24, (ulong)(9.4 * GB), (ulong)(16 * GB), (ulong)(212 * GB), (ulong)(476 * GB), 640_000, 52_000, 82, true, 48L << 20);
    }
}
