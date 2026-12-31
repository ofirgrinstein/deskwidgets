# DeskWidgets

**Your deadlines, calendar and day, drawn on the Windows wallpaper behind your icons.**

[עברית](README.he.md)

![Clock, weather, calendar and tasks on the desktop](docs/images/en1.png)

DeskWidgets shows your assignments from Moodle or Canvas next to your calendar, the weather, news and more. It sits on the desktop itself, so there is no window to open and nothing in the way of your work.

- **Assignments from your university.** Moodle, Canvas, Blackboard, Brightspace, Todoist, or any calendar link, in one list by due date.
- **Build your own screen, on the screen.** Drag the widgets themselves, change their size, hide or add. You see the result as you go, and nothing changes until you save.
- **Your own widgets without code.** Drop a text or JSON file in a folder and it becomes a card.
- **Light.** One small native program. No embedded browser, no extra libraries, and it rests while a full-screen window covers it.
- **Private.** No account and no tracking. [What leaves your computer](docs/privacy.md) is one short table.
- **English and Hebrew**, each in its own direction. Switch with one click.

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

![The first window: how many screens there are, with a small picture of each choice](docs/images/welcome-en.png)

The first window asks how many screens you have and which widgets go on each one. It recommends a set that fits your screens, and shows them as they will look. A guide of four short steps follows. Close it whenever you like: **Screens and widgets** and **Short guide** in the tray menu bring both back.

Everything starts from the round clock icon in the tray, near the Windows clock.

1. **Connect services**: choose Moodle, Canvas or another service, and paste its calendar link. [Where to find each link](docs/connect.md).
2. **Arrange widgets**: put everything where you want it, on the desktop itself.

## Arranging

![A widget is dragged to a new place and the others make room](docs/images/arrange-en.png)

Choose **Arrange widgets**. The desktop stays as it is, and every widget can now be moved.

| To | Do this |
| --- | --- |
| Move | Drag. Other widgets make room, and lines show when edges are aligned. Hold Alt to place freely |
| Move to another monitor | Drag it there |
| Change size | Drag the corner, or turn the mouse wheel over the selected widget |
| Hide | × on the widget, or Delete |
| Change what it shows | The gear, or a double click, on widgets that have settings |
| Add | **Add widget**, then click a widget or drag it to its place |
| Let the app arrange | **Tidy up**: everything is balanced beside your icons |
| Change the background | **Background**, then a design or a picture of your own. The desktop changes at once |
| Change the language | The button with the name of the other language |
| Finish | **Save** (Enter) or **Cancel** (Esc). Ctrl+Z undoes one step |

The arrow keys move the selected widget, and Tab selects the next one. A screen that you never arranged by hand is balanced again whenever a widget joins or leaves it.

![The Add widget panel](docs/images/add-en.png)

## Backgrounds

![Six backgrounds in one style: plain, blue waves, teal height lines, violet orbits, graphite tracks and copper hexagons](docs/images/backgrounds.png)

Six quiet designs in one style, each with its own colour for titles and highlights. They are drawn by the app at the exact size of the screen, so there are no image files and nothing gets blurred. **Your picture** uses a file from the computer, darkened a little so that text stays readable. The picture is only read, never copied or sent.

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
| Sentence of the day | One line along the bottom. `quotes.txt` replaces the built-in ones |
| Cards | Anything you or a script writes to a file |

These wait under **Add widget**. The last four can be added more than once:

| Widget | Shows |
| --- | --- |
| Pomodoro timer | Focus rounds and breaks, with Do Not Disturb |
| Round clock | A classic clock face |
| World clock | The time in up to five cities |
| Habits | A daily tick, and the last seven days |
| Time progress | How much of the day, week, month and year has passed |
| Countdown | Days left until a date |
| Sticky note | Free text on a coloured note |
| Links | Buttons for sites, files and folders |
| Picture | A picture from your computer |

Cities, currency, news feeds, colours and optional parts are in **Edit settings**. Each setting is explained in the file, and changes apply when you save.

## Good to know

- Widgets are drawn *behind* the icons. If icons cover them, move the icons or choose **Tidy up**.
- It uses an undocumented but common way to draw behind desktop icons, so a Windows update can break it until the app is updated.
- Other programs that replace the wallpaper, such as Wallpaper Engine, use the same place. Run one at a time.
- The Do Not Disturb button also relies on an undocumented part of Windows. When it fails, the Windows settings page opens instead.

## Take part

[How to add a widget, a service or a language](docs/extending.md) · [Contributing](CONTRIBUTING.md) · [Security](SECURITY.md)

Weather by [Open-Meteo](https://open-meteo.com/) (CC BY 4.0). Shabbat times by [Hebcal](https://www.hebcal.com/) (CC BY 4.0). Exchange rates by [Frankfurter](https://frankfurter.dev/). This project is not connected to any of the services it mentions; their names belong to their owners.

[MIT licence](LICENSE)
