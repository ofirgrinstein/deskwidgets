using System.IO;
using AppKit;
using CoreGraphics;
using Foundation;
using ImageIO;

namespace System.Drawing
{
    public abstract class Image : IDisposable
    {
        public int Width { get; protected init; }
        public int Height { get; protected init; }
        public Size Size => new(Width, Height);

        /// <summary>Reads any format that macOS knows. A picture that a phone stored turned comes out upright.</summary>
        public static Image FromStream(Stream stream, bool useColors = false, bool validate = false)
        {
            using var data = NSData.FromStream(stream) ?? throw new ArgumentException("unreadable picture");
            using var source = CGImageSource.FromData(data);
            if (source == null || source.ImageCount == 0) throw new ArgumentException("unreadable picture");
            // The "thumbnail" is the whole picture, turned the right way, and no larger than any screen needs.
            using var image = source.CreateThumbnail(0, new CGImageThumbnailOptions { CreateThumbnailFromImageAlways = true, CreateThumbnailWithTransform = true, MaxPixelSize = 8000 })
                ?? throw new ArgumentException("unreadable picture");
            return new Bitmap(image);
        }

        // Turned already, see above.
        public int[] PropertyIdList => Array.Empty<int>();
        public Imaging.PropertyItem? GetPropertyItem(int id) => null;
        public void RotateFlip(RotateFlipType how) { }

        internal abstract void DrawOn(CGContext g, RectangleF to, RectangleF? part, bool smooth);
        public abstract void Dispose();
    }

    /// <summary>Pixels in memory. The first row is the top one, and y points down when drawing on it.</summary>
    public sealed class Bitmap : Image
    {
        internal readonly CGBitmapContext Context;
        public Imaging.PixelFormat PixelFormat { get; }

        public Bitmap(int width, int height, Imaging.PixelFormat format = Imaging.PixelFormat.Format32bppPArgb)
        {
            Width = width; Height = height; PixelFormat = format;
            var alpha = format == Imaging.PixelFormat.Format24bppRgb ? CGBitmapFlags.NoneSkipFirst : CGBitmapFlags.PremultipliedFirst;
            Context = new CGBitmapContext(IntPtr.Zero, width, height, 8, width * 4, CgTypes.Space, alpha | CGBitmapFlags.ByteOrder32Little);
            Context.TranslateCTM(0, height);
            Context.ScaleCTM(1, -1);
        }

        internal Bitmap(CGImage image) : this((int)image.Width, (int)image.Height)
        {
            Context.SaveState();
            Context.TranslateCTM(0, Height);
            Context.ScaleCTM(1, -1);
            Context.DrawImage(new CGRect(0, 0, Width, Height), image);
            Context.RestoreState();
        }

        /// <summary>Kept until someone draws here again: taking it anew for every small repaint costs time.</summary>
        private CGImage? _picture;
        private int _drawing;
        internal void Begin() { _drawing++; Forget(); }
        internal void End() { _drawing--; Forget(); }
        private void Forget() { _picture?.Dispose(); _picture = null; }

        internal CGImage Picture
        {
            get
            {
                if (_drawing > 0) Forget();
                return _picture ??= Context.ToImage() ?? throw new InvalidOperationException("no picture");
            }
        }

        public Bitmap Clone(Rectangle part, Imaging.PixelFormat format)
        {
            var copy = new Bitmap(part.Width, part.Height, format);
            DrawOn(copy.Context, new RectangleF(0, 0, part.Width, part.Height), part, false);
            return copy;
        }

        internal override void DrawOn(CGContext g, RectangleF to, RectangleF? part, bool smooth)
        {
            var all = Picture;
            using var cut = part is { } p && p != new RectangleF(0, 0, Width, Height) ? all.WithImageInRect(p.Cg()) : null;
            g.SaveState();
            g.InterpolationQuality = smooth ? CGInterpolationQuality.High : CGInterpolationQuality.None;
            g.TranslateCTM(to.X, to.Y + to.Height);
            g.ScaleCTM(1, -1);
            g.DrawImage(new CGRect(0, 0, to.Width, to.Height), cut ?? all);
            g.RestoreState();
        }

        public void Save(string path, Imaging.ImageFormat format)
        {
            using var rep = new NSBitmapImageRep(Picture);
            using var data = rep.RepresentationUsingTypeProperties(NSBitmapImageFileType.Png, new NSDictionary()) ?? throw new IOException("the picture could not be made");
            if (!data.Save(path, true)) throw new IOException("the picture could not be saved");
        }

        public override void Dispose() { Forget(); Context.Dispose(); }
    }
}
