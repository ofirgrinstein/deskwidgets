using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DeskWidgets;

/// <summary>
/// Interface language. The English text is the key, so English needs no table and a missing translation still reads
/// well. To add a language: copy LangHe.cs, translate the values, and add a line to <see cref="All"/>.
/// </summary>
internal static class Lang
{
    /// <param name="Name">In the language itself.</param>
    /// <param name="Culture">Names of days and months, unless Windows is set to another country with this language.</param>
    /// <param name="Full">A date with the day of the week.</param>
    /// <param name="Font">For a script that Segoe UI lacks. Part of every Windows 10 and 11.</param>
    internal sealed record Entry(string Code, string Name, string Culture, string Full, string Month, string Short, Func<Dictionary<string, string>>? Table, string Font = "");

    internal static readonly Entry[] All =
    {
        new("en", "English", "en-US", "dddd, MMMM d, yyyy", "MMMM yyyy", "MMM d", null),
        new("zh", "中文", "zh-CN", "yyyy'年'M'月'd'日' dddd", "yyyy'年'M'月'", "M'月'd'日'", () => LangZh.Table, "Microsoft YaHei UI"),
        new("hi", "हिन्दी", "hi-IN", "dddd, d MMMM yyyy", "MMMM yyyy", "d/M", () => LangHi.Table, "Nirmala UI"),
        new("es", "Español", "es-ES", "dddd, d 'de' MMMM 'de' yyyy", "MMMM yyyy", "d/M", () => LangEs.Table),
        new("ar", "العربية", "ar-EG", "dddd، d MMMM yyyy", "MMMM yyyy", "d/M", () => LangAr.Table),
        new("fr", "Français", "fr-FR", "dddd d MMMM yyyy", "MMMM yyyy", "d/M", () => LangFr.Table),
        new("he", "עברית", "he-IL", "dddd, d בMMMM yyyy", "MMMM yyyy", "d.M", () => LangHe.Table),
    };

    /// <summary>What the user can choose, each in its own words.</summary>
    public static readonly (string Code, string Name)[] Choices = All.Select(l => (l.Code, l.Name)).ToArray();

    private static Dictionary<string, string>? _table;
    private static Entry _now = All[0];

    public static string Code => _now.Code;
    public static string Name => _now.Name;
    /// <summary>True for right-to-left languages: the whole screen is mirrored.</summary>
    public static bool Rtl { get; private set; }
    public static CultureInfo Culture { get; private set; } = new("en-US");

    /// <summary>"auto" follows the Windows display language. Anything unknown is English.</summary>
    public static void Set(string code)
    {
        if (code.Equals("auto", StringComparison.OrdinalIgnoreCase)) code = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        var wanted = Array.Find(All, l => l.Code.Equals(code, StringComparison.OrdinalIgnoreCase)) ?? All[0];
        _table = wanted.Table?.Invoke(); // Each table is made when its language is first used.
        _now = wanted;
        Culture = CultureInfo.CurrentCulture.TwoLetterISOLanguageName == _now.Code ? Gregorian(CultureInfo.CurrentCulture) : new CultureInfo(_now.Culture);
        Rtl = Culture.TextInfo.IsRightToLeft;
    }

    /// <summary>The month grid and the dates are Gregorian, also where Windows counts years another way.</summary>
    private static CultureInfo Gregorian(CultureInfo culture)
    {
        if (culture.Calendar is GregorianCalendar) return culture;
        var copy = (CultureInfo)culture.Clone();
        foreach (var calendar in culture.OptionalCalendars)
            if (calendar is GregorianCalendar) { copy.DateTimeFormat.Calendar = calendar; return copy; }
        return new CultureInfo(_now.Culture);
    }

    /// <summary>On a Mac: the texts that say where things are there, by language and English text. Null on Windows.</summary>
    internal static Func<string, string, string?>? Local { get; set; }

    public static string T(string english) => Local?.Invoke(_now.Code, english) is { } here ? here : _table != null && _table.TryGetValue(english, out var s) ? s : english;

    public static string T(string english, params object[] args) => string.Format(CultureInfo.InvariantCulture, T(english), args);

    // ---- dates -----------------------------------------------------------------------------------------------------

    public static string FullDate(DateTime d) => Begin(d.ToString(_now.Full, Culture));
    public static string MonthAndYear(DateTime d) => Begin(d.ToString(_now.Month, Culture));
    public static string ShortDate(DateTime d) => d.ToString(_now.Short, _now.Code == "en" ? Culture : CultureInfo.InvariantCulture);
    public static string DayName(DateTime d) => Begin(d.ToString("dddd", Culture));

    /// <summary>For the seven narrow columns of a month.</summary>
    public static string DayLetter(DayOfWeek d) => _now.Code switch
    {
        "he" => "אבגדהוש"[(int)d] + "׳",
        "ar" => "حنثرخجس"[(int)d].ToString(),
        _ => Culture.DateTimeFormat.GetAbbreviatedDayName(d).TrimEnd('.'),
    };

    public static DayOfWeek FirstDay => _now.Code == "he" ? DayOfWeek.Sunday : Culture.DateTimeFormat.FirstDayOfWeek;
    public static bool IsWeekend(DayOfWeek d) => d == DayOfWeek.Saturday || d == (Rtl ? DayOfWeek.Friday : DayOfWeek.Sunday);

    /// <summary>Spanish and French write days and months in small letters, also where a line begins.</summary>
    private static string Begin(string s) => s.Length == 0 ? s : char.ToUpper(s[0], Culture) + s[1..];

    // ---- letters ---------------------------------------------------------------------------------------------------

    /// <summary>Hebrew and Arabic letters, in the basic blocks and in the presentation forms.</summary>
    public static bool IsRtl(char ch) => ch is >= '\u0590' and <= '\u08FF' or >= '\uFB1D' and <= '\uFDFF' or >= '\uFE70' and <= '\uFEFC';

    /// <summary>The font to draw with. Thin Segoe UI stays: it is used only for large digits and English sentences.</summary>
    public static string Face(string family) => _now.Font.Length == 0 ? family : family switch
    {
        "Segoe UI" or "Segoe UI Semibold" => _now.Font,
        _ => family,
    };
}
