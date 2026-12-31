using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;

namespace DeskWidgets;

/// <summary>Headlines from RSS or Atom feeds, or the most popular Hacker News stories for a search.</summary>
internal sealed class NewsWidget : Widget
{
    internal sealed record Headline(string Title, string Source, DateTimeOffset When);
    private sealed record Section(string Title, List<Headline> Items);
    private volatile List<Section>? _sections;

    public override string Id => "news";
    public override string Name => Lang.T("News");
    public override string About => Lang.T("Headlines from the feeds you choose");
    public override int Width => 610;

    public override IEnumerable<Job> Jobs() { yield return new("news", TimeSpan.FromMinutes(30), Fetch); }

    public override void Draw(Canvas c)
    {
        var news = _sections;
        if (news == null) { c.Loading(c.Header(Name)); return; }
        var r = c.R;
        float y = r.Top;
        var font = c.F(18);
        foreach (var section in news)
        {
            if (y + c.S(90) > r.Bottom) return;
            y = c.Header(section.Title, y);
            foreach (var h in section.Items)
            {
                int lines = c.LinesOf(h.Title, font, r.Width);
                if (y + font.GetHeight(c.G) * lines + c.S(20) > r.Bottom) return;
                c.Say(h.Title, font, Canvas.Text, r.Right, y, r.Width, lines);
                y += font.GetHeight(c.G) * lines + c.S(1);
                string ago = Ago(h.When);
                c.Say(ago.Length > 0 ? h.Source + "  ·  " + ago : h.Source, c.F(13), Canvas.Muted, r.Right, y, r.Width);
                y += c.S(27);
            }
            y += c.S(10);
        }
    }

    private static string Ago(DateTimeOffset when)
    {
        var d = DateTimeOffset.Now - when;
        if (when == default || d < TimeSpan.Zero) return "";
        if (d.TotalMinutes < 60) return Lang.T("{0} min ago", Math.Max(1, (int)d.TotalMinutes));
        return d.TotalHours < 24 ? Lang.T("{0} h ago", (int)d.TotalHours) : Lang.T("{0} days ago", (int)d.TotalDays);
    }

    private async Task Fetch(CancellationToken ct)
    {
        var previous = _sections;
        var sections = new List<Section>();
        foreach (var s in Cfg.Sections)
        {
            var items = new List<Headline>();
            try { items = s.Popular.Length > 0 ? await Popular(s.Popular, s.Items, ct).ConfigureAwait(false) : await Latest(s.Feeds, s.Items, ct).ConfigureAwait(false); }
            catch (Exception ex) when (ex is not OperationCanceledException) { Log.Write("news: " + ex.GetBaseException().Message); }
            // One failing source must not blank the section that worked last time.
            if (items.Count == 0 && previous?.Find(p => p.Title == s.Title) is { } old) items = old.Items;
            sections.Add(new Section(s.Title, items));
        }
        _sections = sections;
    }

    /// <summary>RSS has no popularity figure, so "most popular" comes from Hacker News points over the last two days.</summary>
    private async Task<List<Headline>> Popular(string query, int count, CancellationToken ct)
    {
        long since = DateTimeOffset.UtcNow.AddDays(-2).ToUnixTimeSeconds();
        using var doc = await Host.Web.Json("https://hn.algolia.com/api/v1/search?tags=story&restrictSearchableAttributes=title&hitsPerPage=50&query="
            + Uri.EscapeDataString(query) + "&numericFilters=created_at_i%3E" + since, ct).ConfigureAwait(false);
        var hits = new List<(int points, Headline h)>();
        foreach (var hit in doc.RootElement.GetProperty("hits").EnumerateArray())
        {
            int points = hit.TryGetProperty("points", out var p) && p.ValueKind == JsonValueKind.Number ? p.GetInt32() : 0;
            DateTimeOffset when = hit.TryGetProperty("created_at_i", out var t) ? DateTimeOffset.FromUnixTimeSeconds(t.GetInt64()) : default;
            if (Config.Str(hit, "title") is { Length: > 0 } title) hits.Add((points, new Headline(title, "Hacker News  ·  " + Lang.T("{0} points", points), when)));
        }
        return hits.OrderByDescending(h => h.points).Take(count).Select(h => h.h).ToList();
    }

    /// <summary>Takes turns between the feeds, keeping each feed's own (editorial) order.</summary>
    private async Task<List<Headline>> Latest(List<(string name, string url)> feeds, int count, CancellationToken ct)
    {
        var lists = new List<List<Headline>>();
        foreach (var (name, url) in feeds)
        {
            var list = new List<Headline>();
            try
            {
                using var s = await Host.Web.Stream(url, ct).ConfigureAwait(false);
                ParseFeed(s, name, list);
                lists.Add(list);
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { Log.Write($"feed {name}: {ex.GetBaseException().Message}"); }
        }
        var result = new List<Headline>();
        var seen = new HashSet<string>();
        for (int i = 0; result.Count < count && lists.Any(l => i < l.Count); i++)
            foreach (var list in lists)
                if (i < list.Count && result.Count < count && seen.Add(list[i].Title)) result.Add(list[i]);
        return result;
    }

    internal static void ParseFeed(Stream s, string source, List<Headline> into)
    {
        using var x = XmlReader.Create(s, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, IgnoreComments = true, IgnoreWhitespace = true, XmlResolver = null });
        string title = ""; DateTimeOffset when = default; bool inItem = false; int taken = 0;
        // ReadElementContentAsString already moves to the next node, so a blind Read() would skip it,
        // which loses the item when a date is its last element.
        bool advance = true;
        while (taken < 12 && (!advance || x.Read()))
        {
            advance = true;
            if (x.NodeType == XmlNodeType.Element)
            {
                string n = x.LocalName;
                if (n is "item" or "entry") { inItem = true; title = ""; when = default; }
                else if (inItem && n == "title" && x.Prefix.Length == 0) { title = WebUtility.HtmlDecode(x.ReadElementContentAsString()).Trim(); advance = false; }
                else if (inItem && n is "pubDate" or "published" or "updated" && when == default)
                {
                    DateTimeOffset.TryParse(x.ReadElementContentAsString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out when);
                    advance = false;
                }
            }
            else if (x.NodeType == XmlNodeType.EndElement && x.LocalName is "item" or "entry")
            {
                if (inItem && title.Length > 0) { into.Add(new Headline(title, source, when)); taken++; }
                inItem = false;
            }
        }
    }

    public override void Demo()
    {
        var now = DateTimeOffset.Now;
        Headline H(string title, int hours) => new(Lang.T(title), Lang.T("Example feed"), now.AddHours(-hours));
        _sections = new()
        {
            new(Lang.T("Technology"), new() { H("Example headline: a small open source tool reaches version 1.0", 2), H("Example headline: what developers learned from a year of side projects", 5), H("Example headline: a faster way to read calendar files", 9) }),
            new(Lang.T("World"), new() { H("Example headline: city opens a new public library", 1), H("Example headline: trains run on time for a whole month", 4), H("Example headline: scientists map an unexplored cave", 11) }),
        };
    }
}
