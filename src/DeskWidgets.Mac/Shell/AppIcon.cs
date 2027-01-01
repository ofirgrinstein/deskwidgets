using System;
using System.Drawing;

namespace DeskWidgets;

/// <summary>The sign in the menu bar, for its picture in the short guide.</summary>
internal sealed class AppIcon : IDisposable
{
    public const string Symbol = "square.grid.2x2";
    private readonly int _size;
    private AppIcon(int size) => _size = Math.Max(8, size);

    public static AppIcon Load(int size) => new(size);

    public Bitmap ToBitmap()
    {
        var picture = new Bitmap(_size, _size, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(picture);
        using var pen = new Pen(Color.White, _size / 15f);
        float side = _size * 0.32f;
        for (int i = 0; i < 4; i++)
            using (var square = Canvas.Rounded(new RectangleF(_size * (i % 2 == 0 ? 0.13f : 0.55f), _size * (i < 2 ? 0.13f : 0.55f), side, side), _size / 14f)) g.DrawPath(pen, square);
        return picture;
    }

    public void Dispose() { }
}
