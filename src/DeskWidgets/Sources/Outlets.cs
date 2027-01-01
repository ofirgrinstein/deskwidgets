using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DeskWidgets;

/// <summary>Popular news outlets of each country, from news.txt, and the names of the countries. Read only when news is fetched.</summary>
internal static class Outlets
{
    /// <summary>World news instead of a country.</summary>
    public const string World = "--";

    internal sealed record Outlet(string Country, string Language, string Url, string Name);

    internal static IEnumerable<string> Lines(string file)
    {
        using var reader = new StreamReader(typeof(Outlets).Assembly.GetManifestResourceStream(file) ?? throw new FileNotFoundException(file), Encoding.UTF8);
        while (reader.ReadLine() is { } line) if (line.Length > 0 && line[0] != '#') yield return line;
    }

    internal static IEnumerable<Outlet> All()
    {
        foreach (string line in Lines("news.txt")) yield return Read(line);
    }

    internal static Outlet Read(string line) { var p = line.Split(' ', 4); return new(p[0], p[1], p[2], p[3]); }

    /// <summary>The outlets in this language, or else in the first language of the country. Empty for a country that is not listed.</summary>
    public static List<(string name, string url)> Of(string country, string language)
    {
        var all = new List<Outlet>();
        foreach (var o in All()) if (o.Country.Equals(country, StringComparison.OrdinalIgnoreCase)) all.Add(o);
        if (!all.Exists(o => o.Language == language) && all.Count > 0) language = all[0].Language;
        return all.FindAll(o => o.Language == language).ConvertAll(o => (o.Name, o.Url));
    }

    /// <summary>In the language of the app. The columns of the file are in the order of <see cref="Lang.All"/>.</summary>
    public static string NameOf(string country)
    {
        foreach (string line in Lines("countries.txt"))
            if (line.StartsWith(country + "|", StringComparison.OrdinalIgnoreCase)) return line.Split('|')[1 + Array.FindIndex(Lang.All, l => l.Code == Lang.Code)];
        return country.ToUpperInvariant();
    }
}
