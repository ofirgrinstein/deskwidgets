using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace DeskWidgets;

/// <summary>
/// The short guide of the first run: a picture and two lines for each step. It can be closed at any point and opened
/// again from the tray. The pictures are drawn when a step opens, with made-up data, and kept only while it shows.
/// </summary>
internal sealed class Tour : Form
{
    private sealed record Step(string Title, string Text, Func<Size, float, Bitmap> Picture);

    private static readonly string SeenPath = Path.Combine(Config.Dir, "guide-seen");
    private static readonly Color Bg = Color.FromArgb(0x14, 0x1A, 0x25), Dim = Color.FromArgb(0xA3, 0xAF, 0xBF), Quiet = Color.FromArgb(0x3A, 0x46, 0x58);

    private readonly float _scale;
    private readonly Config _cfg;
    private readonly Step[] _steps;
    private readonly Action _arrange;
    private readonly Button _back, _next, _close;
    private readonly Font _titleFont, _textFont, _buttonFont;
    private readonly RectangleF _pictureRect, _titleRect, _textRect;
    private Bitmap? _picture;
    private int _at;

    public static bool Seen => File.Exists(SeenPath);

    /// <param name="arrange">Opens the arranging mode, offered on the last step.</param>
    public Tour(Native.Monitor monitor, Config cfg, Action arrange)
    {
        _scale = Math.Min(monitor.Scale, monitor.Work.Height / 640f);
        _cfg = cfg; _arrange = arrange;
        _steps = new[]
        {
            new Step(Lang.T("Welcome to DeskWidgets"), Lang.T("Your day, on the desktop itself. The widgets sit behind your icons, so nothing gets in the way of your work."), Desktop),
            new Step(Lang.T("Arrange it your way"), Lang.T("Drag widgets, change their size, hide some and add others. Nothing changes until you save."), Arranging),
            new Step(Lang.T("Choose a look"), Lang.T("Pick a background, or use a picture of your own. One button switches between Hebrew and English."), Looks),
            new Step(Lang.T("Connect your services"), Lang.T("Paste a calendar link to see your events and deadlines. The links stay on this computer."), Services),
            new Step(Lang.T("Everything is in the tray"), Lang.T("Right-click the round clock icon near the Windows clock. If you do not see it, press the small arrow there."), Tray),
        };

        Text = "DeskWidgets"; AccessibleName = Lang.T("Short guide");
        AutoScaleMode = AutoScaleMode.None; FormBorderStyle = FormBorderStyle.None; ShowIcon = false; TopMost = true; KeyPreview = true;
        StartPosition = FormStartPosition.Manual; BackColor = Bg; DoubleBuffered = true;
        RightToLeft = Lang.Rtl ? RightToLeft.Yes : RightToLeft.No;
        Size = new Size(P(640), P(560));
        Location = new Point(monitor.Work.Left + (monitor.Work.Width - Width) / 2, monitor.Work.Top + (monitor.Work.Height - Height) / 2);

        _titleFont = new Font("Segoe UI Semibold", P(26), GraphicsUnit.Pixel);
        _textFont = new Font("Segoe UI", P(17), GraphicsUnit.Pixel);
        _buttonFont = new Font("Segoe UI Semibold", P(16), GraphicsUnit.Pixel);
        _pictureRect = new RectangleF(P(28), P(56), P(584), P(290));
        _titleRect = new RectangleF(P(28), P(362), P(584), P(38));
        _textRect = new RectangleF(P(28), P(404), P(584), P(62));

        _next = Make(P(150), true); _back = Make(P(100), false); _close = Make(P(40), false);
        _close.Text = "✕"; _close.AccessibleName = Lang.T("Close"); _close.FlatAppearance.BorderSize = 0; _close.Height = P(36);
        int y = P(496);
        _next.Location = new Point(Lang.Rtl ? P(28) : Width - P(28) - _next.Width, y);
        _back.Location = new Point(Lang.Rtl ? _next.Right + P(10) : _next.Left - P(10) - _back.Width, y);
        _close.Location = new Point(Lang.Rtl ? P(12) : Width - P(12) - _close.Width, P(10));
        _back.Text = Lang.T("Back");
        _next.Click += (_, _) => { if (_at < _steps.Length - 1) Go(_at + 1); else { Close(); _arrange(); } };
        _back.Click += (_, _) => Go(_at - 1);
        _close.Click += (_, _) => Close();
        Controls.AddRange(new Control[] { _next, _back, _close });
        Go(0);
    }

    private int P(float v) => (int)Math.Round(v * _scale);

    private Button Make(int width, bool primary)
    {
        var b = new Button
        {
            Size = new Size(width, P(42)), FlatStyle = FlatStyle.Flat, Font = _buttonFont, Cursor = Cursors.Hand, UseVisualStyleBackColor = false,
            BackColor = primary ? _cfg.Accent : Bg, ForeColor = primary ? Color.FromArgb(0x0B, 0x10, 0x18) : Canvas.Text,
        };
        b.FlatAppearance.BorderColor = primary ? _cfg.Accent : Quiet;
        b.FlatAppearance.MouseOverBackColor = primary ? ControlPaint.Light(_cfg.Accent, 0.3f) : Color.FromArgb(0x22, 0x2B, 0x39);
        return b;
    }

    private void Go(int step)
    {
        _at = Math.Clamp(step, 0, _steps.Length - 1);
        _picture?.Dispose();
        _picture = null;
        try { _picture = _steps[_at].Picture(Size.Round(_pictureRect.Size), _scale); }
        catch (Exception ex) { Log.Write("guide: " + ex.Message); } // The words matter more than the picture.
        _back.Visible = _at > 0;
        _next.Text = Lang.T(_at < _steps.Length - 1 ? "Next" : "Start arranging");
        Invalidate();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Activate();
        _next.Focus();
        // Marked when it shows, not when it is finished: a guide that returns after being closed is a nuisance.
        try { File.WriteAllText(SeenPath, ""); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("guide: " + ex.Message); }
    }

    [System.Runtime.InteropServices.DllImport("dwmapi")] private static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int round = 2;
        DwmSetWindowAttribute(Handle, 33, ref round, 4); // Rounded corners and a shadow, on Windows 11.
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keys)
    {
        int step = Lang.Rtl ? -1 : 1;
        switch (keys)
        {
            case Keys.Escape: Close(); return true;
            case Keys.Right: Go(_at + step); return true;
            case Keys.Left: Go(_at - step); return true;
        }
        return base.ProcessCmdKey(ref msg, keys);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) { _picture?.Dispose(); _titleFont.Dispose(); _textFont.Dispose(); _buttonFont.Dispose(); }
    }

    // ---- drawing ---------------------------------------------------------------------------------------------------

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Renderer.Quality(g);
        using (var edge = new Pen(Quiet, Math.Max(1, P(1)))) g.DrawRectangle(edge, 0, 0, Width - 1, Height - 1);
        if (_picture != null)
        {
            using var frame = Canvas.Rounded(_pictureRect, P(14));
            using var brush = new TextureBrush(_picture, WrapMode.Clamp);
            brush.TranslateTransform(_pictureRect.X, _pictureRect.Y);
            g.FillPath(brush, frame);
            using var line = new Pen(Quiet, Math.Max(1, P(1)));
            g.DrawPath(line, frame);
        }
        var flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | (Lang.Rtl ? TextFormatFlags.Right | TextFormatFlags.RightToLeft : TextFormatFlags.Left);
        TextRenderer.DrawText(g, _steps[_at].Title, _titleFont, Rectangle.Round(_titleRect), Canvas.Text, flags);
        TextRenderer.DrawText(g, _steps[_at].Text, _textFont, Rectangle.Round(_textRect), Dim, flags);

        for (int i = 0; i < _steps.Length; i++)
        {
            float wide = P(i == _at ? 24 : 8), x = P(28);
            for (int k = 0; k < i; k++) x += P(k == _at ? 24 : 8) + P(7);
            var r = new RectangleF(Lang.Rtl ? Width - x - wide : x, P(513), wide, P(8));
            using var dot = Canvas.Rounded(r, r.Height / 2 - 0.1f);
            using var fill = new SolidBrush(i == _at ? _cfg.Accent : Quiet);
            g.FillPath(fill, dot);
        }
    }

    // ---- the pictures ----------------------------------------------------------------------------------------------

    private Bitmap Blank(Size size, Action<Graphics> draw)
    {
        var picture = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(picture);
        Renderer.Quality(g);
        (Backdrop.Find(_cfg.Background) ?? Backdrop.All[0]).Draw(g, new Rectangle(Point.Empty, size), size, _cfg.BgFrom, _cfg.BgTo, _cfg.Accent);
        Renderer.Quality(g);
        draw(g);
        return picture;
    }

    /// <summary>A small desktop, drawn by the real widgets.</summary>
    private Bitmap Desktop(Size size, float scale)
    {
        var (cfg, all, _) = Preview.Demo(Lang.Code);
        cfg.UseBackground(_cfg.Background == Backdrop.Own ? "current" : _cfg.Background, "");
        return Preview.Picture(size, scale * 0.4f, cfg, all, new ScreenLayout("clock", "weather", "calendar", "quote"), 100);
    }

    private Bitmap Arranging(Size size, float scale) => Editor.Picture(size, scale * 0.4f, Lang.Code, new ScreenLayout("clock", "weather", "calendar"), "move", _cfg.Background == Backdrop.Own ? "current" : _cfg.Background);

    private Bitmap Looks(Size size, float scale) => Blank(size, g =>
    {
        float gap = 14 * scale, pad = 22 * scale, w = (size.Width - pad * 2 - gap * 2) / 3, h = (size.Height - pad * 2 - gap) / 2;
        for (int i = 0; i < Backdrop.All.Length; i++)
        {
            var design = Backdrop.All[i];
            var r = new RectangleF(pad + i % 3 * (w + gap), pad + i / 3 * (h + gap), w, h);
            var large = new Size((int)(w * 4), (int)(h * 4));
            using var whole = new Bitmap(large.Width, large.Height, PixelFormat.Format32bppPArgb);
            using (var b = Graphics.FromImage(whole)) design.Draw(b, new Rectangle(Point.Empty, large), large, design.From, design.To, design.Accent);
            using var small = new Bitmap(whole, Size.Ceiling(r.Size));
            using var brush = new TextureBrush(small, WrapMode.Clamp);
            brush.TranslateTransform(r.X, r.Y);
            using var frame = Canvas.Rounded(r, 10 * scale);
            g.FillPath(brush, frame);
            using var pen = new Pen(Color.FromArgb(150, design.Accent), Math.Max(1, 1.4f * scale));
            g.DrawPath(pen, frame);
        }
    });

    private Bitmap Services(Size size, float scale) => Blank(size, g =>
    {
        using var font = new Font("Segoe UI Semibold", 17 * scale, GraphicsUnit.Pixel);
        using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        string[] names = { "Moodle", "Canvas", "Google Calendar", "Outlook", "Todoist", "Blackboard" };
        float gap = 16 * scale, pad = 34 * scale, w = (size.Width - pad * 2 - gap * 2) / 3, h = 66 * scale, top = (size.Height - h * 2 - gap) / 2;
        using var white = new SolidBrush(Canvas.Text);
        for (int i = 0; i < names.Length; i++)
        {
            var r = new RectangleF(pad + i % 3 * (w + gap), top + i / 3 * (h + gap), w, h);
            using var frame = Canvas.Rounded(r, 14 * scale);
            using var fill = new SolidBrush(Color.FromArgb(235, 0x1C, 0x24, 0x31));
            using var pen = new Pen(Color.FromArgb(120, _cfg.Accent), Math.Max(1, 1.3f * scale));
            g.FillPath(fill, frame); g.DrawPath(pen, frame);
            g.DrawString(names[i], font, white, r, center);
        }
    });

    private Bitmap Tray(Size size, float scale) => Blank(size, g =>
    {
        float h = 64 * scale, y = size.Height - h;
        using (var bar = new SolidBrush(Color.FromArgb(240, 0x1D, 0x25, 0x32))) g.FillRectangle(bar, 0, y, size.Width, h);
        using var font = new Font("Segoe UI", 16 * scale, GraphicsUnit.Pixel);
        using var white = new SolidBrush(Canvas.Text);
        using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        // The taskbar is mirrored in a right-to-left Windows, not by the language of this app, so it is drawn as most people see it.
        g.DrawString("12:30", font, white, new RectangleF(size.Width - 84 * scale, y, 74 * scale, h), center);
        using var pen = new Pen(Canvas.Muted, 2 * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        float cx = size.Width - 190 * scale, cy = y + h / 2;
        g.DrawLines(pen, new PointF[] { new(cx - 6 * scale, cy + 3 * scale), new(cx, cy - 3 * scale), new(cx + 6 * scale, cy + 3 * scale) });
        float ix = size.Width - 122 * scale, r = 13 * scale;
        using (var halo = new SolidBrush(Color.FromArgb(60, _cfg.Accent))) g.FillEllipse(halo, ix - r * 2, cy - r * 2, r * 4, r * 4);
        using var accent = new Pen(_cfg.Accent, 2.6f * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawEllipse(accent, ix - r, cy - r, r * 2, r * 2);
        g.DrawLine(accent, ix, cy, ix, cy - r * 0.6f); g.DrawLine(accent, ix, cy, ix + r * 0.5f, cy + r * 0.25f);

        string[] items = { "Arrange widgets", "Background", "Connect services", "Refresh now" };
        float mw = 220 * scale, row = 36 * scale, mh = row * items.Length + 14 * scale;
        var menu = new RectangleF(ix - mw + 30 * scale, y - mh - 14 * scale, mw, mh);
        using var frame = Canvas.Rounded(menu, 10 * scale);
        using var fill = new SolidBrush(Color.FromArgb(250, 0x22, 0x2B, 0x39));
        using var edge = new Pen(Quiet, Math.Max(1, scale));
        g.FillPath(fill, frame); g.DrawPath(edge, frame);
        for (int i = 0; i < items.Length; i++)
        {
            string text = Lang.T(items[i]);
            using var side = new StringFormat(Lang.Rtl ? StringFormatFlags.DirectionRightToLeft : 0) { LineAlignment = StringAlignment.Center };
            g.DrawString(text, font, white, new RectangleF(menu.X + 14 * scale, menu.Y + 7 * scale + i * row, mw - 28 * scale, row), side);
        }
    });
}
