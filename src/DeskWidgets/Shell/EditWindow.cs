using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Windows.Forms;

namespace DeskWidgets;

/// <summary>One monitor while its widgets are being arranged: drawing and input. The decisions are in <see cref="Editor"/>.</summary>
internal sealed class EditWindow : Form
{
    private enum Part { None, Item, Corner, Hide, Settings, Bar, BarButton, Panel, Card, CardDelete, PanelClose, Tray, Background }
    private readonly record struct Hit(Part Part, EditItem? Item = null, int Index = -1);
    private sealed record BarButton(string Text, Action Click, bool Primary, bool Enabled) { public RectangleF Rect; }

    private static readonly Color Panel = Color.FromArgb(0x1A, 0x21, 0x2D), Edge = Color.FromArgb(0x33, 0x3E, 0x4F), Ink = Color.FromArgb(0x0B, 0x10, 0x18);

    private readonly Editor _editor;
    private readonly bool _main;
    private readonly float _dpi;
    private readonly Point _offset;
    private readonly FontCache _fonts = new();
    private readonly Dictionary<Widget, (Size Size, float Scale, Bitmap Picture)> _pictures = new();
    private readonly Dictionary<string, Bitmap> _samples = new();
    private Hit _hover, _pressed;
    private Point _down;
    private PointF _barMoved;
    private PointF _barBefore;
    private float _scroll;
    private bool _allowClose;

    public readonly Native.Monitor Monitor;
    public readonly EditScreen Screen;

    public EditWindow(Editor editor, EditScreen screen, Native.Monitor monitor, bool main)
    {
        _editor = editor; Screen = screen; Monitor = monitor; _main = main; _dpi = monitor.Scale;
        _offset = new Point(monitor.Work.X - monitor.Bounds.X, monitor.Work.Y - monitor.Bounds.Y);
        Text = Lang.T("Arrange widgets");
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; KeyPreview = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = editor.Config.BgFrom;
        Bounds = monitor.Work; // The taskbar stays visible.
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    // The size it is meant to have. Windows limits the real one to the screen, which must not cut a picture for the documentation.
    private new int Width => Monitor.Work.Width;
    private new int Height => Monitor.Work.Height;
    public void DrawTo(Graphics g) => OnPaint(new PaintEventArgs(g, new Rectangle(0, 0, Width, Height)));

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Bounds = Monitor.Work; }
    protected override void OnDpiChanged(DpiChangedEventArgs e) { e.Cancel = true; base.OnDpiChanged(e); }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_allowClose && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; BeginInvoke(_editor.Cancel); } // Alt+F4.
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        _allowClose = true;
        base.Dispose(disposing);
        if (!disposing) return;
        ForgetPictures();
        foreach (var b in _samples.Values) b.Dispose();
        _samples.Clear();
        _fonts.Dispose(); _languages?.Dispose();
    }

    // ---- units and pixels ------------------------------------------------------------------------------------------

    private float S(float v) => v * _dpi;
    public PointF ToUnits(Point p) => new(p.X / _dpi, p.Y / _dpi);
    private RectangleF Px(RectangleF r) => new(r.X * _dpi, r.Y * _dpi, r.Width * _dpi, r.Height * _dpi);
    private Font F(float size, FontStyle style = FontStyle.Regular, string family = "Segoe UI") => _fonts.Get(family, S(size), style);

    /// <summary>The item with its frame, handles and glow.</summary>
    public void InvalidateItem(EditItem item)
    {
        var r = Rectangle.Ceiling(Px(item.Shown));
        r.Inflate((int)S(26), (int)S(26));
        Invalidate(r);
    }

    public void ForgetPictures()
    {
        foreach (var p in _pictures.Values) p.Picture.Dispose();
        _pictures.Clear();
        _back?.Dispose(); _ownPicture?.Dispose();
        _back = _ownPicture = null;
    }

    public void Refresh(Widget widget)
    {
        if (_pictures.Remove(widget, out var old)) old.Picture.Dispose();
        if (Screen.Items.Find(i => i.Widget == widget) is { } item) InvalidateItem(item);
    }

    // ---- drawing ---------------------------------------------------------------------------------------------------

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        try
        {
            float fade = _editor.Fade;
            if (fade < 1) DrawBack(g, e.ClipRectangle, fade);
            else
            {
                if (_back == null)
                {
                    _back = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
                    using var b = Graphics.FromImage(_back);
                    DrawBack(b, new Rectangle(0, 0, Width, Height), 1);
                }
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(_back, e.ClipRectangle, e.ClipRectangle, GraphicsUnit.Pixel);
                g.CompositingMode = CompositingMode.SourceOver;
            }
            Renderer.Quality(g);

            var moving = _editor.Moving;
            foreach (var i in Screen.Items) if (i != moving || _editor.Resizing) DrawItem(g, e.ClipRectangle, i, fade);
            if (_editor.LandingOn == this) DrawGuides(g);
            if (moving != null && !_editor.Resizing) DrawHeld(g, moving);
            else if (_main && moving == null)
            {
                if (_editor.GalleryOpen) DrawGallery(g); else { DrawBar(g, fade); if (_editor.BackgroundsOpen && !_editor.Asking) DrawTray(g); }
            }
        }
        catch (Exception ex) { Log.Write("arrange: " + ex.Message); }
    }

    /// <summary>Kept as a picture while arranging, so that a drag repaints quickly on large screens.</summary>
    private Bitmap? _back, _ownPicture;

    private void DrawBack(Graphics g, Rectangle clip, float fade)
    {
        if (_ownPicture == null && _editor.Config.Background == Backdrop.Own) _ownPicture = Backdrop.Load(_editor.Config.BackgroundFile, Monitor.Bounds.Size);
        g.TranslateTransform(-_offset.X, -_offset.Y);
        Renderer.DrawBackground(g, new Rectangle(clip.Location + (Size)_offset, clip.Size), Monitor.Bounds.Size, _editor.Config, _ownPicture);
        g.ResetTransform();
        Renderer.Quality(g);
        DrawGrid(g, clip, fade);
        DrawIcons(g, fade);
    }

    private static Color A(Color c, float part) => Color.FromArgb((int)(c.A * Math.Clamp(part, 0, 1)), c);

    private void DrawGrid(Graphics g, Rectangle clip, float fade)
    {
        const int Step = 40;
        using var dot = new SolidBrush(Color.FromArgb((int)(26 * fade), 255, 255, 255));
        float step = S(Step), size = Math.Max(1, S(1.6f));
        for (float x = MathF.Floor(clip.Left / step) * step; x < clip.Right; x += step)
            for (float y = MathF.Floor(clip.Top / step) * step; y < clip.Bottom; y += step) g.FillRectangle(dot, x, y, size, size);
    }

    /// <summary>The real icons are covered, so their places are marked.</summary>
    private void DrawIcons(Graphics g, float fade)
    {
        using var fill = new SolidBrush(Color.FromArgb((int)(22 * fade), 255, 255, 255));
        foreach (var icon in Screen.Icons)
        {
            var r = Px(icon);
            float side = Math.Min(r.Width, r.Height) * 0.42f;
            using var square = Canvas.Rounded(new RectangleF(r.X + (r.Width - side) / 2, r.Y + r.Height * 0.12f, side, side), S(7));
            using var name = Canvas.Rounded(new RectangleF(r.X + r.Width * 0.22f, r.Y + r.Height * 0.12f + side + S(9), r.Width * 0.56f, S(7)), S(3));
            g.FillPath(fill, square); g.FillPath(fill, name);
        }
    }

    private const int Pad = 6;

    /// <summary>The widget as a picture, drawn again only when its size or content changes.</summary>
    private Bitmap Picture(EditItem item)
    {
        var size = new Size(Math.Max(1, (int)MathF.Round(S(item.Rect.Width))), Math.Max(1, (int)MathF.Round(S(item.Rect.Height))));
        float scale = item.Scale * _dpi;
        if (_pictures.TryGetValue(item.Widget, out var known))
        {
            if (known.Size == size && known.Scale == scale) return known.Picture;
            known.Picture.Dispose();
        }
        using var fonts = new FontCache();
        var picture = Render(item.Widget, size, scale, fonts);
        _pictures[item.Widget] = (size, scale, picture);
        return picture;
    }

    private Bitmap Render(Widget widget, Size size, float scale, FontCache fonts)
    {
        var picture = new Bitmap(size.Width + Pad * 2, size.Height + Pad * 2, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(picture);
        Renderer.Quality(g);
        try { widget.Draw(new Canvas(g, new Rectangle(new Point(Pad, Pad), size), scale, _editor.Config, fonts)); }
        catch (Exception ex) { Log.Write($"draw {widget.Id}: {ex.GetType().Name}: {ex.Message}"); }
        return picture;
    }

    private void DrawPicture(Graphics g, EditItem item, RectangleF to, float opacity = 1)
    {
        var picture = Picture(item);
        float fx = to.Width / (picture.Width - Pad * 2), fy = to.Height / (picture.Height - Pad * 2);
        if (opacity >= 1 && Math.Abs(fx - 1) < 0.01f && Math.Abs(fy - 1) < 0.01f) { g.DrawImageUnscaled(picture, (int)MathF.Round(to.X) - Pad, (int)MathF.Round(to.Y) - Pad); return; }
        using var look = new ImageAttributes();
        look.SetColorMatrix(new ColorMatrix { Matrix33 = opacity });
        g.DrawImage(picture, Rectangle.Round(new RectangleF(to.X - Pad * fx, to.Y - Pad * fy, picture.Width * fx, picture.Height * fy)), 0, 0, picture.Width, picture.Height, GraphicsUnit.Pixel, look);
    }

    private RectangleF Frame(RectangleF units) { var r = Px(units); r.Inflate(S(6), S(6)); return r; }

    private void DrawItem(Graphics g, Rectangle clip, EditItem item, float fade)
    {
        var frame = Frame(item.Shown);
        if (!frame.IntersectsWith(RectangleF.Inflate(clip, S(26), S(26)))) return;
        bool active = item == _editor.Selected || _editor.Moving == null && _hover.Item == item;
        using (var path = Canvas.Rounded(frame, S(12)))
        {
            using var fill = new SolidBrush(Color.FromArgb((int)((active ? 20 : 8) * fade), 255, 255, 255));
            g.FillPath(fill, path);
            DrawPicture(g, item, Px(item.Shown));
            using var pen = new Pen(active ? A(_editor.Config.Accent, fade) : Color.FromArgb((int)(46 * fade), 255, 255, 255), Math.Max(1, S(active ? 1.8f : 1)));
            g.DrawPath(pen, path);
        }
        if (!active || _editor.Moving != null && !_editor.Resizing) return;

        var corner = CornerOf(item);
        using (var dot = new SolidBrush(_editor.Config.Accent)) g.FillEllipse(dot, corner);
        using (var ring = new Pen(Ink, S(2.5f))) g.DrawEllipse(ring, corner);
        if (_editor.Resizing) { Pill(g, MathF.Round(item.Scale * 100) + "%", new PointF(frame.X + frame.Width / 2, frame.Bottom - S(22))); return; }
        RoundButton(g, HideOf(item), "\uE711", _hover == new Hit(Part.Hide, item) ? Canvas.Bad : Panel);
        if (item.Widget.Fields.Length > 0) RoundButton(g, SettingsOf(item), "\uE713", _hover == new Hit(Part.Settings, item) ? _editor.Config.Accent : Panel);
    }

    private RectangleF CornerOf(EditItem i) { var f = Frame(i.Shown); return new(f.Right - S(9), f.Bottom - S(9), S(18), S(18)); }
    private RectangleF HideOf(EditItem i) { var f = Frame(i.Shown); return new(Lang.Rtl ? f.Left - S(15) : f.Right - S(15), f.Top - S(15), S(30), S(30)); }
    private RectangleF SettingsOf(EditItem i) { var r = HideOf(i); r.X += Lang.Rtl ? S(36) : -S(36); return r; }

    private void RoundButton(Graphics g, RectangleF r, string glyph, Color fill)
    {
        using var brush = new SolidBrush(fill);
        using var pen = new Pen(Edge, Math.Max(1, S(1)));
        g.FillEllipse(brush, r); g.DrawEllipse(pen, r);
        Centered(g, glyph, F(13, FontStyle.Regular, "Segoe MDL2 Assets"), fill == Panel ? Canvas.Text : Ink, r); // Part of Windows 10 and 11.
    }

    private void Pill(Graphics g, string text, PointF center)
    {
        var font = F(15, FontStyle.Bold);
        float w = g.MeasureString(text, font).Width + S(20), h = S(30);
        var r = new RectangleF(center.X - w / 2, center.Y - h / 2, w, h);
        using var path = Canvas.Rounded(r, h / 2 - 1);
        using var fill = new SolidBrush(_editor.Config.Accent);
        g.FillPath(fill, path);
        Centered(g, text, font, Ink, r);
    }

    private RectangleF HeldRect(EditItem item)
    {
        var owner = _editor.LandingOn!;
        var at = PointToClient(owner.PointToScreen(Point.Round(new PointF(item.Shown.X * owner._dpi, item.Shown.Y * owner._dpi))));
        return new RectangleF(at.X, at.Y, S(item.Shown.Width), S(item.Shown.Height));
    }

    /// <summary>Repaints only what a drag touches. Called before and after each step.</summary>
    public void InvalidateDrag(EditItem item)
    {
        if (_editor.LandingOn == null) return;
        void Mark(RectangleF r, float around) { var area = Rectangle.Ceiling(r); area.Inflate((int)S(around), (int)S(around)); if (area.IntersectsWith(new Rectangle(0, 0, Width, Height))) Invalidate(area); }
        if (_editor.Resizing) { if (_editor.LandingOn == this) InvalidateItem(item); return; }
        Mark(HeldRect(item), 34);
        if (_editor.LandingOn != this) return;
        Mark(Px(item.Rect), 12);
        foreach (var guide in _editor.Guides) Mark(guide.Vertical ? new RectangleF(S(guide.At), 0, 1, Height) : new RectangleF(0, S(guide.At), Width, 1), 2);
    }

    private void DrawHeld(Graphics g, EditItem item)
    {
        // Every window draws it, so it is whole while it crosses from one monitor to another.
        var owner = _editor.LandingOn!;
        if (owner == this && !_editor.NoRoom)
        {
            using var place = Canvas.Rounded(Frame(item.Rect), S(12));
            using var fill = new SolidBrush(Color.FromArgb(34, _editor.Config.Accent));
            using var pen = new Pen(_editor.Config.Accent, S(1.8f)) { DashStyle = DashStyle.Dash };
            g.FillPath(fill, place); g.DrawPath(pen, place);
        }
        var r = HeldRect(item);
        var frame = r; frame.Inflate(S(6), S(6));
        if (!frame.IntersectsWith(new Rectangle(0, 0, Width, Height))) return;
        for (int i = 4; i > 0; i--)
        {
            var glow = frame; glow.Offset(0, S(6)); glow.Inflate(S(i * 3), S(i * 3));
            using var shade = Canvas.Rounded(glow, S(12 + i * 3));
            using var dark = new SolidBrush(Color.FromArgb(26, 0, 0, 0));
            g.FillPath(dark, shade);
        }
        using var path = Canvas.Rounded(frame, S(12));
        using var back = new SolidBrush(Color.FromArgb(215, Panel));
        using var edge = new Pen(_editor.NoRoom ? Canvas.Bad : _editor.Config.Accent, S(1.8f));
        g.FillPath(back, path);
        DrawPicture(g, item, r);
        g.DrawPath(edge, path);
    }

    private void DrawGuides(Graphics g)
    {
        using var pen = new Pen(Color.FromArgb(170, _editor.Config.Accent), Math.Max(1, S(1)));
        foreach (var guide in _editor.Guides)
            if (guide.Vertical) g.DrawLine(pen, S(guide.At), 0, S(guide.At), Height);
            else g.DrawLine(pen, 0, S(guide.At), Width, S(guide.At));
    }

    // ---- text ------------------------------------------------------------------------------------------------------

    private static bool HasRtl(string s) => s.Any(Lang.IsRtl);

    private static void Centered(Graphics g, string text, Font font, Color color, RectangleF r)
    {
        using var format = new StringFormat(StringFormatFlags.NoWrap | (HasRtl(text) ? StringFormatFlags.DirectionRightToLeft : 0)) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
        using var brush = new SolidBrush(color);
        g.DrawString(text, font, brush, r, format);
    }

    /// <summary>Text from the side where reading starts.</summary>
    private static void Start(Graphics g, string text, Font font, Color color, RectangleF r)
    {
        bool rtl = HasRtl(text);
        using var format = new StringFormat(rtl ? StringFormatFlags.DirectionRightToLeft : 0) { Alignment = rtl == Lang.Rtl ? StringAlignment.Near : StringAlignment.Far, Trimming = StringTrimming.EllipsisWord };
        using var brush = new SolidBrush(color);
        g.DrawString(text, font, brush, r, format);
    }

    private static Color Mix(Color a, Color b, float t) => Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    // ---- the bar ---------------------------------------------------------------------------------------------------

    private RectangleF _bar;
    private List<BarButton> _buttons = new();

    private PointF? _barPlace;
    private int _barFor;
    private int Rests() { var hash = new HashCode(); foreach (var i in Screen.Items) hash.Add(i.Rect); return hash.ToHashCode(); }

    /// <summary>The bar with its light and its note, for the pulse of the first run.</summary>
    public void InvalidateBar() { if (_main) Invalidate(Rectangle.Ceiling(RectangleF.Inflate(_bar, S(40), S(60)))); }

    /// <summary>Where the bar covers the least of the widgets, near the middle if possible. Chosen again only when widgets came to rest under it.</summary>
    private PointF FreePlace(float width)
    {
        float middle = (Width - width) / 2, least = float.MaxValue;
        var best = new PointF(middle, S(18));
        for (float y = S(18); y < Height - S(130); y += S(20))
            for (float x = S(20); x < Width - width; x += S(20))
            {
                var place = new RectangleF(x, y, width, S(112));
                float cost = Screen.Items.Sum(i => { var r = RectangleF.Intersect(place, Px(i.Rect)); return r.Width * r.Height; }) + Math.Abs(x - middle) * _dpi * 4;
                if (cost < least - 1) { least = cost; best = place.Location; }
            }
        return best;
    }

    private void LayBar(Graphics g)
    {
        _buttons = _editor.Asking
            ? new()
            {
                new(Lang.T("Keep editing"), () => { _editor.Asking = false; _editor.Repaint(); }, true, true),
                new(Lang.T("Discard"), _editor.Cancel, false, true),
            }
            : new()
            {
                new("+  " + Lang.T("Add widget"), _editor.ToggleGallery, false, true),
                new(Lang.T("Background"), _editor.ToggleBackgrounds, false, true),
                new(Lang.T("Tidy up"), _editor.Tidy, false, _editor.Session.Screens.Exists(s => s.Items.Count > 0)),
                new(Lang.T("Undo"), _editor.Undo, false, _editor.Session.Changed),
                new(Lang.Name + "  ▾", ShowLanguages, false, true),
                new(Lang.T("Cancel"), _editor.Cancel, false, true),
                new(Lang.T("Save"), _editor.Save, true, true),
            };
        var font = F(17, FontStyle.Regular, "Segoe UI Semibold");
        float gap = S(8), height = S(44), width = S(26);
        var widths = _buttons.ConvertAll(b => g.MeasureString(b.Text, font).Width + S(30));
        float question = _editor.Asking ? g.MeasureString(Lang.T("Discard the changes?"), font).Width + S(16) : 0;
        width += widths.Sum() + gap * (_buttons.Count - 1) + question + S(14);
        // Not while something is dragged, and never after the user put the bar somewhere.
        if (_barPlace != null && _barMoved.IsEmpty && _editor.Moving == null && _barFor != Rests() && Screen.Items.Exists(i => Px(i.Rect).IntersectsWith(_bar))) _barPlace = null;
        if (_barPlace == null) _barFor = Rests();
        var place = _barPlace ??= FreePlace(width);
        float x = Math.Clamp(place.X + _barMoved.X, 0, Math.Max(0, Width - width)), y = Math.Clamp(place.Y + _barMoved.Y, 0, Height - height - S(20));
        _bar = new RectangleF(x, y, width, height + S(20));
        float at = S(26) + question;
        for (int i = 0; i < _buttons.Count; i++)
        {
            float left = Lang.Rtl ? _bar.Right - at - widths[i] : _bar.X + at;
            _buttons[i].Rect = new RectangleF(left, _bar.Y + S(10), widths[i], height);
            at += widths[i] + gap;
        }
    }

    private ContextMenuStrip? _languages;

    /// <summary>Under the button that names the language in use, also for someone who cannot read it.</summary>
    private void ShowLanguages()
    {
        int at = _buttons.FindIndex(b => b.Click == ShowLanguages);
        if (at < 0) return;
        _languages?.Dispose();
        _languages = new ContextMenuStrip { ShowImageMargin = false, ShowCheckMargin = true };
        foreach (var (code, name) in Lang.Choices)
            _languages.Items.Add(new ToolStripMenuItem(name, null, (_, _) => BeginInvoke(() => _editor.SwitchLanguage(code))) { Checked = code == Lang.Code });
        var r = _buttons[at].Rect;
        _languages.Show(this, new Point((int)r.X, (int)(r.Bottom + S(6))));
    }

    private void DrawBar(Graphics g, float fade)
    {
        LayBar(g);
        bool urge = _editor.Urging && !_editor.Asking;
        float pulse = urge ? _editor.Pulse : 0;
        if (urge) Canvas.Glow(g, _bar, S(18), S(6), _editor.Config.Accent, 10 + 80 * pulse);
        using (var path = Canvas.Rounded(_bar, S(18)))
        {
            using var fill = new SolidBrush(A(Color.FromArgb(244, Panel), fade));
            using var pen = urge ? new Pen(Color.FromArgb((int)(70 + 185 * pulse), _editor.Config.Accent), S(1 + 1.4f * pulse)) : new Pen(A(Edge, fade), Math.Max(1, S(1)));
            g.FillPath(fill, path); g.DrawPath(pen, path);
        }
        using (var dots = new SolidBrush(A(Canvas.Muted, fade)))
            for (int i = 0; i < 6; i++)
            {
                float dx = S(10 + i % 2 * 7);
                g.FillEllipse(dots, Lang.Rtl ? _bar.Right - dx - S(3) : _bar.X + dx, _bar.Y + _bar.Height / 2 - S(9) + i / 2 * S(8), S(3), S(3));
            }
        var font = F(17, FontStyle.Regular, "Segoe UI Semibold");
        if (_editor.Asking)
        {
            float w = g.MeasureString(Lang.T("Discard the changes?"), font).Width + S(8);
            Centered(g, Lang.T("Discard the changes?"), font, A(Canvas.Text, fade), new RectangleF(Lang.Rtl ? _bar.Right - S(26) - w : _bar.X + S(26), _bar.Y, w, _bar.Height));
        }
        for (int i = 0; i < _buttons.Count; i++)
        {
            var b = _buttons[i];
            bool hot = b.Enabled && _hover == new Hit(Part.BarButton, null, i);
            using var path = Canvas.Rounded(b.Rect, S(11));
            if (urge && b.Primary) Canvas.Glow(g, b.Rect, S(11), S(3.4f), Color.White, 90 * pulse);
            Color fill = b.Primary ? hot || pulse > 0 ? Mix(_editor.Config.Accent, Color.White, hot ? 0.4f : 0.5f * pulse) : _editor.Config.Accent : hot ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(14, 255, 255, 255);
            using var brush = new SolidBrush(A(fill, fade));
            g.FillPath(brush, path);
            Centered(g, b.Text, font, A(b.Primary ? Ink : b.Enabled ? Canvas.Text : Color.FromArgb(0x55, 0x5F, 0x6E), fade), b.Rect);
        }

        string? note = _editor.Message ?? (urge ? Lang.T("To start using DeskWidgets, press Save") : null) ?? (_editor.Session.Changed || _editor.GalleryOpen ? null : Lang.T("Drag a widget to move it. Drag its corner to change its size."));
        if (note == null || _editor.BackgroundsOpen) return;
        var small = F(16);
        float nw = g.MeasureString(note, small).Width + S(28), nh = S(34);
        var r = new RectangleF(_bar.X + (_bar.Width - nw) / 2, _bar.Bottom + S(8) + nh > Height ? _bar.Y - S(8) - nh : _bar.Bottom + S(8), nw, nh);
        using var bubble = Canvas.Rounded(r, nh / 2 - 1);
        using var shade = new SolidBrush(A(Color.FromArgb(225, 0x10, 0x15, 0x1E), fade));
        g.FillPath(shade, bubble);
        if (urge) { using var line = new Pen(Color.FromArgb((int)(60 + 150 * pulse), _editor.Config.Accent), S(1.2f)); g.DrawPath(line, bubble); }
        Centered(g, note, small, A(Canvas.Text, fade), r);
    }

    // ---- the backgrounds -------------------------------------------------------------------------------------------

    private RectangleF _tray;
    private readonly List<(string Id, RectangleF Rect)> _choices = new();

    /// <summary>A narrow tray under the bar: the desktop itself is the preview, so it is not dimmed.</summary>
    private void DrawTray(Graphics g)
    {
        int count = Backdrop.All.Length + 1;
        float gap = S(10), pad = S(14), wide = Math.Min(S(136), (Width - S(24) - pad * 2 - gap * (count - 1)) / count), high = wide * 9 / 16, name = S(26);
        float width = pad * 2 + count * wide + (count - 1) * gap, height = pad * 2 + high + name;
        float x = Math.Clamp(_bar.X + (_bar.Width - width) / 2, S(6), Width - width - S(6));
        float y = _bar.Bottom + S(8) + height > Height ? _bar.Y - S(8) - height : _bar.Bottom + S(8);
        _tray = new RectangleF(x, y, width, height);
        using (var path = Canvas.Rounded(_tray, S(18)))
        {
            using var fill = new SolidBrush(Color.FromArgb(244, Panel));
            using var pen = new Pen(Edge, Math.Max(1, S(1)));
            g.FillPath(fill, path); g.DrawPath(pen, path);
        }
        _choices.Clear();
        for (int i = 0; i < count; i++)
        {
            var design = i < Backdrop.All.Length ? Backdrop.All[i] : null;
            string id = design?.Id ?? Backdrop.Own;
            int at = Lang.Rtl ? count - 1 - i : i;
            var r = new RectangleF(x + pad + at * (wide + gap), y + pad, wide, high);
            _choices.Add((id, new RectangleF(r.X, r.Y, r.Width, r.Height + name)));
            bool chosen = _editor.Config.Background == id, hot = _hover == new Hit(Part.Background, null, i);
            using var frame = Canvas.Rounded(r, S(9));
            if (design != null)
            {
                using var picture = new TextureBrush(Thumbnail(design, Size.Ceiling(r.Size)), WrapMode.Clamp);
                picture.TranslateTransform(r.X, r.Y);
                g.FillPath(picture, frame);
            }
            else
            {
                using var empty = new SolidBrush(Color.FromArgb(hot ? 40 : 20, 255, 255, 255));
                g.FillPath(empty, frame);
                Centered(g, "\uE8B9", F(24, FontStyle.Regular, "Segoe MDL2 Assets"), Canvas.Text, r);
            }
            using var edge = new Pen(chosen ? _editor.Config.Accent : Color.FromArgb(hot ? 130 : 45, 255, 255, 255), S(chosen ? 2.6f : 1.2f));
            g.DrawPath(edge, frame);
            Centered(g, Lang.T(design?.Name ?? "Your picture"), F(14, chosen ? FontStyle.Bold : FontStyle.Regular), chosen ? Canvas.Text : Canvas.Muted, new RectangleF(r.X - gap / 2, r.Bottom + S(4), r.Width + gap, name));
        }
    }

    private Bitmap Thumbnail(Backdrop design, Size size)
    {
        string key = "background:" + design.Id + size;
        if (_samples.TryGetValue(key, out var known)) return known;
        // Drawn larger and reduced, so that the lines keep their proportions.
        var large = new Size(size.Width * 4, size.Height * 4);
        using var whole = new Bitmap(large.Width, large.Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(whole)) design.Draw(g, new Rectangle(Point.Empty, large), large, design.From, design.To, design.Accent);
        var small = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(small)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.DrawImage(whole, new Rectangle(Point.Empty, size)); }
        return _samples[key] = small;
    }

    // ---- the Add widget panel --------------------------------------------------------------------------------------

    private const float CardW = 236, CardH = 214, CardGap = 14, PanelPad = 24, PanelTop = 74;
    private RectangleF _panel, _close;
    private int _columns;
    private float _scrollMost;

    private void LayPanel()
    {
        _columns = Math.Clamp((int)((Width / _dpi - 80 - PanelPad * 2) / (CardW + CardGap)), 1, 4);
        int rows = (_editor.Gallery.Count + _columns - 1) / _columns;
        float width = PanelPad * 2 + _columns * CardW + (_columns - 1) * CardGap, content = rows * (CardH + CardGap) - CardGap;
        float height = Math.Min(PanelTop + content + PanelPad, Height / _dpi - 170);
        _scrollMost = Math.Max(0, PanelTop + content + PanelPad - height);
        _scroll = Math.Clamp(_scroll, 0, _scrollMost);
        _panel = Px(new RectangleF((Width / _dpi - width) / 2, Math.Max(120, (Height / _dpi - height) / 2 + 40), width, height));
        _close = new RectangleF(Lang.Rtl ? _panel.X + S(18) : _panel.Right - S(54), _panel.Y + S(20), S(36), S(36));
    }

    private RectangleF CardRect(int i)
    {
        int column = i % _columns, row = i / _columns;
        if (Lang.Rtl) column = _columns - 1 - column;
        return new RectangleF(_panel.X + S(PanelPad + column * (CardW + CardGap)), _panel.Y + S(PanelTop + row * (CardH + CardGap) - _scroll), S(CardW), S(CardH));
    }

    private RectangleF CardDelete(RectangleF card) => new(Lang.Rtl ? card.X + S(8) : card.Right - S(36), card.Y + S(8), S(28), S(28));
    private RectangleF PanelBody => new(_panel.X, _panel.Y + S(PanelTop - 4), _panel.Width, _panel.Height - S(PanelTop));

    private void DrawGallery(Graphics g)
    {
        LayPanel();
        using (var dim = new SolidBrush(Color.FromArgb(120, 0, 0, 0))) g.FillRectangle(dim, new Rectangle(0, 0, Width, Height));
        using (var path = Canvas.Rounded(_panel, S(22)))
        {
            using var fill = new SolidBrush(Color.FromArgb(250, 0x14, 0x1A, 0x25));
            using var pen = new Pen(Edge, Math.Max(1, S(1)));
            g.FillPath(fill, path); g.DrawPath(pen, path);
        }
        float pad = S(PanelPad), width = _panel.Width - pad * 2 - S(50), left = Lang.Rtl ? _panel.X + pad + S(50) : _panel.X + pad;
        Start(g, Lang.T("Add widget"), F(22, FontStyle.Regular, "Segoe UI Semibold"), Canvas.Text, new RectangleF(left, _panel.Y + S(12), width, S(34)));
        Start(g, Lang.T("Click to add, or drag to a place on the screen."), F(15), Canvas.Muted, new RectangleF(left, _panel.Y + S(43), width, S(24)));
        RoundButton(g, _close, "\uE711", _hover.Part == Part.PanelClose ? _editor.Config.Accent : Panel);

        var saved = g.Save();
        g.SetClip(PanelBody);
        for (int i = 0; i < _editor.Gallery.Count; i++)
        {
            var r = CardRect(i);
            if (!r.IntersectsWith(PanelBody)) continue;
            var card = _editor.Gallery[i];
            bool hot = _hover.Index == i && _hover.Part is Part.Card or Part.CardDelete;
            using var path = Canvas.Rounded(r, S(14));
            using var fill = new SolidBrush(Color.FromArgb(hot ? 34 : 16, 255, 255, 255));
            using var pen = new Pen(hot ? _editor.Config.Accent : Color.FromArgb(26, 255, 255, 255), Math.Max(1, S(hot ? 1.6f : 1)));
            g.FillPath(fill, path); g.DrawPath(pen, path);
            var picture = Sample(card);
            g.DrawImageUnscaled(picture, (int)(r.X + (r.Width - picture.Width) / 2), (int)(r.Y + S(12) + Math.Max(0, S(124) - picture.Height) / 2));
            Start(g, card.Name, F(16, FontStyle.Regular, "Segoe UI Semibold"), Canvas.Text, new RectangleF(r.X + S(10), r.Y + S(142), r.Width - S(20), S(24)));
            Start(g, card.About, F(13.5f), Canvas.Muted, new RectangleF(r.X + S(10), r.Y + S(166), r.Width - S(20), S(40)));
            if (card.CanDelete && hot) RoundButton(g, CardDelete(r), "\uE74D", _hover.Part == Part.CardDelete ? Canvas.Bad : Panel);
        }
        g.Restore(saved);
        if (_scrollMost <= 0) return;
        float track = PanelBody.Height - S(16), thumb = track * PanelBody.Height / (PanelBody.Height + S(_scrollMost));
        using var bar = Canvas.Rounded(new RectangleF(_panel.Right - S(11), PanelBody.Y + S(4) + (track - thumb) * _scroll / _scrollMost, S(5), thumb), S(2.4f));
        using var grey = new SolidBrush(Color.FromArgb(90, 255, 255, 255));
        g.FillPath(grey, bar);
    }

    private Bitmap Sample(GalleryCard card)
    {
        string key = (card.IsNew ? "new:" : "") + card.Id;
        if (_samples.TryGetValue(key, out var known)) return known;
        var w = card.Sample;
        // A tall widget shows its upper part, at a size that can still be recognised.
        float scale = Math.Max(Math.Min(Math.Min((CardW - 24) / w.Width, 124f / w.Height), 0.62f), Math.Min(0.38f, (CardW - 24) / w.Width)) * _dpi;
        using var fonts = new FontCache();
        using var whole = Render(w, new Size(Math.Max(1, (int)(w.Width * scale)), Math.Max(1, (int)(w.Height * scale))), scale, fonts);
        return _samples[key] = whole.Clone(new Rectangle(0, 0, whole.Width, Math.Min(whole.Height, (int)S(124))), whole.PixelFormat);
    }

    // ---- mouse -----------------------------------------------------------------------------------------------------

    private Hit HitTest(Point p)
    {
        if (_main)
        {
            if (!_editor.GalleryOpen)
            {
                for (int i = 0; i < _buttons.Count; i++) if (_buttons[i].Rect.Contains(p)) return new(Part.BarButton, null, i);
                if (_bar.Contains(p)) return new(Part.Bar);
                if (_editor.BackgroundsOpen && !_editor.Asking && _tray.Contains(p)) { int at = _choices.FindIndex(c => c.Rect.Contains(p)); return at < 0 ? new(Part.Tray) : new(Part.Background, null, at); }
            }
            else
            {
                if (_close.Contains(p)) return new(Part.PanelClose);
                if (PanelBody.Contains(p))
                    for (int i = 0; i < _editor.Gallery.Count; i++)
                    {
                        var r = CardRect(i);
                        if (r.Contains(p)) return new(_editor.Gallery[i].CanDelete && CardDelete(r).Contains(p) ? Part.CardDelete : Part.Card, null, i);
                    }
                return new(Part.Panel, null, _panel.Contains(p) ? 1 : 0);
            }
        }
        if (_editor.GalleryOpen) return default;
        // The handles of the active item reach over its neighbours.
        foreach (var item in new[] { _hover.Item, _editor.Selected })
        {
            if (item == null || !Screen.Items.Contains(item)) continue;
            if (HideOf(item).Contains(p)) return new(Part.Hide, item);
            if (item.Widget.Fields.Length > 0 && SettingsOf(item).Contains(p)) return new(Part.Settings, item);
            if (RectangleF.Inflate(CornerOf(item), S(5), S(5)).Contains(p)) return new(Part.Corner, item);
        }
        foreach (var item in Screen.Items) if (Frame(item.Shown).Contains(p)) return new(Part.Item, item);
        return default;
    }

    private void SetHover(Hit hit)
    {
        if (hit == _hover) return;
        if (_hover.Item != null) InvalidateItem(_hover.Item);
        if (hit.Item != null) InvalidateItem(hit.Item);
        if (_hover.Item == null || hit.Item == null)
        {
            if (_main) Invalidate(Rectangle.Ceiling(_bar));
            if (_editor.GalleryOpen) Invalidate(Rectangle.Ceiling(_panel));
            if (_editor.BackgroundsOpen) Invalidate(Rectangle.Ceiling(_tray));
        }
        _hover = hit;
        Cursor = hit.Part switch
        {
            Part.Item or Part.Bar => Cursors.SizeAll,
            Part.Corner => Cursors.SizeNWSE,
            Part.None or Part.Panel or Part.Tray => Cursors.Default,
            Part.BarButton when !_buttons[hit.Index].Enabled => Cursors.Default,
            _ => Cursors.Hand,
        };
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || _editor.Moving != null) return;
        SetHover(HitTest(e.Location));
        _pressed = _hover; _down = e.Location; _barBefore = _barMoved;
        if (_pressed.Item != _editor.Selected && !_editor.GalleryOpen && _pressed.Part is Part.None or Part.Item or Part.Corner) { _editor.Selected = _pressed.Item; _editor.Repaint(); }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        bool free = (ModifierKeys & Keys.Alt) != 0;
        if (_editor.Moving != null) { if (Capture) _editor.MoveTo(PointToScreen(e.Location), free); return; }
        if (_pressed.Part == Part.None || e.Button != MouseButtons.Left) { SetHover(HitTest(e.Location)); return; }
        if (_pressed.Part == Part.Bar)
        {
            _barMoved = new PointF(_barBefore.X + e.X - _down.X, _barBefore.Y + e.Y - _down.Y);
            Invalidate();
            return;
        }
        // A click with a shaking hand is not a drag.
        if (Math.Abs(e.X - _down.X) + Math.Abs(e.Y - _down.Y) < S(5)) return;
        if (_pressed.Part == Part.Card) { var card = _editor.Gallery[_pressed.Index]; _hover = default; _editor.StartFromGallery(card, this, e.Location); return; }
        if (_pressed.Item is not { } item || _pressed.Part is not (Part.Item or Part.Corner)) return;
        var at = ToUnits(_down);
        bool resize = _pressed.Part == Part.Corner;
        _editor.StartMove(item, resize ? new SizeF(item.Rect.Right - at.X, item.Rect.Bottom - at.Y) : new SizeF(at.X - item.Rect.X, at.Y - item.Rect.Y), resize);
        _editor.MoveTo(PointToScreen(e.Location), free);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        var pressed = _pressed;
        _pressed = default;
        if (_editor.Moving != null) { _editor.Drop(); return; }
        var hit = HitTest(e.Location);
        if (hit != pressed) return;
        // After this message, because an action may close the window or open another.
        void Later(Action act) => BeginInvoke(act);
        switch (hit.Part)
        {
            case Part.BarButton when _buttons[hit.Index].Enabled: Later(_buttons[hit.Index].Click); break;
            case Part.Hide: Later(() => _editor.Hide(hit.Item!)); break;
            case Part.Settings: Later(() => _editor.Settings(hit.Item!)); break;
            case Part.Background: string chosen = _choices[hit.Index].Id; Later(() => _editor.SetBackground(chosen)); break;
            case Part.PanelClose: case Part.Panel when hit.Index == 0: Later(_editor.ToggleGallery); break;
            case Part.Card: var card = _editor.Gallery[hit.Index]; Later(() => _editor.AddFromGallery(card, Screen)); break;
            case Part.CardDelete: var gone = _editor.Gallery[hit.Index]; Later(() => _editor.Delete(gone)); break;
        }
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        // Another window took the mouse in the middle of a drag.
        if (!Capture && _pressed.Part != Part.None && _editor.Moving != null) { _pressed = default; _editor.CancelMove(); }
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (HitTest(e.Location) is { Part: Part.Item, Item: { } item }) BeginInvoke(() => _editor.Settings(item));
    }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (_editor.Moving == null) SetHover(default); }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (_editor.Moving != null) return;
        if (_editor.GalleryOpen) { _scroll = Math.Clamp(_scroll - e.Delta * 0.7f, 0, _scrollMost); Invalidate(); return; }
        // Only on the selected widget, so that a stray turn of the wheel changes nothing.
        if (_editor.Selected is not { } item || _hover.Item != item) { _wheel = 0; return; }
        // A touchpad sends many small parts of what one notch of a wheel sends at once.
        _wheel += e.Delta;
        if (Math.Abs(_wheel) < 120) return;
        _editor.Scale(item, Math.Sign(_wheel) * 0.05f);
        _wheel = 0;
    }
    private int _wheel;

    // ---- keyboard --------------------------------------------------------------------------------------------------

    protected override bool ProcessCmdKey(ref Message msg, Keys keys)
    {
        float step = (keys & Keys.Shift) != 0 ? 1 : 10;
        switch (keys)
        {
            case Keys.Escape:
                if (_editor.Moving != null) { _pressed = default; _editor.CancelMove(); }
                else if (_editor.GalleryOpen) _editor.ToggleGallery();
                else if (_editor.BackgroundsOpen) _editor.ToggleBackgrounds();
                else if (_editor.Asking) { _editor.Asking = false; _editor.Repaint(); }
                else BeginInvoke(_editor.Cancel);
                return true;
            case Keys.Control | Keys.Z: if (_editor.Moving == null) _editor.Undo(); return true;
        }
        if (_editor.Moving != null || _editor.GalleryOpen || _editor.Asking) return base.ProcessCmdKey(ref msg, keys);
        switch (keys)
        {
            case Keys.Enter: case Keys.Control | Keys.S: BeginInvoke(_editor.Save); return true;
            case Keys.Tab: _editor.SelectNext(1); return true;
            case Keys.Shift | Keys.Tab: _editor.SelectNext(-1); return true;
            case Keys.Delete when _editor.Selected != null: _editor.Hide(_editor.Selected); return true;
            case Keys.Add or Keys.Oemplus when _editor.Selected != null: _editor.Scale(_editor.Selected, 0.05f); return true;
            case Keys.Subtract or Keys.OemMinus when _editor.Selected != null: _editor.Scale(_editor.Selected, -0.05f); return true;
        }
        switch (keys & ~Keys.Shift)
        {
            case Keys.Left: _editor.Nudge(-step, 0); return true;
            case Keys.Right: _editor.Nudge(step, 0); return true;
            case Keys.Up: _editor.Nudge(0, -step); return true;
            case Keys.Down: _editor.Nudge(0, step); return true;
        }
        return base.ProcessCmdKey(ref msg, keys);
    }
}
