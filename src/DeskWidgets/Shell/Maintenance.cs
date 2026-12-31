using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace DeskWidgets;

internal sealed record MaintenanceResult(DateTime When, long Freed, int Files, List<string> Notes);

/// <summary>
/// One-button upkeep, run as its own background-priority process (--maintain).
///
/// Deliberately limited to things that cost nothing afterwards: old leftovers nobody will read again.
/// It does NOT touch Prefetch, thumbnail or browser caches, shader caches or indexes: those exist to make the
/// computer faster, and clearing them slows it down. It does NOT empty the Recycle Bin (that is the user's
/// undo) and it needs no administrator rights.
/// </summary>
internal static class Maintenance
{
    public static readonly string ResultPath = Path.Combine(Config.Dir, "maintenance.json");
    private static readonly string ReportPath = Path.Combine(Config.Dir, "maintenance-report.txt");

    [DllImport("kernel32")] private static extern bool SetPriorityClass(IntPtr process, uint cls);
    [DllImport("kernel32")] private static extern IntPtr GetCurrentProcess();
    private const uint ProcessModeBackgroundBegin = 0x00100000; // Lowers CPU, disk and memory priority together.

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }
    [DllImport("shell32", CharSet = CharSet.Unicode)] private static extern int SHQueryRecycleBin(string? root, ref SHQUERYRBINFO info);

    private sealed class Tally { public long Bytes; public int Files, Skipped; }

    public static int Run(bool dryRun)
    {
        SetPriorityClass(GetCurrentProcess(), ProcessModeBackgroundBegin);
        Config.Load(); // For the language of the report.
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\');
        var report = new List<string> { (dryRun ? "DRY RUN " : "") + DateTime.Now.ToString("yyyy-MM-dd HH:mm") };
        long freed = 0; int files = 0;

        void Area(string name, string dir, int days, params string[] keep)
        {
            // Never follow a redirected TEMP somewhere outside the user's own local app data.
            if (!Directory.Exists(dir) || !Path.GetFullPath(dir).StartsWith(local + "\\", StringComparison.OrdinalIgnoreCase))
            { report.Add($"{name}: skipped ({dir})"); return; }
            var t = new Tally();
            Clean(dir, DateTime.Now.AddDays(-days), dryRun, t, new HashSet<string>(keep, StringComparer.OrdinalIgnoreCase), true);
            freed += t.Bytes; files += t.Files;
            report.Add($"{name}: {t.Files} files, {t.Bytes / 1048576.0:0.0} MB, skipped {t.Skipped} (in use or protected)");
        }

        // Three days keeps anything a running program may come back to. "claude" holds live session files.
        Area("Temp", temp, 3, "claude");
        Area("Crash dumps", Path.Combine(local, "CrashDumps"), 7);
        Area("Windows error reports", Path.Combine(local, "Microsoft", "Windows", "WER"), 7);

        var notes = HealthNotes(report);
        var result = new MaintenanceResult(DateTime.Now, freed, files, notes);
        report.AddRange(notes);
        if (dryRun) { File.WriteAllLines(ReportPath + ".dry", report); return 0; }

        File.WriteAllLines(ReportPath, report);
        Save(result);
        return 0;
    }

    private static void Clean(string dir, DateTime before, bool dryRun, Tally t, HashSet<string> keep, bool top)
    {
        try
        {
            foreach (var path in Directory.EnumerateFileSystemEntries(dir))
            {
                try
                {
                    var attr = File.GetAttributes(path);
                    // A junction or symlink may point at real data elsewhere: never walk through it.
                    if ((attr & FileAttributes.ReparsePoint) != 0) { t.Skipped++; continue; }
                    if (top && keep.Contains(Path.GetFileName(path))) { t.Skipped++; continue; }

                    if ((attr & FileAttributes.Directory) != 0)
                    {
                        Clean(path, before, dryRun, t, keep, false);
                        if (!dryRun && Directory.GetLastWriteTime(path) < before && !HasEntries(path)) Directory.Delete(path);
                        continue;
                    }
                    var info = new FileInfo(path);
                    if (info.LastWriteTime >= before || info.CreationTime >= before) continue;
                    if ((attr & (FileAttributes.ReadOnly | FileAttributes.System)) != 0) { t.Skipped++; continue; }
                    long size = info.Length;
                    if (!dryRun) info.Delete();
                    t.Bytes += size; t.Files++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { t.Skipped++; }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { t.Skipped++; }
    }

    private static long FolderSize(string dir)
    {
        long total = 0;
        try
        {
            var opts = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
            foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*", opts)) total += f.Length;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return total;
    }

    private static bool HasEntries(string dir)
    {
        using var e = Directory.EnumerateFileSystemEntries(dir).GetEnumerator();
        return e.MoveNext();
    }

    /// <summary>Read-only checks. Only things worth acting on are reported, plus one reassuring line.</summary>
    private static List<string> HealthNotes(List<string> report)
    {
        var notes = new List<string>();
        try
        {
            var drive = new DriveInfo("C");
            double pct = 100.0 * drive.AvailableFreeSpace / drive.TotalSize;
            if (pct < 10) notes.Add(Lang.T("Only {0}% free on C:", Math.Round(pct)));
        }
        catch (IOException) { }

        // Large folders only the user can judge: reported, never deleted.
        string downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        long dl = FolderSize(downloads);
        if (dl > 1L << 30) notes.Add(Lang.T("Downloads folder: {0} GB", (dl / 1073741824.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)));

        double days = Environment.TickCount64 / 86400000.0;
        if (days >= 7) notes.Add(Lang.T("On for {0} days: restart soon", (int)days));

        using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired"))
            if (k != null) notes.Add(Lang.T("An update is waiting for a restart"));

        var bin = new SHQUERYRBINFO { cbSize = Marshal.SizeOf<SHQUERYRBINFO>() };
        if (SHQueryRecycleBin(null, ref bin) == 0 && bin.i64Size > 1L << 30)
            notes.Add(Lang.T("Recycle Bin: {0} GB (not deleted)", (bin.i64Size / 1073741824.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)));

        string health = Shell("(Get-PhysicalDisk|%{$_.HealthStatus}) -join ','; (Get-MpComputerStatus).AntivirusSignatureAge");
        report.Add("disk,defender: " + health.Replace("\r\n", " | "));
        var lines = health.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length > 0 && lines[0].Length > 0)
            notes.Insert(0, lines[0].Contains("Warning", StringComparison.OrdinalIgnoreCase) || lines[0].Contains("Unhealthy", StringComparison.OrdinalIgnoreCase)
                ? Lang.T("The drive reports a problem: back up now") : Lang.T("The drive is healthy"));
        if (lines.Length > 1 && int.TryParse(lines[1], out int age) && age > 7) notes.Add(Lang.T("Defender definitions are {0} days old", age));
        return notes;
    }

    private static string Shell(string script)
    {
        try
        {
            var info = new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -Command \"" + script.Replace("\"", "\\\"") + "\"")
            { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            using var p = Process.Start(info);
            if (p == null) return "";
            p.ErrorDataReceived += (_, _) => { };
            p.BeginErrorReadLine();
            var read = p.StandardOutput.ReadToEndAsync();
            if (!p.WaitForExit(45000)) { p.Kill(); return ""; }
            return read.GetAwaiter().GetResult();
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { return ""; }
    }

    private static void Save(MaintenanceResult r)
    {
        using var s = File.Create(ResultPath);
        using var w = new Utf8JsonWriter(s);
        w.WriteStartObject();
        w.WriteString("when", r.When);
        w.WriteNumber("freed", r.Freed);
        w.WriteNumber("files", r.Files);
        w.WriteStartArray("notes");
        foreach (var n in r.Notes) w.WriteStringValue(n);
        w.WriteEndArray();
        w.WriteEndObject();
    }

    public static MaintenanceResult? Load()
    {
        try
        {
            if (!File.Exists(ResultPath)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllBytes(ResultPath));
            var r = doc.RootElement;
            var notes = new List<string>();
            foreach (var n in r.GetProperty("notes").EnumerateArray()) notes.Add(n.GetString() ?? "");
            return new MaintenanceResult(r.GetProperty("when").GetDateTime(), r.GetProperty("freed").GetInt64(), r.GetProperty("files").GetInt32(), notes);
        }
        catch (Exception ex) when (ex is IOException or JsonException or KeyNotFoundException or FormatException or InvalidOperationException) { return null; }
    }
}
