<div dir="rtl">

# חיבור מערכות

גרסה באנגלית: [English](connect.md)

לוחצים לחיצה ימנית על סמל הרקע במגש ובוחרים **חיבור מערכות**. בוחרים מערכת, מדביקים את הקישור שלה ולוחצים **חיבור**. אין התחברות ואין סיסמה: הקישור עצמו נותן גישה לקריאה, ולכן לא כדאי לשתף אותו.

| מערכת | מה לבחור בחלון | איפה הקישור |
| --- | --- | --- |
| מערכת **Moodle** (גם כשהמוסד קורא לה בשם אחר) | Moodle | לוח שנה, ייבוא או ייצוא של לוחות שנה, ייצוא. בוחרים אירועים של קורסים וטווח זמן, ואז "קבלת כתובת". [המדריך של Moodle](https://docs.moodle.org/500/en/Calendar_export) |
| **Canvas** | Canvas | בוחרים Calendar ואז Calendar Feed. [המדריך של Canvas](https://community.canvaslms.com/t5/Student-Guide/How-do-I-view-the-Calendar-iCal-feed-to-subscribe-to-an-external/ta-p/331) |
| **Blackboard** | קישור ICS | בהגדרות לוח השנה, Share calendar. [המדריך של Blackboard](https://help.anthology.com/blackboard/instructor/en/getting-started/calendar.html) |
| **Brightspace (D2L)** | קישור ICS | בוחרים Calendar ואז Subscribe. [מדריך ל-Brightspace](https://www.cdli.ca/help-centre/student/brightspace/calendar-subscriptions.html) |
| **Todoist** | קישור ICS | קישור היומן של פרויקט. [המדריך של Todoist](https://www.todoist.com/help/todoist/integrations/add-a-todoist-calendar-feed-pAk3tk) |
| **Google Calendar** | יומן | הגדרות, היומן שלך, "כתובת סודית בפורמט iCal" |
| יומני **Outlook, Apple** ואחרים | יומן | מפרסמים או משתפים את היומן ומעתיקים את קישור ה-ICS |
| **כל דבר אחר** | קובץ JSON | קובץ שסקריפט שלך כותב. הסבר בהמשך |

"יומן" מופיע בלוח השנה. כל השאר מופיעות יחד ברשימת המטלות, לפי תאריך ההגשה.

מוסדות משנים את המסכים האלה, ויכולים גם לכבות את הייצוא. אם הוא לא מופיע, אפשר לשאול את התמיכה של המוסד על "ייצוא לוח שנה".

## כל כמה זמן פונים לכל מערכת

אל Moodle פונים פעם ביום, אל קישורים אחרים כל 6 שעות, וקובץ נקרא כל 15 דקות. אתרי Moodle רבים חוסמים תוכנות שפונות לעיתים קרובות, ולכן אחרי סירוב לא מנסים שוב עד למחרת. הרשימה הקיימת נשארת, ולצד הכותרת מופיע תאריך העדכון האחרון. "רענון עכשיו" בתפריט שבמגש פונה פעם אחת, מיד.

## אפשרויות נוספות

הקובץ `sources.json` בתיקיית ההגדרות (סמל הרקע במגש, "פתיחת תיקיית ההגדרות") מקבל יותר ממה שיש בחלון:

</div>

```json
{
  "sources": [
    {
      "type": "moodle",
      "name": "האוניברסיטה שלי",
      "url": "https://moodle.example.edu/calendar/export_execute.php?...",
      "hours": 24,
      "courses": [ { "code": "MATH-101", "name": "אלגברה" } ]
    },
    { "type": "ics", "name": "עבודה", "url": "https://example.com/feed.ics", "match": "deadline" }
  ]
}
```

<div dir="rtl">

- השדה `hours`: הזמן בין פנייה לפנייה.
- השדה `courses`: להציג רק את הקורסים האלה, בשמות שבחרת.
- השדה `match`: להציג רק אירועים שהטקסט הזה מופיע בכותרת שלהם.

אם במערכת חסר שם הקורס, אפשר להשלים אותו בקובץ `course-names.txt`, שורה לכל קורס: `מילים מהכותרת|שם הקורס`.

## מקור משלך: קובץ JSON

</div>

```json
[ { "title": "לקרוא את פרק 4", "due": "2026-03-01T23:59", "course": "היסטוריה" } ]
```

<div dir="rtl">

כל תוכנה יכולה לכתוב את הקובץ הזה. יש דוגמה ב-[examples/tasks-from-script.ps1](../examples/tasks-from-script.ps1).

## כרטיסים

כדי להציג משהו שאינו מטלה, שמים קובץ `.txt` או `.json` בתיקייה `cards`. תוך שניות הוא הופך לווידג'ט, ומחכה תחת **סידור הרקע** ואז **הוספת ווידג'ט**.

</div>

```json
{ "title": "קניות", "rows": [ "חלב", { "label": "לחם", "value": "2" } ] }
```

<div dir="rtl">

בקובץ טקסט השורה הראשונה היא הכותרת. מוצגות עד 8 שורות. דוגמה: [examples/card-disk-space.ps1](../examples/card-disk-space.ps1).

</div>
