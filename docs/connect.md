# Connecting services

[עברית](connect.he.md)

Right-click the tray icon and choose **Connect services**. Pick the service, paste its link, press **Connect**. There is no sign-in and no password: the link itself gives read access, so do not share it.

| Service | Choose in the window | Where the link is |
| --- | --- | --- |
| **Moodle**, also when your school gives it another name | Moodle | *Calendar > Import or export calendars > Export calendar*. Choose *Events related to courses* and a time range, then *Get calendar URL*. [Moodle guide](https://docs.moodle.org/500/en/Calendar_export) |
| **Canvas** | Canvas | *Calendar > Calendar Feed*. [Canvas guide](https://community.canvaslms.com/t5/Student-Guide/How-do-I-view-the-Calendar-iCal-feed-to-subscribe-to-an-external/ta-p/331) |
| **Blackboard** | ICS link | *Calendar > settings > Share calendar*. [Blackboard guide](https://help.anthology.com/blackboard/instructor/en/getting-started/calendar.html) |
| **Brightspace (D2L)** | ICS link | *Calendar > Subscribe*. [Brightspace guide](https://www.cdli.ca/help-centre/student/brightspace/calendar-subscriptions.html) |
| **Todoist** | ICS link | The calendar feed of a project. [Todoist guide](https://www.todoist.com/help/todoist/integrations/add-a-todoist-calendar-feed-pAk3tk) |
| **Google Calendar** | Calendar | *Settings > your calendar > Secret address in iCal format* |
| **Outlook, Apple and others** | Calendar | Publish or share the calendar, and copy its ICS link |
| **Anything else** | JSON file | A file that a script of yours writes. See below |

A *Calendar* appears in the calendar widget. All the others appear in the task list, sorted together by due date.

Universities change these pages and can switch the export off. If you do not see it, ask your institution's support for "calendar export".

## How often each service is asked

Moodle once a day, other links every 6 hours, a file every 15 minutes. Many Moodle sites block programs that ask often, so a refusal is not retried until the next day. The list you already have stays, with the date of its last update beside the title. **Refresh now** in the tray menu asks once, immediately.

## Finer control

`sources.json` in the settings folder (tray icon > *Open the settings folder*) accepts more than the window:

```json
{
  "sources": [
    {
      "type": "moodle",
      "name": "My university",
      "url": "https://moodle.example.edu/calendar/export_execute.php?...",
      "hours": 24,
      "courses": [ { "code": "MATH-101", "name": "Algebra" } ]
    },
    { "type": "ics", "name": "Work", "url": "https://example.com/feed.ics", "match": "deadline" }
  ]
}
```

- `hours`: time between requests.
- `courses`: show only these courses, under the names you choose.
- `match`: show only events whose title contains this text.

If a feed leaves out the course, `course-names.txt` can fill it in, one line each: `words in the title|course`.

## Your own source: a JSON file

```json
[ { "title": "Read chapter 4", "due": "2026-03-01T23:59", "course": "History" } ]
```

Any program can write this file. There is an example in [examples/tasks-from-script.ps1](../examples/tasks-from-script.ps1).

## Cards

To show something that is not a task, put a `.txt` or `.json` file in the `cards` folder. It becomes a widget within seconds, waiting under *Hidden* in the **Arrange widgets** window.

```text
Shopping
Milk
Bread
```

```json
{ "title": "Server", "rows": [ "All good", { "label": "Uptime", "value": "12 days" } ] }
```

The first text line is the title, and up to 8 rows are shown. Example: [examples/card-disk-space.ps1](../examples/card-disk-space.ps1).
