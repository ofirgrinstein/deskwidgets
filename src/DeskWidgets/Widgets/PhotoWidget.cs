using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace DeskWidgets;

/// <summary>A picture from this computer. Only a copy of the drawn size is kept in memory.</summary>
internal sealed class PhotoWidget : Widget
{
    private Bitmap? _ready;
    private string _readyFor = "";
    private bool _demo;
    public PhotoWidget(string id) => Id = id;

    public override string Id { get; }
    public override string Name => Lang.T("Picture");
    public override string About => Lang.T("A picture from your computer");
    public override int Width => 420;
    public override int Height => 280;
    public override Field[] Fields => new[] { new Field("file", Lang.T("Picture"), FieldKind.Picture) };

    public override void Draw(Canvas c)
    {
        string file = Setting("file");
        string key = file + "|" + c.R.Size;
        if (_readyFor != key)
        {
            _ready?.Dispose(); _ready = null; _readyFor = key;
            try { if (file.Length > 0) _ready = Fit(file, c.R.Size); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or OutOfMemoryException) { Log.Write("picture: " + ex.GetType().Name); } // GDI+ reports a broken picture as "out of memory".
        }
        using var frame = Canvas.Rounded(c.R, c.S(16));
        if (_ready != null)
        {
            // A brush keeps the rounded corners smooth, where a clip would leave them jagged.
            using var picture = new TextureBrush(_ready, WrapMode.Clamp);
            picture.TranslateTransform(c.R.X, c.R.Y);
            c.G.FillPath(picture, frame);
            return;
        }
        using (var back = new LinearGradientBrush(c.R, Color.FromArgb(0x2B, 0x4C, 0x7E), Color.FromArgb(0x7A, 0x5C, 0x9E), 60f)) c.G.FillPath(back, frame);
        if (!_demo) { c.SayCentered(Lang.T("No picture yet"), c.F(20), Canvas.Text, c.R); return; }
        c.Dot(Color.FromArgb(0xF6, 0xD9, 0x7A), c.R.Right - c.S(120), c.R.Top + c.S(44), c.S(56));
        using var hill = new SolidBrush(Color.FromArgb(0x16, 0x2A, 0x45));
        float b = c.R.Bottom - c.S(14);
        c.G.FillPolygon(hill, new PointF[] { new(c.R.Left + c.S(20), b), new(c.R.Left + c.S(140), b - c.S(130)), new(c.R.Left + c.S(220), b - c.S(50)), new(c.R.Left + c.S(290), b - c.S(110)), new(c.R.Left + c.S(400), b) });
    }

    /// <summary>Fills the frame and cuts what is left over, the same amount on both sides.</summary>
    internal static Bitmap Fit(string file, Size size)
    {
        using var stream = File.OpenRead(file);
        using var picture = Image.FromStream(stream, false, false);
        // Phones store a turned picture with a note saying so.
        if (Array.IndexOf(picture.PropertyIdList, 0x0112) >= 0)
            picture.RotateFlip(picture.GetPropertyItem(0x0112)!.Value![0] switch { 3 => RotateFlipType.Rotate180FlipNone, 6 => RotateFlipType.Rotate90FlipNone, 8 => RotateFlipType.Rotate270FlipNone, _ => RotateFlipType.RotateNoneFlipNone });
        float f = Math.Max((float)size.Width / picture.Width, (float)size.Height / picture.Height), w = picture.Width * f, h = picture.Height * f;
        var result = new Bitmap(Math.Max(1, size.Width), Math.Max(1, size.Height), PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(result);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.DrawImage(picture, (size.Width - w) / 2, (size.Height - h) / 2, w, h);
        return result;
    }

    public override void Demo() => _demo = true;
}
