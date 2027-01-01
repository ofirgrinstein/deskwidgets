using System.Runtime.InteropServices;
using CoreGraphics;

// The part of GDI+ that the shared code uses, on top of Core Graphics. The names and the meaning are those of
// System.Drawing, which exists only on Windows, so the widgets are written once and draw the same on both systems.

namespace System.Drawing
{
    [Flags] public enum FontStyle { Regular = 0, Bold = 1, Italic = 2, Underline = 4, Strikeout = 8 }
    public enum GraphicsUnit { World, Display, Pixel, Point }
    public enum StringAlignment { Near, Center, Far }
    public enum StringTrimming { None, Character, Word, EllipsisCharacter, EllipsisWord }
    [Flags] public enum StringFormatFlags { DirectionRightToLeft = 1, NoWrap = 0x1000, LineLimit = 0x2000, NoClip = 0x4000 }
    public enum RotateFlipType { RotateNoneFlipNone, Rotate90FlipNone, Rotate180FlipNone, Rotate270FlipNone }

    public sealed class StringFormat : IDisposable
    {
        public StringFormatFlags FormatFlags;
        public StringTrimming Trimming = StringTrimming.Character;
        public StringAlignment Alignment, LineAlignment;
        internal bool Tight;

        public StringFormat() { }
        public StringFormat(StringFormatFlags flags) => FormatFlags = flags;
        /// <summary>Without the margin of a sixth of the letter size that text otherwise has at both sides.</summary>
        public static StringFormat GenericTypographic => new() { Tight = true };
        public void Dispose() { }
    }

    internal static class CgTypes
    {
        private static readonly CGColorSpace Srgb = CGColorSpace.CreateSrgb()!;
        public static CGColorSpace Space => Srgb;
        private static CGColor Cg(this Color c) => new(Srgb, new NFloat[] { c.R / 255f, c.G / 255f, c.B / 255f, c.A / 255f });
        // The context keeps what it needs. The colour itself goes at once, not when memory is next tidied up.
        public static void Fill(this CGContext g, Color c) { using var color = c.Cg(); g.SetFillColor(color); }
        public static void Stroke(this CGContext g, Color c) { using var color = c.Cg(); g.SetStrokeColor(color); }
        public static CGRect Cg(this RectangleF r) => new(r.X, r.Y, r.Width, r.Height);
        public static CGRect Cg(this Rectangle r) => new(r.X, r.Y, r.Width, r.Height);
    }

    /// <summary>A rectangle with holes. All that the renderer needs to paint the background around the widgets.</summary>
    public sealed class Region : IDisposable
    {
        internal readonly Rectangle Whole;
        internal readonly Collections.Generic.List<Rectangle> Holes = new();
        public Region(Rectangle r) => Whole = r;
        public void Exclude(Rectangle r) => Holes.Add(r);
        public void Dispose() { }
    }
}

namespace System.Drawing.Text
{
    public enum TextRenderingHint { SystemDefault, SingleBitPerPixelGridFit, SingleBitPerPixel, AntiAliasGridFit, AntiAlias, ClearTypeGridFit }
}

namespace System.Drawing.Imaging
{
    public enum PixelFormat { Format24bppRgb, Format32bppPArgb, Format32bppArgb }
    public enum ImageFormat { Png }
    public sealed class PropertyItem { public byte[]? Value; }
    /// <summary>Only the opacity is used.</summary>
    public sealed class ColorMatrix { public float Matrix33 = 1; }
    public sealed class ImageAttributes : IDisposable
    {
        internal float Opacity = 1;
        public void SetColorMatrix(ColorMatrix m) => Opacity = m.Matrix33;
        public void SetWrapMode(Drawing2D.WrapMode mode) { } // Edges stay clean by themselves.
        public void Dispose() { }
    }
}
