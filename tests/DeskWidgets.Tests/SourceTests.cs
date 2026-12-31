using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace DeskWidgets.Tests;

public class SourceTests
{
    private static readonly DateTime Now = new(2026, 3, 1, 9, 0, 0);

    private static string Feed(params string[] events) => "BEGIN:VCALENDAR\r\n" + string.Concat(events) + "END:VCALENDAR\r\n";
    private static string Event(string title, string start = "DTSTART:20260305T120000", string extra = "") =>
        $"BEGIN:VEVENT\r\nUID:{(extra.StartsWith("UID:") ? extra[4..] : "x1")}\r\n{start}\r\nSUMMARY:{title}\r\n{(extra.StartsWith("UID:") ? "" : extra)}END:VEVENT\r\n";

    [Theory]
    [InlineData("Essay 1 is due", "Essay 1")]
    [InlineData("Quiz 2 closes", "Quiz 2")]
    [InlineData("יש להגיש את 'תרגיל 2'", "תרגיל 2")]
    [InlineData("בוחן 4 נסגר", "בוחן 4")]
    public void Moodle_recognises_deadlines(string summary, string title)
    {
        Assert.True(MoodleSource.IsDeadline(summary, out string found));
        Assert.Equal(title, found);
    }

    [Theory]
    [InlineData("Lecture 5")]
    [InlineData("Quiz 2 opens")]
    public void Moodle_skips_everything_else(string summary) => Assert.False(MoodleSource.IsDeadline(summary, out _));

    [Fact]
    public void Moodle_keeps_the_course_and_the_filter_drops_others()
    {
        var c = new SourceConfig { Type = "moodle", Name = "m" };
        c.Courses.Add(("MATH-1", "Algebra"));
        var list = new MoodleSource(c).Parse(Feed(
            Event("Essay is due", extra: "CATEGORIES:MATH-1 2026\r\n"), Event("Report is due", extra: "CATEGORIES:BIO-7\r\n"), Event("Lecture", extra: "CATEGORIES:MATH-1\r\n")), Now);
        Assert.Equal(new Assignment(new DateTime(2026, 3, 5, 12, 0, 0), "Essay", "Algebra"), Assert.Single(list));
    }

    [Fact]
    public void Canvas_takes_assignments_with_the_course_in_brackets()
    {
        var list = new CanvasSource(new SourceConfig()).Parse(Feed(
            Event("Problem set 3 [PHYS 101]", extra: "UID:event-assignment-12"), Event("Office hours [PHYS 101]", extra: "UID:event-calendar-event-9")), Now);
        var a = Assert.Single(list);
        Assert.Equal(("Problem set 3", "PHYS 101"), (a.Title, a.Course));
    }

    [Fact]
    public void All_day_deadline_ends_at_the_end_of_the_day()
    {
        var a = Assert.Single(new IcsSource(new SourceConfig()).Parse(Feed(Event("Pay rent", "DTSTART;VALUE=DATE:20260305")), Now));
        Assert.Equal(new DateTime(2026, 3, 5, 23, 59, 0), a.Due);
    }

    [Fact]
    public void Match_filters_by_title()
    {
        var list = new IcsSource(new SourceConfig { Match = "exam" }).Parse(Feed(Event("Final Exam"), Event("Party")), Now);
        Assert.Equal("Final Exam", Assert.Single(list).Title);
    }

    [Fact]
    public void Weekly_events_repeat()
    {
        var events = new List<CalEvent>();
        Ics.Read(new StringReader(Feed(Event("Class", "DTSTART:20260302T100000", "RRULE:FREQ=WEEKLY;COUNT=3\r\n"))), Now, Now.AddDays(60), events);
        Assert.Equal(new[] { 2, 9, 16 }, events.Select(e => e.Start.Day));
    }

    [Fact]
    public void Json_file_source()
    {
        var list = FileSource.Parse("""[ { "title": "Read", "due": "2026-03-02T18:00", "course": "Books" }, { "title": "No date" } ]""");
        Assert.Equal(new Assignment(new DateTime(2026, 3, 2, 18, 0, 0), "Read", "Books"), Assert.Single(list));
        Assert.Throws<SourceException>(() => FileSource.Parse("{}"));
    }

    [Fact]
    public void Sources_survive_saving()
    {
        var s = new SourceConfig { Type = "moodle", Name = "בית ספר", Url = "https://example.edu/x?a=1&b=2", Match = "x", Hours = 12 };
        s.Courses.Add(("1", "One"));
        var back = Assert.Single(SourceList.Parse(SourceList.ToJson(new[] { s })));
        Assert.Equal((s.Type, s.Name, s.Url, s.Match, s.Hours), (back.Type, back.Name, back.Url, back.Match, back.Hours));
        Assert.Equal(s.Courses, back.Courses);
    }

    [Fact]
    public void Every_type_can_be_created()
    {
        foreach (var k in TaskSource.Types) Assert.NotNull(TaskSource.Create(new SourceConfig { Type = k.Type }));
        Assert.Null(TaskSource.Create(new SourceConfig { Type = "calendar" }));
        Assert.Equal(24, new MoodleSource(new SourceConfig()).Every.TotalHours);
    }
}

public class TaskStoreTests
{
    [Fact]
    public void Failure_keeps_the_saved_list_and_its_date()
    {
        string dir = Setup.NewFolder();
        var store = new TaskStore(dir);
        var a = new Assignment(DateTime.Now.AddDays(2), "Essay", "Writing");
        store.Put("moodle:a", new() { a });
        var updated = store.For("moodle:a").Updated;
        store.Put("moodle:a", null);
        var again = new TaskStore(dir);
        Assert.Equal(updated, again.For("moodle:a").Updated);
        Assert.Equal("Essay", Assert.Single(again.Upcoming(new[] { "moodle:a" }, 30)).Title);
        Assert.Empty(again.Upcoming(Array.Empty<string>(), 30)); // A disconnected service disappears.
    }

    [Fact]
    public void Added_and_ticked_tasks_are_remembered()
    {
        string dir = Setup.NewFolder();
        var store = new TaskStore(dir);
        store.Add(DateTime.Today.AddDays(1).AddHours(12), "A|B", "C");
        var a = Assert.Single(store.Upcoming(Array.Empty<string>(), 30));
        Assert.Equal("A B", a.Title);
        store.ToggleDone(a);
        Assert.True(new TaskStore(dir).IsDone(a));
        store.ToggleDone(a);
        Assert.False(new TaskStore(dir).IsDone(a));
    }

    [Fact]
    public void Past_and_distant_tasks_are_left_out()
    {
        var store = new TaskStore(Setup.NewFolder());
        store.Put("x", new() { new(DateTime.Now.AddHours(-1), "Past", ""), new(DateTime.Now.AddDays(40), "Far", ""), new(DateTime.Now.AddDays(3), "Near", "") });
        Assert.Equal("Near", Assert.Single(store.Upcoming(new[] { "x" }, 30)).Title);
    }
}
