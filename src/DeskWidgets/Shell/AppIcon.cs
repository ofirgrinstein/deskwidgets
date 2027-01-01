using System;
using System.Drawing;

namespace DeskWidgets;

/// <summary>The logo, taken from the program file, so there is one picture of it. Its sources are docs/images/logo*.svg.</summary>
internal static class AppIcon
{
    /// <param name="size">Wanted size in pixels. The small sizes are drawn with less detail.</param>
    public static Icon Load(int size) =>
        (Environment.ProcessPath is { } path ? Icon.ExtractIcon(path, 0, size) : null) ?? (Icon)SystemIcons.Application.Clone();
}
