using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace DeskWidgets;

/// <summary>
/// The answers of the first-run window: how many screens there are and which widgets go on each. Starts from a
/// recommendation, or from the layout that already exists.
/// </summary>
internal sealed class SetupPlan
{
    public const int Most = 3;
    /// <summary>Text smaller than this share of its normal size counts as crowded.</summary>
    private const float Comfortable = 0.9f, Crowded = 0.6f;
    private static readonly SizeF Common = new(1920, 1032);

    /// <summary>What the window offers, in the order in which it is laid out. Widgets that need settings are added later, while arranging.</summary>
    public static readonly string[] Offered =
        { "clock", "weather", "calendar", "tasks", "news", "ai", "currency", "notes", "system", "tools", "analog", "world", "habits", "progress", "pomodoro", "quote" };

    /// <summary>By number of screens, most useful first. The first screen is the largest.</summary>
    private static readonly string[][][] Suggested =
    {
        new[] { new[] { "clock", "calendar", "weather", "tasks", "quote", "notes", "system", "currency" } },
        new[] { new[] { "clock", "calendar", "weather", "tasks", "quote" }, new[] { "news", "notes", "system", "currency", "tools", "ai" } },
        new[] { new[] { "clock", "calendar", "weather", "tasks", "quote" }, new[] { "news", "notes", "system", "currency", "tools" }, new[] { "analog", "world", "habits", "pomodoro", "progress" } },
    };

    private readonly List<SizeF> _screens;
    private readonly List<ScreenLayout>? _existing;
    private readonly Func<string, Shape?> _shapeOf;
    private readonly List<string>[] _picks = Enumerable.Range(0, Most).Select(_ => new List<string>()).ToArray();
    private bool _own;

    public int Count { get; private set; }
    /// <summary>Screens that are connected now, up to the number the window can ask about.</summary>
    public int Connected { get; }

    /// <param name="screens">Usable size of each connected screen in units, largest first.</param>
    /// <param name="existing">The saved layout, or null on a first run.</param>
    public SetupPlan(List<SizeF> screens, List<ScreenLayout>? existing, Func<string, Shape?> shapeOf)
    {
        _screens = screens; _existing = existing; _shapeOf = shapeOf;
        Connected = Count = Math.Clamp(screens.Count, 1, Most);
        if (existing != null && existing.Exists(s => s.Items.Count > 0))
        {
            _own = true;
            for (int i = 0; i < Math.Min(Most, existing.Count); i++) _picks[i].AddRange(existing[i].Items.Select(p => p.Id).Where(Offered.Contains));
        }
        else Suggest();
    }

    public SizeF SizeOf(int screen) => screen < _screens.Count ? _screens[screen] : Common;
    public IReadOnlyList<string> On(int screen) => _picks[screen];

    /// <summary>The recommendation follows the number of screens until the user makes a choice.</summary>
    public void SetCount(int count)
    {
        Count = Math.Clamp(count, 1, Most);
        if (!_own) Suggest();
    }

    /// <summary>Forgets the choices and goes back to the recommendation.</summary>
    public void Suggest()
    {
        _own = false;
        for (int i = 0; i < Most; i++)
        {
            _picks[i].Clear();
            if (i < Count) _picks[i].AddRange(InOrder(Suggested[Count - 1][i].Take(Recommended(i))));
        }
    }

    /// <summary>The screen that shows this widget, or -1.</summary>
    public int ScreenOf(string id) => Array.FindIndex(_picks, 0, Count, p => p.Contains(id));

    /// <summary>Adds a widget to a screen, moves it there from another one, or takes it off.</summary>
    public void Toggle(int screen, string id)
    {
        _own = true;
        bool here = _picks[screen].Contains(id);
        foreach (var p in _picks) p.Remove(id);
        if (here) return;
        _picks[screen].Add(id);
        var order = InOrder(_picks[screen]);
        _picks[screen].Clear();
        _picks[screen].AddRange(order);
    }

    private static List<string> InOrder(IEnumerable<string> ids) => ids.OrderBy(id => Array.IndexOf(Offered, id)).ToList();

    /// <summary>How many widgets keep their text at a comfortable size on this screen, tried with the real arranger.</summary>
    public int Recommended(int screen)
    {
        var ids = Suggested[Count - 1][screen];
        int best = Math.Min(3, ids.Length);
        for (int n = best + 1; n <= ids.Length; n++) if (TextSize(screen, InOrder(ids.Take(n))) >= Comfortable) best = n;
        return best;
    }

    public bool IsCrowded(int screen) => _picks[screen].Count > 0 && TextSize(screen, _picks[screen]) < Crowded;

    private float TextSize(int screen, IEnumerable<string> ids)
    {
        var layout = new ScreenLayout(ids.ToArray());
        var spots = Arranger.Place(layout, _shapeOf, SizeOf(screen), 120, 1, false);
        return spots.Where(s => _shapeOf(s.Id) is { Strip: false }).Select(s => s.Scale).DefaultIfEmpty(1).Min();
    }

    /// <summary>True when saving would place again a screen that the user arranged by hand.</summary>
    public bool Rearranges(int screen) => Before(screen) is { Auto: false } old && _picks[screen].Exists(id => !old.Items.Exists(p => p.Id == id));

    private ScreenLayout? Before(int screen) => _existing != null && screen < _existing.Count ? _existing[screen] : null;

    /// <summary>
    /// The layout to save. What the window does not offer, such as pictures and cards, stays where it was. A screen
    /// arranged by hand keeps its places unless a widget was added to it.
    /// </summary>
    public List<ScreenLayout> Result()
    {
        var result = new List<ScreenLayout>();
        for (int i = 0; i < Count; i++)
        {
            var layout = Before(i)?.Clone() ?? new ScreenLayout();
            if (Rearranges(i)) layout.Auto = true;
            layout.Items.RemoveAll(p => Offered.Contains(p.Id) && !_picks[i].Contains(p.Id));
            foreach (string id in _picks[i]) if (!layout.Items.Exists(p => p.Id == id)) layout.Items.Add(new Placement(id));
            result.Add(layout);
        }
        // The window asks about three screens. A fourth one keeps what it had.
        if (Count == Most && _existing != null)
            foreach (var extra in _existing.Skip(Most))
            {
                var layout = extra.Clone();
                layout.Items.RemoveAll(p => ScreenOf(p.Id) >= 0);
                result.Add(layout);
            }
        return result;
    }
}
