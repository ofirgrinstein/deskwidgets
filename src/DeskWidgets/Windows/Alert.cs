using System;
using System.Drawing;
using System.Windows.Forms;

namespace DeskWidgets;

/// <summary>
/// A timer or reminder alert. Windows notifications are held back during Do Not Disturb, so this is an ordinary
/// always-on-top window of our own. It does not take the keyboard focus: typing cannot dismiss it by accident.
/// It stays until answered. The window exists only while it is on screen.
/// </summary>
internal sealed class Alert : Form
{
    private static readonly Color Back = Color.FromArgb(0x15, 0x1A, 0x24), Fore = Color.FromArgb(0xE8, 0xEC, 0xF2), Muted = Color.FromArgb(0x8D, 0x97, 0xA8);

    public Alert(Native.Monitor monitor, string title, string? nextLabel, Color accent, Action? startNext)
    {
        float s = monitor.Scale;
        int P(float v) => (int)Math.Round(v * s);

        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        RightToLeft = Lang.Rtl ? RightToLeft.Yes : RightToLeft.No;
        BackColor = accent; // Shows as a thin frame around the inner panel.
        Size = new Size(P(460), P(190));
        Location = new Point(monitor.Work.Left + (monitor.Work.Width - Width) / 2, monitor.Work.Top + (monitor.Work.Height - Height) / 2);

        var panel = new Panel { BackColor = Back, Dock = DockStyle.Fill };
        Padding = new Padding(Math.Max(1, P(2)));
        Controls.Add(panel);

        panel.Controls.Add(new Label
        {
            Text = title, ForeColor = Fore, AutoSize = false, TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font(Lang.Face("Segoe UI"), P(26), FontStyle.Regular, GraphicsUnit.Pixel),
            Bounds = new Rectangle(P(16), P(24), P(424), P(60)),
        });

        Button Make(string text, Color color, int x, int width, Action onClick)
        {
            var b = new Button
            {
                Text = text, ForeColor = Fore, BackColor = Back, FlatStyle = FlatStyle.Flat, TabStop = false,
                Font = new Font(Lang.Face("Segoe UI"), P(18), FontStyle.Regular, GraphicsUnit.Pixel),
                Bounds = new Rectangle(x, P(108), width, P(52)),
            };
            b.FlatAppearance.BorderColor = color;
            // Act first: closing the window disposes this button along with the handler that is running.
            b.Click += (_, _) => { onClick(); Close(); };
            panel.Controls.Add(b);
            return b;
        }

        if (nextLabel == null || startNext == null) { Make(Lang.T("Close"), accent, P(16), P(424), () => { }); return; }
        // The suggested next step is where reading starts.
        Make(nextLabel, accent, P(Lang.Rtl ? 170 : 16), P(270), startNext);
        Make(Lang.T("Close"), Muted, P(Lang.Rtl ? 16 : 298), P(142), () => { });
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
            return p;
        }
    }
}
