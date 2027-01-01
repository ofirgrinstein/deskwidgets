using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace DeskWidgets;

/// <summary>
/// Arranging on the desktop itself. Each monitor is covered by an <see cref="EditWindow"/> that looks like the desktop
/// and shows the real widgets. The windows and the animation timer exist only until the user saves or cancels.
/// </summary>
internal sealed class Editor : IDisposable
{
    private readonly List<Widget> _all;
    private readonly IHost _host;
    private readonly Action<List<ScreenLayout>?, (string, string)[]> _finish;
    private readonly Action<List<Widget>> _need;
    private readonly List<EditWindow> _windows = new();
    private readonly System.Windows.Forms.Timer _clock = new() { Interval = 15 };
    private long _last;
    private bool _closing, _busy;

    public readonly EditSession Session;
    public readonly List<GalleryCard> Gallery = new();
    public Config Config => _host.Config;
    private readonly string _firstLanguage = Lang.Code;
    private readonly (string Id, string File) _firstBackground;
    public EditItem? Selected;
    public bool Asking, GalleryOpen, BackgroundsOpen;
    public string? Message;
    /// <summary>The controls appear softly over a desktop that does not move.</summary>
    public float Fade;

    // ---- the item under the mouse button ---------------------------------------------------------------------------
    public EditItem? Moving;
    public bool Resizing, NoRoom;
    /// <summary>Where the item lands if it is dropped now.</summary>
    public EditWindow? LandingOn;
    public readonly List<Arranger.Guide> Guides = new();
    private readonly Dictionary<EditItem, RectangleF> _from = new();
    private readonly Dictionary<EditScreen, bool> _autoBefore = new();
    private SizeF _grip;
    private EditScreen? _home;
    private int _homeIndex;
    private float _scaleBefore;
    private bool _isNew;

    /// <param name="finish">Gets the layout to save, or null when nothing changed or the user cancelled, and the changed values for config.json.</param>
    /// <param name="need">Told which widgets are on screen, so that a new one gets its data.</param>
    public Editor(IHost host, List<Widget> all, List<Native.Monitor> monitors, List<ScreenLayout> layouts, Action<List<ScreenLayout>?, (string, string)[]> finish, Action<List<Widget>> need, bool show = true)
    {
        _host = host; _finish = finish; _need = need;
        _all = new(all);
        _firstBackground = (host.Config.Background, host.Config.BackgroundFile);
        var screens = new List<EditScreen>();
        for (int i = 0; i < monitors.Count; i++) screens.Add(ScreenFor(monitors[i], show ? Zoom.Get(i) : 1, host.Config, show));
        Session = new EditSession(screens, layouts, id => _all.Find(w => w.Id == id))
        {
            ReadExtra = () => (Lang.Code, Config.Background, Config.BackgroundFile),
            WriteExtra = o => { var (language, id, file) = ((string, string, string))o!; Lang.Set(language); Config.UseBackground(id, file); },
        };
        for (int i = 0; i < monitors.Count; i++) _windows.Add(new EditWindow(this, screens[i], monitors[i], i == 0));
        _clock.Tick += (_, _) => Step();
        if (!show) { Fade = 1; return; }
        foreach (var w in Enumerable.Reverse(_windows)) w.Show();
        _windows[0].Activate();
        Animate();
        Urging = !System.IO.File.Exists(SavedOncePath);
        if (!Urging || !SystemInformation.UIEffectsEnabled) return;
        _pulseFrom = Environment.TickCount64;
        _pulse.Tick += (_, _) => { if (!GalleryOpen && Moving == null) _windows[0].InvalidateBar(); };
        _pulse.Start();
    }

    public static EditScreen ScreenFor(Native.Monitor m, float zoom, Config cfg, bool readIcons = true)
    {
        var icons = readIcons ? Native.Icons(m) : new() { new Rectangle(0, 0, (int)(90 * m.Scale), 1) };
        float x = m.Work.X - m.Bounds.X, y = m.Work.Y - m.Bounds.Y;
        var size = new SizeF(m.Work.Width / m.Scale, m.Work.Height / m.Scale);
        var cells = (icons ?? new()).ConvertAll(i => new RectangleF((i.X - x) / m.Scale, (i.Y - y) / m.Scale, i.Width / m.Scale, i.Height / m.Scale));
        var room = icons == null ? (Left: cfg.IconMargin, Right: 0) : Arranger.IconRoom(cells, size.Width);
        return new EditScreen
        {
            Size = size, Zoom = zoom, Icons = cells, IconSpace = room.Left, IconSpaceRight = room.Right,
        };
    }

    public bool SameMonitors(List<Native.Monitor> now) => now.Count == _windows.Count && _windows.TrueForAll(w => now.Exists(m => m.Work == w.Monitor.Work));
    public EditWindow WindowOf(EditScreen s) => _windows.Find(w => w.Screen == s)!;

    /// <summary>New content of a widget, such as the next minute.</summary>
    public void Refresh(Widget widget) { foreach (var w in _windows) w.Refresh(widget); }
    /// <summary>Until something is saved for the first time, the bar pulses softly and asks for it.</summary>
    public bool Urging { get; private set; }
    private static readonly string SavedOncePath = System.IO.Path.Combine(Config.Dir, "saved-once");
    private readonly System.Windows.Forms.Timer _pulse = new() { Interval = 55 };
    private long _pulseFrom;
    /// <summary>0 to 1 and back in a second and a half. Steady when Windows is set to show no animations.</summary>
    public float Pulse => _pulse.Enabled ? (1 - MathF.Cos((Environment.TickCount64 - _pulseFrom) % 1500 / 1500f * 2 * MathF.PI)) / 2 : 0.7f;

    public void Repaint() { foreach (var w in _windows) w.Invalidate(); }

    // ---- animation -------------------------------------------------------------------------------------------------

    public void Animate()
    {
        if (_clock.Enabled) return;
        _last = Environment.TickCount64;
        _clock.Start();
    }

    private void Step()
    {
        long now = Environment.TickCount64;
        float seconds = Math.Min(0.05f, (now - _last) / 1000f);
        _last = now;
        float part = 1 - MathF.Exp(-seconds * 18);
        bool more = false;
        if (Fade < 1) { Fade = Math.Min(1, Fade + seconds * 6); more = true; Repaint(); }
        foreach (var w in _windows)
            foreach (var i in w.Screen.Items)
            {
                if (i == Moving && !Resizing || i.Shown == i.Rect) continue;
                w.InvalidateItem(i);
                RectangleF a = i.Shown, b = i.Rect;
                float far = Math.Max(Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y)), Math.Max(Math.Abs(a.Width - b.Width), Math.Abs(a.Height - b.Height)));
                i.Shown = far < 0.4f ? b : new RectangleF(a.X + (b.X - a.X) * part, a.Y + (b.Y - a.Y) * part, a.Width + (b.Width - a.Width) * part, a.Height + (b.Height - a.Height) * part);
                more |= i.Shown != i.Rect;
                w.InvalidateItem(i);
            }
        if (!more) _clock.Stop();
    }

    // ---- dragging --------------------------------------------------------------------------------------------------

    /// <param name="grip">Where the item is held, in units from its corner.</param>
    public void StartMove(EditItem item, SizeF grip, bool resize)
    {
        Session.Remember();
        Begin(item, grip, resize);
    }

    private void Begin(EditItem item, SizeF grip, bool resize)
    {
        Message = null;
        Moving = Selected = item; Resizing = resize; _grip = grip; NoRoom = false; _scaleBefore = item.Scale;
        _from.Clear(); _autoBefore.Clear();
        foreach (var s in Session.Screens) { _autoBefore[s] = s.Auto; foreach (var i in s.Items) _from[i] = i.Rect; }
        _home = Session.ScreenOf(item);
        _homeIndex = _home?.Items.IndexOf(item) ?? -1;
        LandingOn = _home == null ? null : WindowOf(_home);
        Repaint();
    }

    /// <summary>Takes a widget from the gallery straight into the hand.</summary>
    public void StartFromGallery(GalleryCard card, EditWindow window, Point at)
    {
        Session.Remember();
        var widget = Take(card);
        var item = new EditItem { Widget = widget };
        item.Rect = new RectangleF(0, 0, widget.Width, widget.Height);
        GalleryOpen = false;
        _isNew = true;
        Begin(item, new SizeF(widget.Width / 2f, Math.Min(60, widget.Height / 2f)), false);
        MoveTo(window.PointToScreen(at), false);
    }

    public void MoveTo(Point screen, bool free)
    {
        if (Moving is not { } item) return;
        var window = Resizing ? LandingOn! : _windows.Find(w => w.Bounds.Contains(screen)) ?? LandingOn ?? _windows[0];
        var s = window.Screen;
        var at = window.ToUnits(window.PointToClient(screen));

        foreach (var w in _windows) w.InvalidateDrag(item);
        if (window != LandingOn && LandingOn != null) Leave(LandingOn.Screen, item);
        LandingOn = window;
        Guides.Clear();
        if (Resizing) ResizeTo(s, item, at, free);
        else
        {
            var rect = new RectangleF(at.X - _grip.Width, at.Y - _grip.Height, item.Rect.Width, item.Rect.Height);
            item.Shown = rect;
            var others = s.Items.Where(i => i != item).Select(i => _from.TryGetValue(i, out var r) ? r : i.Rect).ToList();
            var want = free ? rect : Arranger.Snap(rect, others, s.Size, 9, Guides);
            NoRoom = !Session.Put(s, item, want, _from);
            // Guides are only true while the item lands exactly there.
            if (NoRoom || Math.Abs(item.Rect.X - want.X) > 0.5f || Math.Abs(item.Rect.Y - want.Y) > 0.5f) Guides.Clear();
        }
        foreach (var w in _windows) w.InvalidateDrag(item);
        Animate();
    }

    /// <summary>The screen that the item just left closes the gap if the app arranges it.</summary>
    private void Leave(EditScreen s, EditItem item)
    {
        s.Items.Remove(item);
        s.Auto = _autoBefore[s];
        foreach (var i in s.Items) if (_from.TryGetValue(i, out var r)) i.Rect = r;
        Session.Balance(s);
    }

    private void ResizeTo(EditScreen s, EditItem item, PointF at, bool free)
    {
        var start = _from[item];
        float ratio = Math.Max((at.X + _grip.Width - start.X) / start.Width, (at.Y + _grip.Height - start.Y) / start.Height);
        float scale = Math.Clamp(_scaleBefore * ratio, 0.4f, Layout.MaxScale);
        if (!free) scale = MathF.Round(scale * 20) / 20;
        float before = item.Scale;
        if (TryScale(s, item, start, scale)) return;
        TryScale(s, item, start, before);
    }

    private bool TryScale(EditScreen s, EditItem item, RectangleF start, float scale)
    {
        float f = scale / _scaleBefore;
        var want = new RectangleF(start.X, start.Y, start.Width * f, start.Height * f);
        if (want.Right > s.Size.Width || want.Bottom > s.Size.Height || s.Icons.Exists(i => i.IntersectsWith(want))) return false;
        if (!Session.Put(s, item, want, _from)) return false;
        item.Scale = scale;
        return true;
    }

    public void Drop()
    {
        if (Moving is not { } item) return;
        if (NoRoom) { Say("There is no room here. Make a widget smaller, or hide one."); CancelMove(); return; }
        bool added = _isNew;
        bool same = !added && _home != null && Session.ScreenOf(item) == _home && item.Rect == _from[item] && item.Scale == _scaleBefore;
        EndMove();
        if (same) Session.Forget();
        if (added) { Need(); if (Template(item.Widget)) Settings(item, false); }
        Animate();
        Repaint();
    }

    /// <summary>Everything returns to where it was before the drag.</summary>
    public void CancelMove()
    {
        if (Moving is not { } item) return;
        foreach (var s in Session.Screens)
        {
            s.Items.Remove(item);
            if (s == _home) s.Items.Insert(_homeIndex, item);
            s.Auto = _autoBefore[s];
            foreach (var i in s.Items) if (_from.TryGetValue(i, out var r)) i.Rect = r;
        }
        item.Scale = _scaleBefore;
        if (_isNew) { Selected = null; Session.Undo(); } else Session.Forget();
        EndMove();
        Animate();
        Repaint();
    }

    private void EndMove() { Moving = null; Resizing = NoRoom = _isNew = false; LandingOn = null; Guides.Clear(); }

    // ---- single steps ----------------------------------------------------------------------------------------------

    public void Nudge(float dx, float dy)
    {
        if (Selected is not { } item || Session.ScreenOf(item) is not { } s) return;
        Session.Remember();
        var want = item.Rect; want.Offset(dx, dy);
        // A step never pushes others around: it stops at them.
        if (!Arranger.IsFree(want, s.Icons.Concat(s.Items.Where(i => i != item).Select(i => i.Rect)).ToList(), s.Size)) { Session.Forget(); return; }
        s.Auto = false; item.Rect = want;
        Animate(); Repaint();
    }

    public void Scale(EditItem item, float delta)
    {
        if (Session.ScreenOf(item) is not { } s) return;
        StartMove(item, default, true);
        if (TryScale(s, item, item.Rect, Math.Clamp(MathF.Round((item.Scale + delta) * 20) / 20, 0.4f, Layout.MaxScale))) Drop(); else CancelMove();
    }

    public void Hide(EditItem item)
    {
        Session.Remember();
        Session.Remove(item);
        if (Selected == item) Selected = null;
        Message = Lang.T("{0} is hidden. It waits under Add widget.", item.Widget.Name);
        Animate(); Repaint();
    }

    public void Tidy() { Session.Remember(); foreach (var s in Session.Screens) Session.Tidy(s); Message = null; Animate(); Repaint(); }

    public void Undo()
    {
        if (!Session.Changed) return;
        Session.Undo(); Selected = null; Message = null;
        foreach (var w in _windows) w.ForgetPictures();
        if (GalleryOpen) FillGallery();
        foreach (var s in Session.Screens) Session.Balance(s); // The language may have turned around.
        Animate(); Repaint();
    }

    public void SelectNext(int step)
    {
        var items = Session.Screens.SelectMany(s => s.Items).ToList();
        if (items.Count == 0) return;
        int at = Selected == null ? (step > 0 ? -1 : 0) : items.IndexOf(Selected);
        Selected = items[(at + step + items.Count) % items.Count];
        Repaint();
    }

    public void ToggleBackgrounds() { BackgroundsOpen = !BackgroundsOpen; Message = null; Selected = null; Repaint(); }

    /// <summary>Seen at once on every screen, and saved or cancelled with the rest.</summary>
    public void SetBackground(string id)
    {
        string file = Config.BackgroundFile;
        if (id == Backdrop.Own)
        {
            if (_busy) return;
            _busy = true;
            try
            {
                using var open = new OpenFileDialog { Filter = Lang.T("Picture") + "|*.jpg;*.jpeg;*.png;*.bmp;*.gif" };
                if (open.ShowDialog(_windows[0]) != DialogResult.OK || _closing) return;
                file = open.FileName;
            }
            finally { _busy = false; }
        }
        if (id == Config.Background && file == Config.BackgroundFile) return;
        Session.Remember();
        Config.UseBackground(id, file);
        foreach (var w in _windows) w.ForgetPictures();
        Repaint();
    }

    /// <summary>Shown at once, and saved or cancelled with the rest.</summary>
    public void SwitchLanguage()
    {
        Session.Remember();
        int at = Array.FindIndex(Lang.Choices, c => c.Code == Lang.Code);
        Lang.Set(Lang.Choices[(at + 1) % Lang.Choices.Length].Code);
        Message = null;
        foreach (var s in Session.Screens) Session.Balance(s);
        foreach (var w in _windows) w.ForgetPictures();
        if (GalleryOpen) FillGallery();
        Animate(); Repaint();
    }

    private void Say(string text) => Message = Lang.T(text);

    // ---- settings of one widget ------------------------------------------------------------------------------------

    private static bool Template(Widget w) => WidgetCatalog.TemplateOf(w.Id) != null;

    public void Settings(EditItem item, bool remember = true)
    {
        if (item.Widget.Fields.Length == 0 || _busy || Session.ScreenOf(item) is not { } s) return;
        _busy = true;
        try
        {
            using var dialog = new WidgetDialog(Config.Accent, item.Widget, WidgetSettings.Get(item.Widget.Id));
            if (dialog.ShowDialog(WindowOf(s)) != DialogResult.OK || dialog.Answers == null || _closing) return;
            if (remember) Session.Remember();
            WidgetSettings.Set(item.Widget.Id, dialog.Answers);
            Session.Refit(item);
            Refresh(item.Widget);
        }
        finally { _busy = false; }
        Animate(); Repaint();
    }

    // ---- gallery ---------------------------------------------------------------------------------------------------

    public void ToggleGallery()
    {
        GalleryOpen = !GalleryOpen;
        BackgroundsOpen = false;
        Message = null; Selected = null;
        if (GalleryOpen) FillGallery();
        Repaint();
    }

    private void FillGallery()
    {
        Gallery.Clear();
        // Pictures show made-up data, so a widget that is not connected yet still shows what it is for.
        var stage = new Preview(Config);
        var samples = WidgetCatalog.Create(stage);
        foreach (var w in _all)
        {
            if (Session.Has(w.Id) || Template(w) && !WidgetSettings.Ids().Contains(w.Id)) continue;
            var sample = samples.Find(x => x.Id == w.Id);
            sample?.Demo();
            Gallery.Add(new GalleryCard(w.Id, w.Name, w.About, sample ?? w, Template(w)));
        }
        foreach (var (kind, create) in WidgetCatalog.Templates)
        {
            var sample = create(kind + ":new");
            string name = sample.Name;
            sample.Host = stage; sample.Demo();
            Gallery.Add(new GalleryCard(kind, name, sample.About, sample, false, true));
        }
    }

    private Widget Take(GalleryCard card)
    {
        if (!card.IsNew) return _all.Find(w => w.Id == card.Id)!;
        string id = WidgetSettings.NewId(card.Id);
        WidgetSettings.Set(id, new());
        _all.RemoveAll(w => w.Id == id); // Left over from a step that was undone.
        var widget = WidgetCatalog.TemplateOf(id)!(id);
        widget.Host = _host;
        _all.Add(widget);
        return widget;
    }

    public void AddFromGallery(GalleryCard card, EditScreen screen)
    {
        Session.Remember();
        var widget = Take(card);
        // The screen in front first, then any other with room.
        var item = Session.Add(widget, screen);
        foreach (var other in Session.Screens) if (item == null && other != screen) item = Session.Add(widget, other);
        if (item == null) { Session.Undo(); GalleryOpen = false; Say("There is no room here. Make a widget smaller, or hide one."); Repaint(); return; }
        GalleryOpen = false; Selected = item; Message = null;
        Need();
        Animate(); Repaint();
        if (card.IsNew) Settings(item, false);
    }

    /// <summary>Removes a hidden copy and what was written in it.</summary>
    public void Delete(GalleryCard card)
    {
        Session.Remember();
        WidgetSettings.Set(card.Id, null);
        FillGallery();
        Repaint();
    }

    private void Need() => _need(Session.Screens.SelectMany(s => s.Items).Select(i => i.Widget).ToList());

    /// <summary>Made-up widgets while they are being arranged, for the documentation. Nothing appears on the screen.</summary>
    public static void SavePicture(string path, Size size, float scale, int screen, string language, string pose)
    {
        var screens = Preview.Demo(language).Screens;
        using var picture = Picture(size, scale, language, screens[Math.Clamp(screen, 0, screens.Count - 1)], pose, pose == "background" ? "current" : Backdrop.First);
        picture.Save(path, System.Drawing.Imaging.ImageFormat.Png);
    }

    public static Bitmap Picture(Size size, float scale, string language, ScreenLayout layout, string pose, string background)
    {
        var (cfg, all, _) = Preview.Demo(language);
        cfg.UseBackground(background, "");
        var monitor = new Native.Monitor(new Rectangle(Point.Empty, size), new Rectangle(0, 0, size.Width, size.Height - (int)(48 * scale)), scale, true);
        using var editor = new Editor(new Preview(cfg), all, new() { monitor }, new() { layout }, (_, _) => { }, _ => { }, false);
        var window = editor._windows[0];
        window.Screen.Icons.Clear(); // Only their room is wanted, not their outline.
        window.CreateControl();
        _ = window.Handle;
        if (pose == "add") editor.ToggleGallery();
        else if (pose == "background") editor.ToggleBackgrounds();
        else
        {
            var item = editor.Session.Screens[0].Items[1];
            var to = new PointF(item.Rect.X + 60, item.Rect.Y + 170);
            editor.StartMove(item, SizeF.Empty, false);
            editor.MoveTo(window.PointToScreen(new Point((int)(to.X * scale), (int)(to.Y * scale))), false);
            foreach (var i in editor.Session.Screens[0].Items) if (i != item) i.Shown = i.Rect;
        }
        var picture = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(picture);
        Renderer.DrawBackground(g, new Rectangle(Point.Empty, size), size, cfg, null); // Under the taskbar.
        window.DrawTo(g);
        return picture;
    }

    // ---- end -------------------------------------------------------------------------------------------------------

    public void Save()
    {
        if (_closing || _busy) return;
        CancelMove();
        if (Urging)
            try { System.IO.File.WriteAllText(SavedOncePath, ""); }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { Log.Write("saved once: " + ex.Message); }
        var values = new List<(string, string)>();
        if (Lang.Code != _firstLanguage) values.Add(("language", Lang.Code));
        if ((Config.Background, Config.BackgroundFile) != _firstBackground) { values.Add(("background", Config.Background)); values.Add(("backgroundFile", Config.BackgroundFile)); }
        Finish(Session.Changed ? Session.Result() : null, values.ToArray());
    }

    public void Cancel()
    {
        if (_closing || _busy) return;
        CancelMove();
        if (Session.Changed && !Asking) { Asking = true; GalleryOpen = BackgroundsOpen = false; Repaint(); return; }
        Finish(null);
    }

    /// <summary>Ends without saving, for example when a monitor was unplugged.</summary>
    public void Abort() { if (!_closing) Finish(null); }

    private void Finish(List<ScreenLayout>? result, params (string, string)[] values) { _closing = true; _clock.Stop(); _pulse.Stop(); _finish(result, values); }

    public void Dispose()
    {
        _closing = true;
        _clock.Dispose(); _pulse.Dispose();
        foreach (var w in _windows) w.Dispose();
        _windows.Clear();
    }
}

/// <summary>An entry of the Add widget panel.</summary>
/// <param name="CanDelete">A hidden widget that holds the user's own text or settings.</param>
/// <param name="IsNew">Makes another copy each time.</param>
internal sealed record GalleryCard(string Id, string Name, string About, Widget Sample, bool CanDelete, bool IsNew = false);
