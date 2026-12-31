using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Xunit;

namespace DeskWidgets.Tests;

public class ConfigTests
{
    [Fact]
    public void Built_in_settings_are_valid_in_both_languages()
    {
        foreach (var (json, sections) in new[] { (DefaultConfig.En, 2), (DefaultConfig.He, 3) })
        {
            var c = new Config();
            c.Read(json);
            Assert.Equal(sections, c.Sections.Count);
            Assert.False(c.Maintenance); // It deletes files: off unless the user turns it on.
        }
    }

    [Fact]
    public void Broken_values_fall_back()
    {
        var c = new Config();
        c.Read("""{ "metricsSeconds": "abc", "taskDays": -4, "colors": 7, "newsSections": {}, "show": [] }""");
        Assert.InRange(c.MetricsSeconds, 1, 60);
        Assert.InRange(c.TaskDays, 1, 365);
    }
}

public class LayoutTests
{
    [Fact]
    public void A_widget_appears_once() =>
        Assert.Equal(new[] { "a,b", "c" }, Layout.Parse("""{ "screens": [ ["a","b","a"], ["b","c", 5] ] }""").Select(s => string.Join(',', s)));

    [Theory]
    [InlineData(1, "a,b,c")]
    [InlineData(2, "a|b,c")]
    [InlineData(4, "a|b|c|")]
    public void Widgets_of_missing_screens_move_to_the_last(int monitors, string expected)
    {
        var screens = new List<List<string>> { new() { "a" }, new() { "b" }, new() { "c" } };
        Assert.Equal(expected, string.Join('|', Layout.ForMonitors(screens, monitors).Select(s => string.Join(',', s))));
    }

    [Fact]
    public void Small_neighbours_share_a_column_and_rows_wrap()
    {
        var rows = Flow.Rows(new[] { (300, 300), (320, 400), (300, 740), (300, 740) }, 700);
        Assert.Equal(new[] { 2, 1 }, rows.Select(r => r.Count));
        Assert.Equal(new[] { 0, 1 }, rows[0][0].Items);
        Assert.Equal(320, rows[0][0].Width);
    }

    [Fact]
    public void Default_layout_names_existing_widgets()
    {
        var all = WidgetCatalog.Create(new Preview(new Config()));
        Assert.Equal(all.Count, all.Select(w => w.Id).Distinct().Count());
        foreach (var id in Layout.Default.SelectMany(s => s)) Assert.Contains(all, w => w.Id == id);
        foreach (var w in all) w.Demo(); // Demo data must not need the network or a desktop.
    }
}

public class ContentTests
{
    [Fact]
    public void Card_from_text()
    {
        var c = CardWidget.Parse("Shopping\r\n\r\nMilk\r\nBread\r\n", false);
        Assert.Equal("Shopping", c.Title);
        Assert.Equal(new[] { ("Milk", ""), ("Bread", "") }, c.Rows);
    }

    [Fact]
    public void Card_from_json()
    {
        var c = CardWidget.Parse("""{ "title": "Server", "rows": [ "All good", { "label": "Uptime", "value": 12 }, 7 ] }""", true);
        Assert.Equal(new[] { ("All good", ""), ("Uptime", "12"), ("", "") }, c.Rows);
    }

    [Fact]
    public void Feed_items_keep_title_and_date()
    {
        var list = new List<NewsWidget.Headline>();
        NewsWidget.ParseFeed(new MemoryStream(Encoding.UTF8.GetBytes("""
            <rss><channel><title>Site</title>
            <item><title>One &amp;amp; two</title><pubDate>Sun, 01 Mar 2026 08:00:00 GMT</pubDate></item>
            <item><title>Second</title></item></channel></rss>
            """)), "S", list);
        Assert.Equal(new[] { "One & two", "Second" }, list.Select(h => h.Title));
        Assert.Equal(8, list[0].When.UtcDateTime.Hour);
    }
}

public class LanguageTests
{
    /// <summary>Finds every text handed to Lang.T (or to a helper that calls it) and checks the Hebrew table has it.</summary>
    [Fact]
    public void Everything_is_translated()
    {
        var keys = new HashSet<string>();
        string app = Path.Combine(Setup.RepoRoot(), "src", "DeskWidgets");
        foreach (var file in Directory.EnumerateFiles(app, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains("obj") && !f.EndsWith("LangHe.cs")))
        {
            string code = File.ReadAllText(file);
            foreach (Match call in Regex.Matches(code, @"(?:Lang\.T\(|\bItem\(\w+(?:\.\w+)?, )"))
            {
                // Every literal in the first argument, up to the comma or bracket that ends it.
                int depth = 0;
                for (int i = call.Index + call.Length; i < code.Length; i++)
                {
                    char ch = code[i];
                    if (ch == '"')
                    {
                        int end = i + 1;
                        while (code[end] != '"') end += code[end] == '\\' ? 2 : 1;
                        keys.Add(Regex.Unescape(code[(i + 1)..end]));
                        i = end;
                    }
                    else if (ch is '(' or '{') depth++;
                    else if (ch is ')' or '}' && --depth < 0) break;
                    else if (ch == ',' && depth == 0) break;
                }
            }
        }
        for (int code = 0; code < 100; code++) keys.Add(WeatherWidget.Describe(code));
        foreach (var k in TaskSource.Types) { if (k.Type is "ics" or "file") keys.Add(k.Label); keys.Add(k.Help); }
        foreach (var file in new[] { "ToolsWidget.cs", "QuoteWidget.cs" })
        {
            string code = File.ReadAllText(Path.Combine(app, "Widgets", file));
            int from = code.IndexOf("private static readonly", StringComparison.Ordinal), to = code.IndexOf("    };", from, StringComparison.Ordinal);
            foreach (Match m in Regex.Matches(code[code.IndexOf('{', from)..to], "\"([^\"]+)\"")) keys.Add(m.Groups[1].Value);
        }
        keys.Remove(""); keys.Remove("file"); // Compared with, not shown.
        Assert.True(keys.Count > 150);
        Assert.Equal(Array.Empty<string>(), keys.Where(k => !LangHe.Table.ContainsKey(k)).ToArray());
    }

    [Fact]
    public void Translations_keep_their_placeholders()
    {
        static string Holes(string s) => string.Join(',', Regex.Matches(s, @"\{\d\}").Select(m => m.Value).OrderBy(v => v));
        foreach (var (en, he) in LangHe.Table) if (!en.Contains("title")) Assert.Equal(Holes(en), Holes(he));
    }

    [Fact]
    public void Unknown_language_is_english()
    {
        Lang.Set("xx");
        Assert.Equal(("en", false, "Tasks"), (Lang.Code, Lang.Rtl, Lang.T("Tasks")));
        Lang.Set("he");
        Assert.Equal(("he", true, "מטלות"), (Lang.Code, Lang.Rtl, Lang.T("Tasks")));
        Lang.Set("en");
    }
}
