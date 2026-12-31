using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DeskWidgets;

/// <summary>Focus timer with breaks, and a switch for Windows' Do Not Disturb.</summary>
internal sealed class PomodoroWidget : Widget
{
    public override string Id => "pomodoro";
    public override string Name => Lang.T("Pomodoro timer");
    public override string About => Lang.T("Focus rounds and breaks");
    public override int Width => 380;
    public override int Height => 560;

    /// <summary>Start, reset, skip, Do Not Disturb.</summary>
    private static Rectangle ButtonRect(Canvas c, int i)
    {
        float gap = c.S(12), height = c.S(52), side = (c.R.Width - gap * 2) * 0.25f, main = side * 2, top = c.R.Top + c.S(440);
        return Rectangle.Round(c.Mirror(i switch
        {
            0 => new RectangleF(c.R.Right - main, top, main, height),
            1 => new RectangleF(c.R.Right - main - gap - side, top, side, height),
            2 => new RectangleF(c.R.Left, top, side, height),
            _ => new RectangleF(c.R.Left, top + height + gap, c.R.Width, height),
        }));
    }

    public override IEnumerable<Hotspot> Buttons(Canvas c)
    {
        yield return new(ButtonRect(c, 0), () => { Pomodoro.Toggle(Cfg); Host.Do(Command.PomodoroChanged); });
        yield return new(ButtonRect(c, 1), () => { Pomodoro.Reset(); Host.Do(Command.PomodoroChanged); });
        yield return new(ButtonRect(c, 2), () => { Pomodoro.Skip(); Host.Do(Command.PomodoroChanged); });
        yield return new(ButtonRect(c, 3), () => Host.Do(Command.ToggleDoNotDisturb));
    }

    public override void Draw(Canvas c)
    {
        var mode = Pomodoro.Mode;
        Color color = mode == PomodoroMode.Focus ? Cfg.Accent : Canvas.Good;
        c.Header(Lang.T(mode switch { PomodoroMode.Focus => "Focus", PomodoroMode.ShortBreak => "Short break", _ => "Long break" }));

        float d = c.S(330), pen = Math.Max(3, c.S(10));
        var box = new RectangleF(c.R.Left + (c.R.Width - d) / 2 + pen / 2, c.R.Top + c.S(56) + pen / 2, d - pen, d - pen);
        var left = Pomodoro.Remaining(Cfg);
        double full = Pomodoro.Full(Cfg).TotalSeconds;
        float part = full > 0 ? (float)Math.Clamp(left.TotalSeconds / full, 0, 1) : 0;
        using (var track = new Pen(Canvas.Faint, pen)) c.G.DrawEllipse(track, box);
        if (part > 0)
            using (var arc = new Pen(color, pen) { StartCap = LineCap.Round, EndCap = LineCap.Round }) c.G.DrawArc(arc, box, -90, 360 * part);

        // Rounded up, so the display shows 25:00 at the start and 00:00 only at the very end.
        int seconds = (int)Math.Ceiling(left.TotalSeconds);
        c.SayCentered($"{seconds / 60:00}:{seconds % 60:00}", c.F(72, "Segoe UI Light"), Canvas.Text, box);

        int round = Pomodoro.Rounds % Pomodoro.RoundsPerSet + (mode == PomodoroMode.Focus ? 1 : 0);
        if (round == 0) round = Pomodoro.RoundsPerSet;
        c.SayCentered(Lang.T("Round {0} of {1}  ·  {2} done today", round, Pomodoro.RoundsPerSet, Pomodoro.DoneToday), c.F(17), Canvas.Muted, new RectangleF(c.R.Left, c.R.Top + c.S(396), c.R.Width, c.S(30)));

        c.Button(ButtonRect(c, 0), Lang.T(Pomodoro.Running ? "Pause" : Pomodoro.Started ? "Resume" : "Start"), 22, Color.FromArgb(44, color), color);
        c.Button(ButtonRect(c, 1), Lang.T("Reset"), 17, null, Canvas.Muted);
        c.Button(ButtonRect(c, 2), Lang.T("Skip"), 17, null, Canvas.Muted);
        // States what Windows reports, not what was last clicked.
        bool dnd = Pomodoro.DoNotDisturb == true;
        c.Button(ButtonRect(c, 3), Lang.T(dnd ? "Do Not Disturb: on" : "Do Not Disturb: off"), 18, dnd ? Color.FromArgb(44, Canvas.Warn) : null, dnd ? Canvas.Warn : Canvas.Muted);
    }
}
