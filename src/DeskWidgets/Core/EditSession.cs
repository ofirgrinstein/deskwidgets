using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace DeskWidgets;

/// <summary>A widget while screens are being arranged. Rect is where it belongs, Shown is where it is drawn on its way there.</summary>
internal sealed class EditItem
{
    public required Widget Widget;
    public RectangleF Rect, Shown;
    public float Scale = 1;
}

internal sealed class EditScreen
{
    public SizeF Size;
    /// <summary>Desktop icons, in units.</summary>
    public List<RectangleF> Icons = new();
    public float IconSpace, IconSpaceRight, Zoom = 1;
    public bool Auto = true;
    public List<EditItem> Items = new();
}

/// <summary>
/// The screens as they are being arranged. Nothing is written until the user saves. Holds no windows and draws
/// nothing, so all of it can be tested.
/// </summary>
internal sealed class EditSession
{
    private sealed record State(List<(bool Auto, List<(Widget Widget, RectangleF Rect, float Scale)> Items)> Screens, object Settings, object? Extra);

    private readonly Func<string, Widget?> _find;
    private readonly List<State> _undo = new();
    private readonly List<ScreenLayout> _away;
    /// <summary>Choices outside the layout, such as language and background, that undo brings back too.</summary>
    public Func<object?> ReadExtra = () => null;
    public Action<object?> WriteExtra = _ => { };
    public readonly List<EditScreen> Screens;

    /// <param name="layouts">The saved layout, which may have more screens than are connected now.</param>
    public EditSession(List<EditScreen> screens, List<ScreenLayout> layouts, Func<string, Widget?> find)
    {
        Screens = screens; _find = find;
        // Widgets of a disconnected screen that did not join the last one keep waiting for it.
        _away = screens.Count > 0 && screens.Count - 1 < layouts.Count && !layouts[screens.Count - 1].Auto ? layouts.Skip(screens.Count).ToList() : new();
        var shown = Layout.ForMonitors(layouts, screens.Count);
        for (int i = 0; i < screens.Count; i++)
        {
            var s = screens[i];
            s.Auto = shown[i].Auto;
            foreach (var spot in Arranger.Place(shown[i], ShapeOf, s.Size, s.IconSpace, s.Zoom, Lang.Rtl, s.IconSpaceRight))
                s.Items.Add(new EditItem { Widget = _find(spot.Id)!, Rect = spot.Rect, Shown = spot.Rect, Scale = spot.Scale });
            // The strip is placed last, but the saved order is the user's.
            s.Items = s.Items.OrderBy(i2 => shown[i].Items.FindIndex(p => p.Id == i2.Widget.Id)).ToList();
        }
    }

    private Shape? ShapeOf(string id) => _find(id) is { } w ? WidgetCatalog.ShapeOf(w) : null;

    public bool Changed => _undo.Count > 0;
    public bool Has(string id) => Screens.Exists(s => s.Items.Exists(i => i.Widget.Id == id));
    public EditScreen? ScreenOf(EditItem item) => Screens.Find(s => s.Items.Contains(item));

    /// <summary>Call before a change, so that it can be undone.</summary>
    public void Remember()
    {
        _undo.Add(new State(Screens.ConvertAll(s => (s.Auto, s.Items.ConvertAll(i => (i.Widget, i.Rect, i.Scale)))), WidgetSettings.Snapshot(), ReadExtra()));
        if (_undo.Count > 100) _undo.RemoveAt(1); // The first one stays: it says that something changed.
    }

    /// <summary>Drops the last remembered state after a change that did not happen.</summary>
    public void Forget() => _undo.RemoveAt(_undo.Count - 1);

    public void Undo()
    {
        if (_undo.Count == 0) return;
        var state = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        var now = Screens.SelectMany(s => s.Items).ToDictionary(i => i.Widget.Id);
        for (int i = 0; i < Screens.Count; i++)
        {
            Screens[i].Auto = state.Screens[i].Auto;
            Screens[i].Items = state.Screens[i].Items.ConvertAll(o =>
            {
                if (!now.TryGetValue(o.Widget.Id, out var item)) item = new EditItem { Widget = o.Widget, Shown = o.Rect };
                item.Rect = o.Rect; item.Scale = o.Scale;
                return item;
            });
        }
        WidgetSettings.Restore(state.Settings);
        WriteExtra(state.Extra);
    }

    /// <summary>Places the widgets of an automatic screen again, for example after one left it.</summary>
    public void Balance(EditScreen s)
    {
        if (s.Items.Count == 0) s.Auto = true;
        if (!s.Auto) return;
        var layout = new ScreenLayout(s.Items.Select(i => i.Widget.Id).ToArray());
        foreach (var spot in Arranger.Place(layout, ShapeOf, s.Size, s.IconSpace, s.Zoom, Lang.Rtl, s.IconSpaceRight))
        {
            var item = s.Items.Find(i => i.Widget.Id == spot.Id)!;
            item.Rect = spot.Rect; item.Scale = spot.Scale;
        }
    }

    /// <summary>Lets the app arrange a screen again, in the order in which the user placed the widgets.</summary>
    public void Tidy(EditScreen s)
    {
        var order = Arranger.ReadingOrder(s.Items.Select(i => new Spot(i.Widget.Id, i.Rect, i.Scale)), Lang.Rtl);
        s.Items = s.Items.OrderBy(i => order.IndexOf(i.Widget.Id)).ToList();
        s.Auto = true;
        Balance(s);
    }

    /// <summary>
    /// Puts an item on a screen at the wanted place, moving others when needed. The others start from the given places,
    /// so they return when the item moves on. False when there is no room.
    /// </summary>
    public bool Put(EditScreen s, EditItem item, RectangleF want, IReadOnlyDictionary<EditItem, RectangleF> from)
    {
        var others = s.Items.FindAll(i => i != item);
        var room = Arranger.MakeRoom(want, others.ConvertAll(o => from.TryGetValue(o, out var r) ? r : o.Rect), s.Icons, s.Size);
        for (int i = 0; i < others.Count; i++) others[i].Rect = room?.Others[i] ?? (from.TryGetValue(others[i], out var r) ? r : others[i].Rect);
        if (room is not { } found) return false;
        item.Rect = found.Place;
        if (!s.Items.Contains(item)) s.Items.Add(item);
        s.Auto = false;
        return true;
    }

    public void Remove(EditItem item)
    {
        if (ScreenOf(item) is not { } s) return;
        s.Items.Remove(item);
        Balance(s);
    }

    /// <summary>Adds a widget where there is room, smaller when it has to be. Null when the screen is full.</summary>
    public EditItem? Add(Widget widget, EditScreen s)
    {
        var item = new EditItem { Widget = widget };
        if (s.Auto)
        {
            s.Items.Add(item);
            Balance(s);
            item.Shown = Shrunk(item.Rect);
            return item;
        }
        var taken = s.Icons.Concat(s.Items.Select(i => i.Rect)).ToList();
        for (float scale = 1; scale >= 0.55f; scale -= 0.1f)
        {
            var size = new SizeF(widget.Width * scale, widget.Height * scale);
            if (Arranger.NearestFree(new RectangleF((s.Size.Width - size.Width) / 2, (s.Size.Height - size.Height) / 2, size.Width, size.Height), taken, s.Size) is not { } free) continue;
            item.Rect = free; item.Scale = scale; item.Shown = Shrunk(free);
            s.Items.Add(item);
            return item;
        }
        return null;
    }

    private static RectangleF Shrunk(RectangleF r) => new(r.X + r.Width * 0.1f, r.Y + r.Height * 0.1f, r.Width * 0.8f, r.Height * 0.8f);

    /// <summary>After its settings changed, a widget may be taller or shorter.</summary>
    public void Refit(EditItem item)
    {
        if (ScreenOf(item) is not { } s) return;
        if (s.Auto) { Balance(s); return; }
        var want = item.Rect with { Height = item.Widget.Height * item.Scale };
        Put(s, item, want, new Dictionary<EditItem, RectangleF>());
    }

    /// <summary>What to save.</summary>
    public List<ScreenLayout> Result()
    {
        var result = Screens.ConvertAll(s => new ScreenLayout
        {
            Auto = s.Auto, Size = s.Size,
            Items = s.Items.ConvertAll(i => s.Auto ? new Placement(i.Widget.Id) : new Placement(i.Widget.Id, i.Scale, i.Rect.X, i.Rect.Y, i.Rect.Width)),
        });
        foreach (var away in _away) { var kept = away.Clone(); kept.Items.RemoveAll(p => Has(p.Id)); result.Add(kept); }
        return result;
    }
}
