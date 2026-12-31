using System;
using System.Collections.Generic;
using System.Globalization;

namespace DeskWidgets;

/// <summary>
/// Interface language. The English text is the key, so English needs no table and a missing translation still reads
/// well. To add a language: copy LangHe.cs, translate the values, and register it in <see cref="Tables"/>.
/// </summary>
internal static class Lang
{
    private static readonly Dictionary<string, Dictionary<string, string>> Tables = new() { ["he"] = LangHe.Table };
    /// <summary>What the user can choose, each in its own words.</summary>
    public static readonly (string Code, string Name)[] Choices = { ("en", "English"), ("he", "עברית") };
    private static Dictionary<string, string>? _table;

    public static string Code { get; private set; } = "en";
    /// <summary>True for right-to-left languages: the whole screen is mirrored.</summary>
    public static bool Rtl { get; private set; }
    public static CultureInfo Culture { get; private set; } = new("en-US");

    /// <summary>"auto" follows the Windows display language and falls back to English.</summary>
    public static void Set(string code)
    {
        if (code.Length == 0 || code.Equals("auto", StringComparison.OrdinalIgnoreCase)) code = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        code = code.ToLowerInvariant();
        Code = Tables.TryGetValue(code, out _table) ? code : "en";
        Culture = Code == "en"
            ? CultureInfo.CurrentCulture.TwoLetterISOLanguageName == "en" ? CultureInfo.CurrentCulture : new CultureInfo("en-US")
            : new CultureInfo(Code);
        Rtl = Culture.TextInfo.IsRightToLeft;
    }

    public static string T(string english) => _table != null && _table.TryGetValue(english, out var s) ? s : english;

    public static string T(string english, params object[] args) => string.Format(CultureInfo.InvariantCulture, T(english), args);
}
