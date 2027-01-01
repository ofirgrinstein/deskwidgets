using System;
using System.Collections.Generic;
using System.Drawing;
using AppKit;
using CoreGraphics;

namespace DeskWidgets;

/// <summary>A window without a frame behind the desktop icons, covering one screen, painted on demand.</summary>
internal sealed class Wall : IDisposable
{
    private sealed class Sheet : NSView
    {
        private readonly Wall _wall;
        public Sheet(Wall wall, CGRect frame) : base(frame) => _wall = wall;
        public override bool IsFlipped => true;
        public override bool IsOpaque => true;

        public override void DrawRect(CGRect dirty)
        {
            // Given back at once: each of them keeps a whole picture of the screen in memory.
            using var current = NSGraphicsContext.CurrentContext;
            using var context = current?.CGContext;
            if (context == null) return;
            float scale = _wall.Monitor.Scale;
            // The renderer counts in pixels.
            context.SaveState();
            context.ScaleCTM(1 / scale, 1 / scale);
            try
            {
                using var g = new Graphics(context);
                foreach (var r in _wall.Dirty(this, dirty)) _wall.Renderer.Paint(g, Rectangle.Ceiling(new RectangleF((float)r.X * scale, (float)r.Y * scale, (float)r.Width * scale, (float)r.Height * scale)));
            }
            catch (Exception ex) { Log.Write("paint: " + ex.Message); }
            finally { context.RestoreState(); }
        }
    }

    public readonly Renderer Renderer;
    public readonly Native.Monitor Monitor;
    private readonly NSWindow _window;
    private readonly Sheet _sheet;
    /// <summary>Something changed while this screen was covered: repaint all of it once it shows again.</summary>
    public bool Stale;

    public Wall(Native.Monitor mon, IReadOnlyList<Widget> widgets, IEnumerable<Spot> spots, Config cfg)
    {
        Monitor = mon;
        Renderer = new Renderer(mon.Bounds.Size, new Rectangle(mon.Work.X - mon.Bounds.X, mon.Work.Y - mon.Bounds.Y, mon.Work.Width, mon.Work.Height), mon.Scale, cfg, widgets, spots);
        _window = Desktop.Window(mon.Screen!.Frame, Native.BehindIcons);
        _window.IsOpaque = true;
        _window.IgnoresMouseEvents = true;
        _window.ColorSpace = NSColorSpace.SRGBColorSpace; // The colours are made for it; macOS fits them to the screen.
        _sheet = new Sheet(this, new CGRect(CGPoint.Empty, mon.Screen!.Frame.Size));
        _window.ContentView = _sheet;
        _window.OrderFront(null);
    }

    /// <summary>AppKit joins the parts that changed into one large rectangle. Painting each one alone is far less work.</summary>
    private IEnumerable<CGRect> Dirty(NSView view, CGRect all)
    {
        var parts = new List<CGRect>();
        foreach (var r in _parts) if (view.NeedsToDraw(r)) parts.Add(CGRect.Intersect(r, all));
        bool enough = parts.Count > 0 && !_whole;
        _parts.Clear();
        _whole = false;
        return enough ? parts : new List<CGRect> { all };
    }
    private readonly List<CGRect> _parts = new();
    private bool _whole = true;

    /// <summary>False while ordinary windows cover the whole screen, or while it is asleep.</summary>
    public bool Visible => (_window.OcclusionState & NSWindowOcclusionState.Visible) != 0;

    public void Invalidate(Widget widget)
    {
        if (Renderer.RectOf(widget) is not { } r) return;
        float s = Monitor.Scale;
        var part = new CGRect(r.X / s, r.Y / s, r.Width / s, r.Height / s);
        _parts.Add(part);
        _sheet.SetNeedsDisplayInRect(part);
    }

    public void InvalidateAll() { _whole = true; _sheet.NeedsDisplay = true; }

    public void Dispose()
    {
        _window.OrderOut(null);
        _window.ContentView = null;
        _sheet.Dispose();
        _window.Dispose();
        Renderer.Dispose();
    }
}

internal static class Desktop
{
    /// <summary>A bare window that stays where it is: on every desktop, in Mission Control and when the other windows step aside.</summary>
    public static NSWindow Window(CGRect frame, NSWindowLevel level)
    {
        var window = new NSPanel(frame, NSWindowStyle.Borderless | NSWindowStyle.NonactivatingPanel, NSBackingStore.Buffered, false)
        {
            Level = level,
            CollectionBehavior = NSWindowCollectionBehavior.CanJoinAllSpaces | NSWindowCollectionBehavior.Stationary | NSWindowCollectionBehavior.IgnoresCycle | NSWindowCollectionBehavior.FullScreenNone,
            HasShadow = false,
            HidesOnDeactivate = false,
            AnimationBehavior = NSWindowAnimationBehavior.None,
        };
        window.ReleaseWhenClosed(false);
        return window;
    }
}
