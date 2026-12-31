using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace DeskWidgets;

/// <summary>
/// One list per screen and one for hidden widgets. Widgets are dragged inside and between the lists, or moved with the
/// buttons and Alt+arrows. Nothing changes on the wallpaper until Save.
/// </summary>
internal sealed class ArrangeDialog : DarkForm
{
    private sealed record Item(string Id, string Name) { public override string ToString() => Name; }

    private readonly List<ListBox> _lists = new();
    private readonly Label _error = new() { AutoSize = true, ForeColor = Color.FromArgb(0xF2, 0x8B, 0x82) };
    private ListBox _active;
    private Point _pressed;
    private int _pressedIndex = -1;
    private Item? _dragged;

    private ListBox HiddenList => _lists[^1];

    public ArrangeDialog(Color accent, IReadOnlyList<Widget> all, List<List<string>> screens, int monitors) : base(accent)
    {
        Text = Lang.T("Arrange widgets");
        var root = Stack();
        root.Padding = new Padding(26, 18, 26, 22);
        root.Controls.Add(Title(Text));
        root.Controls.Add(new Label { Text = Lang.T("Drag widgets to change their order or screen. The first one is where reading starts."), AutoSize = true, ForeColor = Dim, Font = new Font("Segoe UI", 10f), Margin = new Padding(2, 0, 0, 14) });

        int count = Math.Min(DeskWidgets.Layout.MaxScreens, Math.Max(2, Math.Max(monitors, screens.Count)));
        var columns = Side();
        for (int i = 0; i <= count; i++)
        {
            var cell = Stack();
            string title = i == count ? Lang.T("Hidden") : i == 0 ? Lang.T("Main screen") : Lang.T("Screen {0}", i + 1);
            if (i < count && i >= monitors) title += "  " + Lang.T("(not connected)");
            cell.Controls.Add(Caption(title));
            var list = DarkList(220, 330);
            list.AllowDrop = true;
            list.AccessibleName = title;
            Wire(list);
            _lists.Add(list);
            cell.Controls.Add(list);
            columns.Controls.Add(cell);
        }
        _active = _lists[0];
        root.Controls.Add(columns);
        Fill(all, screens);

        var move = Side();
        foreach (var (label, act) in new (string, Action)[] { (Lang.T("Up"), () => Shift(-1)), (Lang.T("Down"), () => Shift(1)), (Lang.T("Next list"), () => MoveToList(1)), (Lang.T("Hide"), Hide_), (Lang.T("Default order"), () => Fill(all, DeskWidgets.Layout.Default.Select(s => s.ToList()).ToList())) })
        {
            var b = Flat(label, false);
            b.Click += (_, _) => act();
            move.Controls.Add(b);
        }
        root.Controls.Add(move);
        root.Controls.Add(_error);

        var save = Flat(Lang.T("Save"), true);
        var cancel = Flat(Lang.T("Cancel"), false);
        save.Click += (_, _) => Save();
        cancel.Click += (_, _) => Close();
        var bottom = Side();
        bottom.Margin = new Padding(0, 16, 0, 0);
        bottom.Controls.AddRange(new Control[] { save, cancel });
        root.Controls.Add(bottom);
        Controls.Add(root);
        AcceptButton = save; CancelButton = cancel;
    }

    private void Fill(IReadOnlyList<Widget> all, List<List<string>> screens)
    {
        foreach (var l in _lists) l.Items.Clear();
        var used = new HashSet<string>();
        for (int i = 0; i < screens.Count && i < _lists.Count - 1; i++)
            foreach (var id in screens[i])
                if (all.FirstOrDefault(w => w.Id == id) is { } w && used.Add(id)) _lists[i].Items.Add(new Item(id, w.Name));
        foreach (var w in all) if (used.Add(w.Id)) HiddenList.Items.Add(new Item(w.Id, w.Name));
    }

    private void Wire(ListBox list)
    {
        list.Enter += (_, _) => Activate(list);
        list.MouseDown += (_, e) => { Activate(list); _pressed = e.Location; _pressedIndex = list.IndexFromPoint(e.Location); };
        list.MouseMove += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || _pressedIndex < 0 || _pressedIndex >= list.Items.Count) return;
            var slack = SystemInformation.DragSize;
            if (Math.Abs(e.X - _pressed.X) < slack.Width && Math.Abs(e.Y - _pressed.Y) < slack.Height) return;
            int index = _pressedIndex;
            _pressedIndex = -1;
            // Only text travels through the drag: the item itself stays in this window, so nothing needs serializing.
            _dragged = (Item)list.Items[index];
            try { list.DoDragDrop(_dragged.Id, DragDropEffects.Move); } finally { _dragged = null; }
        };
        list.DragOver += (_, e) => e.Effect = _dragged != null ? DragDropEffects.Move : DragDropEffects.None;
        list.DragDrop += (_, e) =>
        {
            if (_dragged is not { } item) return;
            int at = list.IndexFromPoint(list.PointToClient(new Point(e.X, e.Y)));
            Place(item, list, at < 0 ? list.Items.Count : at);
        };
        list.KeyDown += (_, e) =>
        {
            if (!e.Alt) return;
            if (e.KeyCode == Keys.Up) Shift(-1);
            else if (e.KeyCode == Keys.Down) Shift(1);
            else if (e.KeyCode is Keys.Left or Keys.Right) MoveToList((e.KeyCode == Keys.Right) != Lang.Rtl ? 1 : -1);
            else return;
            e.Handled = e.SuppressKeyPress = true;
        };
    }

    private void Activate(ListBox list)
    {
        _active = list;
        foreach (var other in _lists) if (other != list) other.ClearSelected();
    }

    /// <summary>Moves an item to a position counted before the move.</summary>
    private void Place(Item item, ListBox target, int index)
    {
        var from = _lists.Find(l => l.Items.Contains(item));
        if (from == null) return;
        int old = from.Items.IndexOf(item);
        from.Items.RemoveAt(old);
        index = Math.Clamp(index, 0, target.Items.Count);
        target.Items.Insert(index, item);
        target.Focus();
        Activate(target);
        target.SelectedIndex = index;
    }

    private void Shift(int by)
    {
        if (_active.SelectedItem is Item item && _active.SelectedIndex + by >= 0 && _active.SelectedIndex + by < _active.Items.Count) Place(item, _active, _active.SelectedIndex + by);
    }

    private void MoveToList(int by)
    {
        if (_active.SelectedItem is not Item item) return;
        var target = _lists[(_lists.IndexOf(_active) + by + _lists.Count) % _lists.Count];
        Place(item, target, target.Items.Count);
    }

    private void Hide_() { if (_active.SelectedItem is Item item && _active != HiddenList) Place(item, HiddenList, HiddenList.Items.Count); }

    private void Save()
    {
        try { DeskWidgets.Layout.Save(_lists.Take(_lists.Count - 1).Select(l => l.Items.Cast<Item>().Select(i => i.Id).ToList()).ToList()); Close(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _error.Text = ex.Message; }
    }
}
