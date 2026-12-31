using System;
using System.IO;
using System.Runtime.CompilerServices;

[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)] // The language is global.

namespace DeskWidgets.Tests;

internal static class Setup
{
    /// <summary>The tests never touch the settings of an installed copy.</summary>
    [ModuleInitializer]
    internal static void Init() => Environment.SetEnvironmentVariable("DESKWIDGETS_HOME", NewFolder());

    public static string NewFolder() => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "deskwidgets-tests-" + Guid.NewGuid().ToString("N"))).FullName;

    public static string RepoRoot([CallerFilePath] string path = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, "..", ".."));
}
