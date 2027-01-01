using System.Runtime.InteropServices;
using CoreGraphics;

namespace System.Drawing.Drawing2D
{
    public enum SmoothingMode { Default, HighSpeed, HighQuality, None, AntiAlias }
    public enum PixelOffsetMode { Default, HighSpeed, HighQuality, None, Half }
    public enum CompositingMode { SourceOver, SourceCopy }
    public enum InterpolationMode { Default, Low, High, Bilinear, Bicubic, NearestNeighbor, HighQualityBilinear, HighQualityBicubic }
    public enum CombineMode { Replace, Intersect, Union, Xor, Exclude }
    public enum LineCap { Flat, Square, Round }
    public enum LineJoin { Miter, Bevel, Round }
    public enum DashStyle { Solid, Dash, Dot }
    public enum WrapMode { Tile, TileFlipXY, Clamp }
    public enum LinearGradientMode { Horizontal, Vertical, ForwardDiagonal, BackwardDiagonal }

    public sealed class GraphicsState { internal int Depth; internal CompositingMode Mode; internal CGAffineTransform Place; }

    /// <summary>Angles run clockwise in degrees from the right, because y points down. Each part is joined to the one before it.</summary>
    public sealed class GraphicsPath : IDisposable
    {
        internal readonly CGPath Path = new();
        private bool _new = true;

        public void StartFigure() => _new = true;
        public void CloseFigure() { Path.CloseSubpath(); _new = true; }

        private void To(float x, float y) { if (_new) Path.MoveToPoint(x, y); else Path.AddLineToPoint(x, y); _new = false; }

        public void AddArc(RectangleF r, float start, float sweep) => AddArc(r.X, r.Y, r.Width, r.Height, start, sweep);
        public void AddArc(float x, float y, float w, float h, float start, float sweep)
        {
            float rx = w / 2, ry = h / 2, from = start * MathF.PI / 180, to = (start + sweep) * MathF.PI / 180;
            To(x + rx + rx * MathF.Cos(from), y + ry + ry * MathF.Sin(from));
            if (rx <= 0 || ry <= 0) return;
            var place = new CGAffineTransform(rx, 0, 0, ry, x + rx, y + ry);
            Path.AddArc(place, 0, 0, 1, from, to, sweep < 0);
        }

        public void AddLine(PointF a, PointF b) { To(a.X, a.Y); To(b.X, b.Y); }
        public void AddLine(float x1, float y1, float x2, float y2) { To(x1, y1); To(x2, y2); }
        public void AddLines(PointF[] points) { foreach (var p in points) To(p.X, p.Y); }
        public void AddPolygon(PointF[] points) { _new = true; AddLines(points); CloseFigure(); }
        public void AddRectangle(RectangleF r) { Path.AddRect(r.Cg()); _new = true; }
        public void AddEllipse(RectangleF r) { Path.AddEllipseInRect(r.Cg()); _new = true; }
        public void AddEllipse(float x, float y, float w, float h) => AddEllipse(new RectangleF(x, y, w, h));
        public void AddBezier(PointF a, PointF b, PointF c, PointF d) { To(a.X, a.Y); Path.AddCurveToPoint(b.X, b.Y, c.X, c.Y, d.X, d.Y); }

        /// <summary>A smooth line through all points (a cardinal spline).</summary>
        public void AddCurve(PointF[] p, float tension) => AddCurve(p, false, tension);
        internal void AddCurve(PointF[] p, bool closed, float tension = 0.5f)
        {
            int n = p.Length;
            if (n < 2) return;
            PointF At(int i) => closed ? p[(i + n) % n] : p[Math.Clamp(i, 0, n - 1)];
            To(p[0].X, p[0].Y);
            float t = tension / 3;
            for (int i = 0; i < (closed ? n : n - 1); i++)
            {
                PointF a = At(i), b = At(i + 1), before = At(i - 1), after = At(i + 2);
                Path.AddCurveToPoint(a.X + (b.X - before.X) * t, a.Y + (b.Y - before.Y) * t, b.X - (after.X - a.X) * t, b.Y - (after.Y - a.Y) * t, b.X, b.Y);
            }
            if (closed) CloseFigure();
        }

        public RectangleF GetBounds() { var b = Path.PathBoundingBox; return new((float)b.X, (float)b.Y, (float)b.Width, (float)b.Height); }
        public void Dispose() => Path.Dispose();
    }

    public sealed class LinearGradientBrush : Brush
    {
        private readonly RectangleF _r;
        private readonly Color _from, _to;
        private readonly float _angle;
        private readonly bool _corners;

        public LinearGradientBrush(RectangleF r, Color from, Color to, float angle) { _r = r; _from = from; _to = to; _angle = angle; }
        public LinearGradientBrush(RectangleF r, Color from, Color to, LinearGradientMode mode) : this(r, from, to, mode switch
        { LinearGradientMode.Horizontal => 0f, LinearGradientMode.Vertical => 90f, LinearGradientMode.ForwardDiagonal => 45f, _ => 135f })
            => _corners = mode is LinearGradientMode.ForwardDiagonal or LinearGradientMode.BackwardDiagonal;

        internal override void Paint(CGContext g)
        {
            using var gradient = new CGGradient(CgTypes.Space, new NFloat[] { _from.R / 255f, _from.G / 255f, _from.B / 255f, _from.A / 255f, _to.R / 255f, _to.G / 255f, _to.B / 255f, _to.A / 255f }, new NFloat[] { 0, 1 });
            const CGGradientDrawingOptions Beyond = CGGradientDrawingOptions.DrawsBeforeStartLocation | CGGradientDrawingOptions.DrawsAfterEndLocation;
            g.SaveState();
            float w = _r.Width, h = _r.Height;
            // Diagonal: both other corners get the colour in the middle, whatever the shape of the rectangle.
            g.TranslateCTM(_r.X, _r.Y);
            if (_corners) { g.ScaleCTM(w, h); w = h = 1; }
            float a = _angle * MathF.PI / 180, dx = MathF.Cos(a), dy = MathF.Sin(a), reach = (Math.Abs(w * dx) + Math.Abs(h * dy)) / 2;
            g.DrawLinearGradient(gradient, new CGPoint(w / 2 - dx * reach, h / 2 - dy * reach), new CGPoint(w / 2 + dx * reach, h / 2 + dy * reach), Beyond);
            g.RestoreState();
        }
    }

    /// <summary>From the middle of an ellipse to its edge.</summary>
    public sealed class PathGradientBrush : Brush
    {
        private readonly RectangleF _r;
        private bool _bell;
        public Color CenterColor = Color.Black;
        public Color[] SurroundColors = { Color.White };
        public PointF FocusScales;
        public PathGradientBrush(GraphicsPath path) => _r = path.GetBounds();
        public void SetSigmaBellShape(float focus) => _bell = true;

        internal override void Paint(CGContext g)
        {
            const int Steps = 24;
            var colors = new NFloat[(Steps + 1) * 4];
            var places = new NFloat[Steps + 1];
            Color edge = SurroundColors[0];
            for (int i = 0; i <= Steps; i++)
            {
                float t = i / (float)Steps, k = _bell ? 1 - t * t * (3 - 2 * t) : 1 - t;
                float Mix(byte a, byte b) => (b + (a - b) * k) / 255f;
                places[i] = t;
                colors[i * 4] = Mix(CenterColor.R, edge.R); colors[i * 4 + 1] = Mix(CenterColor.G, edge.G); colors[i * 4 + 2] = Mix(CenterColor.B, edge.B); colors[i * 4 + 3] = Mix(CenterColor.A, edge.A);
            }
            using var gradient = new CGGradient(CgTypes.Space, colors, places);
            g.SaveState();
            g.TranslateCTM(_r.X + _r.Width / 2, _r.Y + _r.Height / 2);
            g.ScaleCTM(_r.Width / 2, _r.Height / 2);
            g.DrawRadialGradient(gradient, CGPoint.Empty, 0, CGPoint.Empty, 1, 0);
            g.RestoreState();
        }
    }
}

namespace System.Drawing
{
    public abstract class Brush : IDisposable
    {
        /// <summary>Colours everything inside the current clip.</summary>
        internal abstract void Paint(CGContext g);
        public virtual void Dispose() { }
    }

    public sealed class SolidBrush : Brush
    {
        public Color Color;
        public SolidBrush(Color color) => Color = color;
        internal override void Paint(CGContext g) { g.Fill(Color); g.FillRect(g.GetClipBoundingBox()); }
    }

    public sealed class TextureBrush : Brush
    {
        private readonly Bitmap _picture;
        private float _x, _y, _w = 1, _h = 1;
        public TextureBrush(Bitmap picture, Drawing2D.WrapMode mode) => _picture = picture;
        public void TranslateTransform(float x, float y) { _x += x; _y += y; }
        public void ScaleTransform(float x, float y) { _w *= x; _h *= y; }
        internal override void Paint(CGContext g) => _picture.DrawOn(g, new RectangleF(_x, _y, _picture.Width * _w, _picture.Height * _h), null, _w != 1 || _h != 1);
    }

    public sealed class Pen : IDisposable
    {
        public Color Color;
        public float Width;
        public Drawing2D.LineCap StartCap, EndCap;
        public Drawing2D.LineJoin LineJoin;
        public Drawing2D.DashStyle DashStyle;
        public float[]? DashPattern;
        public Pen(Color color, float width = 1) { Color = color; Width = width; }

        internal void Use(CGContext g)
        {
            g.Stroke(Color);
            g.SetLineWidth(Width);
            g.SetLineCap(StartCap switch { Drawing2D.LineCap.Round => CGLineCap.Round, Drawing2D.LineCap.Square => CGLineCap.Square, _ => CGLineCap.Butt });
            g.SetLineJoin(LineJoin switch { Drawing2D.LineJoin.Round => CGLineJoin.Round, Drawing2D.LineJoin.Bevel => CGLineJoin.Bevel, _ => CGLineJoin.Miter });
            var dash = DashPattern ?? DashStyle switch { Drawing2D.DashStyle.Dash => new[] { 3f, 1f }, Drawing2D.DashStyle.Dot => new[] { 1f, 1f }, _ => Array.Empty<float>() };
            g.SetLineDash(0, Array.ConvertAll(dash, d => (NFloat)(d * Width))); // Counted in widths of the line.
        }
        public void Dispose() { }
    }
}
