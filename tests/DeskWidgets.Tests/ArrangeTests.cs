using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Xunit;

namespace DeskWidgets.Tests;

public class ArrangeTests
{
    private static readonly SizeF Hd = new(1920, 1032);
    private static readonly List<Widget> All = WidgetCatalog.Create(new Preview(new Config()));
    private static Shape? ShapeOf(string id) => All.Find(w => w.Id == id) is { } w ? WidgetCatalog.ShapeOf(w) : null;
    private static List<Spot> Auto(SizeF size, params string[] ids) => Arranger.Place(new ScreenLayout(ids), ShapeOf, size, 110, 1, false);

    private static void AssertTidy(IEnumerable<RectangleF> rects, SizeF size)
    {
        var list = rects.ToList();
        for (int i = 0; i < list.Count; i++)
        {
            Assert.True(list[i].Left >= -0.5 && list[i].Top >= -0.5 && list[i].Right <= size.Width + 0.5 && list[i].Bottom <= size.Height + 0.5, $"{list[i]} leaves the screen");
            for (int j = 0; j < i; j++) Assert.False(RectangleF.Inflate(list[i], -1, -1).IntersectsWith(RectangleF.Inflate(list[j], -1, -1)), $"{list[i]} covers {list[j]}");
        }
    }

    [Theory]
    [InlineData(1920, 1032)]
    [InlineData(1366, 720)]
    [InlineData(2560, 1392)]
    [InlineData(1080, 1872)]
    public void Any_number_of_widgets_fits_without_overlap(int width, int height)
    {
        var ids = All.Select(w => w.Id).ToArray();
        for (int n = 1; n <= ids.Length; n++)
        {
            var spots = Auto(new SizeF(width, height), ids[..n]);
            Assert.Equal(n, spots.Count);
            AssertTidy(spots.Select(s => s.Rect), new SizeF(width, height));
        }
    }

    [Fact]
    public void What_remains_on_a_screen_is_centred_beside_the_icons()
    {
        var spots = Auto(Hd, "clock", "weather", "calendar");
        float left = spots.Min(s => s.Rect.Left) - 110, right = Hd.Width - Arranger.Edge - spots.Max(s => s.Rect.Right);
        Assert.InRange(left - right, -2, 2);
        Assert.Contains(spots, s => s.Rect.Right > Hd.Width * 0.6f);
        Assert.Contains(spots, s => s.Rect.Left < Hd.Width * 0.4f);
    }

    [Theory]
    [InlineData(0, 90, 120, 0)]        // Icons at the left.
    [InlineData(1830, 90, 30, 120)]    // At the right, as on a right-to-left Windows.
    [InlineData(-1, 0, 30, 0)]         // None.
    public void Room_is_kept_at_the_side_of_the_icons(float x, float width, float left, float right)
    {
        var icons = width > 0 ? new[] { new RectangleF(x, 0, width, 100) } : Array.Empty<RectangleF>();
        Assert.Equal((left, right), Arranger.IconRoom(icons, 1920));
        var spots = Arranger.Place(new ScreenLayout("clock", "weather", "calendar"), ShapeOf, Hd, left, 1, true, right);
        Assert.Equal(3, spots.Count);
        Assert.All(spots, s => Assert.DoesNotContain(icons, i => i.IntersectsWith(s.Rect)));
    }

    [Fact]
    public void Icons_all_over_the_screen_never_push_the_widgets_out()
    {
        var icons = Enumerable.Range(0, 21).Select(i => new RectangleF(i * 90, 0, 90, 100)).ToArray();
        var (left, right) = Arranger.IconRoom(icons, 1920);
        Assert.Equal(3, Arranger.Place(new ScreenLayout("clock", "weather", "calendar"), ShapeOf, Hd, left, 1, true, right).Count);
    }

    [Fact]
    public void A_dropped_widget_moves_the_ones_under_it()
    {
        var others = new[] { new RectangleF(100, 100, 300, 300), new RectangleF(900, 100, 300, 300) };
        var room = Arranger.MakeRoom(new RectangleF(120, 120, 300, 300), others, Array.Empty<RectangleF>(), Hd)!.Value;
        Assert.Equal(new PointF(120, 120), room.Place.Location);
        Assert.NotEqual(others[0], room.Others[0]);
        Assert.Equal(others[1], room.Others[1]);
        AssertTidy(room.Others.Append(room.Place), Hd);
    }

    [Fact]
    public void A_full_screen_refuses()
    {
        var full = new[] { new RectangleF(0, 0, 1920, 1032) };
        Assert.Null(Arranger.MakeRoom(new RectangleF(10, 10, 300, 300), full, Array.Empty<RectangleF>(), Hd));
        Assert.Null(Arranger.NearestFree(new RectangleF(0, 0, 3000, 100), Array.Empty<RectangleF>(), Hd));
    }

    [Fact]
    public void Snaps_to_a_neighbour()
    {
        var guides = new List<Arranger.Guide>();
        var r = Arranger.Snap(new RectangleF(604, 507, 200, 100), new[] { new RectangleF(600, 100, 300, 300) }, Hd, 9, guides);
        Assert.Equal(600, r.X);
        Assert.Equal(507, r.Y);
        Assert.Single(guides);
    }

    [Fact]
    public void Places_survive_saving_and_another_screen_size()
    {
        var made = new ScreenLayout { Auto = false, Size = Hd, Items = { new("clock", 1.5f, 960, 100, 600), new("notes", 1, 200, 500, 320) } };
        var read = Layout.Parse(Layout.ToJson(new[] { made, new ScreenLayout("tasks") }));
        Assert.Equal(made.Items, read[0].Items);
        Assert.False(read[0].Auto);
        Assert.True(read[1].Auto);
        var half = Arranger.Place(read[0], ShapeOf, new SizeF(960, 516), 0, 1, false);
        Assert.Equal(480, half[0].Rect.X, 1);
        Assert.Equal(0.75f, half[0].Scale, 2);
    }

    private static EditSession Session(params ScreenLayout[] layouts) =>
        new(layouts.Select(_ => new EditScreen { Size = Hd, IconSpace = 110 }).ToList(), layouts.ToList(), id => All.Find(w => w.Id == id));

    [Fact]
    public void Editing_moves_hides_adds_and_undoes()
    {
        var s = Session(new ScreenLayout("clock", "weather", "calendar"), new ScreenLayout("news"));
        var before = s.Screens[0].Items.Select(i => (i.Widget.Id, i.Rect)).ToList();
        var clock = s.Screens[0].Items[0];

        s.Remember();
        Assert.True(s.Put(s.Screens[0], clock, new RectangleF(1200, 600, clock.Rect.Width, clock.Rect.Height), new Dictionary<EditItem, RectangleF>()));
        Assert.False(s.Screens[0].Auto);
        AssertTidy(s.Screens[0].Items.Select(i => i.Rect), Hd);

        s.Remember();
        s.Remove(s.Screens[0].Items.Find(i => i.Widget.Id == "weather")!);
        Assert.False(s.Has("weather"));
        s.Remember();
        Assert.NotNull(s.Add(All.Find(w => w.Id == "habits")!, s.Screens[0]));
        AssertTidy(s.Screens[0].Items.Select(i => i.Rect), Hd);
        Assert.Equal(new[] { "clock", "calendar", "habits" }, s.Result()[0].Items.Select(i => i.Id));

        while (s.Changed) s.Undo();
        Assert.True(s.Screens[0].Auto);
        Assert.Equal(before, s.Screens[0].Items.Select(i => (i.Widget.Id, i.Rect)));
    }

    [Fact]
    public void An_automatic_screen_closes_the_gap_and_a_disconnected_one_is_kept()
    {
        var s = Session(new ScreenLayout("clock", "weather", "calendar", "tasks"));
        float before = s.Screens[0].Items[0].Rect.X;
        s.Remove(s.Screens[0].Items[2]);
        Assert.NotEqual(before, s.Screens[0].Items[0].Rect.X);

        var hand = new ScreenLayout { Auto = false, Size = Hd, Items = { new("clock", 1, 500, 100, 320) } };
        var away = new EditSession(new() { new EditScreen { Size = Hd } }, new() { hand, new ScreenLayout("news", "tasks") }, id => All.Find(w => w.Id == id));
        Assert.Equal(new[] { "news", "tasks" }, away.Result()[1].Items.Select(i => i.Id));
    }

    [Fact]
    public void Settings_make_and_remove_copies()
    {
        string id = WidgetSettings.NewId("sticky");
        WidgetSettings.Set(id, new() { ["title"] = "Hello" });
        var all = WidgetCatalog.Create(new Preview(new Config()));
        Assert.True(WidgetCatalog.Sync(all, new Preview(new Config())));
        Assert.Equal("Hello", all.Find(w => w.Id == id)!.Name);
        WidgetSettings.Set(id, null);
        Assert.True(WidgetCatalog.Sync(all, new Preview(new Config())));
        Assert.DoesNotContain(all, w => w.Id == id);
        Assert.Equal("b", WidgetSettings.Parse("""{ "x:1": { "a": "b", "c": 5 }, "y": 3 }""")["x:1"]["a"]);
    }

    [Fact]
    public void Language_changes_without_touching_other_settings()
    {
        Assert.Equal("{\n  // \"language\": \"x\"\n  \"language\": \"he\", // auto\n  \"city\": \"a\"\n}", Config.With("{\n  // \"language\": \"x\"\n  \"language\": \"en\", // auto\n  \"city\": \"a\"\n}", "language", "he"));
        foreach (var json in new[] { "{ }", "{ \"city\": \"a\" }", DefaultConfig.En, DefaultConfig.He, "{\"language\":\"en\"}" })
        {
            var c = new Config();
            c.Read(Config.With(json, "language", "he"));
            Assert.Equal("he", c.Language);
        }
    }

    [Fact]
    public void Background_is_saved_beside_the_other_settings_and_mistakes_fall_back()
    {
        foreach (var json in new[] { "{ }", DefaultConfig.En, DefaultConfig.He })
        {
            const string File = "C:\\my \"pictures\"\\תמונה $1.jpg";
            string saved = Config.With(Config.With(json, "background", "picture"), "backgroundFile", File);
            saved = Config.With(Config.With(saved, "backgroundFile", File), "language", "he"); // A second time, over the first.
            var c = new Config(); c.Read(saved);
            Assert.Equal(("picture", File, "he"), (c.Background, c.BackgroundFile, c.Language));
        }
        var cfg = new Config();
        var own = cfg.Accent;
        foreach (var design in Backdrop.All)
        {
            cfg.UseBackground(design.Id, "");
            Assert.Equal(design.Id == Backdrop.First ? own : design.Accent, cfg.Accent);
            Assert.True(LangHe.Table.ContainsKey(design.Name), design.Name);
        }
        cfg.UseBackground("no such design", "");
        Assert.Equal((Backdrop.First, own), (cfg.Background, cfg.Accent));
        Assert.Null(Backdrop.Load("no such file", new System.Drawing.Size(10, 10)));
    }

    [Fact]
    public void Undo_brings_back_choices_outside_the_layout()
    {
        string choice = "a";
        var session = new EditSession(new List<EditScreen>(), new List<ScreenLayout>(), _ => null) { ReadExtra = () => choice, WriteExtra = o => choice = (string)o! };
        session.Remember(); choice = "b";
        session.Undo();
        Assert.Equal("a", choice);
    }

    [Fact]
    public void Untouched_news_follows_the_language_and_own_feeds_stay()
    {
        Lang.Set("he");
        var c = new Config(); c.Read(DefaultConfig.En); c.TranslateNews();
        var he = new Config(); he.Read(DefaultConfig.He);
        Assert.Equal(he.Sections.Select(s => s.Title), c.Sections.Select(s => s.Title));
        var own = new Config(); own.Read("""{ "newsSections": [ { "title": "Mine", "popular": "x" } ] }"""); own.TranslateNews();
        Assert.Equal("Mine", own.Sections.Single().Title);
        Lang.Set("en");
    }

    [Fact]
    public void World_clock_knows_every_city()
    {
        foreach (var (city, zone) in WorldClockWidget.Cities)
        {
            Assert.True(TimeZoneInfo.TryFindSystemTimeZoneById(zone, out _), zone);
            Assert.True(LangHe.Table.ContainsKey(city), city);
        }
    }

    private static SetupPlan Plan(int screens, List<ScreenLayout>? existing = null)
    {
        var all = WidgetCatalog.Create(new Preview(new Config()));
        return new SetupPlan(Enumerable.Repeat(new SizeF(1920, 1032), screens).ToList(), existing, id => all.Find(w => w.Id == id) is { } w ? WidgetCatalog.ShapeOf(w) : null);
    }

    [Fact]
    public void Setup_offers_only_widgets_that_exist_and_recommends_a_set_for_each_screen()
    {
        var ids = WidgetCatalog.Create(new Preview(new Config())).Select(w => w.Id).ToList();
        Assert.Equal(ids.OrderBy(x => x), SetupPlan.Offered.OrderBy(x => x));
        for (int count = 1; count <= SetupPlan.Most; count++)
        {
            var plan = Plan(1);
            plan.SetCount(count);
            var result = plan.Result();
            Assert.Equal(count, result.Count);
            for (int i = 0; i < count; i++)
            {
                Assert.InRange(result[i].Items.Count, 3, 8);
                Assert.Equal(plan.Recommended(i), result[i].Items.Count);
                Assert.False(plan.IsCrowded(i));
            }
            Assert.Equal(result.Sum(s => s.Items.Count), result.SelectMany(s => s.Items).Select(p => p.Id).Distinct().Count());
        }
    }

    [Fact]
    public void Setup_keeps_one_place_for_each_widget_and_remembers_choices()
    {
        var plan = Plan(2);
        plan.Toggle(1, "clock"); // From the first screen to the second.
        Assert.Equal(1, plan.ScreenOf("clock"));
        plan.SetCount(1);
        Assert.Equal(-1, plan.ScreenOf("clock"));
        plan.SetCount(2);
        Assert.Equal(1, plan.ScreenOf("clock"));
        plan.Toggle(1, "clock");
        Assert.Equal(-1, plan.ScreenOf("clock"));
        foreach (string id in SetupPlan.Offered) if (plan.ScreenOf(id) != 0) plan.Toggle(0, id);
        Assert.True(plan.IsCrowded(0));
    }

    [Fact]
    public void Setup_leaves_an_existing_layout_alone()
    {
        var byHand = new ScreenLayout { Auto = false, Size = new SizeF(1920, 1032), Items = { new("clock", 1.2f, 100, 50, 450), new("photo:1", 1, 700, 50, 300), new("news", 1, 1100, 50, 610) } };
        var before = new List<ScreenLayout> { byHand, new("weather"), new("tasks"), new("quote", "card:x") };
        Assert.Equal(Layout.ToJson(before), Layout.ToJson(Plan(3, before).Result()));

        var plan = Plan(3, before);
        plan.Toggle(0, "news");
        Assert.Equal(new[] { "clock", "photo:1" }, plan.Result()[0].Items.Select(p => p.Id));
        Assert.False(plan.Result()[0].Auto);
        plan.Toggle(0, "quote"); // From the fourth screen, which the window does not show.
        Assert.True(plan.Rearranges(0));
        Assert.True(plan.Result()[0].Auto);
        Assert.Equal(new[] { "card:x" }, plan.Result()[3].Items.Select(p => p.Id));
    }

    [Theory]
    [InlineData("Start small. Start now.", false)]
    [InlineData("\"Ask.\" It helps.", false)]
    [InlineData("לאט זה בסדר.", true)]
    [InlineData("...", false)]
    public void A_sentence_is_read_in_its_own_direction(string text, bool rtl) => Assert.Equal(rtl, QuoteWidget.IsRtl(text));
}
