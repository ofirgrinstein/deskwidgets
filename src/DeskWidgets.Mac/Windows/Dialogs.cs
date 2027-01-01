using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using AppKit;

namespace DeskWidgets;

/// <summary>The questions a widget asks about itself (<see cref="Widget.Fields"/>).</summary>
internal sealed class WidgetDialog : Dialog
{
    private readonly List<(string Key, Func<string> Read)> _answers = new();
    /// <summary>Set when the user pressed Done.</summary>
    public Dictionary<string, string>? Answers { get; private set; }

    public WidgetDialog(Color accent, Widget widget, Dictionary<string, string> values) : base(accent, widget.Name)
    {
        foreach (var f in widget.Fields)
        {
            Caption(f.Label);
            _answers.Add((f.Key, Make(f, values.TryGetValue(f.Key, out var v) ? v : f.Default)));
        }
        var row = Row();
        // Return makes a new line in a long text, so there it does not press the button.
        Button(row, Lang.T("Done"), () => { Answers = _answers.ToDictionary(a => a.Key, a => a.Read()); Result = DialogResult.OK; Close(); }, true);
        Button(row, Lang.T("Cancel"), Close);
    }

    private Func<string> Make(Field f, string value)
    {
        switch (f.Kind)
        {
            case FieldKind.Date:
                var day = DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : DateTime.Today.AddDays(30);
                var picker = Date(day.AddHours(12), NSDatePickerElementFlags.YearMonthDateDay);
                return () => Value(picker).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

            case FieldKind.Choices:
                var chosen = value.Split('\n');
                var boxes = f.Choices!.Select(c => Check(Lang.T(c), chosen.Contains(c))).ToList();
                return () => string.Join('\n', f.Choices!.Where((_, i) => boxes[i].State == NSCellStateValue.On));

            case FieldKind.Picture:
                string file = value;
                var row = Row();
                var name = NSTextField.CreateLabel(file.Length > 0 ? Path.GetFileName(file) : Lang.T("No picture yet"));
                Button(row, Lang.T("Choose…"), () =>
                {
                    using var open = new OpenFileDialog();
                    if (open.ShowDialog() == DialogResult.OK) { file = open.FileName; name.StringValue = Path.GetFileName(file); }
                });
                row.AddArrangedSubview(name);
                return () => file;

            case FieldKind.Lines:
                var lines = Lines(value, 150);
                return () => lines.Value.Replace("\r", "").Trim();

            default:
                var line = Line(value, f.Hint);
                return () => line.StringValue.Trim();
        }
    }
}

/// <summary>Connects services by link. No passwords and no sign-in: links are kept in sources.json on this computer.</summary>
internal sealed class SourcesDialog : Dialog
{
    private readonly List<(string Type, string Label, string Help)> _kinds = new();
    private readonly List<SourceConfig> _sources = SourceList.Load();
    private readonly NSPopUpButton _saved, _kind;
    private readonly NSTextField _name, _link, _help, _error;

    /// <param name="type">The service that is chosen when it opens.</param>
    public SourcesDialog(Color accent, string? type = null) : base(accent, Lang.T("Connect services"))
    {
        Note(Lang.T("A private link works like a password. It is saved only on this computer, so do not share it."));
        _kinds.Add(("calendar", Lang.T("Calendar: Google, Outlook or Apple"), Lang.T("In Google Calendar: Settings > your calendar > \"Secret address in iCal format\". Shown in the calendar widget.")));
        foreach (var t in TaskSource.Types) _kinds.Add((t.Type, Lang.T(t.Label), Lang.T(t.Help)));

        Caption(Lang.T("Connected"));
        var row = Row(18);
        _saved = Choice(Array.Empty<string>(), -1, row);
        Button(row, Lang.T("Remove selected"), () => { int at = (int)_saved!.IndexOfSelectedItem; if (at >= 0 && at < _sources.Count) { _sources.RemoveAt(at); Save(); } });

        Caption(Lang.T("Service"));
        int first = Math.Max(0, type == null ? 1 : _kinds.FindIndex(k => k.Type == type));
        _kind = Choice(_kinds.Select(k => k.Label), first);
        _help = Note(_kinds[first].Help);
        _kind.Activated += (_, _) => _help.StringValue = _kinds[(int)_kind.IndexOfSelectedItem].Help;
        Caption(Lang.T("Name"));
        _name = Line();
        Caption(Lang.T("Link or file path"));
        _link = Line(link: true);
        _error = Problem();
        var bottom = Row();
        Button(bottom, Lang.T("Connect"), Add, true);
        Button(bottom, Lang.T("Close"), Close);
        ShowList();
    }

    private void ShowList()
    {
        _saved.RemoveAllItems();
        foreach (var s in _sources) _saved.Menu!.AddItem(new NSMenuItem(s.Name + "  ·  " + (_kinds.Find(k => k.Type == s.Type).Label ?? s.Type))); // Never the link.
        _saved.Enabled = _sources.Count > 0;
    }

    private void Add()
    {
        var kind = _kinds[(int)_kind.IndexOfSelectedItem];
        string link = _link.StringValue.Trim(), name = _name.StringValue.Trim();
        if (name.Length == 0) name = kind.Label;
        if (kind.Type == "file" ? !File.Exists(Environment.ExpandEnvironmentVariables(link.Trim('"')))
            : !(Uri.TryCreate(link, UriKind.Absolute, out var u) && u.Scheme is "https" or "webcal"))
        { _error.StringValue = Lang.T(kind.Type == "file" ? "The file was not found" : "The link must start with https:// or webcal://"); Focus(_link); return; }
        // The name tells saved lists apart.
        string unique = name;
        for (int i = 2; _sources.Exists(s => s.Type == kind.Type && s.Name == unique); i++) unique = name + " " + i;
        _sources.Add(new SourceConfig { Type = kind.Type, Name = unique, Url = link });
        if (Save()) _name.StringValue = _link.StringValue = "";
    }

    private bool Save()
    {
        _error.StringValue = "";
        try { SourceList.Save(_sources); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _error.StringValue = ex.Message; return false; }
        ShowList();
        return true;
    }
}

/// <summary>
/// A new task for the list, or a new event. An event needs no sign-in: Google Calendar's own page opens, already filled
/// in. Its link cannot carry a reminder, so the reminder chosen here is shown by this app.
/// </summary>
internal sealed class EntryDialog : Dialog
{
    private static readonly int[] LengthMinutes = { 15, 30, 60, 90, 120, 180 }, RemindMinutes = { -1, 0, 5, 15, 30, 60, 1440 };
    private static readonly string[] Rules = { "", "DAILY", "WEEKLY", "MONTHLY", "YEARLY" };
    private static string[] T(params string[] texts) => Array.ConvertAll(texts, Lang.T);

    public EntryDialog(Color accent, Action<string> open, bool task = false) : base(accent, Lang.T(task ? "New task" : "New calendar event"))
    {
        const NSDatePickerElementFlags Day = NSDatePickerElementFlags.YearMonthDateDay, Hour = NSDatePickerElementFlags.HourMinute;
        Note(Lang.T(task ? "Shown only in the task list on the wallpaper" : "Opens in Google Calendar, filled in and ready to save"));
        Caption(Lang.T(task ? "Task" : "Event"));
        var title = Line(hint: Lang.T("For example: Submit exercise 3"));
        var next = DateTime.Now.AddHours(1);
        NSTextField error;

        if (task)
        {
            Caption(Lang.T("Course"));
            var course = Line();
            Caption(Lang.T("Due date"));
            var due = Date(next.Date.AddHours(23).AddMinutes(59), Day | Hour);
            error = Problem();
            var row = Row();
            Button(row, Lang.T("Add"), () =>
            {
                if (title.StringValue.Trim().Length == 0) { error.StringValue = Lang.T("The task needs a name"); Focus(title); return; }
                TasksWidget.Store.Add(Value(due), title.StringValue.Trim(), course.StringValue.Trim());
                Close();
            }, true);
            Button(row, Lang.T("Cancel"), Close);
            return;
        }

        Caption(Lang.T("Date"));
        var when = Row();
        var start = Date(next.Date.AddHours(next.Hour), Day | Hour, when);
        var length = Choice(T("15 minutes", "30 minutes", "1 hour", "An hour and a half", "2 hours", "3 hours"), 2, when);
        var allDay = Check(Lang.T("All day"), false);
        allDay.Activated += (_, _) => { bool on = allDay.State == NSCellStateValue.On; length.Enabled = !on; start.DatePickerElements = on ? Day : Day | Hour; };
        Caption(Lang.T("Location"));
        var location = Line(hint: Lang.T("Optional"));
        Caption(Lang.T("Description"));
        var details = Lines("", 70);
        Caption(Lang.T("Reminder"));
        var remind = Choice(T("No reminder", "At the time of the event", "5 minutes before", "15 minutes before", "30 minutes before", "An hour before", "A day before"), 3);
        Caption(Lang.T("Repeat"));
        var repeat = Choice(T("Does not repeat", "Every day", "Every week", "Every month", "Every year"), 0);
        error = Problem();
        var buttons = Row();
        Button(buttons, Lang.T("Continue to Google Calendar"), () =>
        {
            string name = title.StringValue.Trim(), where = location.StringValue.Trim(), about = details.Value.Trim();
            if (name.Length == 0) { error.StringValue = Lang.T("The event needs a name"); Focus(title); return; }
            bool whole = allDay.State == NSCellStateValue.On;
            DateTime from = whole ? Value(start).Date : Value(start), to = whole ? from.AddDays(1) : from.AddMinutes(LengthMinutes[(int)length.IndexOfSelectedItem]);
            string format = whole ? "yyyyMMdd" : "yyyyMMdd'T'HHmm'00'";
            int early = RemindMinutes[(int)remind.IndexOfSelectedItem];
            open("https://calendar.google.com/calendar/render?action=TEMPLATE&text=" + Uri.EscapeDataString(name)
                + "&dates=" + from.ToString(format, CultureInfo.InvariantCulture) + "/" + to.ToString(format, CultureInfo.InvariantCulture)
                + "&ctz=" + Uri.EscapeDataString(TimeZoneInfo.Local.Id)
                + (about.Length > 0 ? "&details=" + Uri.EscapeDataString(about) : "")
                + (where.Length > 0 ? "&location=" + Uri.EscapeDataString(where) : "")
                + (repeat.IndexOfSelectedItem > 0 ? "&recur=" + Uri.EscapeDataString("RRULE:FREQ=" + Rules[(int)repeat.IndexOfSelectedItem]) : ""));
            if (early >= 0) Reminders.Add(from.AddMinutes(-early), name, from);
            Close();
        }, true);
        Button(buttons, Lang.T("Cancel"), Close);
    }
}

/// <summary>A reminder, or the end of a timer. It stays until it is answered, and does not take the keyboard.</summary>
internal sealed class Alert : Form
{
    private readonly List<(RectangleF Rect, string Text, Color Color, Action Click)> _buttons = new();
    private readonly FontCache _fonts = new();
    private readonly string _title;
    private readonly Color _accent;
    private readonly float _s;
    private int _hover = -1;

    public Alert(Native.Monitor monitor, string title, string? nextLabel, Color accent, Action? startNext)
    {
        _title = title; _accent = accent; _s = monitor.Scale;
        BackColor = Color.FromArgb(0x15, 0x1A, 0x24);
        Size = new Size((int)(460 * _s), (int)(190 * _s));
        Location = new Point(monitor.Work.Left + (monitor.Work.Width - Width) / 2, monitor.Work.Top + (monitor.Work.Height - Height) / 2);
        Floats = true;
        RectangleF R(float x, float w) => new(x * _s, 108 * _s, w * _s, 52 * _s);
        if (nextLabel == null || startNext == null) { _buttons.Add((R(16, 428), Lang.T("Close"), accent, () => { })); return; }
        // The suggested next step is where reading starts.
        _buttons.Add((R(Lang.Rtl ? 174 : 16, 270), nextLabel, accent, startNext));
        _buttons.Add((R(Lang.Rtl ? 16 : 302, 142), Lang.T("Close"), Canvas.Muted, () => { }));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var c = new Canvas(e.Graphics, new Rectangle(Point.Empty, Size), _s, new Config(), _fonts);
        using (var edge = new Pen(_accent, 2 * _s)) using (var frame = Canvas.Rounded(new RectangleF(_s, _s, Width - 2 * _s, Height - 2 * _s), 13 * _s)) e.Graphics.DrawPath(edge, frame);
        c.SayCentered(_title, c.F(25), Canvas.Text, new RectangleF(16 * _s, 24 * _s, Width - 32 * _s, 60 * _s));
        for (int i = 0; i < _buttons.Count; i++) c.Button(Rectangle.Round(_buttons[i].Rect), _buttons[i].Text, 18, _hover == i ? Color.FromArgb(50, _buttons[i].Color) : null, _buttons[i].Color);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int now = _buttons.FindIndex(b => b.Rect.Contains(e.Location));
        if (now == _hover) return;
        _hover = now; Cursor = now >= 0 ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        int at = _buttons.FindIndex(b => b.Rect.Contains(e.Location));
        if (at >= 0) BeginInvoke(() => { _buttons[at].Click(); Close(); });
    }

    protected override void Dispose(bool disposing) { base.Dispose(disposing); if (disposing) _fonts.Dispose(); }
}
