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
    private const int EdgeMargin = 70, StripHeight = 76;
    private readonly record struct Cell(Widget Widget, Rectangle Rect);

    private readonly Size _size;
    private readonly Rectangle _work;
    private readonly float _dpi;
    private readonly Config _cfg;
    private readonly FontCache _fonts = new();
    private readonly List<Cell> _cells = new();
    private float _scale;

    /// <param name="size">Monitor size in physical pixels.</param>
    /// <param name="work">Usable area (without the taskbar), relative to the monitor.</param>
    /// <param name="iconRight">Where the desktop icons end on this monitor, or -1 when unknown.</param>
    public Renderer(Size size, Rectangle work, float dpi, Config cfg, IReadOnlyList<Widget> widgets, float zoom = 1f, int iconRight = -1)
    {
        _size = size; _work = work; _dpi = dpi; _cfg = cfg; _scale = dpi;
        Place(widgets.Where(w => !w.Strip).ToList(), widgets.FirstOrDefault(w => w.Strip), zoom, iconRight >= 0 ? iconRight / dpi + 30 : cfg.IconMargin);
    }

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

    private Canvas CanvasFor(Graphics? g, Cell cell) => new(g, cell.Rect, _scale, _cfg, _fonts);

    /// <summary>Starts at the wanted text size and shrinks until everything fits. The group sits at the right, away from the icons.</summary>
    private void Place(List<Widget> widgets, Widget? strip, float zoom, float iconMargin)
    {
        float logicalH = _work.Height / _dpi, available = _work.Width / _dpi - iconMargin - EdgeMargin;
        var sizes = widgets.ConvertAll(w => (w.Width, w.Height));
        for (float ui = zoom; ui >= 0.3f && widgets.Count > 0; ui -= 0.05f)
        {
            var rows = Flow.Rows(sizes, available / ui);
            float height = rows.Sum(Flow.HeightOf) + (rows.Count - 1) * Flow.RowGap;
            float reserved = 30 + (ui > 1 && strip != null ? 110 : 0);
            if (height * ui > logicalH - reserved || rows.Exists(r => Flow.WidthOf(r) * ui > available)) continue;

            _scale = _dpi * ui;
            float y = _work.Top + (logicalH / ui - height) * 0.42f * _scale;
            foreach (var row in rows)
            {
                float x = _work.Right - EdgeMargin * _dpi - Flow.WidthOf(row) * _scale;
                // Reading order: the first column is rightmost in Hebrew and leftmost in English.
                foreach (var column in Lang.Rtl ? Enumerable.Reverse(row) : row)
                {
                    float top = y;
                    foreach (int i in column.Items)
                    {
                        _cells.Add(new Cell(widgets[i], Rectangle.Round(new RectangleF(x, top, column.Width * _scale, sizes[i].Height * _scale))));
                        top += (sizes[i].Height + Flow.StackGap) * _scale;
                    }
                    x += (column.Width + Flow.ColumnGap) * _scale;
                }
                y += (Flow.HeightOf(row) + Flow.RowGap) * _scale;
            }
            break;
        }
        if (strip != null) AddStrip(strip, iconMargin);
    }

    /// <summary>Under the shorter columns when there is room, otherwise under everything; left out when it would touch a widget.</summary>
    private void AddStrip(Widget strip, float iconMargin)
    {
        float height = StripHeight * _dpi, lowest = _work.Bottom - height - 14 * _dpi;
        int deepest = _cells.Count > 0 ? _cells.Max(c => c.Rect.Bottom) : 0;
        var upper = _cells.Where(c => c.Rect.Bottom + 60 * _scale < deepest).ToList();
        if (upper.Count > 0 && Fits(upper)) return;
        if (_cells.Count > 0 && Fits(_cells.ToList())) return;
        if (_cells.Count == 0)
            _cells.Add(new Cell(strip, Rectangle.Round(RectangleF.FromLTRB(_work.Left + iconMargin * _dpi, lowest, _work.Right - EdgeMargin * _dpi, lowest + height))));

        bool Fits(List<Cell> above)
        {
            float top = Math.Min(lowest, above.Max(c => c.Rect.Bottom) + 16 * _dpi);
            var box = Rectangle.Round(RectangleF.FromLTRB(above.Min(c => c.Rect.Left), top, above.Max(c => c.Rect.Right), top + height));
            if (_cells.Exists(c => c.Rect.IntersectsWith(box))) return false;
            _cells.Add(new Cell(strip, box));
            return true;
        }
    }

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
                DrawBackground(b, r);
                b.SmoothingMode = SmoothingMode.AntiAlias;
                b.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                b.PixelOffsetMode = PixelOffsetMode.HighQuality;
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

    private void DrawBackground(Graphics g, Rectangle r)
    {
        using var brush = new LinearGradientBrush(new Rectangle(0, 0, Math.Max(1, _size.Width), Math.Max(1, _size.Height)), _cfg.BgFrom, _cfg.BgTo, LinearGradientMode.ForwardDiagonal);
        g.FillRectangle(brush, r);
    }

    public void Dispose() => _fonts.Dispose();
}
