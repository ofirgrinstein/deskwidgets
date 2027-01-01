using System;
using System.Drawing;
using System.Windows.Forms;

namespace DeskWidgets;

/// <summary>Shared look of the app's windows: the wallpaper's palette, in the direction of the language.</summary>
internal abstract class DarkForm : Form
{
    protected static readonly Color Bg = Color.FromArgb(0x12, 0x17, 0x20), Field = Color.FromArgb(0x1C, 0x23, 0x2F),
        Line = Color.FromArgb(0x2E, 0x38, 0x47), Fg = Color.FromArgb(0xE3, 0xEC, 0xF6), Dim = Color.FromArgb(0x8A, 0x97, 0xA8);
    protected readonly Color Accent;

    protected DarkForm(Color accent)
    {
        Accent = accent;
        RightToLeft = Lang.Rtl ? RightToLeft.Yes : RightToLeft.No; RightToLeftLayout = Lang.Rtl;
        BackColor = Bg; ForeColor = Fg; Font = new Font(Lang.Face("Segoe UI"), 11f);
        FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = MinimizeBox = false; ShowIcon = false;
        StartPosition = FormStartPosition.CenterScreen; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        TopMost = true;
    }

    [System.Runtime.InteropServices.DllImport("dwmapi")] private static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int on = 1, round = 2, caption = Bg.R | Bg.G << 8 | Bg.B << 16;
        DwmSetWindowAttribute(Handle, 20, ref on, 4);      // Dark title bar.
        DwmSetWindowAttribute(Handle, 33, ref round, 4);   // Rounded corners.
        DwmSetWindowAttribute(Handle, 35, ref caption, 4); // Title bar in the window's own colour.
    }

    protected static Label Caption(string text) => new() { Text = text, AutoSize = true, ForeColor = Dim, Font = new Font(Lang.Face("Segoe UI"), 10f), Margin = new Padding(2, 0, 0, 0) };
    protected static Label Title(string text) => new() { Text = text, AutoSize = true, ForeColor = Fg, Font = new Font(Lang.Face("Segoe UI Semibold"), 17f), Margin = new Padding(0, 0, 0, 2) };
    protected static FlowLayoutPanel Stack() => new() { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = Padding.Empty };
    protected static FlowLayoutPanel Side() => new() { FlowDirection = FlowDirection.LeftToRight, AutoSize = true, WrapContents = false, Margin = Padding.Empty };

    protected Button Flat(string text, bool primary)
    {
        var b = new Button
        {
            Text = text, FlatStyle = FlatStyle.Flat, Height = 42, MinimumSize = new Size(primary ? 180 : 100, 42), AutoSize = true, Cursor = Cursors.Hand,
            BackColor = primary ? Accent : Bg, ForeColor = primary ? Color.FromArgb(0x0B, 0x10, 0x18) : Fg,
            Font = new Font(Lang.Face("Segoe UI Semibold"), 11.5f), Margin = new Padding(0, 0, 10, 0),
        };
        b.FlatAppearance.BorderColor = primary ? Accent : Line;
        b.FlatAppearance.MouseOverBackColor = primary ? ControlPaint.Light(Accent, 0.25f) : Field;
        return b;
    }

    /// <summary>Drawn here, for comfortable rows and for text that starts at the reading side in both directions.</summary>
    protected ListBox DarkList(int width, int height)
    {
        var list = new ListBox
        {
            Width = width, Height = height, BackColor = Field, ForeColor = Fg, BorderStyle = BorderStyle.None, IntegralHeight = false,
            Font = new Font(Lang.Face("Segoe UI"), 11.5f), Margin = new Padding(0, 6, 14, 10), DrawMode = DrawMode.OwnerDrawFixed,
        };
        list.ItemHeight = list.Font.Height * 3 / 2;
        list.DrawItem += (_, e) =>
        {
            if (e.Index < 0) return;
            bool selected = (e.State & DrawItemState.Selected) != 0;
            using (var back = new SolidBrush(selected ? Accent : Field)) e.Graphics.FillRectangle(back, e.Bounds);
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | (Lang.Rtl ? TextFormatFlags.Right | TextFormatFlags.RightToLeft : TextFormatFlags.Left);
            TextRenderer.DrawText(e.Graphics, list.Items[e.Index].ToString(), list.Font, Rectangle.Inflate(e.Bounds, -8, 0), selected ? Bg : Fg, flags);
        };
        return list;
    }
}
