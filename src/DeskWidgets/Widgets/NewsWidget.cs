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

/// <summary>Headlines of popular outlets in the country of the user, world news, RSS or Atom feeds of their own, or the most popular Hacker News stories for a search.</summary>
internal sealed class NewsWidget : Widget
{
    internal sealed record Headline(string Title, string Source, DateTimeOffset When);
    private sealed record Section(string Title, List<Headline> Items);
    private volatile List<Section>? _sections;

    /// <summary>Some older feeds are written in the code page of their country.</summary>
    static NewsWidget() => System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);

    public override string Id => "news";
    public override string Name => Lang.T("News");
    public override string About => Lang.T("Headlines from your country and the world");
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
                c.Say(ago.Length > 0 ? h.Source + Dot + ago : h.Source, c.F(13), Canvas.Muted, r.Right, y, r.Width);
                y += c.S(27);
            }
            y += c.S(10);
        }
    }

    /// <summary>The mark keeps a number behind an English name in its place on a right-to-left line.</summary>
    private static string Dot => Lang.Rtl ? "\u200F  ·  " : "  ·  ";

    private static string Ago(DateTimeOffset when)
    {
        var d = DateTimeOffset.Now - when;
        if (when == default || d < TimeSpan.Zero) return "";
        if (d.TotalMinutes < 60) return Lang.T("{0} min ago", Math.Max(1, (int)d.TotalMinutes));
        return d.TotalHours < 48 ? Lang.T("{0} h ago", (int)d.TotalHours) : Lang.T("{0} days ago", (int)d.TotalDays);
    }

    private async Task Fetch(CancellationToken ct)
    {
        var previous = _sections;
        var sections = new List<Section>();
        int spare = 0;
        var seen = new HashSet<string>(); // An outlet can be both in a country and in the world.
        foreach (var s in Cfg.Sections)
        {
            var items = new List<Headline>();
            string title = s.Title, country = s.World ? Outlets.World : s.Country;
            if (country.Equals("auto", StringComparison.OrdinalIgnoreCase)) country = await Host.Web.FindCountry(ct).ConfigureAwait(false);
            var feeds = country.Length > 0 ? Outlets.Of(country, Lang.Code) : s.Feeds;
            // A country without a list of outlets leaves its room to the next section.
            if (country.Length > 0 && feeds.Count == 0) { spare += s.Items; continue; }
            int count = s.Items + spare; spare = 0;
            if (title.Length == 0) title = TitleOf(s, country);
            try { items = s.Popular.Length > 0 ? await Popular(s.Popular, count, ct).ConfigureAwait(false) : await Latest(feeds, count, country.Length > 0 ? 2 : int.MaxValue, seen, ct).ConfigureAwait(false); }
            catch (Exception ex) when (ex is not OperationCanceledException) { Log.Write("news: " + ex.GetBaseException().Message); }
            // One failing source must not blank the section that worked last time.
            if (items.Count == 0 && previous?.Find(p => p.Title == title) is { } old) items = old.Items;
            sections.Add(new Section(title, items));
        }
        _sections = sections;
    }

    internal static string TitleOf(NewsSectionConfig s, string country) =>
        s.World ? Lang.T("World news")
        : country.Length > 0 ? Lang.T("News") + "  ·  " + Outlets.NameOf(country)
        : s.Popular == "AI" ? Lang.T("AI news")
        : s.Popular.Length > 0 ? s.Popular : Lang.T("News");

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
            if (Config.Str(hit, "title") is { Length: > 0 } title) hits.Add((points, new Headline(title, "Hacker News" + Dot + Lang.T("{0} points", points), when)));
        }
        return hits.OrderByDescending(h => h.points).Take(count).Select(h => h.h).ToList();
    }

    /// <summary>Takes turns between the feeds, keeping each feed's own (editorial) order.</summary>
    /// <param name="most">Stop after this many feeds that answered with headlines.</param>
    private async Task<List<Headline>> Latest(List<(string name, string url)> feeds, int count, int most, HashSet<string> seen, CancellationToken ct)
    {
        var lists = new List<List<Headline>>();
        foreach (var (name, url) in feeds)
        {
            var list = new List<Headline>();
            try
            {
                using var s = await Host.Web.Whole(url, ct).ConfigureAwait(false);
                // What was read before a mistake in the file is still news.
                try { ParseFeed(s, name, list); } catch (XmlException) when (list.Count > 0) { }
                DropOld(list);
                if (list.Count > 0) lists.Add(list);
                if (lists.Count == most) break;
            }
            // A feed that is too slow is a failed feed. Only the end of the app itself stops here.
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested) { Log.Write($"feed {name}: {ex.GetBaseException().Message}"); }
        }
        var result = new List<Headline>();
        for (int i = 0; result.Count < count && lists.Any(l => i < l.Count); i++)
            foreach (var list in lists)
                if (i < list.Count && result.Count < count && seen.Add(list[i].Title)) result.Add(list[i]);
        return result;
    }

    /// <summary>Some feeds pin an article from years ago between today's.</summary>
    internal static void DropOld(List<Headline> list)
    {
        var limit = DateTimeOffset.Now.AddDays(-7);
        if (list.Exists(h => h.When >= limit)) list.RemoveAll(h => h.When != default && h.When < limit);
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
                else if (inItem && n == "title" && x.Prefix.Length == 0) { title = string.Join(' ', WebUtility.HtmlDecode(x.ReadElementContentAsString()).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)); advance = false; }
                else if (inItem && n is "pubDate" or "published" or "updated" or "date" && when == default)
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

    /// <summary>For whoever maintains news.txt: asks every outlet once and writes down what came back. Another file in the same form can be checked before it is added.</summary>
    internal static async Task Check(Web web, string report, string? candidates)
    {
        using var few = new SemaphoreSlim(12);
        var lines = await Task.WhenAll((candidates == null ? Outlets.All() : File.ReadLines(candidates).Select(Outlets.Read)).Select(async o =>
        {
            await few.WaitAsync().ConfigureAwait(false);
            var list = new List<Headline>();
            string result;
            try
            {
                using var s = await web.Whole(o.Url, CancellationToken.None).ConfigureAwait(false);
                try { ParseFeed(s, o.Name, list); } catch (XmlException) when (list.Count > 0) { }
                var last = list.Count > 0 ? list.Max(h => h.When) : default;
                result = list.Count == 0 ? "EMPTY" : last == default ? "ok, no dates" : DateTimeOffset.Now - last > TimeSpan.FromDays(3) ? "OLD " + last.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "ok";
            }
            catch (Exception ex) { result = "FAILED " + string.Join(' ', ex.GetBaseException().Message.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)); }
            finally { few.Release(); }
            return string.Join('\t', o.Country, o.Language, o.Name, result, list.Count, list.Count > 0 ? list[0].Title : "", o.Url);
        })).ConfigureAwait(false);
        File.WriteAllLines(report, lines);
    }

    public override void Demo()
    {
        var now = DateTimeOffset.Now;
        Headline H(string title, int hours) => new(Lang.T(title), Lang.T("Example feed"), now.AddHours(-hours));
        _sections = new()
        {
            new(Lang.T("News") + "  ·  " + Outlets.NameOf(Lang.Culture.Name[^2..]), new() { H("Example headline: city opens a new public library", 1), H("Example headline: trains run on time for a whole month", 4) }),
            new(Lang.T("World news"), new() { H("Example headline: scientists map an unexplored cave", 3) }),
            new(Lang.T("Technology"), new() { H("Example headline: a small open source tool reaches version 1.0", 2), H("Example headline: what developers learned from a year of side projects", 5), H("Example headline: a faster way to read calendar files", 9) }),
        };
    }
}
