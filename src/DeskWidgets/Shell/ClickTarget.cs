using System;
using System.Drawing;
using System.Windows.Forms;

namespace DeskWidgets;

/// <summary>
/// The wallpaper sits behind the icon layer and never sees a click. This nearly invisible window (alpha 1 of 255,
/// still hit-testable) covers only one drawn button. Owned by Progman, it stays just above the desktop and below
/// ordinary windows, and it never takes focus. The button itself is painted by the wallpaper.
/// </summary>
internal sealed class ClickTarget : NativeWindow, IDisposable
{
    private readonly Action _clicked;

    public ClickTarget(IntPtr progman, Rectangle screen, Action clicked)
    {
        _clicked = clicked;
        CreateHandle(new CreateParams
        {
            Caption = "DeskWidgetsButton",
            Parent = progman, // For a popup window this is the owner, not a parent.
            Style = Native.WS_POPUP | Native.WS_VISIBLE,
            ExStyle = Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_LAYERED,
            X = screen.X, Y = screen.Y, Width = screen.Width, Height = screen.Height,
        });
        Native.SetLayeredWindowAttributes(Handle, 0, 1, Native.LWA_ALPHA);
        const int SwpNoSize = 1, SwpNoMove = 2, SwpNoActivate = 0x10;
        Native.SetWindowPos(Handle, new IntPtr(1) /* HWND_BOTTOM: as low as the owner allows */, 0, 0, 0, 0, SwpNoSize | SwpNoMove | SwpNoActivate);
    }

    public bool Alive => Handle != IntPtr.Zero && Native.IsWindow(Handle);

    /// <summary>"Show desktop" and similar actions can minimise this window, which would silently kill the button.</summary>
    public void RestoreIfMinimized()
    {
        if (!Alive || !Native.IsIconic(Handle)) return;
        Native.ShowWindow(Handle, 4 /* SW_SHOWNOACTIVATE */);
        const int SwpNoSize = 1, SwpNoMove = 2, SwpNoActivate = 0x10;
        Native.SetWindowPos(Handle, new IntPtr(1), 0, 0, 0, 0, SwpNoSize | SwpNoMove | SwpNoActivate);
    }

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case Native.WM_ERASEBKGND: m.Result = new IntPtr(1); return;
            case Native.WM_PAINT:
                Native.BeginPaint(m.HWnd, out var ps);
                Native.PatBlt(ps.hdc, ps.rc.L, ps.rc.T, ps.rc.R - ps.rc.L, ps.rc.B - ps.rc.T, 0x00000042 /* BLACKNESS */);
                Native.EndPaint(m.HWnd, ref ps);
                return;
            case Native.WM_MOUSEACTIVATE: m.Result = new IntPtr(Native.MA_NOACTIVATE); return;
            case Native.WM_SETCURSOR:
                Native.SetCursor(Native.LoadCursor(IntPtr.Zero, new IntPtr(32649) /* IDC_HAND */));
                m.Result = new IntPtr(1);
                return;
            case Native.WM_LBUTTONUP: _clicked(); return;
        }
        base.WndProc(ref m);
    }

    public void Dispose() { if (Alive) DestroyHandle(); }
}
