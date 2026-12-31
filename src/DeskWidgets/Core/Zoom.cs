using System;
using System.Globalization;
using System.IO;
using System.Linq;

namespace DeskWidgets;

/// <summary>Text size per screen, kept in zoom.txt as one number per line. Layout may still shrink a screen to fit.</summary>
internal static class Zoom
{
    private static readonly string FilePath = Path.Combine(Config.Dir, "zoom.txt");
    private static readonly float[] Values = Load();

    private static float[] Load()
    {
        var v = Enumerable.Repeat(1f, Layout.MaxScreens).ToArray();
        try
        {
            if (File.Exists(FilePath))
            {
                var lines = File.ReadAllLines(FilePath);
                if (lines.Length == 3) lines = lines.Skip(1).ToArray(); // Older files began with a copy of the first screen.
                for (int i = 0; i < lines.Length && i < v.Length; i++)
                    if (float.TryParse(lines[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var f)) v[i] = Math.Clamp(f, 0.6f, 2f);
            }
        }
        catch (IOException) { }
        return v;
    }

    public static float Get(int screen) => screen < Values.Length ? Values[screen] : 1f;

    /// <summary>Adds delta, or resets to normal when delta is 0.</summary>
    public static void Change(int screen, float delta)
    {
        Values[screen] = delta == 0 ? 1f : Math.Clamp(MathF.Round((Values[screen] + delta) * 10) / 10, 0.6f, 2f);
        Save();
    }

    /// <summary>The largest size: each screen then takes the biggest layout that fits it.</summary>
    public static void FitAll()
    {
        Array.Fill(Values, 2f);
        Save();
    }

    private static void Save()
    {
        try { File.WriteAllLines(FilePath, Values.Select(f => f.ToString(CultureInfo.InvariantCulture))); }
        catch (IOException ex) { Log.Write("zoom: " + ex.Message); }
    }
}
