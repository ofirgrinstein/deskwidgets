namespace DeskWidgets;

/// <summary>The settings file written on first run, with its explanations.</summary>
internal static class DefaultConfig
{
    public const string Text = """
// DeskWidgets settings. The file is reloaded by itself a few seconds after you save it.
// Order of the widgets: tray icon > Arrange widgets. Links to other services: tray icon > Connect services.
{
  // "en", "zh", "hi", "es", "ar", "fr" or "he". "auto" follows Windows.
  "language": "en",

  // "auto" = current location, rounded to about 1 km. Or a fixed city name, and then no location service is used.
  "city": "auto",

  // Exchange rates are shown in this currency. "auto" follows your Windows region. Or a code such as "EUR".
  "currency": "auto",

  // How many days ahead the task list looks
  "taskDays": 30,

  // News sections, in this order. "items" is how many headlines to show (1 to 6). "title" is optional.
  // "country": "auto" shows popular outlets of the country you are in, in your language when there are any.
  //            Or a country code such as "FR". "auto" follows "city" above.
  // "world": "auto" shows world news in your language.
  // "popular" searches Hacker News, ranked by points.
  // "feeds" are RSS or Atom feeds of your choice: [{ "name": "My paper", "url": "https://example.com/rss.xml" }]
  "newsSections": [
    { "country": "auto", "items": 3 },
    { "world": "auto", "items": 2 },
    { "popular": "AI", "items": 2 }
  ],

  // Optional parts inside widgets.
  // shabbat: Hebrew date and Shabbat times ("auto" = when the language is Hebrew). claudeUsage, codexUsage: counted from local files only.
  // maintenance: a button that DELETES old temporary files. Read the guide before turning it on.
  "show": { "shabbat": "auto", "claudeUsage": false, "codexUsage": false, "maintenance": false },

  // Pomodoro timer, in minutes
  "pomodoroFocus": 25, "pomodoroShort": 5, "pomodoroLong": 15,

  // Seconds between system readings. Higher = less background work.
  "metricsSeconds": 5,

  // Space kept free for desktop icons on the left, used only when their position cannot be read
  "iconMargin": 240,

  // Background: "plain", "current", "contour", "orbit", "circuit", "lattice" or "picture".
  // Easier to choose in: tray icon > Arrange widgets > Background. "colors" are for "plain" and "picture".
  "background": "current",
  "backgroundFile": "",
  "colors": { "from": "#0B0E13", "to": "#151A24", "accent": "#7CC4FF" }
}
""";

    /// <summary>News sections as versions 1.0.0 to 1.0.2 wrote them. Whoever never changed them gets the ones above.</summary>
    public static readonly string[] EarlierNews =
    {
        """
        { "newsSections": [
            { "title": "AI news", "popular": "AI" },
            { "title": "World", "items": 4, "feeds": [ { "name": "BBC", "url": "https://feeds.bbci.co.uk/news/world/rss.xml" }, { "name": "NPR", "url": "https://feeds.npr.org/1001/rss.xml" } ] }
        ] }
        """,
        """
        { "newsSections": [
            { "title": "חדשות AI", "popular": "AI" },
            { "title": "חדשות מישראל", "items": 2, "feeds": [ { "name": "ynet", "url": "https://www.ynet.co.il/Integration/StoryRss2.xml" }, { "name": "וואלה", "url": "https://rss.walla.co.il/feed/1" } ] },
            { "title": "חדשות מהעולם", "items": 2, "feeds": [ { "name": "BBC", "url": "https://feeds.bbci.co.uk/news/world/rss.xml" }, { "name": "NPR", "url": "https://feeds.npr.org/1001/rss.xml" } ] }
        ] }
        """,
    };
}
