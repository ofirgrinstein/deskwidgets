using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using CoreGraphics;

namespace System.Drawing
{
    /// <summary>Draws on a picture or on a view, with y pointing down. Everything is undone again at the end.</summary>
    public sealed class Graphics : IDisposable
    {
        private readonly CGContext _g;
        private int _depth;
        private int _clipAt = -1;
        private CompositingMode _mode;
        private CGAffineTransform _place = CGAffineTransform.MakeIdentity();
        private readonly Bitmap? _picture;

        /// <param name="g">A context in which y points down already.</param>
        internal Graphics(CGContext g) { _g = g; _g.SaveState(); _g.SetAllowsAntialiasing(true); _g.SetShouldAntialias(true); _g.SetShouldSmoothFonts(false); }
        private Graphics(Bitmap picture) : this(picture.Context) { _picture = picture; picture.Begin(); }
        public static Graphics FromImage(Bitmap picture) => new(picture);
        public void Dispose() { while (_depth > 0) Pop(); _g.RestoreState(); _picture?.End(); }

        private void Push() { _g.SaveState(); _depth++; }
        private void Pop() { _g.RestoreState(); _depth--; }

        // Core Graphics always smooths shapes and letters, so there is nothing to choose.
        public SmoothingMode SmoothingMode { get; set; }
        public PixelOffsetMode PixelOffsetMode { get; set; }
        public Text.TextRenderingHint TextRenderingHint { get; set; }
        public InterpolationMode InterpolationMode { get; set; }

        public CompositingMode CompositingMode
        {
            get => _mode;
            set { _mode = value; _g.SetBlendMode(value == CompositingMode.SourceCopy ? CGBlendMode.Copy : CGBlendMode.Normal); }
        }

        // ---- state ---------------------------------------------------------------------------------------------------

        public GraphicsState Save() { var s = new GraphicsState { Depth = _depth, Mode = _mode, Place = _place }; Push(); return s; }
        public void Restore(GraphicsState state) { while (_depth > state.Depth) Pop(); _place = state.Place; CompositingMode = state.Mode; }

        public void TranslateTransform(float x, float y) => Place(CGAffineTransform.MakeTranslation(x, y));
        public void ScaleTransform(float x, float y) => Place(CGAffineTransform.MakeScale(x, y));
        public void ResetTransform() { _g.ConcatCTM(_place.Invert()); _place = CGAffineTransform.MakeIdentity(); }
        private void Place(CGAffineTransform t) { _g.ConcatCTM(t); _place = CGAffineTransform.Multiply(t, _place); }

        // Core Graphics can only make a clip smaller. Nothing here sets a second one without going back first.
        public void SetClip(Rectangle r) => _g.ClipToRect(r.Cg());
        public void SetClip(RectangleF r) => _g.ClipToRect(r.Cg());
        public void SetClip(Rectangle r, CombineMode mode) => _g.ClipToRect(r.Cg());

        public void SetClip(GraphicsPath path, CombineMode mode = CombineMode.Replace)
        {
            if (mode == CombineMode.Exclude) { _g.AddRect(_g.GetClipBoundingBox().Inset(-1, -1)); _g.AddPath(path.Path); _g.EOClip(); }
            else { _g.AddPath(path.Path); _g.Clip(); }
        }

        /// <summary>Until <see cref="ResetClip"/>.</summary>
        public Region Clip
        {
            set
            {
                _clipAt = _depth;
                Push();
                _g.ClipToRect(value.Whole.Cg());
                foreach (var hole in value.Holes) { _g.AddRect(value.Whole.Cg()); _g.AddRect(hole.Cg()); _g.EOClip(); }
            }
        }

        public void ResetClip()
        {
            if (_clipAt < 0) return;
            while (_depth > _clipAt) Pop();
            _clipAt = -1;
            CompositingMode = _mode;
        }

        // ---- shapes --------------------------------------------------------------------------------------------------

        private void Fill(Brush brush, Action shape)
        {
            if (brush is SolidBrush solid) { _g.SetFillColor(solid.Color.Cg()); shape(); _g.FillPath(); return; }
            _g.SaveState();
            shape();
            _g.Clip();
            brush.Paint(_g);
            _g.RestoreState();
        }

        public void FillRectangle(Brush b, RectangleF r) => Fill(b, () => _g.AddRect(r.Cg()));
        public void FillRectangle(Brush b, Rectangle r) => FillRectangle(b, (RectangleF)r);
        public void FillRectangle(Brush b, float x, float y, float w, float h) => FillRectangle(b, new RectangleF(x, y, w, h));
        public void FillEllipse(Brush b, RectangleF r) => Fill(b, () => _g.AddEllipseInRect(r.Cg()));
        public void FillEllipse(Brush b, float x, float y, float w, float h) => FillEllipse(b, new RectangleF(x, y, w, h));
        public void FillPath(Brush b, GraphicsPath path) => Fill(b, () => _g.AddPath(path.Path));
        public void FillPolygon(Brush b, PointF[] points) { using var path = new GraphicsPath(); path.AddPolygon(points); FillPath(b, path); }

        private void Stroke(Pen pen, GraphicsPath path) { pen.Use(_g); _g.AddPath(path.Path); _g.StrokePath(); }

        public void DrawPath(Pen pen, GraphicsPath path) => Stroke(pen, path);
        public void DrawLine(Pen pen, PointF a, PointF b) => DrawLine(pen, a.X, a.Y, b.X, b.Y);
        public void DrawLine(Pen pen, float x1, float y1, float x2, float y2) { using var path = new GraphicsPath(); path.AddLine(x1, y1, x2, y2); Stroke(pen, path); }
        public void DrawLines(Pen pen, PointF[] points) { using var path = new GraphicsPath(); path.AddLines(points); Stroke(pen, path); }
        public void DrawRectangle(Pen pen, float x, float y, float w, float h) { using var path = new GraphicsPath(); path.AddRectangle(new RectangleF(x, y, w, h)); Stroke(pen, path); }
        public void DrawRectangle(Pen pen, Rectangle r) => DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
        public void DrawEllipse(Pen pen, RectangleF r) { using var path = new GraphicsPath(); path.AddEllipse(r); Stroke(pen, path); }
        public void DrawEllipse(Pen pen, float x, float y, float w, float h) => DrawEllipse(pen, new RectangleF(x, y, w, h));
        public void DrawArc(Pen pen, RectangleF r, float start, float sweep) { using var path = new GraphicsPath(); path.AddArc(r, start, sweep); Stroke(pen, path); }
        public void DrawArc(Pen pen, float x, float y, float w, float h, float start, float sweep) => DrawArc(pen, new RectangleF(x, y, w, h), start, sweep);
        public void DrawBezier(Pen pen, PointF a, PointF b, PointF c, PointF d) { using var path = new GraphicsPath(); path.AddBezier(a, b, c, d); Stroke(pen, path); }
        public void DrawCurve(Pen pen, PointF[] points) { using var path = new GraphicsPath(); path.AddCurve(points, false); Stroke(pen, path); }
        public void DrawClosedCurve(Pen pen, PointF[] points) { using var path = new GraphicsPath(); path.AddCurve(points, true); Stroke(pen, path); }

        // ---- pictures ------------------------------------------------------------------------------------------------

        private bool Smooth => InterpolationMode != InterpolationMode.NearestNeighbor;
        public void DrawImage(Image image, Rectangle to, float x, float y, float w, float h, GraphicsUnit unit) =>
            image.DrawOn(_g, to, new RectangleF(x, y, w, h), Smooth && (to.Width != w || to.Height != h));
        public void DrawImage(Image image, Rectangle to, Rectangle from, GraphicsUnit unit) => DrawImage(image, to, from.X, from.Y, from.Width, from.Height, unit);
        public void DrawImage(Image image, Rectangle to, float x, float y, float w, float h, GraphicsUnit unit, Imaging.ImageAttributes look)
        {
            _g.SaveState();
            _g.SetAlpha(look.Opacity);
            DrawImage(image, to, x, y, w, h, unit);
            _g.RestoreState();
        }
        public void DrawImage(Image image, float x, float y, float w, float h) => image.DrawOn(_g, new RectangleF(x, y, w, h), null, Smooth);
        public void DrawImage(Image image, RectangleF to) => image.DrawOn(_g, to, null, Smooth);
        public void DrawImageUnscaled(Image image, int x, int y) => image.DrawOn(_g, new RectangleF(x, y, image.Width, image.Height), null, false);

        // ---- text ----------------------------------------------------------------------------------------------------

        private static bool Rtl(StringFormat f) => (f.FormatFlags & StringFormatFlags.DirectionRightToLeft) != 0;
        private static readonly StringFormat Plain = new();

        private static TextBlock Lay(string text, Font font, SizeF room, StringFormat f)
        {
            float margin = f.Tight ? 0 : font.Margin * 2;
            bool wrap = (f.FormatFlags & StringFormatFlags.NoWrap) == 0;
            int most = room.Height > 0 ? Math.Max(1, (int)(room.Height / font.GetHeight())) : int.MaxValue;
            return new TextBlock(text, font, room.Width > 0 ? Math.Max(1, room.Width - margin) : 0, most, Rtl(f), wrap, f.Trimming != StringTrimming.None);
        }

        public SizeF MeasureString(string text, Font font) => MeasureString(text, font, SizeF.Empty, Plain, out _, out _);
        public SizeF MeasureString(string text, Font font, PointF origin, StringFormat f) => MeasureString(text, font, SizeF.Empty, f, out _, out _);
        public SizeF MeasureString(string text, Font font, int width, StringFormat? f = null) => MeasureString(text, font, new SizeF(width, 0), f ?? Plain, out _, out _);
        public SizeF MeasureString(string text, Font font, SizeF room, StringFormat f, out int letters, out int lines)
        {
            letters = text.Length; lines = 0;
            if (text.Length == 0) return SizeF.Empty;
            using var block = Lay(text, font, room, f);
            lines = block.Lines.Count;
            return new SizeF(block.Width + (f.Tight ? 0 : font.Margin * 2), lines * font.GetHeight());
        }

        public void DrawString(string text, Font font, Brush brush, RectangleF box, StringFormat f)
        {
            if (text.Length == 0) return;
            if (font.Symbols) { DrawSymbol(text[0], font, brush, box); return; }
            using var block = Lay(text, font, box.Size, f);
            if (brush is SolidBrush solid) { _g.SetFillColor(solid.Color.Cg()); Show(block, font, box, f); return; }
            // The letters first, then the colours only where there are letters.
            _g.SaveState();
            _g.BeginTransparencyLayer();
            _g.SetFillColor(Color.White.Cg());
            Show(block, font, box, f);
            _g.SetBlendMode(CGBlendMode.SourceIn);
            _g.ClipToRect(RectangleF.Inflate(box, font.Size, font.Size).Cg());
            brush.Paint(_g);
            _g.EndTransparencyLayer();
            _g.RestoreState();
        }

        /// <summary>The icons of Windows' symbol font, from the symbols of macOS. Always in the middle of the box.</summary>
        private void DrawSymbol(char glyph, Font font, Brush brush, RectangleF box)
        {
            string name = glyph switch { '\uE711' => "xmark", '\uE713' => "gearshape.fill", '\uE74D' => "trash", '\uE8B9' => "photo", _ => "questionmark" };
            using var plain = AppKit.NSImage.GetSystemSymbol(name, null);
            using var image = plain?.GetImage(AppKit.NSImageSymbolConfiguration.Create(font.Size * 2, 0.3)); // Larger, and reduced below: sharp on every screen.
            if (image == null) return;
            var whole = new CGRect(CGPoint.Empty, image.Size);
            using var picture = image.AsCGImage(ref whole, null, null);
            if (picture == null) return;
            double w = image.Size.Width / 2, h = image.Size.Height / 2;
            var r = new CGRect(box.X + (box.Width - w) / 2, box.Y + (box.Height - h) / 2, w, h);
            _g.SaveState();
            _g.BeginTransparencyLayer();
            _g.InterpolationQuality = CGInterpolationQuality.High;
            _g.SaveState();
            _g.TranslateCTM(r.X, r.Y + r.Height); _g.ScaleCTM(1, -1);
            _g.DrawImage(new CGRect(0, 0, w, h), picture);
            _g.RestoreState();
            _g.SetBlendMode(CGBlendMode.SourceIn);
            _g.ClipToRect(r);
            brush.Paint(_g);
            _g.EndTransparencyLayer();
            _g.RestoreState();
        }

        private void Show(TextBlock block, Font font, RectangleF box, StringFormat f)
        {
            float margin = f.Tight ? 0 : font.Margin, line = font.GetHeight(), high = block.Lines.Count * line;
            float y = f.LineAlignment switch { StringAlignment.Center => box.Y + (box.Height - high) / 2, StringAlignment.Far => box.Bottom - high, _ => box.Y };
            _g.TextMatrix = new CGAffineTransform(1, 0, 0, -1, 0, 0);
            foreach (var (text, width) in block.Lines)
            {
                float x = f.Alignment == StringAlignment.Center ? box.X + (box.Width - width) / 2
                    : f.Alignment == StringAlignment.Near != Rtl(f) ? box.X + margin : box.Right - margin - width;
                _g.TextPosition = new CGPoint(x, y + font.Baseline);
                text.Draw(_g);
                if ((font.Style & FontStyle.Strikeout) != 0) _g.FillRect(new CGRect(x, y + font.Baseline - font.Size * 0.28f, width, Math.Max(1, font.Size / 16)));
                y += line;
            }
        }
    }
}
