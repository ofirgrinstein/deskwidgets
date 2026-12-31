namespace DeskWidgets;

/// <summary>The settings file written on first run, with its explanations in the user's language.</summary>
internal static class DefaultConfig
{
    public const string En = """
// DeskWidgets settings. The file is reloaded by itself a few seconds after you save it.
// Order of the widgets: tray icon > Arrange widgets. Links to other services: tray icon > Connect services.
{
  // "auto" follows Windows. Or "en", "he".
  "language": "auto",

  // "auto" = current location, rounded to about 1 km. Or a fixed city name, and then no location service is used.
  "city": "auto",

  // Exchange rates are shown in this currency. "auto" follows your Windows region. Or a code such as "EUR".
  "currency": "auto",

  // How many days ahead the task list looks
  "taskDays": 30,

  // News sections. "popular" searches Hacker News, ranked by points. "feeds" are RSS or Atom feeds. "items" is how many to show.
  "newsSections": [
    { "title": "AI news", "popular": "AI" },
    { "title": "World", "items": 4, "feeds": [
      { "name": "BBC", "url": "https://feeds.bbci.co.uk/news/world/rss.xml" },
      { "name": "NPR", "url": "https://feeds.npr.org/1001/rss.xml" }
    ] }
  ],

  // Optional parts inside widgets.
  // shabbat: Hebrew date and Shabbat times. claudeUsage, codexUsage: counted from local files only.
  // maintenance: a button that DELETES old temporary files. Read the guide before turning it on.
  "show": { "shabbat": false, "claudeUsage": false, "codexUsage": false, "maintenance": false },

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

    public const string He = """
// הגדרות DeskWidgets. הקובץ נטען מחדש מעצמו כמה שניות אחרי שמירה.
// סדר הווידג'טים: סמל הרקע במגש > סידור הרקע. קישורים למערכות: סמל הרקע במגש > חיבור מערכות.
{
  // "auto" = לפי שפת Windows. או "he", או "en".
  "language": "auto",

  // "auto" = המיקום הנוכחי, בעיגול לכ-1 ק"מ. או שם עיר קבוע, ואז לא נעשה שימוש בשירותי מיקום.
  "city": "auto",

  // המטבע שבו מוצגים השערים. "auto" = לפי האזור שמוגדר ב-Windows. או קוד, למשל "ILS".
  "currency": "auto",

  // כמה ימים קדימה להציג מטלות
  "taskDays": 30,

  // מדורי החדשות. "popular" = חיפוש ב-Hacker News, מדורג לפי ניקוד. "feeds" = מקורות RSS. "items" = מספר הידיעות.
  "newsSections": [
    { "title": "חדשות AI", "popular": "AI" },
    { "title": "חדשות מישראל", "items": 2, "feeds": [
      { "name": "ynet", "url": "https://www.ynet.co.il/Integration/StoryRss2.xml" },
      { "name": "וואלה", "url": "https://rss.walla.co.il/feed/1" }
    ] },
    { "title": "חדשות מהעולם", "items": 2, "feeds": [
      { "name": "BBC", "url": "https://feeds.bbci.co.uk/news/world/rss.xml" },
      { "name": "NPR", "url": "https://feeds.npr.org/1001/rss.xml" }
    ] }
  ],

  // חלקים שאפשר להוסיף בתוך הווידג'טים.
  // shabbat: תאריך עברי וזמני שבת. claudeUsage, codexUsage: נספרים מקבצים מקומיים בלבד.
  // maintenance: כפתור שמוחק קבצים זמניים ישנים. לקרוא במדריך לפני שמפעילים.
  "show": { "shabbat": true, "claudeUsage": false, "codexUsage": false, "maintenance": false },

  // טיימר פומודורו, בדקות
  "pomodoroFocus": 25, "pomodoroShort": 5, "pomodoroLong": 15,

  // כל כמה שניות לדגום את מדדי המערכת. מספר גבוה יותר = פחות עבודה ברקע.
  "metricsSeconds": 5,

  // רוחב שנשמר משמאל לאייקונים, רק כשאי אפשר לקרוא את המיקום שלהם
  "iconMargin": 240,

  // רקע: "plain", "current", "contour", "orbit", "circuit", "lattice" או "picture".
  // קל יותר לבחור כך: סמל התוכנה במגש > סידור הרקע > רקע. "colors" חל רק על "plain" ועל "picture".
  "background": "current",
  "backgroundFile": "",
  "colors": { "from": "#0B0E13", "to": "#151A24", "accent": "#7CC4FF" }
}
""";
}
