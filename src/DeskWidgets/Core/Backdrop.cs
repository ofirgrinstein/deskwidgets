using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace DeskWidgets;

/// <summary>
/// The designs behind the widgets. One family: a deep gradient, a soft light and one pattern of thin lines, each in
/// its own shade. They are drawn, not stored as pictures, so they are sharp on every screen and take no memory.
/// Lines stay faint enough for the text in front of them.
/// </summary>
internal sealed class Backdrop
{
    public const string Own = "picture", First = "plain";

    public string Id { get; }
    public string Name { get; }
    public Color From { get; }
    public Color To { get; }
    public Color Accent { get; }
    private readonly Action<Graphics, float, float, Pen>? _lines;

    private Backdrop(string id, string name, string from, string to, string accent, Action<Graphics, float, float, Pen>? lines)
    {
        Id = id; Name = name; _lines = lines;
        From = ColorTranslator.FromHtml(from); To = ColorTranslator.FromHtml(to); Accent = ColorTranslator.FromHtml(accent);
    }

    /// <summary>"plain" takes its colours from the settings file. The names are translated where they are shown.</summary>
    public static readonly Backdrop[] All =
    {
        new(First, "Plain", "#0B0E13", "#151A24", "#7CC4FF", null),
        new("current", "Current", "#070D18", "#10203A", "#6FB8FF", Waves),
        new("contour", "Contour", "#06110F", "#0F2A2A", "#5FE0C6", Contours),
        new("orbit", "Orbit", "#0E0A18", "#221A3C", "#BBA4FF", Orbits),
        new("circuit", "Circuit", "#0D0F12", "#1E242C", "#A9C6E6", Traces),
        new("lattice", "Lattice", "#130C0A", "#2B1B18", "#FFB083", Lattice),
    };

    public static Backdrop? Find(string id) => Array.Find(All, b => b.Id == id);

    /// <param name="size">The whole screen. The same part is always drawn the same way, so small repaints fit in.</param>
    public void Draw(Graphics g, Rectangle clip, Size size, Color from, Color to, Color accent)
    {
        float w = Math.Max(1, size.Width), h = Math.Max(1, size.Height);
        using (var brush = new LinearGradientBrush(new RectangleF(0, 0, w, h), from, to, LinearGradientMode.ForwardDiagonal)) g.FillRectangle(brush, clip);
        if (_lines == null) return;

        var state = g.Save();
        g.SetClip(clip, CombineMode.Intersect);
        g.CompositingMode = CompositingMode.SourceOver; // The caller may be copying; the glow and the lines are half transparent.
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        var light = new RectangleF(w * 0.42f, -h * 0.75f, w * 0.95f, h * 1.6f);
        if (light.IntersectsWith(clip))
        {
            using var path = new GraphicsPath();
            path.AddEllipse(light);
            using var glow = new PathGradientBrush(path) { CenterColor = Color.FromArgb(34, accent), SurroundColors = new[] { Color.FromArgb(0, accent) }, FocusScales = new PointF(0.05f, 0.05f) };
            glow.SetSigmaBellShape(1f);
            g.FillPath(glow, path);
        }
        using (var pen = new Pen(accent, Math.Max(1f, h / 1080f))) _lines(g, w, h, pen);
        g.Restore(state);
    }

    // ---- the patterns ----------------------------------------------------------------------------------------------

    private static void Ink(Pen pen, float alpha) => pen.Color = Color.FromArgb((int)Math.Clamp(alpha, 0, 255), pen.Color);

    private static void Node(Graphics g, Pen pen, float x, float y, float r, float alpha)
    {
        using var fill = new SolidBrush(Color.FromArgb((int)alpha, pen.Color));
        g.FillEllipse(fill, x - r, y - r, r * 2, r * 2);
    }

    /// <summary>A ribbon of lines that twists on its way across the lower half.</summary>
    private static void Waves(Graphics g, float w, float h, Pen pen)
    {
        const int Lines = 26, Steps = 48;
        var points = new PointF[Steps + 1];
        for (int i = 0; i < Lines; i++)
        {
            float t = i / (float)(Lines - 1);
            for (int k = 0; k <= Steps; k++)
            {
                float x = k / (float)Steps;
                float middle = 0.78f + 0.07f * MathF.Sin(x * 5.2f + 0.6f), spread = 0.17f * MathF.Sin(x * 3.6f + 0.9f + t * 0.7f);
                points[k] = new PointF(x * w, (middle + (t - 0.5f) * spread * 2 + 0.02f * MathF.Sin(x * 9 + t * 4)) * h);
            }
            Ink(pen, 14 + 30 * MathF.Sin(t * MathF.PI));
            g.DrawCurve(pen, points);
        }
    }

    /// <summary>Height lines of an imaginary landscape.</summary>
    private static void Contours(Graphics g, float w, float h, Pen pen)
    {
        const int Steps = 72;
        var points = new PointF[Steps];
        foreach (var (cx, cy, first, rings, turn) in new[] { (0.86f, 0.84f, 0.05f, 13, 0f), (0.12f, 0.10f, 0.04f, 9, 2.1f) })
            for (int i = 0; i < rings; i++)
            {
                float radius = (first + i * 0.047f) * h;
                for (int k = 0; k < Steps; k++)
                {
                    float a = k * 2 * MathF.PI / Steps, wobble = 1 + 0.16f * MathF.Sin(a * 3 + turn + i * 0.16f) + 0.08f * MathF.Sin(a * 5 - i * 0.22f + turn);
                    points[k] = new PointF(cx * w + MathF.Cos(a) * radius * wobble * 1.35f, cy * h + MathF.Sin(a) * radius * wobble);
                }
                Ink(pen, (i % 4 == 0 ? 46 : 26) * (1 - i / (rings + 3f)) + 6);
                g.DrawClosedCurve(pen, points);
            }
    }

    /// <summary>Circles around a point outside the corner, with a few bodies on their way.</summary>
    private static void Orbits(Graphics g, float w, float h, Pen pen)
    {
        float cx = w * 0.90f, cy = h * 1.08f;
        for (int i = 0; i < 11; i++)
        {
            float r = h * (0.18f + i * 0.105f + i * i * 0.004f);
            Ink(pen, 44 - i * 3);
            g.DrawEllipse(pen, cx - r, cy - r, r * 2, r * 2);
            if (i % 2 == 0) continue;
            float a = -(1.75f + (i * 0.37f) % 1.1f);
            Node(g, pen, cx + MathF.Cos(a) * r, cy + MathF.Sin(a) * r, h * (0.0028f + i % 3 * 0.0012f), 85);
        }
    }

    /// <summary>Tracks of a circuit board: straight, one bend of 45 degrees, straight, contact.</summary>
    private static void Traces(Graphics g, float w, float h, Pen pen)
    {
        float unit = h / 54;
        for (int i = 0; i < 17; i++)
        {
            float x = w - unit * (3 + i * 1.7f), bend = h * 0.70f - unit * i * 0.7f, run = unit * 6, end = bend - unit * (3 + i * 11 % 13);
            Ink(pen, 24 + i % 3 * 9);
            g.DrawLines(pen, new PointF[] { new(x, h), new(x, bend + run), new(x - run, bend), new(x - run, end) });
            g.DrawEllipse(pen, x - run - unit * 0.28f, end - unit * 0.56f, unit * 0.56f, unit * 0.56f);
            float y = unit * (2.5f + i * 1.3f), stop = w * 0.05f + unit * (i * 7 % 19);
            if (i >= 9) continue;
            g.DrawLines(pen, new PointF[] { new(0, y), new(stop, y), new(stop + unit * 3, y + unit * 3), new(stop + unit * (5 + i * 3 % 8), y + unit * 3) });
            Node(g, pen, stop + unit * (5 + i * 3 % 8), y + unit * 3, unit * 0.2f, 70);
        }
    }

    /// <summary>A honeycomb that fades out towards the middle of the screen.</summary>
    private static void Lattice(Graphics g, float w, float h, Pen pen)
    {
        float side = h / 21, dx = side * 1.5f, dy = side * MathF.Sqrt(3);
        var points = new PointF[4];
        for (int column = 0; column * dx < w + side; column++)
            for (int row = 0; row * dy < h + dy; row++)
            {
                float x = column * dx, y = row * dy + (column % 2 == 0 ? 0 : dy / 2);
                float near = MathF.Max(1 - Distance((w - x) / h, (h - y) / h) / 0.95f, 1 - Distance(x / h, y / h) / 0.55f);
                if (near <= 0.03f) continue;
                // Three sides each: the neighbours draw the others.
                for (int k = 0; k < 4; k++) points[k] = new PointF(x + side * MathF.Cos(k * MathF.PI / 3), y + side * MathF.Sin(k * MathF.PI / 3));
                Ink(pen, 40 * near);
                g.DrawLines(pen, points);
                if ((column * 5 + row * 3) % 17 == 0) Node(g, pen, points[0].X, points[0].Y, h * 0.0026f, 130 * near);
            }
    }

    private static float Distance(float x, float y) => MathF.Sqrt(x * x + y * y);

    // ---- a picture of the user's own -------------------------------------------------------------------------------

    /// <summary>Fills the screen and is darkened, so that light text stays readable on any picture.</summary>
    public static Bitmap? Load(string file, Size size)
    {
        try
        {
            if (file.Length == 0) return null;
            using var fitted = PhotoWidget.Fit(file, size);
            var result = new Bitmap(fitted.Width, fitted.Height, PixelFormat.Format24bppRgb); // No transparency to keep: a quarter less memory.
            using var g = Graphics.FromImage(result);
            g.DrawImageUnscaled(fitted, 0, 0);
            using var shade = new SolidBrush(Color.FromArgb(150, 8, 11, 16));
            g.FillRectangle(shade, 0, 0, result.Width, result.Height);
            return result;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or OutOfMemoryException) { Log.Write("background: " + ex.GetType().Name); return null; }
    }
}
