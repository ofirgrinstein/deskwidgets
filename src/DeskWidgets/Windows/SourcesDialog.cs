using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace DeskWidgets;

/// <summary>Connects services by link. No passwords and no sign-in: links are kept in sources.json on this computer.</summary>
internal sealed class SourcesDialog : DarkForm
{
    private sealed record Kind(string Type, string Label, string Help) { public override string ToString() => Label; }

    private readonly List<SourceConfig> _sources;
    private readonly ListBox _list;
    private readonly ComboBox _kind = new() { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Field, ForeColor = Fg, Width = 520, Margin = new Padding(0, 6, 0, 6) };
    private readonly TextBox _name = Input(), _link = Input();
    private readonly Label _help = new() { ForeColor = Dim, AutoSize = true, MaximumSize = new Size(520, 0), Font = new Font(Lang.Face("Segoe UI"), 10f), Margin = new Padding(2, 0, 0, 12) };
    private readonly Label _error = new() { AutoSize = true, MaximumSize = new Size(520, 0), ForeColor = Color.FromArgb(0xF2, 0x8B, 0x82) };

    private static TextBox Input() => new() { BorderStyle = BorderStyle.FixedSingle, BackColor = Field, ForeColor = Fg, Width = 520, Margin = new Padding(0, 6, 0, 12) };

    /// <param name="demo">Made-up services for a picture, instead of the saved ones.</param>
    /// <param name="type">The service that is chosen when it opens.</param>
    public SourcesDialog(Color accent, List<SourceConfig>? demo = null, string? type = null) : base(accent)
    {
        _sources = demo ?? SourceList.Load();
        Text = Lang.T("Connect services");
        var root = Stack();
        root.Padding = new Padding(26, 18, 26, 22);
        root.Controls.Add(Title(Text));
        root.Controls.Add(new Label { Text = Lang.T("A private link works like a password. It is saved only on this computer, so do not share it."), AutoSize = true, MaximumSize = new Size(520, 0), ForeColor = Dim, Font = new Font(Lang.Face("Segoe UI"), 10f), Margin = new Padding(2, 0, 0, 14) });

        _list = DarkList(520, 120);
        root.Controls.Add(Caption(Lang.T("Connected")));
        root.Controls.Add(_list);
        var remove = Flat(Lang.T("Remove selected"), false);
        remove.Margin = new Padding(0, 0, 0, 18);
        remove.Click += (_, _) => { if (_list.SelectedIndex >= 0) { _sources.RemoveAt(_list.SelectedIndex); Save(); } };
        root.Controls.Add(remove);

        _kind.Items.AddRange(new object[] { new Kind("calendar", Lang.T("Calendar: Google, Outlook or Apple"), Lang.T("In Google Calendar: Settings > your calendar > \"Secret address in iCal format\". Shown in the calendar widget.")) });
        foreach (var t in TaskSource.Types) _kind.Items.Add(new Kind(t.Type, Lang.T(t.Label), Lang.T(t.Help)));
        _kind.SelectedIndexChanged += (_, _) => _help.Text = ((Kind)_kind.SelectedItem!).Help;
        _kind.SelectedIndex = Math.Max(0, type == null ? 1 : _kind.Items.Cast<Kind>().ToList().FindIndex(k => k.Type == type));
        _link.RightToLeft = RightToLeft.No;
        root.Controls.Add(Caption(Lang.T("Service")));
        root.Controls.Add(_kind);
        root.Controls.Add(_help);
        root.Controls.Add(Caption(Lang.T("Name")));
        root.Controls.Add(_name);
        root.Controls.Add(Caption(Lang.T("Link or file path")));
        root.Controls.Add(_link);
        root.Controls.Add(_error);

        var add = Flat(Lang.T("Connect"), true);
        var close = Flat(Lang.T("Close"), false);
        add.Click += (_, _) => Add();
        close.Click += (_, _) => Close();
        var bottom = Side();
        bottom.Margin = new Padding(0, 8, 0, 0);
        bottom.Controls.AddRange(new Control[] { add, close });
        root.Controls.Add(bottom);
        Controls.Add(root);
        AcceptButton = add; CancelButton = close;
        ShowList();
    }

    /// <summary>Draws the window to a file, with made-up services.</summary>
    public static void SavePicture(string path, string language, Color accent)
    {
        Lang.Set(language);
        bool he = Lang.Code == "he";
        using var window = new SourcesDialog(accent, new()
        {
            new() { Type = "moodle", Name = he ? "האוניברסיטה שלי" : "My university" },
            new() { Type = "calendar", Name = he ? "יומן אישי" : "Personal calendar" },
        }) { StartPosition = FormStartPosition.Manual, Location = new Point(-4000, 0), ShowInTaskbar = false };
        window._name.Text = he ? "הקורס השני" : "Second degree";
        window._link.Text = "https://moodle.example.edu/calendar/export_execute.php?...";
        window.Show();
        Application.DoEvents();
        using var picture = new Bitmap(window.ClientSize.Width, window.ClientSize.Height);
        window.Controls[0].DrawToBitmap(picture, window.Controls[0].Bounds);
        picture.Save(path, System.Drawing.Imaging.ImageFormat.Png);
    }

    private void ShowList()
    {
        _list.Items.Clear();
        foreach (var s in _sources) _list.Items.Add(s.Name + "  ·  " + (_kind.Items.Cast<Kind>().FirstOrDefault(k => k.Type == s.Type)?.Label ?? s.Type)); // Never the link.
    }

    private void Add()
    {
        var kind = (Kind)_kind.SelectedItem!;
        string link = _link.Text.Trim(), name = _name.Text.Trim();
        if (name.Length == 0) name = kind.Type == "ics" || kind.Type == "file" || kind.Type == "calendar" ? kind.Label : Lang.T(kind.Label);
        if (kind.Type == "file" ? !File.Exists(Environment.ExpandEnvironmentVariables(link.Trim('"')))
            : !(Uri.TryCreate(link, UriKind.Absolute, out var u) && u.Scheme is "https" or "webcal"))
        { _error.Text = Lang.T(kind.Type == "file" ? "The file was not found" : "The link must start with https:// or webcal://"); _link.Focus(); return; }
        // The name tells saved lists apart.
        string unique = name;
        for (int i = 2; _sources.Exists(s => s.Type == kind.Type && s.Name == unique); i++) unique = name + " " + i;
        _sources.Add(new SourceConfig { Type = kind.Type, Name = unique, Url = link });
        if (Save()) { _name.Clear(); _link.Clear(); }
    }

    private bool Save()
    {
        _error.Text = "";
        try { SourceList.Save(_sources); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _error.Text = ex.Message; return false; }
        ShowList();
        return true;
    }
}
