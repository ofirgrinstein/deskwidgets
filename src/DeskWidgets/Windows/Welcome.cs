using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace DeskWidgets;

/// <summary>
/// The first window a new user sees: how many screens, which widgets on each, and then a short guide. The screens in
/// it are drawn by the real widgets with made-up data, so what is chosen is what appears on the desktop. It can be
/// closed at any point and opened again from the tray.
/// </summary>
internal sealed class Welcome : Form
{
    private sealed record Page(Action<Graphics> Draw, Func<string> Next, Func<bool>? Ready = null, Action? Leave = null);
    /// <summary>A place that reacts to the mouse and to the keyboard. Collected while drawing.</summary>
    private sealed record Area(string Id, RectangleF Rect, Action Click);

    private const float W = 1000, H = 700;
    private static readonly string SeenPath = Path.Combine(Config.Dir, "welcome-seen");
    private static readonly Color Ink = Color.FromArgb(0x07, 0x0E, 0x1A), Bezel = Color.FromArgb(0x05, 0x09, 0x10);

    private readonly float _scale;
    private readonly IReadOnlyList<Native.Monitor> _monitors;
    private readonly SetupPlan _plan;
    private readonly Page[] _pages;
    private readonly bool _setup;
    private readonly Action<string> _language;
    private readonly Action<List<ScreenLayout>> _save;
    private readonly Action _arrange;
    private readonly FontCache _fonts = new();
    private readonly Dictionary<string, Bitmap> _pictures = new();
    private readonly List<Area> _areas = new();
    private readonly System.Windows.Forms.Timer _clock = new() { Interval = 15 };
    private readonly Dictionary<string, Bitmap> _designs = new();
    private readonly Action<string, string> _background;
    private readonly Action<string> _connect;
    private Bitmap _back = null!;
    private Backdrop _look = null!;
    private string _chosen = "", _file = "", _problem = "";
    private Config _demo = null!;
    private List<Widget> _widgets = null!;
    private Bitmap? _layer;
    private string _hover = "", _focus = "";
    private int _at, _screen, _direction = 1;
    private long _since;

    public static bool Seen => File.Exists(SeenPath);

    /// <param name="monitors">Largest first, as the layout counts them. The window opens on the primary one.</param>
    /// <param name="existing">The saved layout, or null on a first run.</param>
    /// <param name="setup">False opens only the short guide.</param>
    /// <param name="look">The background in use: a design and the file of the user's own picture.</param>
    /// <param name="background">Changes it on the desktop at once.</param>
    /// <param name="connect">Opens the window that connects a service of this type.</param>
    public Welcome(IReadOnlyList<Native.Monitor> monitors, List<ScreenLayout>? existing, bool setup, (string Id, string File) look,
        Action<string> language, Action<string, string> background, Action<List<ScreenLayout>> save, Action<string> connect, Action arrange)
    {
        _monitors = monitors; _setup = setup; _language = language; _background = background; _save = save; _connect = connect; _arrange = arrange;
        var home = monitors.FirstOrDefault(m => m.Primary) ?? monitors[0];
        _scale = Math.Min(home.Scale, Math.Min(home.Work.Width / (W + 20), home.Work.Height / (H + 20)));
        Wear(look.Id, look.File);
        LoadDemo();
        _plan = new SetupPlan(monitors.Select(m => new SizeF(m.Work.Width / m.Scale, m.Work.Height / m.Scale)).ToList(), existing, id => _widgets.Find(w => w.Id == id) is { } w ? WidgetCatalog.ShapeOf(w) : null);

        string Continue() => Lang.T("Next");
        var pages = new List<Page>();
        if (setup)
        {
            pages.Add(new(DrawScreens, Continue));
            pages.Add(new(DrawWidgets, () => Lang.T("Put them on the desktop"), () => Enumerable.Range(0, _plan.Count).Any(i => _plan.On(i).Count > 0), () => _save(_plan.Result())));
        }
        pages.Add(new(g => DrawGuide(g, "arrange", setup ? "Your desktop is ready" : "Arrange it your way", "Drag widgets, change their size, hide some and add others. Nothing changes until you save."), Continue));
        pages.Add(new(DrawLooks, Continue));
        pages.Add(new(g => DrawGuide(g, "services", "Connect your services", "Click a service and paste its calendar link to see your events and deadlines. The links stay on this computer."), Continue));
        pages.Add(new(g => DrawGuide(g, "tray", "Everything is in the tray", "Right-click the purple DeskWidgets icon near the Windows clock. If you do not see it, press the small arrow there."), () => Lang.T("Start arranging"), null, () => { Close(); _arrange(); }));
        _pages = pages.ToArray();

        Text = "DeskWidgets"; AutoScaleMode = AutoScaleMode.None; FormBorderStyle = FormBorderStyle.None; MaximizeBox = false; ShowIcon = false; KeyPreview = true;
        StartPosition = FormStartPosition.Manual; DoubleBuffered = true; BackColor = _look.From;
        Size = new Size(P(W), P(H));
        Location = new Point(home.Work.Left + (home.Work.Width - Width) / 2, home.Work.Top + (home.Work.Height - Height) / 2);
        _clock.Tick += (_, _) => { if (Progress >= 1) { _clock.Stop(); _layer?.Dispose(); _layer = null; } Invalidate(); };
    }

    // The size it is meant to have. Windows limits the real one to the screen, which must not cut a picture for the documentation.
    private new int Width => P(W);
    private new int Height => P(H);
    private Color Accent => _look.Accent;
    private int P(float v) => (int)Math.Round(v * _scale);
    private float S(float v) => v * _scale;
    private RectangleF R(float x, float y, float w, float h) => new(S(x), S(y), S(w), S(h));
    /// <summary>Written for left to right, and turned around for right to left.</summary>
    private static float Side(float x, float w) => Lang.Rtl ? W - x - w : x;
    private Font F(float size, bool strong = false) => _fonts.Get(strong ? "Segoe UI Semibold" : "Segoe UI", S(size), FontStyle.Regular);

    private void LoadDemo()
    {
        (_demo, _widgets, _) = Preview.Demo(Lang.Code);
        _demo.UseBackground(_look.Id, "");
        ForgetPictures();
    }

    private void ForgetPictures()
    {
        foreach (var p in _pictures.Values) p.Dispose();
        _pictures.Clear();
    }

    /// <summary>The window wears the chosen background itself. False when the picture cannot be opened, and then nothing changes.</summary>
    private bool Wear(string id, string file)
    {
        var size = new Size(Width, Height);
        Bitmap? own = id == Backdrop.Own ? Backdrop.Load(file, size) : null;
        if (id == Backdrop.Own && own == null && _look != null) return false;
        _look = Backdrop.Find(id) ?? Backdrop.All[0];
        _back?.Dispose();
        _back = own ?? new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        if (own == null) using (var g = Graphics.FromImage(_back)) _look.Draw(g, new Rectangle(Point.Empty, size), size, _look.From, _look.To, Accent);
        (_chosen, _file) = (id == Backdrop.Own && own == null ? "" : id, file);
        return true;
    }

    /// <summary>Seen at once in this window and on the desktop behind it.</summary>
    private void Choose(string id)
    {
        string file = _file;
        _problem = "";
        if (id == Backdrop.Own)
        {
            using var open = new OpenFileDialog { Filter = Lang.T("Picture") + "|*.jpg;*.jpeg;*.png;*.bmp;*.gif" };
            if (open.ShowDialog(this) != DialogResult.OK) return;
            file = open.FileName;
        }
        else if (id == _chosen) return;
        if (!Wear(id, file)) { _problem = "This picture could not be opened"; return; }
        BackColor = _look.From;
        _demo.UseBackground(_look.Id, "");
        ForgetPictures();
        _background(id, file);
        Invalidate();
    }

    // ---- moving between pages --------------------------------------------------------------------------------------

    private float Progress => Math.Clamp((Environment.TickCount64 - _since) / 260f, 0, 1);

    private void Go(int page)
    {
        page = Math.Clamp(page, 0, _pages.Length - 1);
        if (page == _at) return;
        _problem = "";
        _direction = page > _at ? 1 : -1;
        _at = page; _hover = ""; _focus = "";
        if (_screen >= _plan.Count) _screen = 0;
        Animate();
    }

    /// <summary>The new page glides in. The timer runs only for that quarter of a second.</summary>
    private void Animate()
    {
        _layer?.Dispose(); _layer = null;
        if (SystemInformation.UIEffectsEnabled && Visible)
        {
            _layer = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(_layer)) { Renderer.Quality(g); _areas.Clear(); _pages[_at].Draw(g); }
            _since = Environment.TickCount64;
            _clock.Start();
        }
        Invalidate();
    }

    private bool Ready => _pages[_at].Ready?.Invoke() ?? true;

    private void Next()
    {
        if (!Ready) return;
        _pages[_at].Leave?.Invoke();
        if (!IsDisposed && _at < _pages.Length - 1) Go(_at + 1);
    }

    /// <summary>The dots at the bottom. Going forward passes every page, so that nothing chosen on the way is lost.</summary>
    private void Jump(int page)
    {
        if (page <= _at) { Go(page); return; }
        while (_at < page && Ready) Next();
    }

    private void SetLanguage(string code)
    {
        if (code == Lang.Code) return;
        _language(code);
        Lang.Set(code);
        LoadDemo();
        Animate();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Activate();
        // Marked when it shows, not when it is finished: a window that returns after being closed is a nuisance.
        try { Directory.CreateDirectory(Config.Dir); File.WriteAllText(SeenPath, ""); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("welcome: " + ex.Message); }
    }

    [System.Runtime.InteropServices.DllImport("dwmapi")] private static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int round = 2;
        DwmSetWindowAttribute(Handle, 33, ref round, 4); // Rounded corners and a shadow, on Windows 11.
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing) return;
        _clock.Dispose(); _fonts.Dispose(); _back.Dispose(); _layer?.Dispose();
        ForgetPictures();
        foreach (var d in _designs.Values) d.Dispose();
    }

    // ---- mouse and keyboard ----------------------------------------------------------------------------------------

    private Area? At(Point p) => _areas.FindLast(a => a.Rect.Contains(p));

    protected override void OnMouseMove(MouseEventArgs e)
    {
        string now = At(e.Location)?.Id ?? "";
        if (now == _hover) return;
        _hover = now;
        Cursor = now.Length > 0 ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e) { if (_hover.Length > 0) { _hover = ""; Invalidate(); } }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        _focus = "";
        At(e.Location)?.Click();
        if (!IsDisposed) Invalidate();
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        // An empty part of the window moves it, like a title bar.
        if (m.Msg != 0x84 || m.Result != (IntPtr)1) return;
        long at = m.LParam.ToInt64();
        if (At(PointToClient(new Point((short)(at & 0xFFFF), (short)((at >> 16) & 0xFFFF)))) == null && _hover.Length == 0) m.Result = (IntPtr)2;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keys)
    {
        int step = Lang.Rtl ? -1 : 1;
        switch (keys)
        {
            case Keys.Escape: Close(); return true;
            case Keys.Tab: MoveFocus(1); return true;
            case Keys.Shift | Keys.Tab: MoveFocus(-1); return true;
            case Keys.Enter or Keys.Space when _focus.Length > 0: _areas.Find(a => a.Id == _focus)?.Click(); if (!IsDisposed) Invalidate(); return true;
            case Keys.Enter: Next(); return true;
            case Keys.Left or Keys.Right:
                int by = keys == Keys.Right ? step : -step;
                if (_setup && _at == 0) { _plan.SetCount(_plan.Count + by); Invalidate(); }
                else if (_setup && _at == 1) { _screen = Math.Clamp(_screen + by, 0, _plan.Count - 1); Invalidate(); }
                else if (by < 0 || _at < _pages.Length - 1) { if (by > 0) Next(); else Go(_at - 1); }
                return true;
        }
        return base.ProcessCmdKey(ref msg, keys);
    }

    private void MoveFocus(int by)
    {
        var stops = _areas.FindAll(a => !a.Id.StartsWith("dot:")); // Next and Back do the same.
        if (stops.Count == 0) return;
        int at = stops.FindIndex(a => a.Id == _focus);
        _focus = stops[(at < 0 ? (by > 0 ? 0 : stops.Count - 1) : at + by + stops.Count) % stops.Count].Id;
        Invalidate();
    }

    // ---- drawing ---------------------------------------------------------------------------------------------------

    protected override void OnPaint(PaintEventArgs e) => Paint(e.Graphics);

    private new void Paint(Graphics g)
    {
        g.DrawImageUnscaled(_back, 0, 0);
        Renderer.Quality(g);
        _areas.Clear();
        if (_layer != null)
        {
            float t = 1 - MathF.Pow(1 - Progress, 3), shift = (1 - t) * S(46) * _direction * (Lang.Rtl ? -1 : 1);
            using var fade = new ImageAttributes();
            fade.SetColorMatrix(new ColorMatrix { Matrix33 = t });
            g.DrawImage(_layer, new Rectangle((int)shift, 0, Width, Height), 0, 0, Width, Height, GraphicsUnit.Pixel, fade);
        }
        else _pages[_at].Draw(g);
        DrawFrame(g);
        if (_focus.Length > 0 && _areas.Find(a => a.Id == _focus) is { } focused)
        {
            using var ring = new Pen(Color.White, Math.Max(1, S(1.6f))) { DashStyle = DashStyle.Dot };
            using var path = Canvas.Rounded(RectangleF.Inflate(focused.Rect, S(4), S(4)), S(12));
            g.DrawPath(ring, path);
        }
    }

    /// <summary>What stays in place on every page: language, close, progress and the two buttons.</summary>
    private void DrawFrame(Graphics g)
    {
        using (var edge = new Pen(Color.FromArgb(46, 255, 255, 255), Math.Max(1, P(1)))) g.DrawRectangle(edge, 0, 0, Width - 1, Height - 1);

        var close = R(Side(W - 52, 36), 16, 36, 36);
        if (Hot("close")) Fill(g, close, 18, Color.FromArgb(34, 255, 255, 255));
        using (var pen = new Pen(Hot("close") ? Canvas.Text : Canvas.Muted, S(1.7f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            float x = close.X + close.Width / 2, y = close.Y + close.Height / 2, d = S(5.5f);
            g.DrawLine(pen, x - d, y - d, x + d, y + d); g.DrawLine(pen, x - d, y + d, x + d, y - d);
        }

        if (_setup && _at == 0 || _pages[_at].Draw == DrawLooks)
        {
            const float Wide = 86;
            var pill = R(Side(24, Wide * Lang.Choices.Length + 8), 18, Wide * Lang.Choices.Length + 8, 36);
            Fill(g, pill, 18, Color.FromArgb(120, Ink)); Edge(g, pill, 18, Color.FromArgb(40, 255, 255, 255));
            for (int i = 0; i < Lang.Choices.Length; i++)
            {
                var (code, name) = Lang.Choices[i];
                var r = R(Side(28 + i * Wide, Wide), 22, Wide, 28);
                bool on = code == Lang.Code, hot = Hot("lang:" + code);
                if (on) Fill(g, r, 14, Accent);
                Say(g, name, F(14, on), on ? Ink : hot ? Canvas.Text : Canvas.Muted, r);
                _areas.Add(new("lang:" + code, r, () => SetLanguage(code)));
            }
        }

        float dot = 40;
        for (int i = 0; i < _pages.Length; i++)
        {
            float wide = i == _at ? 26 : 8;
            int page = i;
            string id = "dot:" + i;
            Fill(g, R(Side(dot, wide), H - 53, wide, 8), 3.9f, i == _at ? Accent : Color.FromArgb(Hot(id) ? 220 : i < _at ? 120 : 60, Accent));
            if (i != _at) _areas.Add(new(id, R(Side(dot - 4, wide + 8), H - 63, wide + 8, 28), () => Jump(page)));
            dot += wide + 8;
        }

        string next = _pages[_at].Next();
        float width = Math.Max(150, g.MeasureString(next, F(16.5f, true)).Width / _scale + 56);
        var go = R(Side(W - 40 - width, width), H - 73, width, 48);
        if (Ready)
        {
            Glow(g, go, 24, Hot("next") ? 26 : 14);
            Fill(g, go, 24, Hot("next") ? ControlPaint.Light(Accent, 0.4f) : Accent);
            Say(g, next, F(16.5f, true), Ink, go);
        }
        else { Fill(g, go, 24, Color.FromArgb(30, 255, 255, 255)); Say(g, next, F(16.5f, true), Canvas.Muted, go); }
        if (_at > 0)
        {
            var back = R(Side(W - 40 - width - 12 - 104, 104), H - 73, 104, 48);
            if (Hot("back")) Fill(g, back, 24, Color.FromArgb(26, 255, 255, 255));
            Say(g, Lang.T("Back"), F(16.5f), Hot("back") ? Canvas.Text : Canvas.Muted, back);
            _areas.Add(new("back", back, () => Go(_at - 1)));
        }
        if (Ready) _areas.Add(new("next", go, Next));
        _areas.Add(new("close", close, Close));
    }

    private bool Hot(string id) => _hover == id;

    private void Heading(Graphics g, string title, string text, float y)
    {
        Say(g, title, F(33, true), Canvas.Text, R(40, y, W - 80, 46));
        Say(g, text, F(17), Color.FromArgb(0xAE, 0xBA, 0xCB), R(60, y + 47, W - 120, 28));
    }

    // ---- page 1: how many screens ----------------------------------------------------------------------------------

    private void DrawScreens(Graphics g)
    {
        Say(g, Lang.T("Welcome to DeskWidgets"), F(16, true), Accent, R(40, 74, W - 80, 24));
        Heading(g, Lang.T("How many screens do you have?"), Lang.T("Every screen gets its own widgets. You can change this at any time."), 99);

        const float Wide = 288, High = 338, Gap = 22;
        string[] names = { "One screen", "Two screens", "Three screens" };
        for (int i = 0; i < SetupPlan.Most; i++)
        {
            int count = i + 1;
            string id = "count:" + count;
            bool on = _plan.Count == count, hot = Hot(id);
            float x = Side((W - Wide * 3 - Gap * 2) / 2 + i * (Wide + Gap), Wide), y = 204;
            var card = R(x, y, Wide, High);
            if (on) Glow(g, card, 22, 20);
            Fill(g, card, 22, Color.FromArgb(200, 0x0A, 0x14, 0x25));
            Fill(g, card, 22, on ? Color.FromArgb(64, Accent) : Color.FromArgb(hot ? 34 : 18, 255, 255, 255));
            Edge(g, card, 22, on ? Accent : Color.FromArgb(hot ? 90 : 36, 255, 255, 255), on ? 2 : 1);

            // One large, two side by side, or one above two: each group fills the same space.
            float cx = x + Wide / 2;
            if (count == 1) Monitor(g, cx - 108, y + 48, 216, 122, 0, 1, true);
            else if (count == 2) for (int k = 0; k < 2; k++) Monitor(g, Lang.Rtl ? cx + 4 - k * 132 : cx - 128 + k * 132, y + 76, 124, 70, k, 2, true);
            else
            {
                Monitor(g, cx - 62, y + 26, 124, 70, 0, 3, true);
                for (int k = 1; k < 3; k++) Monitor(g, (k == 1) == Lang.Rtl ? cx + 4 : cx - 128, y + 128, 124, 70, k, 3, true);
            }
            Say(g, Lang.T(names[i]), F(21, true), Canvas.Text, R(x, y + 238, Wide, 32));
            if (_plan.Connected == count)
            {
                string text = Lang.T("Connected now");
                float wide = g.MeasureString(text, F(13.5f)).Width / _scale + 38;
                var badge = R(cx - wide / 2, y + 279, wide, 28);
                Fill(g, badge, 14, Color.FromArgb(40, Canvas.Good));
                Fill(g, R(Lang.Rtl ? cx + wide / 2 - 19 : cx - wide / 2 + 12, y + 289.5f, 7, 7), 3.4f, Canvas.Good);
                Say(g, text, F(13.5f), Canvas.Good, R(cx - wide / 2 + (Lang.Rtl ? 0 : 14), y + 279, wide - 14, 28));
            }
            _areas.Add(new(id, card, () => { _plan.SetCount(count); Invalidate(); }));
        }
        string note = _plan.Count > _plan.Connected ? "A screen that is not connected keeps its place. Until then its widgets join the last screen."
            : _plan.Count < _plan.Connected ? "The other screens will show only the background." : "";
        Say(g, Lang.T(note), F(14.5f), Canvas.Muted, R(60, 560, W - 120, 26));
    }

    // ---- page 2: which widgets -------------------------------------------------------------------------------------

    private void DrawWidgets(Graphics g)
    {
        int count = _plan.Count;
        Heading(g, Lang.T(count == 1 ? "What would you like to see?" : "What goes on each screen?"),
            Lang.T(count == 1 ? "Click a widget to add it or take it off. The screen changes with you." : "Click a screen, then choose its widgets."), 24);

        float high = count == 1 ? 208 : count == 2 ? 192 : 160, gap = count == 3 ? 24 : 44, top = 112 + (208 - high) / 2;
        var order = Order();
        var widths = order.ConvertAll(i => high * Ratio(i));
        float shrink = Math.Min(1, (W - 80 - gap * (count - 1)) / widths.Sum()), total = widths.Sum() * shrink + gap * (count - 1), x = (W - total) / 2;
        for (int k = 0; k < count; k++)
        {
            int i = order[k];
            float w = widths[k] * shrink, h = high * shrink, y = top + (high - h) / 2;
            bool on = i == _screen;
            string id = "screen:" + i;
            var frame = R(x, y, w, h);
            if (on && count > 1) Glow(g, frame, 9, 24);
            Monitor(g, x, y, w, h, i, count, false, count > 1 && on ? Accent : count > 1 && Hot(id) ? Color.FromArgb(150, 255, 255, 255) : null, count > 1 && !on ? 0.35f : 0);
            if (count > 1)
            {
                var label = R(x - gap / 2, top + high * 1.13f + 5, w + gap, 24);
                Say(g, Lang.T("Screen {0}", i + 1) + "  ·  " + _plan.On(i).Count, F(15, on), on ? Accent : Canvas.Muted, label);
                _areas.Add(new(id, RectangleF.Union(frame, label), () => { _screen = i; Invalidate(); }));
            }
            x += w + gap;
        }

        DrawAdvice(g, 366);

        const int Columns = 4;
        const float Wide = 222, High = 42, Gap = 8;
        float left = (W - Columns * Wide - (Columns - 1) * Gap) / 2;
        for (int n = 0; n < SetupPlan.Offered.Length; n++)
        {
            string widget = SetupPlan.Offered[n], id = "widget:" + widget;
            int where = _plan.ScreenOf(widget);
            bool here = where == _screen, hot = Hot(id);
            float cx = Side(left + n % Columns * (Wide + Gap), Wide), cy = 408 + n / Columns * (High + Gap);
            var r = R(cx, cy, Wide, High);
            Fill(g, r, 13, Color.FromArgb(215, 0x0C, 0x18, 0x2B));
            Fill(g, r, 13, here ? Color.FromArgb(hot ? 84 : 62, Accent) : Color.FromArgb(hot ? 40 : 20, 255, 255, 255));
            Edge(g, r, 13, here ? Color.FromArgb(210, Accent) : Color.FromArgb(hot ? 80 : 30, 255, 255, 255));
            WidgetIcons.Draw(g, widget, R(Lang.Rtl ? cx + Wide - 34 : cx + 12, cy + 10, 22, 22), here ? Accent : Color.FromArgb(0xAE, 0xBA, 0xCB));
            string name = _widgets.Find(w => w.Id == widget)?.Name ?? widget;
            SayStart(g, name, Fitting(g, name, 15.5f, here, Wide - 80), here ? Canvas.Text : Color.FromArgb(0xC6, 0xCF, 0xDC), R(cx + (Lang.Rtl ? 38 : 44), cy, Wide - 78, High));
            var mark = R(Lang.Rtl ? cx + 11 : cx + Wide - 33, cy + 10, 22, 22);
            if (here)
            {
                Tick(g, mark, Accent);
            }
            else if (where >= 0) { Fill(g, mark, 7, Color.FromArgb(46, 255, 255, 255)); Say(g, (where + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), F(13, true), Canvas.Text, mark); }
            else Edge(g, mark, 10.9f, Color.FromArgb(hot ? 130 : 54, 255, 255, 255), 1.3f);
            _areas.Add(new(id, r, () => { _plan.Toggle(_screen, widget); Invalidate(); }));
        }
    }

    /// <summary>One line between the screens and the widgets: what is recommended, or what the widget under the mouse does.</summary>
    private void DrawAdvice(Graphics g, float y)
    {
        int recommended = _plan.Recommended(_screen), chosen = _plan.On(_screen).Count;
        string text; var color = Color.FromArgb(0xAE, 0xBA, 0xCB);
        if (_hover.StartsWith("widget:") && _widgets.Find(w => "widget:" + w.Id == _hover) is { } hovered) text = hovered.Name + "  ·  " + hovered.About;
        else if (_plan.IsCrowded(_screen)) { text = Lang.T("That is a lot for this screen, so the text will be small. We recommend about {0}.", recommended); color = Canvas.Warn; }
        else if (_plan.Rearranges(_screen)) text = Lang.T("You arranged this screen by hand. With a new widget it will be arranged again.");
        else text = Lang.T("We recommend about {0} widgets for this screen. You chose {1}.", recommended, chosen);
        Say(g, text, F(15.5f), color, R(60, y, W - 120, 28));
    }

    /// <summary>Screens from left to right. When all of them are connected, as they really stand on the desk.</summary>
    private List<int> Order()
    {
        var order = Enumerable.Range(0, _plan.Count).ToList();
        if (_monitors.Count == _plan.Count) return order.OrderBy(i => _monitors[i].Bounds.X).ThenBy(i => _monitors[i].Bounds.Y).ToList();
        if (Lang.Rtl) order.Reverse();
        return order;
    }

    private float Ratio(int screen) => screen < _monitors.Count ? Math.Clamp((float)_monitors[screen].Bounds.Width / _monitors[screen].Bounds.Height, 0.56f, 2.6f) : 16 / 9f;

    // ---- a drawn monitor -------------------------------------------------------------------------------------------

    private void Monitor(Graphics g, float x, float y, float w, float h, int screen, int of, bool example, Color? edge = null, float dim = 0)
    {
        float bezel = Math.Max(2.5f, h * 0.022f), foot = h * 0.13f;
        using (var metal = new LinearGradientBrush(R(x, y + h - 1, w, foot + 4), Color.FromArgb(0x2B, 0x36, 0x47), Color.FromArgb(0x46, 0x55, 0x6B), LinearGradientMode.Vertical))
        {
            g.FillPolygon(metal, new PointF[] { new(S(x + w * 0.44f), S(y + h)), new(S(x + w * 0.56f), S(y + h)), new(S(x + w * 0.575f), S(y + h + foot)), new(S(x + w * 0.425f), S(y + h + foot)) });
            using var plate = Canvas.Rounded(R(x + w * 0.33f, y + h + foot - 1, w * 0.34f, Math.Max(2.4f, h * 0.022f)), S(1.1f));
            g.FillPath(metal, plate);
        }
        var body = R(x, y, w, h);
        Fill(g, body, 7, Bezel);
        var inside = R(x + bezel, y + bezel, w - bezel * 2, h - bezel * 2);
        string[] ids = example ? Example(of)[screen] : _plan.On(screen).ToArray();
        var units = example ? new SizeF(1500, 844) : new SizeF(_plan.SizeOf(screen).Width, _plan.SizeOf(screen).Height + 48);
        var picture = Desktop(ids, units, Size.Ceiling(inside.Size));
        using (var brush = new TextureBrush(picture, WrapMode.Clamp))
        {
            brush.TranslateTransform(inside.X, inside.Y);
            brush.ScaleTransform(inside.Width / picture.Width, inside.Height / picture.Height);
            using var path = Canvas.Rounded(inside, S(4.5f));
            g.FillPath(brush, path);
        }
        if (dim > 0) Fill(g, inside, 4.5f, Color.FromArgb((int)(dim * 255), Ink));
        Edge(g, body, 7, edge ?? Color.FromArgb(70, 255, 255, 255), edge != null ? 2 : 1);
    }

    private readonly Dictionary<int, string[][]> _examples = new();
    private string[][] Example(int count)
    {
        if (_examples.TryGetValue(count, out var known)) return known;
        var plan = new SetupPlan(Enumerable.Repeat(new SizeF(1500, 796), count).ToList(), null, id => _widgets.Find(w => w.Id == id) is { } w ? WidgetCatalog.ShapeOf(w) : null);
        plan.SetCount(count);
        return _examples[count] = Enumerable.Range(0, count).Select(i => plan.On(i).ToArray()).ToArray();
    }

    /// <summary>A small desktop by the real widgets. Drawn larger and reduced, so that it stays sharp.</summary>
    private Bitmap Desktop(string[] ids, SizeF units, Size size)
    {
        string key = string.Join(",", ids) + units + size;
        if (_pictures.TryGetValue(key, out var known)) return known;
        if (_pictures.Count > 40) { foreach (var p in _pictures.Values) p.Dispose(); _pictures.Clear(); } // Someone is trying every combination.
        float scale = Math.Max(size.Width * 2f / units.Width, 0.3f);
        using var large = Preview.Picture(Size.Round(new SizeF(units.Width * scale, units.Height * scale)), scale, _demo, _widgets, new ScreenLayout(ids), 90);
        return _pictures[key] = Reduce(large, size);
    }

    private static Bitmap Reduce(Bitmap large, Size size)
    {
        var small = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(small);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.CompositingMode = CompositingMode.SourceCopy;
        using var edges = new ImageAttributes();
        edges.SetWrapMode(WrapMode.TileFlipXY); // Otherwise the edges blend with nothing and turn dark.
        g.DrawImage(large, new Rectangle(Point.Empty, size), 0, 0, large.Width, large.Height, GraphicsUnit.Pixel, edges);
        return small;
    }

    // ---- the short guide -------------------------------------------------------------------------------------------

    private void DrawGuide(Graphics g, string picture, string title, string text)
    {
        var r = R(130, 72, 740, 372);
        string key = "guide:" + picture;
        if (!_pictures.TryGetValue(key, out var drawn))
            _pictures[key] = drawn = picture switch
            {
                "arrange" => Editor.Picture(Size.Ceiling(r.Size), _scale * 0.5f, Lang.Code, new ScreenLayout("clock", "weather", "calendar"), "move", _look.Id),
                "services" => Services(Size.Ceiling(r.Size)),
                _ => Tray(Size.Ceiling(r.Size)),
            };
        Glow(g, r, 18, 9);
        using (var brush = new TextureBrush(drawn, WrapMode.Clamp))
        {
            brush.TranslateTransform(r.X, r.Y);
            using var path = Canvas.Rounded(r, S(18));
            g.FillPath(brush, path);
        }
        Edge(g, r, 18, Color.FromArgb(60, 255, 255, 255));
        if (picture == "services") ServiceAreas(g);
        else
        {
            // These two only show how it looks on the desktop, and must not pass for something to click.
            string word = Lang.T("Example");
            float wide = g.MeasureString(word, F(13)).Width / _scale + 24;
            var chip = R(Side(130, wide), 38, wide, 26);
            Fill(g, chip, 12.9f, Color.FromArgb(225, Ink)); Edge(g, chip, 12.9f, Color.FromArgb(70, 255, 255, 255));
            Say(g, word, F(13), Canvas.Muted, chip);
        }
        Caption(g, title, text);
    }

    private void Caption(Graphics g, string title, string text)
    {
        Say(g, Lang.T(title), F(30, true), Canvas.Text, R(40, 470, W - 80, 42));
        SayWrapped(g, Lang.T(text), F(17), Color.FromArgb(0xAE, 0xBA, 0xCB), R(120, 517, W - 240, 60));
    }

    private Bitmap Blank(Size size, Action<Graphics> draw)
    {
        var picture = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(picture);
        _look.Draw(g, new Rectangle(Point.Empty, size), size, _look.From, _look.To, Accent);
        Renderer.Quality(g);
        draw(g);
        return picture;
    }

    // ---- page "choose a look" --------------------------------------------------------------------------------------

    private void DrawLooks(Graphics g)
    {
        const float Gap = 18, Wide = (740 - Gap * 2) / 3, High = 146;
        for (int i = 0; i < Backdrop.All.Length; i++)
        {
            var design = Backdrop.All[i];
            var r = R(Side(130 + i % 3 * (Wide + Gap), Wide), 72 + i / 3 * (High + Gap), Wide, High);
            string id = "look:" + design.Id;
            bool on = _chosen == design.Id, hot = Hot(id);
            if (on) Canvas.Glow(g, r, S(14), S(4), design.Accent, 26);
            using (var brush = new TextureBrush(Design(design, Size.Ceiling(r.Size)), WrapMode.Clamp))
            {
                brush.TranslateTransform(r.X, r.Y);
                using var path = Canvas.Rounded(r, S(14));
                g.FillPath(brush, path);
            }
            if (hot && !on) Fill(g, r, 14, Color.FromArgb(16, 255, 255, 255));
            Edge(g, r, 14, on ? design.Accent : Color.FromArgb(hot ? 150 : 56, 255, 255, 255), on ? 2.6f : hot ? 1.6f : 1);
            Say(g, Lang.T(design.Name), F(15.5f, true), on || hot ? design.Accent : Canvas.Text, new RectangleF(r.X, r.Bottom - S(38), r.Width, S(28)));
            if (on) Tick(g, new RectangleF(Lang.Rtl ? r.X + S(12) : r.Right - S(38), r.Y + S(12), S(26), S(26)), design.Accent);
            _areas.Add(new(id, r, () => Choose(design.Id)));
        }

        bool own = _chosen == Backdrop.Own, over = Hot("look:own");
        string text = Lang.T("Your picture") + (own ? "  ·  " + Path.GetFileName(_file) : "…");
        const float Button = 330;
        var b = R((W - Button) / 2, 400, Button, 44);
        Fill(g, b, 21.9f, Color.FromArgb(215, 0x0C, 0x18, 0x2B));
        Fill(g, b, 21.9f, own ? Color.FromArgb(62, Accent) : Color.FromArgb(over ? 44 : 22, 255, 255, 255));
        Edge(g, b, 21.9f, own ? Accent : Color.FromArgb(over ? 130 : 56, 255, 255, 255), own ? 2 : 1);
        Say(g, text, Fitting(g, text, 15.5f, true, Button - 84), Canvas.Text, R((W - Button) / 2 + 40, 400, Button - 80, 44));
        if (own) Tick(g, R(Side((W + Button) / 2 - 35, 26), 409, 26, 26), Accent);
        _areas.Add(new("look:own", b, () => Choose(Backdrop.Own)));

        Caption(g, "Choose a look", "Click a background to see it on your desktop right away. You can change it at any time.");
        if (_problem.Length > 0) Say(g, Lang.T(_problem), F(15.5f), Canvas.Warn, R(60, 566, W - 120, 28));
    }

    private void Tick(Graphics g, RectangleF r, Color color)
    {
        Fill(g, r, r.Width / _scale / 2 - 0.1f, color);
        float k = r.Width / 22;
        using var pen = new Pen(Ink, 2.1f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        g.DrawLines(pen, new PointF[] { new(r.X + 6.4f * k, r.Y + 11.4f * k), new(r.X + 9.8f * k, r.Y + 14.8f * k), new(r.X + 15.8f * k, r.Y + 7.8f * k) });
    }

    private Bitmap Design(Backdrop design, Size size)
    {
        if (_designs.TryGetValue(design.Id, out var known)) return known;
        using var large = new Bitmap(size.Width * 2, size.Height * 2, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(large)) design.Draw(g, new Rectangle(Point.Empty, large.Size), large.Size, design.From, design.To, design.Accent);
        return _designs[design.Id] = Reduce(large, size);
    }

    private static readonly (string Name, string Type)[] Known = { ("Moodle", "moodle"), ("Canvas", "canvas"), ("Google Calendar", "calendar"), ("Outlook", "calendar"), ("Todoist", "ics"), ("Blackboard", "ics") };
    private static (float X, float Y) Place(int service) => (service % 2 == 0 ? 46 : 740 - 46 - 176, 52 + service / 2 * 104);

    private void ServiceAreas(Graphics g)
    {
        for (int i = 0; i < Known.Length; i++)
        {
            var (name, type) = Known[i];
            var (x, y) = Place(i);
            var r = R(130 + x, 72 + y, 176, 60);
            string id = "service:" + name;
            if (Hot(id)) { Fill(g, r, 16, Color.FromArgb(40, Accent)); Edge(g, r, 16, Accent, 1.6f); }
            _areas.Add(new(id, r, () => _connect(type)));
        }
    }

    private Bitmap Services(Size size) => Blank(size, g =>
    {
        var hub = new PointF(S(370), S(186));
        using var line = new Pen(Color.FromArgb(120, Accent), S(1.4f)) { DashStyle = DashStyle.Dash };
        for (int i = 0; i < Known.Length; i++)
        {
            var (x, y) = Place(i);
            var r = R(x, y, 176, 60);
            var from = new PointF(i % 2 == 0 ? r.Right : r.X, r.Y + r.Height / 2);
            float bend = S(i % 2 == 0 ? 60 : -60);
            g.DrawBezier(line, from, new(from.X + bend, from.Y), new(hub.X - bend, hub.Y), hub);
            Fill(g, r, 16, Color.FromArgb(236, 0x12, 0x20, 0x35)); Edge(g, r, 16, Color.FromArgb(110, Accent));
            Say(g, Known[i].Name, F(16.5f, true), Canvas.Text, r);
        }
        var center = R(370 - 46, 186 - 46, 92, 92);
        Glow(g, center, 28, 30);
        Fill(g, center, 28, Accent);
        WidgetIcons.Draw(g, "calendar", R(370 - 25, 186 - 25, 50, 50), Ink);
    });

    private Bitmap Tray(Size size) => Blank(size, g =>
    {
        const float Bar = 62;
        bool above = OperatingSystem.IsMacOS(); // The menu bar of a Mac.
        float top = above ? 0 : 372 - Bar, middle = top + Bar / 2;
        using (var bar = new SolidBrush(Color.FromArgb(240, 0x16, 0x20, 0x30))) g.FillRectangle(bar, 0, S(top), size.Width, S(Bar) + 1);
        // The taskbar follows the language of Windows, not of this app, so it is drawn as most people see it.
        Say(g, "12:30", F(16), Canvas.Text, R(740 - 100, top, 84, Bar));
        if (!above)
            using (var pen = new Pen(Canvas.Muted, S(2)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(pen, new PointF[] { new(S(526), S(middle + 3)), new(S(532), S(middle - 3)), new(S(538), S(middle + 3)) });
        var icon = R(594 - 25, middle - 25, 50, 50);
        Glow(g, icon, 25, 26);
        Fill(g, icon, 24.9f, Color.FromArgb(70, Accent));
        using (var logo = AppIcon.Load((int)Math.Round(S(30))))
        using (var picture = logo.ToBitmap())
            g.DrawImage(picture, R(594 - 15, middle - 15, 30, 30));

        string[] items = { "Arrange widgets", "Background", "Connect services", "Refresh now" };
        float y = above ? 78 : 100;
        var menu = R(366, y, 250, 194);
        Glow(g, menu, 14, 10);
        Fill(g, menu, 14, Color.FromArgb(250, 0x1C, 0x28, 0x3A)); Edge(g, menu, 14, Color.FromArgb(60, 255, 255, 255));
        Fill(g, R(374, y + 8, 234, 44), 9, Color.FromArgb(60, Accent));
        for (int i = 0; i < items.Length; i++) SayStart(g, Lang.T(items[i]), F(16.5f), Canvas.Text, R(390, y + 8 + i * 44.5f, 202, 44));
    });

    // ---- small tools -----------------------------------------------------------------------------------------------

    private void Fill(Graphics g, RectangleF r, float radius, Color color)
    {
        using var path = Canvas.Rounded(r, S(radius));
        using var brush = new SolidBrush(color);
        g.FillPath(brush, path);
    }

    private void Edge(Graphics g, RectangleF r, float radius, Color color, float width = 1)
    {
        using var path = Canvas.Rounded(r, S(radius));
        using var pen = new Pen(color, Math.Max(1, S(width)));
        g.DrawPath(pen, path);
    }

    private void Glow(Graphics g, RectangleF r, float radius, int strength) => Canvas.Glow(g, r, S(radius), S(4), Accent, strength);

    private static StringFormat Format(StringAlignment side, bool wrap) => new((wrap ? 0 : StringFormatFlags.NoWrap) | (Lang.Rtl ? StringFormatFlags.DirectionRightToLeft : 0))
    { Alignment = side, LineAlignment = wrap ? StringAlignment.Near : StringAlignment.Center, Trimming = StringTrimming.EllipsisWord };

    private static void Write(Graphics g, string text, Font font, Color color, RectangleF r, StringFormat format)
    {
        using var brush = new SolidBrush(color);
        g.DrawString(text, font, brush, r, format);
        format.Dispose();
    }

    private static void Say(Graphics g, string text, Font font, Color color, RectangleF r) => Write(g, text, font, color, r, Format(StringAlignment.Center, false));
    /// <summary>The wanted size, or a little less when the text would not fit.</summary>
    private Font Fitting(Graphics g, string text, float size, bool strong, float width)
    {
        while (size > 11 && g.MeasureString(text, F(size, strong)).Width > S(width)) size -= 0.5f;
        return F(size, strong);
    }

    private static void SayStart(Graphics g, string text, Font font, Color color, RectangleF r) => Write(g, text, font, color, r, Format(StringAlignment.Near, false));
    private static void SayWrapped(Graphics g, string text, Font font, Color color, RectangleF r) => Write(g, text, font, color, r, Format(StringAlignment.Center, true));

    // ---- pictures for the documentation ----------------------------------------------------------------------------

    /// <summary>Draws one page to a file, with pretended screens. Nothing is saved or shown.</summary>
    public static void SavePicture(string path, float scale, string language, int screens, int page, int active, string background)
    {
        int P(int units) => (int)(units * scale);
        Lang.Set(language);
        var monitors = Enumerable.Range(0, screens).Select(i => new Native.Monitor(new Rectangle(i * P(1920), 0, P(1920), P(1080)), new Rectangle(i * P(1920), 0, P(1920), P(1032)), scale, i == 0)).ToList();
        using var window = new Welcome(monitors, null, true, (background, ""), _ => { }, (_, _) => { }, _ => { }, _ => { }, () => { });
        window._at = Math.Clamp(page, 0, window._pages.Length - 1); window._screen = Math.Clamp(active, 0, screens - 1);
        using var picture = new Bitmap(window.Width, window.Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(picture)) window.Paint(g);
        picture.Save(path, ImageFormat.Png);
    }
}
