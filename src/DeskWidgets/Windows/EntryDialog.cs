using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace DeskWidgets;

/// <summary>
/// New event form. It needs no Google sign-in: it opens Google Calendar's own "new event" page, already filled in,
/// and the event is saved there with one click, so it syncs like any other event. Google's link cannot carry a
/// reminder, so the reminder chosen here is shown by this app as a popup (it works even in Do Not Disturb).
/// </summary>
internal sealed class EntryDialog : DarkForm
{
    private readonly bool _task;
    private readonly TextBox _course = Box();
    private readonly TextBox _title = Box(), _date = Box(), _time = Box(), _location = Box(), _details = Box();
    private readonly ComboBox _length = Combo(Lang.T("15 minutes"), Lang.T("30 minutes"), Lang.T("1 hour"), Lang.T("An hour and a half"), Lang.T("2 hours"), Lang.T("3 hours"));
    private readonly ComboBox _remind = Combo(Lang.T("No reminder"), Lang.T("At the time of the event"), Lang.T("5 minutes before"), Lang.T("15 minutes before"), Lang.T("30 minutes before"), Lang.T("An hour before"), Lang.T("A day before"));
    private readonly ComboBox _repeat = Combo(Lang.T("Does not repeat"), Lang.T("Every day"), Lang.T("Every week"), Lang.T("Every month"), Lang.T("Every year"));
    private readonly CheckBox _allDay = new() { Text = Lang.T("All day"), AutoSize = true, ForeColor = Fg, FlatStyle = FlatStyle.Flat };
    private readonly Label _error = new() { AutoSize = true, ForeColor = Color.FromArgb(0xF2, 0x8B, 0x82) };

    private static readonly int[] LengthMinutes = { 15, 30, 60, 90, 120, 180 };
    private static readonly int[] RemindMinutes = { -1, 0, 5, 15, 30, 60, 1440 };
    private static readonly string[] Rules = { "", "DAILY", "WEEKLY", "MONTHLY", "YEARLY" };

    private static TextBox Box() => new() { BorderStyle = BorderStyle.None, BackColor = Field, ForeColor = Fg, Font = new Font(Lang.Face("Segoe UI"), 12f) };

    private static ComboBox Combo(params string[] items)
    {
        var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Field, ForeColor = Fg, Font = new Font(Lang.Face("Segoe UI"), 11.5f), Margin = new Padding(0, 6, 0, 14) };
        c.Items.AddRange(items);
        c.SelectedIndex = 0;
        return c;
    }

    /// <summary>A text box drawn as a soft rounded field, without the classic sunken border.</summary>
    private Control Wrap(Control inner, int width, int height = 40)
    {
        var p = new Panel { Width = width, Height = height, BackColor = Bg, Margin = new Padding(0, 4, 0, 12), Padding = new Padding(12, 9, 12, 6) };
        inner.Dock = DockStyle.Fill;
        p.Controls.Add(inner);
        bool focused = false;
        inner.GotFocus += (_, _) => { focused = true; p.Invalidate(); };
        inner.LostFocus += (_, _) => { focused = false; p.Invalidate(); };
        p.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var r = new Rectangle(0, 0, p.Width - 1, p.Height - 1);
            using var path = new System.Drawing.Drawing2D.GraphicsPath();
            int d = 16;
            path.AddArc(r.X, r.Y, d, d, 180, 90); path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); path.AddArc(r.X, r.Bottom - d, d, d, 90, 90); path.CloseFigure();
            using var fill = new SolidBrush(Field); e.Graphics.FillPath(fill, path);
            using var pen = new Pen(focused ? Accent : Line, focused ? 1.6f : 1f); e.Graphics.DrawPath(pen, path);
        };
        return p;
    }

    public EntryDialog(Color accent, bool task = false) : base(accent)
    {
        _task = task;
        Text = task ? Lang.T("New task") : Lang.T("New event");

        var next = DateTime.Now.AddHours(1);
        _date.Text = next.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        _time.Text = task ? "23:59" : next.ToString("HH:00", CultureInfo.InvariantCulture);
        _length.SelectedIndex = 2;
        _remind.SelectedIndex = 3;
        _details.Multiline = true;
        _title.PlaceholderText = Lang.T("For example: Submit exercise 3");
        _location.PlaceholderText = Lang.T("Optional");
        _details.PlaceholderText = Lang.T("Optional");
        _allDay.CheckedChanged += (_, _) => _time.Enabled = _length.Enabled = !_allDay.Checked;

        var col = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Padding = new Padding(26, 18, 26, 22) };
        if (task)
        {
            col.Controls.Add(new Label { Text = Lang.T("New task"), AutoSize = true, ForeColor = Fg, Font = new Font(Lang.Face("Segoe UI Semibold"), 17f), Margin = new Padding(0, 0, 0, 2) });
            col.Controls.Add(new Label { Text = Lang.T("Shown only in the task list on the wallpaper"), AutoSize = true, ForeColor = Dim, Font = new Font(Lang.Face("Segoe UI"), 10f), Margin = new Padding(2, 0, 0, 18) });
            _title.PlaceholderText = Lang.T("For example: Homework 4");
            _course.PlaceholderText = Lang.T("For example: Statistics");
            col.Controls.Add(Caption(Lang.T("Task")));
            col.Controls.Add(Wrap(_title, 400));
            col.Controls.Add(Caption(Lang.T("Course")));
            col.Controls.Add(Wrap(_course, 400));
            var dateCell = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 14, 0) };
            dateCell.Controls.Add(Caption(Lang.T("Due date"))); dateCell.Controls.Add(Wrap(_date, 140));
            var timeCell = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = Padding.Empty };
            timeCell.Controls.Add(Caption(Lang.T("Time"))); timeCell.Controls.Add(Wrap(_time, 86));
            var when = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
            when.Controls.Add(dateCell); when.Controls.Add(timeCell);
            col.Controls.Add(when);
            col.Controls.Add(_error);
            var add = Flat(Lang.T("Add to the list"), true);
            var no = Flat(Lang.T("Cancel"), false);
            no.DialogResult = DialogResult.Cancel;
            add.Click += (_, _) => Submit();
            var row = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 8, 0, 0) };
            row.Controls.AddRange(new Control[] { add, no });
            col.Controls.Add(row);
            Controls.Add(col);
            AcceptButton = add; CancelButton = no;
            return;
        }
        col.Controls.Add(new Label { Text = Lang.T("New calendar event"), AutoSize = true, ForeColor = Fg, Font = new Font(Lang.Face("Segoe UI Semibold"), 17f), Margin = new Padding(0, 0, 0, 2) });
        col.Controls.Add(new Label { Text = Lang.T("Opens in Google Calendar, filled in and ready to save"), AutoSize = true, ForeColor = Dim, Font = new Font(Lang.Face("Segoe UI"), 10f), Margin = new Padding(2, 0, 0, 18) });

        Control Pair(params (string label, Control c)[] items)
        {
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
            foreach (var (label, c) in items)
            {
                var cell = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 14, 0) };
                cell.Controls.Add(Caption(label));
                cell.Controls.Add(c);
                row.Controls.Add(cell);
            }
            return row;
        }
        _length.Width = 132; _remind.Width = 193; _repeat.Width = 193;
        _allDay.Margin = new Padding(0, 0, 0, 14);

        col.Controls.Add(Caption(Lang.T("Event")));
        col.Controls.Add(Wrap(_title, 400));
        col.Controls.Add(Pair((Lang.T("Date"), Wrap(_date, 140)), (Lang.T("Time"), Wrap(_time, 86)), (Lang.T("Length"), _length)));
        col.Controls.Add(_allDay);
        col.Controls.Add(Caption(Lang.T("Location")));
        col.Controls.Add(Wrap(_location, 400));
        col.Controls.Add(Caption(Lang.T("Description")));
        col.Controls.Add(Wrap(_details, 400, 84));
        col.Controls.Add(Pair((Lang.T("Reminder"), _remind), (Lang.T("Repeat"), _repeat)));
        col.Controls.Add(_error);

        var save = Flat(Lang.T("Continue to Google Calendar"), true);
        var cancel = Flat(Lang.T("Cancel"), false);
        cancel.DialogResult = DialogResult.Cancel;
        save.Click += (_, _) => Submit();
        var buttons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 8, 0, 0) };
        buttons.Controls.AddRange(new Control[] { save, cancel });
        col.Controls.Add(buttons);
        Controls.Add(col);
        AcceptButton = save; CancelButton = cancel;
    }

    public bool Added { get; private set; }

    private void Submit()
    {
        string title = _title.Text.Trim();
        if (title.Length == 0) { _error.Text = _task ? Lang.T("The task needs a name") : Lang.T("The event needs a name"); _title.Focus(); return; }
        if (!DateTime.TryParseExact(_date.Text.Trim(), new[] { "d/M/yyyy", "d/M/yy", "d.M.yyyy", "d.M.yy" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        { _error.Text = Lang.T("Write the date like 17/11/2026"); _date.Focus(); return; }
        var time = TimeSpan.Zero;
        if (!_allDay.Checked && !TimeSpan.TryParseExact(_time.Text.Trim(), new[] { @"h\:mm", @"hh\:mm" }, CultureInfo.InvariantCulture, out time))
        { _error.Text = Lang.T("Write the time like 14:30"); _time.Focus(); return; }

        DateTime start = day.Date + time;
        if (_task)
        {
            TasksWidget.Store.Add(start, title, _course.Text.Trim());
            Added = true;
            Close();
            return;
        }
        DateTime end = _allDay.Checked ? start.AddDays(1) : start.AddMinutes(LengthMinutes[_length.SelectedIndex]);
        string fmt = _allDay.Checked ? "yyyyMMdd" : "yyyyMMdd'T'HHmmss";
        string details = _details.Text.Trim(), location = _location.Text.Trim();
        int remind = RemindMinutes[_remind.SelectedIndex];
        var url = "https://calendar.google.com/calendar/render?action=TEMPLATE"
            + "&text=" + Uri.EscapeDataString(title)
            + "&dates=" + start.ToString(fmt, CultureInfo.InvariantCulture) + "/" + end.ToString(fmt, CultureInfo.InvariantCulture)
            + (TimeZoneInfo.TryConvertWindowsIdToIanaId(TimeZoneInfo.Local.Id, out string? zone) ? "&ctz=" + Uri.EscapeDataString(zone) : "")
            + (details.Length > 0 ? "&details=" + Uri.EscapeDataString(details) : "")
            + (location.Length > 0 ? "&location=" + Uri.EscapeDataString(location) : "")
            + (_repeat.SelectedIndex > 0 ? "&recur=" + Uri.EscapeDataString("RRULE:FREQ=" + Rules[_repeat.SelectedIndex]) : "");

        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { Log.Write("event: " + ex.Message); }
        if (remind >= 0) Reminders.Add(start.AddMinutes(-remind), title, start);
        Close();
    }
}

