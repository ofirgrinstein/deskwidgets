using System;
using System.IO;

namespace DeskWidgets;

internal enum PomodoroMode { Focus, ShortBreak, LongBreak }

/// <summary>
/// Timer state, kept as an end time rather than a countdown, so sleep or a busy moment cannot make it drift.
/// All members are used on the UI thread only.
/// </summary>
internal static class Pomodoro
{
    public const int RoundsPerSet = 4;
    private static readonly string CountPath = Path.Combine(Config.Dir, "pomodoro.txt");

    public static PomodoroMode Mode { get; private set; } = PomodoroMode.Focus;
    public static bool Running { get; private set; }
    public static int Rounds { get; private set; }
    private static DateTime _endsAt;
    private static TimeSpan? _paused;
    private static DateTime _countDay;
    private static int _doneToday;

    public static bool Started => Running || _paused != null;

    /// <summary>Last known Do Not Disturb state, shown on the timer's button.</summary>
    public static bool? DoNotDisturb { get; set; }

    /// <summary>Test run only (--timer-seconds): every stage lasts this long.</summary>
    public static double TestSeconds { get; set; }

    public static TimeSpan Full(Config c) => TestSeconds > 0 ? TimeSpan.FromSeconds(TestSeconds) : TimeSpan.FromMinutes(Mode switch
    {
        PomodoroMode.Focus => c.PomodoroFocus,
        PomodoroMode.ShortBreak => c.PomodoroShort,
        _ => c.PomodoroLong,
    });

    public static TimeSpan Remaining(Config c)
    {
        if (Running) { var left = _endsAt - DateTime.Now; return left > TimeSpan.Zero ? left : TimeSpan.Zero; }
        return _paused ?? Full(c);
    }

    /// <summary>Start, pause or resume.</summary>
    public static void Toggle(Config c)
    {
        if (Running) { _paused = Remaining(c); Running = false; return; }
        _endsAt = DateTime.Now + (_paused ?? Full(c));
        _paused = null;
        Running = true;
    }

    public static void Reset()
    {
        Running = false; _paused = null; Rounds = 0;
        Mode = PomodoroMode.Focus;
    }

    /// <summary>Moves to the next stage without counting this one as a finished focus round.</summary>
    public static void Skip()
    {
        Running = false; _paused = null;
        Mode = Mode == PomodoroMode.Focus ? (Rounds > 0 && Rounds % RoundsPerSet == 0 ? PomodoroMode.LongBreak : PomodoroMode.ShortBreak) : PomodoroMode.Focus;
    }

    /// <summary>Returns true once, when the running stage has just ended. The next stage waits for a click.</summary>
    public static bool Tick(Config c)
    {
        if (!Running || Remaining(c) > TimeSpan.Zero) return false;
        Running = false; _paused = null;
        if (Mode == PomodoroMode.Focus)
        {
            Rounds++;
            AddToToday();
            Mode = Rounds % RoundsPerSet == 0 ? PomodoroMode.LongBreak : PomodoroMode.ShortBreak;
        }
        else
        {
            Mode = PomodoroMode.Focus;
        }
        return true;
    }

    public static int DoneToday
    {
        get { LoadCount(); return _doneToday; }
    }

    private static void LoadCount()
    {
        if (_countDay == DateTime.Today) return;
        _countDay = DateTime.Today;
        _doneToday = 0;
        try
        {
            if (!File.Exists(CountPath)) return;
            var parts = File.ReadAllText(CountPath).Trim().Split(' ');
            if (parts.Length == 2 && parts[0] == _countDay.ToString("yyyyMMdd") && int.TryParse(parts[1], out int n)) _doneToday = n;
        }
        catch (IOException ex) { Log.Write("pomodoro: " + ex.Message); }
    }

    private static void AddToToday()
    {
        LoadCount();
        _doneToday++;
        try { File.WriteAllText(CountPath, _countDay.ToString("yyyyMMdd") + " " + _doneToday); }
        catch (IOException ex) { Log.Write("pomodoro: " + ex.Message); }
    }
}
