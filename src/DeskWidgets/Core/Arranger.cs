using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace DeskWidgets;

/// <summary>What the arranger needs to know about a widget.</summary>
internal readonly record struct Shape(string Id, float Width, float Height, bool Strip = false);

/// <summary>Where a widget ends up, in units, and the scale it is drawn at.</summary>
internal readonly record struct Spot(string Id, RectangleF Rect, float Scale);

/// <summary>Decides where widgets go. Pure arithmetic: no windows, no drawing.</summary>
internal static class Arranger
{
    public const float ColumnHeight = 740, ColumnGap = 45, StackGap = 24, RowGap = 40, Edge = 40, Gap = 12;
    private const float StripHeight = 76, SpreadMost = 110;

    /// <param name="screen">Usable area in units.</param>
    /// <param name="icons">Width kept free at the left for desktop icons.</param>
    /// <param name="zoom">Wanted text size of an automatic screen. It shrinks when the widgets would not fit.</param>
    /// <param name="iconsRight">Width kept free at the right, where a right-to-left Windows puts the icons.</param>
    public static List<Spot> Place(ScreenLayout layout, Func<string, Shape?> shapeOf, SizeF screen, float icons, float zoom, bool rtl, float iconsRight = 0)
    {
        var items = layout.Items.Select(i => (place: i, shape: shapeOf(i.Id))).Where(i => i.shape != null).Select(i => (i.place, shape: i.shape!.Value)).ToList();
        return layout.Auto ? Automatic(items, screen, icons, Math.Max(Edge, iconsRight), zoom, rtl) : ByHand(items, layout.Size, screen);
    }

    /// <summary>How much room the icons need at each side. At least half of the screen is always left for the widgets.</summary>
    public static (float Left, float Right) IconRoom(IReadOnlyList<RectangleF> icons, float width)
    {
        const float beside = 30;
        var atLeft = icons.Where(i => i.X + i.Width / 2 < width / 2).ToList();
        var atRight = icons.Where(i => i.X + i.Width / 2 >= width / 2).ToList();
        float left = atLeft.Count > 0 ? atLeft.Max(i => i.Right) + beside : beside, right = atRight.Count > 0 ? width - atRight.Min(i => i.Left) + beside : 0;
        if (left + right > width / 2)
            if (atLeft.Count >= atRight.Count) right = 0; else left = beside;
        return (Math.Min(left, width / 2), Math.Min(right, width / 2 - beside));
    }

    private static List<Spot> ByHand(List<(Placement place, Shape shape)> items, SizeF made, SizeF screen)
    {
        float fx = screen.Width / made.Width, fy = screen.Height / made.Height, f = Math.Min(fx, fy);
        return items.ConvertAll(i =>
        {
            float scale = i.place.Scale * f, width = (i.place.Width > 0 ? i.place.Width : i.shape.Width * i.place.Scale) * f;
            return new Spot(i.shape.Id, new RectangleF(i.place.X * fx, i.place.Y * fy, width, i.shape.Height * scale), scale);
        });
    }

    // ---- automatic -----------------------------------------------------------------------------------------------

    private sealed class Column { public readonly List<int> Items = new(); public float Width, Height; }

    private static List<List<Column>> Rows(List<SizeF> sizes, float available, float columnHeight)
    {
        var rows = new List<List<Column>>();
        Column? last = null;
        for (int i = 0; i < sizes.Count; i++)
        {
            if (last != null && last.Height + StackGap + sizes[i].Height <= columnHeight) last.Height += StackGap + sizes[i].Height;
            else { last = new Column { Height = sizes[i].Height }; rows.Add(new() { last }); }
            last.Items.Add(i);
            last.Width = Math.Max(last.Width, sizes[i].Width);
        }
        // Columns share a row while they fit.
        for (int i = 1; i < rows.Count;)
            if (WidthOf(rows[i - 1]) + ColumnGap + rows[i][0].Width <= available) { rows[i - 1].Add(rows[i][0]); rows.RemoveAt(i); }
            else i++;
        return rows;
    }

    private static float WidthOf(List<Column> row) => row.Sum(c => c.Width) + (row.Count - 1) * ColumnGap;
    private static float HeightOf(List<Column> row) => row.Max(c => c.Height);

    /// <summary>
    /// Takes the largest size at which everything fits. Among the possible groupings it prefers a single row that uses
    /// the width of the screen, then spreads the columns and centres them in the area beside the icons.
    /// </summary>
    private static List<Spot> Automatic(List<(Placement place, Shape shape)> all, SizeF screen, float left, float edge, float zoom, bool rtl)
    {
        var spots = new List<Spot>();
        var strip = all.Find(i => i.shape.Strip);
        bool hasStrip = strip.place != null;
        var items = all.FindAll(i => !i.shape.Strip);
        var sizes = items.ConvertAll(i => new SizeF(i.shape.Width * i.place.Scale, i.shape.Height * i.place.Scale));
        float right = screen.Width - edge, available = right - left;
        float tallest = sizes.Count > 0 ? sizes.Max(s => s.Height) : 0;
        var limits = new[] { Math.Max(ColumnHeight, tallest), tallest };

        for (float ui = zoom; ui >= 0.2f && items.Count > 0; ui -= 0.05f)
        {
            float roomH = screen.Height - 30 - (hasStrip ? StripHeight + 30 : 0);
            var best = limits.Select(l => Rows(sizes, available / ui, l))
                .Where(r => (r.Sum(HeightOf) + (r.Count - 1) * RowGap) * ui <= roomH && r.TrueForAll(x => WidthOf(x) * ui <= available))
                .OrderBy(r => r.Count).ThenByDescending(r => r.Max(WidthOf)).FirstOrDefault();
            if (best == null) continue;

            float height = (best.Sum(HeightOf) + (best.Count - 1) * RowGap) * ui, y = 15 + (roomH - height) * 0.42f;
            foreach (var row in best)
            {
                float extra = available - WidthOf(row) * ui, spread = row.Count > 1 ? Math.Min(extra / (row.Count + 1), SpreadMost * ui) : 0;
                float x = left + (extra - spread * (row.Count - 1)) / 2;
                // Reading order: the first column is rightmost in Hebrew and leftmost in English.
                foreach (var column in rtl ? Enumerable.Reverse(row) : row)
                {
                    float top = y;
                    foreach (int i in column.Items)
                    {
                        spots.Add(new Spot(items[i].shape.Id, new RectangleF(x, top, column.Width * ui, sizes[i].Height * ui), ui * items[i].place.Scale));
                        top += (sizes[i].Height + StackGap) * ui;
                    }
                    x += (column.Width + ColumnGap) * ui + spread;
                }
                y += (HeightOf(row) + RowGap) * ui;
            }
            break;
        }

        if (hasStrip)
        {
            float h = StripHeight * strip.place!.Scale, lowest = screen.Height - h - 14;
            float l = spots.Count > 0 ? spots.Min(s => s.Rect.Left) : left, r = spots.Count > 0 ? spots.Max(s => s.Rect.Right) : right;
            float y = spots.Count > 0 ? Math.Min(lowest, spots.Max(s => s.Rect.Bottom) + 24) : lowest;
            spots.Add(new Spot(strip.shape.Id, new RectangleF(l, y, r - l, h), strip.place.Scale));
        }
        return spots;
    }

    // ---- arranging by hand ---------------------------------------------------------------------------------------

    /// <summary>A line to show while a dragged widget is aligned with something.</summary>
    public readonly record struct Guide(bool Vertical, float At);

    /// <summary>Pulls a rectangle to nearby edges, centres and even gaps of its neighbours and of the screen.</summary>
    public static RectangleF Snap(RectangleF r, IReadOnlyList<RectangleF> others, SizeF screen, float reach, List<Guide> guides)
    {
        float? Best(IEnumerable<(float delta, float line)> options, bool vertical)
        {
            (float delta, float line)? best = null;
            foreach (var o in options) if (Math.Abs(o.delta) <= reach && (best == null || Math.Abs(o.delta) < Math.Abs(best.Value.delta))) best = o;
            if (best is not { } b) return null;
            guides.Add(new Guide(vertical, b.line));
            return b.delta;
        }

        float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
        var xs = new List<(float, float)> { (Edge - r.Left, Edge), (screen.Width - Edge - r.Right, screen.Width - Edge), (screen.Width / 2 - cx, screen.Width / 2) };
        var ys = new List<(float, float)> { (Edge - r.Top, Edge), (screen.Height - Edge - r.Bottom, screen.Height - Edge), (screen.Height / 2 - cy, screen.Height / 2) };
        foreach (var o in others)
        {
            xs.Add((o.Left - r.Left, o.Left)); xs.Add((o.Right - r.Right, o.Right)); xs.Add((o.X + o.Width / 2 - cx, o.X + o.Width / 2));
            xs.Add((o.Right + ColumnGap - r.Left, o.Right + ColumnGap)); xs.Add((o.Left - ColumnGap - r.Right, o.Left - ColumnGap));
            ys.Add((o.Top - r.Top, o.Top)); ys.Add((o.Bottom - r.Bottom, o.Bottom));
            ys.Add((o.Bottom + StackGap - r.Top, o.Bottom + StackGap)); ys.Add((o.Top - StackGap - r.Bottom, o.Top - StackGap));
        }
        r.X += Best(xs, true) ?? 0;
        r.Y += Best(ys, false) ?? 0;
        return r;
    }

    public static bool IsFree(RectangleF r, IReadOnlyList<RectangleF> others, SizeF screen, float gap = Gap) =>
        r.Left >= -0.01f && r.Top >= -0.01f && r.Right <= screen.Width + 0.01f && r.Bottom <= screen.Height + 0.01f
        && !others.Any(o => r.Left < o.Right + gap - 0.01f && r.Right > o.Left - gap + 0.01f && r.Top < o.Bottom + gap - 0.01f && r.Bottom > o.Top - gap + 0.01f);

    /// <summary>The free place closest to the wanted one, or null when the screen has none of that size.</summary>
    public static RectangleF? NearestFree(RectangleF want, IReadOnlyList<RectangleF> others, SizeF screen, float gap = Gap)
    {
        float maxX = screen.Width - want.Width, maxY = screen.Height - want.Height;
        if (maxX < 0 || maxY < 0) return null;
        want.X = Math.Clamp(want.X, 0, maxX); want.Y = Math.Clamp(want.Y, 0, maxY);
        if (IsFree(want, others, screen, gap)) return want;

        // The nearest free place always touches the wanted lines, a neighbour or the edge of the screen.
        var xs = new List<float> { want.X, 0, maxX };
        var ys = new List<float> { want.Y, 0, maxY };
        foreach (var o in others) { xs.Add(o.Right + gap); xs.Add(o.Left - gap - want.Width); ys.Add(o.Bottom + gap); ys.Add(o.Top - gap - want.Height); }
        RectangleF? best = null;
        float nearest = float.MaxValue;
        foreach (float x in xs)
            foreach (float y in ys)
            {
                float d = (x - want.X) * (x - want.X) + (y - want.Y) * (y - want.Y);
                var r = new RectangleF(x, y, want.Width, want.Height);
                if (d < nearest && IsFree(r, others, screen, gap)) { nearest = d; best = r; }
            }
        return best;
    }

    /// <summary>
    /// Puts a widget at the wanted place. A small overlap moves the widget itself aside. A large one moves the widgets
    /// under it to the nearest free places. Null when neither is possible.
    /// </summary>
    /// <returns>The place of the widget, and the places of the others in the order they were given.</returns>
    public static (RectangleF Place, RectangleF[] Others)? MakeRoom(RectangleF want, IReadOnlyList<RectangleF> others, IReadOnlyList<RectangleF> blocked, SizeF screen)
    {
        var unchanged = others.ToArray();
        // Only the edge of the screen and the icons cannot give way.
        if (NearestFree(want, blocked, screen) is not { } place) return null;
        var all = blocked.Concat(others).ToList();
        var aside = NearestFree(place, all, screen);
        if (aside is { } near && Math.Abs(near.X - place.X) + Math.Abs(near.Y - place.Y) <= 70) return (near, unchanged);

        var taken = new List<RectangleF>(blocked) { place };
        var moved = new List<int>();
        for (int i = 0; i < others.Count; i++)
            if (IsFree(others[i], new[] { place }, screen)) taken.Add(others[i]); else moved.Add(i);
        var result = others.ToArray();
        foreach (int i in moved.OrderByDescending(i => others[i].Width * others[i].Height))
        {
            if ((NearestFree(others[i], taken, screen, StackGap) ?? NearestFree(others[i], taken, screen)) is not { } free) return aside is { } other ? (other, unchanged) : null;
            result[i] = free;
            taken.Add(free);
        }
        return (place, result);
    }

    /// <summary>Reading order of widgets that were placed freely: by column, then from top to bottom.</summary>
    public static List<string> ReadingOrder(IEnumerable<Spot> spots, bool rtl)
    {
        var left = spots.OrderBy(s => rtl ? -s.Rect.Right : s.Rect.Left).ToList();
        var order = new List<string>();
        while (left.Count > 0)
        {
            var first = left[0].Rect;
            // Everything that starts within the first third of this widget belongs to its column.
            var column = left.FindAll(s => rtl ? s.Rect.Right > first.Right - first.Width / 3 : s.Rect.Left < first.Left + first.Width / 3);
            order.AddRange(column.OrderBy(s => s.Rect.Top).Select(s => s.Id));
            left.RemoveAll(column.Contains);
        }
        return order;
    }
}
