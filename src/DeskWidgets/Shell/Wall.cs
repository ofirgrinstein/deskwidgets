using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace DeskWidgets;

/// <summary>One borderless child of the desktop's WorkerW, covering one monitor, painted on demand.</summary>
internal sealed class Wall : NativeWindow, IDisposable
{
    public readonly Renderer Renderer;
    public readonly Native.Monitor Monitor;
    /// <summary>Something changed while this screen was covered: repaint all of it once it shows again.</summary>
    public bool Stale;

    public Wall(IntPtr host, Native.Monitor mon, IReadOnlyList<Widget> widgets, Config cfg, float zoom)
    {
        Monitor = mon;
        var origin = new Native.POINT { X = mon.Bounds.X, Y = mon.Bounds.Y };
        Native.MapWindowPoints(IntPtr.Zero, host, ref origin, 1);
        Renderer = new Renderer(mon.Bounds.Size, new Rectangle(mon.Work.X - mon.Bounds.X, mon.Work.Y - mon.Bounds.Y, mon.Work.Width, mon.Work.Height), mon.Scale, cfg, widgets, zoom, Native.IconRight(mon));
        CreateHandle(new CreateParams
        {
            Caption = "DeskWidgetsWall",
            Parent = host,
            Style = Native.WS_CHILD | Native.WS_VISIBLE,
            ExStyle = Native.WS_EX_NOACTIVATE | Native.WS_EX_LAYERED,
            X = origin.X, Y = origin.Y, Width = mon.Bounds.Width, Height = mon.Bounds.Height,
        });
        // Since 24H2 Progman has no redirection surface (WS_EX_NOREDIRECTIONBITMAP), so a plain GDI child
        // never reaches the screen. A layered child gets a surface of its own.
        Native.SetLayeredWindowAttributes(Handle, 0, 255, Native.LWA_ALPHA);
    }

    public bool Alive => Handle != IntPtr.Zero && Native.IsWindow(Handle);

    public void Invalidate(Widget widget)
    {
        if (!Alive || Renderer.RectOf(widget) is not { } r) return;
        var rc = new Native.RECT { L = r.Left, T = r.Top, R = r.Right, B = r.Bottom };
        Native.InvalidateRect(Handle, ref rc, false);
    }

    public void InvalidateAll()
    {
        if (Alive) Native.RedrawWindow(Handle, IntPtr.Zero, IntPtr.Zero, 0x0001 /* RDW_INVALIDATE */);
    }

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case Native.WM_ERASEBKGND: m.Result = new IntPtr(1); return;
            case Native.WM_NCHITTEST: m.Result = new IntPtr(Native.HTTRANSPARENT); return;
            case Native.WM_PAINT:
                Native.BeginPaint(m.HWnd, out var ps);
                try { using var g = Graphics.FromHdc(ps.hdc); Renderer.Paint(g, ps.rc.ToRect()); }
                catch (Exception ex) { Log.Write("paint: " + ex.Message); }
                finally { Native.EndPaint(m.HWnd, ref ps); }
                return;
        }
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        if (Alive) DestroyHandle();
        Renderer.Dispose();
    }
}
