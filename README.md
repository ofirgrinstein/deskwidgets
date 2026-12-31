# DeskWidgets

**Your deadlines, calendar and day, drawn on the Windows wallpaper behind your icons.**

[עברית](README.he.md)

![Clock, weather, calendar and tasks on the desktop](docs/images/en1.png)

DeskWidgets shows your assignments from Moodle or Canvas next to your calendar, the weather, news and more. It sits on the desktop itself, so there is no window to open and nothing in the way of your work.

- **Assignments from your university.** Moodle, Canvas, Blackboard, Brightspace, Todoist, or any calendar link, in one list by due date.
- **Build your own screen.** Drag widgets into any order, move them between monitors, hide what you do not need.
- **Your own widgets without code.** Drop a text or JSON file in a folder and it becomes a card.
- **Light.** One small native program. No embedded browser, no extra libraries, and it rests while a full-screen window covers it.
- **Private.** No account and no tracking. [What leaves your computer](docs/privacy.md) is one short table.
- **English and Hebrew**, each in its own direction.

![News, AI services, exchange rates, notes, system and shortcuts](docs/images/en2.png)

<sub>The information in these pictures is made up.</sub>

## Install

You need Windows 10 (version 2004 or later) or Windows 11. No administrator rights.

**From a release:** download `win-x64.zip` from [Releases](https://github.com/ofirgrinstein/deskwidgets/releases), extract it and run `install.cmd`. Windows may warn that the publisher is unknown, because the program is not signed.

**From the source**, with the [.NET 10 SDK](https://dotnet.microsoft.com/download):

```bat
git clone https://github.com/ofirgrinstein/deskwidgets
cd deskwidgets
scripts\build.cmd
scripts\install.cmd
```

`install.cmd /autostart` also starts it when you sign in. Running it again updates the app and keeps your settings. `uninstall.cmd` removes everything. Your Windows wallpaper is never changed.

## First steps

Everything starts from the round clock icon in the tray, near the Windows clock.

1. **Connect services**: choose Moodle, Canvas or another service, and paste its calendar link. [Where to find each link](docs/connect.md).
2. **Arrange widgets**: drag to change order or screen.
3. **Text size**: larger or smaller, separately for each monitor.

## The widgets

| Widget | Shows |
| --- | --- |
| Clock | Time and date. Optionally the Hebrew date and Shabbat times |
| Weather | Now and the next four days |
| Calendar | The month, and two weeks of events |
| Tasks | Deadlines from all connected services, with a Done button |
| News | Headlines from any RSS feeds, or popular Hacker News stories on a subject |
| AI services | Whether Claude and ChatGPT are working. Optionally your Claude Code and Codex usage |
| Exchange rates | Dollar, euro or pound in your currency |
| Notes | The first lines of a text file |
| System | Processor, memory, disk, network, battery |
| Shortcuts | New task, new event, arrange, connect |
| Pomodoro timer | Focus rounds and breaks, with Do Not Disturb. Hidden at first |
| Sentence of the day | One line along the bottom. `quotes.txt` replaces the built-in ones |
| Cards | Anything you or a script writes to a file |

Cities, currency, news feeds, colours and optional parts are in **Edit settings**. Each setting is explained in the file, and changes apply when you save.

## Good to know

- Widgets are drawn *behind* the icons. If icons cover them, move the icons or use **Largest text that fits**.
- It uses an undocumented but common way to draw behind desktop icons, so a Windows update can break it until the app is updated.
- Other programs that replace the wallpaper, such as Wallpaper Engine, use the same place. Run one at a time.
- The Do Not Disturb button also relies on an undocumented part of Windows. When it fails, the Windows settings page opens instead.

## Take part

[How to add a widget, a service or a language](docs/extending.md) · [Contributing](CONTRIBUTING.md) · [Security](SECURITY.md)

Weather by [Open-Meteo](https://open-meteo.com/) (CC BY 4.0). Shabbat times by [Hebcal](https://www.hebcal.com/) (CC BY 4.0). Exchange rates by [Frankfurter](https://frankfurter.dev/). This project is not connected to any of the services it mentions; their names belong to their owners.

[MIT licence](LICENSE)
