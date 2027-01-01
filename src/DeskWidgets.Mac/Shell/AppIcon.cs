using System;
using System.Drawing;

namespace DeskWidgets;

/// <summary>The logo, for the picture of the menu bar in the short guide.</summary>
internal sealed class AppIcon : IDisposable
{
    public static AppIcon Load(int size) => new();
    public Bitmap ToBitmap() { using var file = typeof(AppIcon).Assembly.GetManifestResourceStream("logo.png")!; return (Bitmap)Image.FromStream(file); }
    public void Dispose() { }
}
