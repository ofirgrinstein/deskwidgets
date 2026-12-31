using System;
using System.IO;

namespace DeskWidgets;

/// <summary>A small local log. Never write links or titles to it: people paste logs into bug reports.</summary>
internal static class Log
{
    public static bool Verbose;
    private static readonly object Gate = new();

    public static void Write(string line)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Config.Dir);
                var info = new FileInfo(Config.LogPath);
                if (info.Exists && info.Length > 256 * 1024) info.Delete();
                File.AppendAllText(Config.LogPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + line + Environment.NewLine);
            }
        }
        catch (Exception) { /* Logging must never take the wallpaper down. */ }
    }

    public static void Trace(string line) { if (Verbose) Write(line); }
}
