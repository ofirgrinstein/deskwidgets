using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;

namespace DeskWidgets;

/// <summary>
/// Lays out and draws the widgets of one monitor. Only the rectangle that changed is painted, through a temporary
/// buffer of that size, so no full-screen bitmap is ever kept in memory.
/// </summary>
internal sealed class Renderer : IDisposable
{
    private readonly record struct Cell(Widget Widget, Rectangle Rect, float Scale);

    private readonly Size _size;
    private readonly Config _cfg;
    private readonly FontCache _fonts = new();
    private readonly List<Cell> _cells = new();

    /// <param name="size">Monitor size in physical pixels.</param>
    /// <param name="work">Usable area (without the taskbar), relative to the monitor.</param>
    /// <param name="spots">Places of the widgets, in units from the corner of the usable area.</param>
    public Renderer(Size size, Rectangle work, float dpi, Config cfg, IEnumerable<Widget> widgets, IEnumerable<Spot> spots)
    {
        _size = size; _cfg = cfg;
        var byId = widgets.ToDictionary(w => w.Id);
        foreach (var s in spots)
            if (byId.TryGetValue(s.Id, out var w))
                _cells.Add(new Cell(w, Rectangle.Round(new RectangleF(work.X + s.Rect.X * dpi, work.Y + s.Rect.Y * dpi, s.Rect.Width * dpi, s.Rect.Height * dpi)), s.Scale * dpi));
    }

    /// <param name="iconRight">Where the desktop icons end, in pixels, or -1 when unknown.</param>
    public static float IconSpace(int iconRight, float dpi, Config cfg) => iconRight >= 0 ? iconRight / dpi + 30 : cfg.IconMargin;

    public Rectangle? RectOf(Widget w)
    {
        foreach (var c in _cells) if (c.Widget == w) return c.Rect;
        return null;
    }

    public List<Hotspot> Buttons()
    {
        var list = new List<Hotspot>();
        foreach (var cell in _cells) list.AddRange(cell.Widget.Buttons(CanvasFor(null, cell)));
        return list;
    }

    private Canvas CanvasFor(Graphics? g, Cell cell) => new(g, cell.Rect, cell.Scale, _cfg, _fonts);

    public void Paint(Graphics g, Rectangle clip)
    {
        using var rest = new Region(clip);
        foreach (var cell in _cells)
        {
            var r = Rectangle.Intersect(cell.Rect, clip);
            if (r.Width <= 0 || r.Height <= 0) continue;
            using (var bmp = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppPArgb))
            using (var b = Graphics.FromImage(bmp))
            {
                b.TranslateTransform(-r.X, -r.Y);
                DrawBehind(b, cell, r);
                Quality(b);
                b.SetClip(cell.Rect);
                // One faulty widget leaves its own place empty and nothing more.
                try { cell.Widget.Draw(CanvasFor(b, cell)); }
                catch (Exception ex) { Log.Write($"draw {cell.Widget.Id}: {ex.GetType().Name}: {ex.Message}"); }
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.DrawImage(bmp, r, 0, 0, r.Width, r.Height, GraphicsUnit.Pixel);
            }
            rest.Exclude(r);
        }
        g.Clip = rest;
        g.CompositingMode = CompositingMode.SourceCopy;
        DrawBackground(g, clip);
        g.ResetClip();
    }

    public static void Quality(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
    }

    // ---- background ------------------------------------------------------------------------------------------------

    private Bitmap? _picture;
    private bool _pictureTried;
    /// <summary>The background behind widgets that repaint all the time, so that its pattern is not drawn each time.</summary>
    private readonly Dictionary<Widget, (int Paints, Bitmap? Back)> _behind = new();

    private void DrawBackground(Graphics g, Rectangle r)
    {
        if (_cfg.Background == Backdrop.Own && !_pictureTried) { _pictureTried = true; _picture = Backdrop.Load(_cfg.BackgroundFile, _size); }
        DrawBackground(g, r, _size, _cfg, _picture);
    }

    private void DrawBehind(Graphics g, Cell cell, Rectangle r)
    {
        // Plain is a single fill, and a picture is copied anyway: nothing to gain from keeping a piece.
        if (_cfg.Background is Backdrop.First or Backdrop.Own) { DrawBackground(g, r); return; }
        _behind.TryGetValue(cell.Widget, out var known);
        if (known.Back == null && ++known.Paints > 3)
        {
            known.Back = new Bitmap(cell.Rect.Width, cell.Rect.Height, PixelFormat.Format24bppRgb);
            using var b = Graphics.FromImage(known.Back);
            b.TranslateTransform(-cell.Rect.X, -cell.Rect.Y);
            DrawBackground(b, cell.Rect);
        }
        _behind[cell.Widget] = known;
        if (known.Back == null) DrawBackground(g, r); else g.DrawImage(known.Back, r, r.X - cell.Rect.X, r.Y - cell.Rect.Y, r.Width, r.Height, GraphicsUnit.Pixel);
    }

    public static void DrawBackground(Graphics g, Rectangle r, Size size, Config cfg, Bitmap? picture)
    {
        if (picture != null) g.DrawImage(picture, r, r.X, r.Y, r.Width, r.Height, GraphicsUnit.Pixel);
        else (Backdrop.Find(cfg.Background) ?? Backdrop.All[0]).Draw(g, r, size, cfg.BgFrom, cfg.BgTo, cfg.Accent);
    }

    public void Dispose()
    {
        _fonts.Dispose();
        _picture?.Dispose();
        foreach (var b in _behind.Values) b.Back?.Dispose();
        _behind.Clear();
    }
}
