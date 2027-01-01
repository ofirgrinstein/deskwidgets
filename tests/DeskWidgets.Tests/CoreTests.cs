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
    public void A_copy_from_the_Store_keeps_its_files_in_the_folder_of_its_package()
    {
        Assert.Equal(Path.Combine("local", "DeskWidgets"), Config.Folder("local", null));
        Assert.Equal(Path.Combine("local", "Packages", "A.B_c", "LocalState"), Config.Folder("local", "A.B_c"));
    }

    [Fact]
    public void Built_in_settings_are_valid()
    {
        var c = new Config();
        c.Read(DefaultConfig.Text);
        Assert.Equal(new[] { "auto/False//3", "/True//2", "/False/AI/2" }, c.Sections.Select(s => $"{s.Country}/{s.World}/{s.Popular}/{s.Items}"));
        Assert.Equal("en", c.Language);
        Assert.False(c.Maintenance); // It deletes files: off unless the user turns it on.
    }

    [Fact]
    public void Shabbat_times_follow_hebrew_unless_the_file_says_otherwise()
    {
        var usual = new Config(); usual.Read(DefaultConfig.Text);
        var never = new Config(); never.Read("""{ "show": { "shabbat": false } }""");
        var always = new Config(); always.Read("""{ "show": { "shabbat": true } }""");
        Lang.Set("he");
        Assert.Equal((true, false, true), (usual.Shabbat, never.Shabbat, always.Shabbat));
        Lang.Set("en");
        Assert.Equal((false, false, true), (usual.Shabbat, never.Shabbat, always.Shabbat));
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
        Assert.Equal(new[] { "a,b", "c" }, Layout.Parse("""{ "screens": [ ["a","b","a"], ["b","c", 5] ] }""").Select(s => string.Join(',', s.Items.Select(i => i.Id))));

    [Theory]
    [InlineData(1, "a,b,c")]
    [InlineData(2, "a|b,c")]
    [InlineData(4, "a|b|c|")]
    public void Widgets_of_missing_screens_move_to_the_last(int monitors, string expected)
    {
        var screens = new List<ScreenLayout> { new("a"), new("b"), new("c") };
        Assert.Equal(expected, string.Join('|', Layout.ForMonitors(screens, monitors).Select(s => string.Join(',', s.Items.Select(i => i.Id)))));
    }

    [Fact]
    public void Default_layout_names_existing_widgets()
    {
        var all = WidgetCatalog.Create(new Preview(new Config()));
        Assert.Equal(all.Count, all.Select(w => w.Id).Distinct().Count());
        foreach (var id in Layout.Default().SelectMany(s => s.Items).Select(i => i.Id)) Assert.Contains(all, w => w.Id == id);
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
    /// <summary>Finds every text handed to Lang.T (or to a helper that calls it) and checks that every language has it.</summary>
    [Fact]
    public void Everything_is_translated()
    {
        var keys = new HashSet<string>();
        string app = Path.Combine(Setup.RepoRoot(), "src", "DeskWidgets");
        foreach (var file in Directory.EnumerateFiles(app, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains("obj") && !Path.GetFileName(f).StartsWith("Lang")))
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
        foreach (var file in new[] { "ToolsWidget.cs" })
        {
            string code = File.ReadAllText(Path.Combine(app, "Widgets", file));
            int from = code.IndexOf("private static readonly", StringComparison.Ordinal), to = code.IndexOf("    };", from, StringComparison.Ordinal);
            foreach (Match m in Regex.Matches(code[code.IndexOf('{', from)..to], "\"([^\"]+)\"")) keys.Add(m.Groups[1].Value);
        }
        keys.Remove(""); keys.Remove("file"); // Compared with, not shown.
        Assert.True(keys.Count > 150);
        keys.UnionWith(Backdrop.All.Select(b => b.Name));
        keys.UnionWith(WorldClockWidget.Cities.Select(c => c.City));
        foreach (var l in Lang.All.Where(l => l.Table != null))
            Assert.Equal(Array.Empty<string>(), keys.Where(k => !l.Table!().ContainsKey(k)).Select(k => l.Code + ": " + k).ToArray());
    }

    [Fact]
    public void Translations_keep_their_placeholders()
    {
        static string Holes(string s) => string.Join(',', Regex.Matches(s, @"\{\d\}").Select(m => m.Value).OrderBy(v => v));
        foreach (var l in Lang.All.Where(l => l.Table != null))
            foreach (var (en, other) in l.Table!()) if (!en.Contains("title")) Assert.Equal((l.Code, en, Holes(en)), (l.Code, en, Holes(other)));
    }

    [Fact]
    public void Settings_are_written_as_before()
    {
        var made = new ScreenLayout("clock") { Size = new System.Drawing.SizeF(1000, 700.256f), Auto = false };
        made.Items.Clear(); made.Items.Add(new Placement("card:א", 1.25f, 10, 20.5f, 300));
        var old = new System.Text.Json.JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(new { screens = new object[] {
            new { width = 1000.0, height = 700.26, widgets = new[] { new { id = "card:א", scale = 1.25, x = 10.0, y = 20.5, width = 300.0 } } },
            new { widgets = new[] { new { id = "tasks", scale = 1.0 } } } } }, old), Layout.ToJson(new[] { made, new ScreenLayout("tasks") }));
        var all = new Dictionary<string, Dictionary<string, string>> { ["card:1"] = new() { ["text"] = "קניות\n\"חלב\" <b> \\ 🥛" }, ["empty"] = new() };
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(all, old), WidgetSettings.ToJson(all));
        foreach (string text in new[] { "C:\\a b\\\"x\".png", "עיר", "a\tb" })
            Assert.Contains(System.Text.Json.JsonSerializer.Serialize(text, old), Config.With("{ }", "city", text));
    }

    [Fact]
    public void Texts_of_the_mac_replace_real_ones_in_every_language()
    {
        foreach (var (english, words) in Words.Table)
        {
            Assert.True(LangHe.Table.ContainsKey(english) || words[0] == english, english); // Or a text that only a Mac has.
            Assert.Equal(Lang.All.Length, words.Distinct().Count());
            foreach (var l in Lang.All) Assert.NotNull(Words.Find(l.Code, english));
        }
        Assert.Equal("מקום פנוי", Words.Find("he", "Free on C:"));
        Assert.Null(Words.Find("he", "Tasks"));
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

    [Theory]
    [InlineData("en", "Friday, January 1, 2027", "January 2027", "Jan 1", "Fri", DayOfWeek.Sunday)]
    [InlineData("zh", "2027年1月1日 星期五", "2027年1月", "1月1日", "周五", DayOfWeek.Monday)]
    [InlineData("hi", "शुक्रवार, 1 जनवरी 2027", "जनवरी 2027", "1/1", "शुक्र", DayOfWeek.Sunday)]
    [InlineData("es", "Viernes, 1 de enero de 2027", "Enero 2027", "1/1", "vie", DayOfWeek.Monday)]
    [InlineData("ar", "الجمعة، 1 يناير 2027", "يناير 2027", "1/1", "ج", DayOfWeek.Saturday)]
    [InlineData("fr", "Vendredi 1 janvier 2027", "Janvier 2027", "1/1", "ven", DayOfWeek.Monday)]
    [InlineData("he", "יום שישי, 1 בינואר 2027", "ינואר 2027", "1.1", "ו׳", DayOfWeek.Sunday)]
    public void Dates_are_written_the_way_of_the_language(string code, string full, string month, string small, string letter, DayOfWeek first)
    {
        Lang.Set(code);
        var d = new DateTime(2027, 1, 1);
        Assert.Equal((full, month, small, letter, first), (Lang.FullDate(d), Lang.MonthAndYear(d), Lang.ShortDate(d), Lang.DayLetter(d.DayOfWeek), Lang.FirstDay));
        Assert.Equal(code is "ar" or "he", Lang.Rtl);
        Lang.Set("en");
    }

    [Fact]
    public void Dates_stay_gregorian_where_windows_counts_years_another_way()
    {
        var before = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            var saudi = (System.Globalization.CultureInfo)new System.Globalization.CultureInfo("ar-SA").Clone();
            saudi.DateTimeFormat.Calendar = saudi.OptionalCalendars.First(c => c is System.Globalization.UmAlQuraCalendar);
            System.Globalization.CultureInfo.CurrentCulture = saudi;
            Lang.Set("ar");
            Assert.Contains("2027", Lang.FullDate(new DateTime(2027, 1, 1)));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = before; Lang.Set("en"); }
    }
}

public class OutletTests
{
    [Fact]
    public void Every_line_is_complete_and_every_country_has_a_name_in_each_language()
    {
        var all = Outlets.All().ToList();
        Assert.Equal(all.Count, all.Select(o => o.Url).Distinct().Count());
        foreach (var o in all) Assert.True(Uri.TryCreate(o.Url, UriKind.Absolute, out _) && o.Name.Trim().Length > 0 && o.Country.Length == 2, o.ToString());
        var names = Outlets.Lines("countries.txt").Select(l => l.Split('|')).ToList();
        Assert.Equal(all.Select(o => o.Country).Where(c => c != Outlets.World).Distinct().OrderBy(c => c), names.Select(n => n[0]).OrderBy(c => c));
        foreach (var n in names) { Assert.Equal(1 + Lang.All.Length, n.Length); Assert.DoesNotContain("", n); }
        foreach (var l in Lang.All) Assert.True(all.Exists(o => o.Country == Outlets.World && o.Language == l.Code), l.Code);
    }

    [Theory]
    [InlineData("IL", "he", "וואלה")]
    [InlineData("il", "en", "The Jerusalem Post")]
    [InlineData("IL", "zh", "וואלה")]
    [InlineData("CA", "fr", "Radio-Canada")]
    [InlineData("XX", "en", null)]
    public void News_comes_from_the_country_in_the_language_of_the_app_when_there_is_some(string country, string language, string? first) =>
        Assert.Equal(first, Outlets.Of(country, language).Select(o => o.name).FirstOrDefault());

    [Fact]
    public void Old_articles_go_only_when_there_are_newer_ones()
    {
        var now = DateTimeOffset.Now;
        var mixed = new List<NewsWidget.Headline> { new("new", "", now), new("old", "", now.AddYears(-2)), new("undated", "", default) };
        NewsWidget.DropOld(mixed);
        Assert.Equal(new[] { "new", "undated" }, mixed.Select(h => h.Title));
        var quiet = new List<NewsWidget.Headline> { new("old", "", now.AddYears(-2)) };
        NewsWidget.DropOld(quiet);
        Assert.Single(quiet);
    }

    [Fact]
    public void Sections_without_a_title_name_themselves()
    {
        var c = new Config(); c.Read(DefaultConfig.Text);
        Lang.Set("he");
        Assert.Equal(new[] { "חדשות  ·  ישראל", "חדשות מהעולם", "חדשות AI" }, c.Sections.Select(s => NewsWidget.TitleOf(s, s.Country.Length > 0 ? "IL" : "")));
        Lang.Set("en");
        Assert.Equal("News  ·  Israel", NewsWidget.TitleOf(c.Sections[0], "IL"));
    }
}
