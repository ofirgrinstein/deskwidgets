using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace DeskWidgets;

/// <summary>Service status of Claude and ChatGPT, and optionally local usage counters ("claudeUsage", "codexUsage").</summary>
internal sealed class AiWidget : Widget
{
    private sealed record Service(string Name, string Indicator);
    private sealed record ClaudeData(int Sessions, long Tokens);
    private sealed record CodexData(long Today, long Month, double? WeeklyPercent);
    private volatile List<Service>? _services;
    private volatile ClaudeData? _claude;
    private volatile CodexData? _codex;

    public override string Id => "ai";
    public override string Name => Lang.T("AI services");
    public override string About => Lang.T("Are Claude and ChatGPT working?");
    public override int Height => 115 + (Cfg.ClaudeUsage ? 70 : 0) + (Cfg.CodexUsage ? 96 : 0);

    public override IEnumerable<Job> Jobs()
    {
        yield return new("ai-status", TimeSpan.FromMinutes(10), FetchStatus);
        if (Cfg.ClaudeUsage) yield return new("claude-usage", TimeSpan.FromMinutes(10), ReadClaude);
        if (Cfg.CodexUsage) yield return new("codex-usage", TimeSpan.FromMinutes(30), ReadCodex);
    }

    public override void Draw(Canvas c)
    {
        var r = c.R;
        float y = c.Header(Name);
        if (_services is not { } services) { c.Loading(y); y += c.S(64); }
        else
            foreach (var s in services)
            {
                (Color dot, string label) = s.Indicator switch
                {
                    "none" => (Canvas.Good, "Working"), "minor" => (Canvas.Warn, "Minor issue"), "major" => (Canvas.Bad, "Outage"), "critical" => (Canvas.Bad, "Major outage"),
                    "maintenance" => (Canvas.Warn, "Maintenance"), _ => (Canvas.Muted, "Unknown"),
                };
                c.Say(s.Name, c.F(19), Canvas.Text, r.Right, y, c.S(110));
                c.SayEnd(Lang.T(label), c.F(19), Canvas.Muted, r.Left + c.S(22), y, r.Width - c.S(130));
                c.Dot(dot, r.Left + c.S(2), y + c.S(8), c.S(11));
                y += c.S(32);
            }

        if (Cfg.ClaudeUsage && _claude is { } u)
        {
            y += c.S(10);
            c.Say(Lang.T("Claude Code today"), c.F(16), Canvas.Muted, r.Right, y, r.Width); y += c.S(26);
            c.Say(Lang.T("{0} sessions  ·  {1} tokens", u.Sessions, Compact(u.Tokens)), c.F(19), Canvas.Text, r.Right, y, r.Width); y += c.S(34);
        }
        if (Cfg.CodexUsage && _codex is { } x)
        {
            y += c.S(10);
            c.Say("ChatGPT Codex", c.F(16), Canvas.Muted, r.Right, y, r.Width); y += c.S(26);
            c.Say(Lang.T("Today {0}  ·  30 days {1} tokens", Compact(x.Today), Compact(x.Month)), c.F(19), Canvas.Text, r.Right, y, r.Width); y += c.S(30);
            if (x.WeeklyPercent is { } weekly) c.Say(Lang.T("Weekly limit {0}%", Math.Round(weekly)), c.F(16), Canvas.Muted, r.Right, y, r.Width);
        }
    }

    private static string Compact(long n) =>
        n >= 1_000_000 ? (n / 1_000_000.0).ToString("0.#", CultureInfo.InvariantCulture) + "M"
        : n >= 1_000 ? (n / 1_000.0).ToString("0.#", CultureInfo.InvariantCulture) + "K" : n.ToString(CultureInfo.InvariantCulture);

    private async Task FetchStatus(CancellationToken ct)
    {
        var list = new List<Service>();
        foreach (var (name, url) in new[] { ("Claude", "https://status.claude.com/api/v2/status.json"), ("ChatGPT", "https://status.openai.com/api/v2/status.json") })
        {
            string indicator = "unknown";
            try
            {
                using var doc = await Host.Web.Json(url, ct).ConfigureAwait(false);
                indicator = Config.Str(doc.RootElement.GetProperty("status"), "indicator", "unknown");
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { Log.Write($"status {name}: {ex.Message}"); }
            list.Add(new Service(name, indicator));
        }
        _services = list;
    }

    private static IEnumerable<string> Lines(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536, FileOptions.SequentialScan);
        using var r = new StreamReader(fs);
        while (r.ReadLine() is { } line) yield return line;
    }

    private static IEnumerable<string> Logs(DateTime since, CancellationToken ct, params string[] folder)
    {
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Path.Combine(folder));
        if (!Directory.Exists(root)) yield break;
        foreach (var path in Directory.EnumerateFiles(root, "*.jsonl", SearchOption.AllDirectories))
        {
            ct.ThrowIfCancellationRequested();
            if (File.GetLastWriteTime(path) >= since) yield return path;
        }
    }

    /// <summary>Counts today's Claude Code activity from the local transcripts. Reads only; nothing leaves this computer.</summary>
    private Task ReadClaude(CancellationToken ct)
    {
        int sessions = 0; long tokens = 0;
        var today = DateTime.Today;
        var seen = new HashSet<string>();
        foreach (var path in Logs(today, ct, ".claude", "projects"))
        {
            bool active = false;
            foreach (var line in Lines(path))
            {
                if (!line.Contains("\"usage\"", StringComparison.Ordinal)) continue;
                try
                {
                    using var doc = JsonDocument.Parse(line);
                    var o = doc.RootElement;
                    if (!o.TryGetProperty("timestamp", out var ts) || !ts.TryGetDateTimeOffset(out var when) || when.LocalDateTime < today) continue;
                    if (!o.TryGetProperty("message", out var msg) || !msg.TryGetProperty("usage", out var u)) continue;
                    active = true;
                    // One API response is logged on several lines; count it once.
                    string id = Config.Str(o, "requestId");
                    if (id.Length > 0 && !seen.Add(id)) continue;
                    tokens += N(u, "input_tokens") + N(u, "output_tokens") + N(u, "cache_creation_input_tokens");
                }
                catch (JsonException) { /* A line still being written. */ }
            }
            if (active && !path.Contains("subagents", StringComparison.OrdinalIgnoreCase)) sessions++;
        }
        _claude = new ClaudeData(sessions, tokens);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Counts Codex tokens from its local session logs, reading only the counter lines. auth.json is never read and
    /// nothing leaves this computer. Cached input is left out, which matches how the Claude figure is counted.
    /// </summary>
    private Task ReadCodex(CancellationToken ct)
    {
        long today = 0, month = 0; double? weekly = null; DateTimeOffset newest = default;
        DateTime startToday = DateTime.Today, startMonth = startToday.AddDays(-30);
        foreach (var path in Logs(startMonth, ct, ".codex", "sessions"))
        {
            long previous = 0;
            foreach (var line in Lines(path))
            {
                if (!line.Contains("\"token_count\"", StringComparison.Ordinal)) continue;
                try
                {
                    using var doc = JsonDocument.Parse(line);
                    var o = doc.RootElement;
                    if (!o.TryGetProperty("timestamp", out var ts) || !ts.TryGetDateTimeOffset(out var when) || !o.TryGetProperty("payload", out var p)) continue;
                    if (p.TryGetProperty("rate_limits", out var limits) && when > newest && limits.ValueKind == JsonValueKind.Object)
                    {
                        newest = when;
                        weekly = null;
                        if (limits.TryGetProperty("secondary", out var s) && s.ValueKind == JsonValueKind.Object && s.TryGetProperty("used_percent", out var used)
                            && s.TryGetProperty("resets_at", out var reset) && DateTimeOffset.FromUnixTimeSeconds(reset.GetInt64()) > DateTimeOffset.Now)
                            weekly = used.GetDouble(); // A window that already reset says nothing about now.
                    }
                    if (!p.TryGetProperty("info", out var info) || info.ValueKind != JsonValueKind.Object || !info.TryGetProperty("total_token_usage", out var u)) continue;
                    // The totals are cumulative per session: attribute each increase to the day it happened.
                    long total = N(u, "input_tokens") - N(u, "cached_input_tokens") + N(u, "output_tokens"), delta = total - previous;
                    previous = total;
                    if (delta <= 0) continue;
                    if (when.LocalDateTime >= startMonth) month += delta;
                    if (when.LocalDateTime >= startToday) today += delta;
                }
                catch (Exception ex) when (ex is JsonException or InvalidOperationException) { /* A line still being written, or a new format. */ }
            }
        }
        _codex = new CodexData(today, month, weekly);
        return Task.CompletedTask;
    }

    private static long N(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt64() : 0;

    public override void Demo() { _services = new() { new("Claude", "none"), new("ChatGPT", "none") }; _claude = new(6, 1_240_000); _codex = new(310_000, 8_600_000, 34); }
}
