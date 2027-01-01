using System;
using System.Drawing;
using AppKit;
using CoreGraphics;
using Foundation;

namespace DeskWidgets;

/// <summary>
/// The widgets sit behind the icons, where the Finder takes every click. This clear window above the icons covers only
/// one drawn button, and it never takes focus from the app in front. The button itself is painted by the wall.
/// </summary>
internal sealed class ClickTarget : IDisposable
{
    private sealed class Area : NSView
    {
        private readonly Action _clicked;
        public Area(CGRect frame, Action clicked) : base(frame) => _clicked = clicked;
        public override bool AcceptsFirstMouse(NSEvent? e) => true;
        public override void ResetCursorRects() => AddCursorRect(Bounds, NSCursor.PointingHandCursor);
        public override void MouseDown(NSEvent e) { }
        public override void MouseUp(NSEvent e) { if (Bounds.Contains(ConvertPointFromView(e.LocationInWindow, null))) _clicked(); }
    }

    private readonly NSWindow _window;

    public ClickTarget(Native.Monitor monitor, Rectangle place, Action clicked)
    {
        var frame = monitor.ToPoints(place);
        _window = Desktop.Window(frame, Native.AboveIcons);
        _window.IsOpaque = false;
        _window.BackgroundColor = NSColor.Clear;
        _window.ContentView = new Area(new CGRect(CGPoint.Empty, frame.Size), clicked);
        _window.IgnoresMouseEvents = false; // Said aloud, or clicks on clear pixels would fall through.
        _window.OrderFront(null);
    }

    public void Dispose() { _window.OrderOut(null); _window.ContentView?.Dispose(); _window.Dispose(); }
}
