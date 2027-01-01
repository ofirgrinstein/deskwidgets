using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace DeskWidgets;

/// <summary>The questions a widget asks about itself (<see cref="Widget.Fields"/>).</summary>
internal sealed class WidgetDialog : DarkForm
{
    private readonly List<(string Key, Func<string> Read)> _answers = new();

    /// <summary>Set when the user pressed Done.</summary>
    public Dictionary<string, string>? Answers { get; private set; }

    public WidgetDialog(Color accent, Widget widget, Dictionary<string, string> values) : base(accent)
    {
        Text = widget.Name;
        var col = Stack();
        col.Padding = new Padding(26, 18, 26, 22);
        col.Controls.Add(Title(widget.Name));
        foreach (var f in widget.Fields)
        {
            var caption = Caption(f.Label);
            caption.Margin = new Padding(2, 10, 0, 4);
            col.Controls.Add(caption);
            string value = values.TryGetValue(f.Key, out var v) ? v : f.Default;
            col.Controls.Add(Make(f, value));
        }

        var done = Flat(Lang.T("Done"), true);
        done.Click += (_, _) => { Answers = _answers.ToDictionary(a => a.Key, a => a.Read()); DialogResult = DialogResult.OK; };
        var cancel = Flat(Lang.T("Cancel"), false);
        cancel.DialogResult = DialogResult.Cancel;
        var buttons = Side();
        buttons.Margin = new Padding(0, 18, 0, 0);
        buttons.Controls.Add(done); buttons.Controls.Add(cancel);
        col.Controls.Add(buttons);
        Controls.Add(col);
        CancelButton = cancel;
        if (!widget.Fields.Any(f => f.Kind == FieldKind.Lines)) AcceptButton = done;
    }

    private Control Make(Field f, string value)
    {
        switch (f.Kind)
        {
            case FieldKind.Date:
                var date = new DateTimePicker { Width = 420, Format = DateTimePickerFormat.Long, RightToLeftLayout = Lang.Rtl, Font = new Font(Lang.Face("Segoe UI"), 12f) };
                date.Value = DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d >= date.MinDate && d <= date.MaxDate ? d : DateTime.Today.AddDays(30);
                _answers.Add((f.Key, () => date.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
                return date;

            case FieldKind.Choices:
                var chosen = value.Split('\n');
                var list = new CheckedListBox { Width = 420, Height = 300, BackColor = Field, ForeColor = Fg, BorderStyle = BorderStyle.None, CheckOnClick = true, IntegralHeight = false, Font = new Font(Lang.Face("Segoe UI"), 12f) };
                foreach (var c in f.Choices!) list.Items.Add(Lang.T(c), chosen.Contains(c));
                _answers.Add((f.Key, () => string.Join('\n', list.CheckedIndices.Cast<int>().Select(i => f.Choices[i]))));
                return list;

            case FieldKind.Picture:
                string file = value;
                var row = Side();
                var name = new Label { AutoSize = false, Width = 280, Height = 42, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, ForeColor = Dim, Text = file.Length > 0 ? System.IO.Path.GetFileName(file) : Lang.T("No picture yet") };
                var browse = Flat(Lang.T("Choose…"), false);
                browse.Click += (_, _) =>
                {
                    using var open = new OpenFileDialog { Filter = Lang.T("Picture") + "|*.jpg;*.jpeg;*.png;*.bmp;*.gif" };
                    if (open.ShowDialog(this) == DialogResult.OK) { file = open.FileName; name.Text = System.IO.Path.GetFileName(file); }
                };
                row.Controls.Add(browse); row.Controls.Add(name);
                _answers.Add((f.Key, () => file));
                return row;

            default:
                bool lines = f.Kind == FieldKind.Lines;
                var box = new TextBox
                {
                    Width = 420, Multiline = lines, AcceptsReturn = lines, BackColor = Field, ForeColor = Fg, BorderStyle = BorderStyle.FixedSingle, MaxLength = lines ? 2000 : 80,
                    Font = new Font(Lang.Face("Segoe UI"), 12f), PlaceholderText = f.Hint, Text = value.Replace("\n", Environment.NewLine),
                };
                if (lines) { box.Height = 150; box.ScrollBars = ScrollBars.Vertical; }
                _answers.Add((f.Key, () => box.Text.Replace("\r", "").Trim()));
                return box;
        }
    }
}
