using System;
using System.Drawing;
using System.Runtime.InteropServices;
using Xunit;

namespace DeskWidgets.Tests;

/// <summary>Real windows, so these check something only on Windows. Elsewhere they pass without doing anything.</summary>
public class WindowTests
{
    private const int LayoutRtl = 0x00400000;

    [DllImport("user32", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowEx(int exStyle, string cls, string? title, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
    [DllImport("user32")] private static extern bool DestroyWindow(IntPtr h);

    /// <summary>
    /// The desktop of a right-to-left Windows is mirrored: positions in it count from its right edge. The screens have
    /// different sizes, and the desktop starts wherever the leftmost and highest screen does.
    /// </summary>
    [Theory]
    [InlineData(false, 0, 0, 1920, 1080, 1920, 30, 1680, 1050)]
    [InlineData(true, 0, 0, 1920, 1080, 1920, 30, 1680, 1050)]
    [InlineData(true, 0, 0, 1920, 1080, -1680, -200, 1680, 1050)]
    [InlineData(true, 0, 0, 1920, 1080, 0, 0, 1920, 1080)]
    public void Each_screen_is_covered_exactly(bool mirrored, int x1, int y1, int w1, int h1, int x2, int y2, int w2, int h2)
    {
        if (!OperatingSystem.IsWindows()) return;
        Rectangle first = new(x1, y1, w1, h1), second = new(x2, y2, w2, h2), all = Rectangle.Union(first, second);
        IntPtr desktop = CreateWindowEx(mirrored ? LayoutRtl : 0, "Static", null, Native.WS_POPUP, all.X, all.Y, all.Width, all.Height, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        Assert.NotEqual(IntPtr.Zero, desktop);
        try
        {
            foreach (var screen in new[] { first, second })
            {
                IntPtr wall = CreateWindowEx(0, "Static", null, Native.WS_CHILD, 0, 0, 10, 10, desktop, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                Assert.NotEqual(IntPtr.Zero, wall);
                Native.PlaceChild(wall, desktop, screen);
                Assert.True(Native.GetWindowRect(wall, out var at));
                Assert.Equal(screen, at.ToRect());
                // The wall itself is not mirrored: what it paints and repaints counts from its left edge.
                var corner = new Native.POINT();
                Native.MapWindowPoints(wall, IntPtr.Zero, ref corner, 1);
                Assert.Equal(screen.Location, new Point(corner.X, corner.Y));
            }
        }
        finally { DestroyWindow(desktop); }
    }
}
