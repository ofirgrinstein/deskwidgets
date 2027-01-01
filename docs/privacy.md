# What leaves your computer

[עברית](privacy.he.md)

There is no account, no server of ours and no usage tracking. Each widget contacts only the services below, and only while it is on a screen. Hide a widget and its requests stop.

| Widget | Service | What is sent |
| --- | --- | --- |
| Weather, Shabbat times | api.open-meteo.com, hebcal.com | Your location, rounded to about 1 km, and your time zone |
| Name of your place, and the country for the news | api.bigdatacloud.net | The same rounded location |
| Location when Windows location is off | ipwho.is | Your IP address, as with every website |
| A fixed city | geocoding-api.open-meteo.com | The city name from the settings |
| Exchange rates | api.frankfurter.dev | The currency code |
| News | Up to four news outlets of your country, two to four for world news ([the list](../src/DeskWidgets/Sources/news.txt)), your own feeds, hn.algolia.com | The search words in the settings. Each outlet sees your IP address, as when you open its website |
| AI services | status.claude.com, status.openai.com | Nothing |
| Calendar, tasks | The services you connected | Your private link, to that service only |
| New calendar event | calendar.google.com, in your browser | What you typed in the form, when you press Continue |

To avoid any use of your location, write a city in the settings: `"city": "London"`.

## What stays on your computer

Everything is in `%LOCALAPPDATA%\DeskWidgets`. A copy from Microsoft Store keeps it in the folder Windows gives that app, and Windows deletes it when you uninstall. *Open the settings folder* in the tray menu shows either one.

| File | Content |
| --- | --- |
| `sources.json` | Links of connected services. **Treat it like a password file.** |
| `config.json`, `layout.json`, `widgets.json` | Settings, places, and what you typed in widgets |
| `tasks-cache.json`, `my-assignments.txt`, `tasks-done.txt` | Your tasks |
| `notes.txt`, `habits.txt`, `cards\` | Your note, habits and cards |
| `log.txt` | Errors. Links are never written to it |

Ticking a task changes only your own list. No service is told.

The optional Claude Code and Codex counters read those programs' local session files to add up token numbers. Nothing from them is sent or stored.

## Computer maintenance

This part is **off** until you set `"maintenance": true`. The button then permanently deletes, after asking:

- files in your Temp folder older than 3 days
- crash dumps and Windows error reports older than 7 days

It skips files in use, read-only files and links to other folders. It does not touch documents, downloads, browser data or the Recycle Bin, and has no administrator rights. `DeskWidgets.exe --maintain --dry` writes a report of what would be deleted to `maintenance-report.txt.dry`, and deletes nothing.
