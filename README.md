<div align="center">

<img src="docs/images/logo.svg" width="112" height="112" alt="The DeskWidgets logo: widgets floating above a glowing grid">

# DeskWidgets

**Your deadlines, calendar and day, on the Windows desktop itself, behind your icons.**

[![CI](https://github.com/ofirgrinstein/deskwidgets/actions/workflows/ci.yml/badge.svg)](https://github.com/ofirgrinstein/deskwidgets/actions/workflows/ci.yml)

**English** · [עברית](README.he.md)

[Install](#install) · [First run](#first-run) · [Arrange](#arrange-the-desktop) · [Backgrounds](#backgrounds) · [Connect services](#connect-your-services) · [Widgets](#the-widgets) · [Privacy](docs/privacy.md)

</div>

![A desktop with a clock, weather, calendar, tasks and a sentence of the day](docs/images/en-1.png)

DeskWidgets puts your assignments from Moodle or Canvas next to your calendar, the weather, the news and more. It is part of the desktop, so there is no window to open and nothing in the way of your work.

- **Assignments from your university.** Moodle, Canvas, Blackboard, Brightspace, Todoist or any calendar link, in one list by due date.
- **Arranged on the desktop itself.** Drag the real widgets, change their size, hide or add. You see the result as you go, and nothing changes until you save.
- **One to three screens, and more.** The first window asks what you have and recommends widgets for each screen.
- **Your own widgets without code.** Put a text or JSON file in a folder and it becomes a card.
- **Light.** One small native program, without an embedded browser or extra libraries. [Measured below](#how-light-it-is).
- **Private.** No account and no tracking. [What leaves your computer](docs/privacy.md) is one short table.
- **Seven languages**: English, 中文, हिन्दी, Español, العربية, Français and עברית, each in its own direction. Change the language at any time.
- **News from your country.** Headlines of popular outlets where you are, in your language when there are some, next to world news.

| | |
| --- | --- |
| ![News, AI services, exchange rates, notes, system and shortcuts](docs/images/en-2.png) | ![Round clock, countdown, sticky note, habits, world clock, links, progress and a picture](docs/images/en-3.png) |

<sub>Everything shown in the pictures is made up.</sub>

## Install

You need Windows 10 (version 2004 or later) or Windows 11. No administrator rights.

**[Download DeskWidgets-Setup.exe](https://github.com/ofirgrinstein/deskwidgets/releases/latest/download/DeskWidgets-Setup.exe)**, open it and click **Install**. That is all.

The program is not signed, so Windows may show "Windows protected your PC". Choose **More info**, then **Run anyway**.

To update, download and open the new version: your settings are kept, also from versions that came as a zip. To remove it, use *Settings > Apps > Installed apps*. It asks whether to delete your settings too. Your Windows wallpaper is never changed.

**From the source**, with the [.NET 10 SDK](https://dotnet.microsoft.com/download):

```bat
git clone https://github.com/ofirgrinstein/deskwidgets
cd deskwidgets
scripts\build.cmd
scripts\install.cmd
```

`install.cmd /autostart` also starts it when you sign in, and `uninstall.cmd` removes everything.

## First run

![The first window asks how many screens there are](docs/images/welcome-en.png)

**1. Your screens.** The window finds the connected screens and marks the answer. You can change it, and choose the language. The app starts in English.

![Three drawn screens, and the list of widgets below them](docs/images/choose-en.png)

**2. Your widgets.** A recommended set for the size of each screen is already marked. Click a screen, then click widgets to add them or take them off. The drawn screens change with every click.

**3. A short guide** of four steps follows. In it you choose a background with one click, and can connect a service. Close it whenever you like.

**4. Save.** The desktop opens for arranging, and the bar glows until you press **Save** for the first time.

Afterwards everything is in the purple DeskWidgets icon in the tray, near the Windows clock. **Screens and widgets** and **Short guide** open these windows again.

## Arrange the desktop

![A widget is dragged to a new place and the others make room](docs/images/move-en.png)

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
| Change the language | The button with the name of the language, then another one |
| Finish | **Save** (Enter) or **Cancel** (Esc). Ctrl+Z undoes one step |

The arrow keys move the selected widget, and Tab selects the next one. A screen that you never arranged by hand is balanced again whenever a widget joins or leaves it.

![The Add widget panel, with a small picture of each widget](docs/images/add-en.png)

## Backgrounds

![Six backgrounds: plain, blue waves, teal height lines, violet orbits, graphite tracks and copper hexagons](docs/images/backgrounds.png)

Six quiet designs in one style, each with its own colour for titles and highlights. Press **Background** while arranging, and the whole desktop changes at once. It stays only if you save.

![The backgrounds tray while arranging](docs/images/background-en.png)

The designs are drawn at the exact size of the screen, so nothing gets blurred. **Your picture** uses a file from the computer, darkened a little so that text stays readable. The picture is only read, never copied or sent.

## Connect your services

Most services can give you a private calendar link. DeskWidgets reads that link: no password and no sign-in.

1. Right-click the tray icon and choose **Connect services**.
2. Choose the service and paste its link.
3. Press **Connect**.

| Service | Where the link is |
| --- | --- |
| Moodle | *Calendar > Import or export calendars > Export calendar*, then *Recent and next 60 days* and *Get calendar URL*. [Step by step](docs/connect.md#moodle-step-by-step) |
| Canvas | *Calendar > Calendar Feed* |
| Blackboard | *Calendar > settings > Share calendar* |
| Brightspace | *Calendar > Subscribe* |
| Todoist | The calendar feed of a project |
| Google Calendar | *Settings > your calendar > Secret address in iCal format* |
| Outlook, Apple | Share or publish the calendar and copy its ICS link |
| Anything else | A JSON file that a script of yours writes |

[The full guide](docs/connect.md) links to each service's own instructions and explains how often it is asked. A link works like a password, so it is saved only on your computer. Do not share it.

## The widgets

| Widget | Shows |
| --- | --- |
| Clock | Time and date. Optionally the Hebrew date and Shabbat times |
| Weather | Now and the next four days |
| Calendar | The month, and two weeks of events |
| Tasks | Deadlines from all connected services, with a Done button |
| News | Headlines of popular outlets in your country, world news, and popular Hacker News stories on a subject. Or any RSS feeds of your choice |
| AI services | Whether Claude and ChatGPT are working. Optionally your Claude Code and Codex usage |
| Exchange rates | Dollar, euro or pound in your currency |
| Notes | The first lines of a text file |
| System | Processor, memory, disk, network, battery |
| Shortcuts | New task, new event, arrange, connect |
| Sentence of the day | One line along the bottom. The built-in sentences are in English, and `quotes.txt` replaces them |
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

## How light it is

Measured on one PC with two screens, over several minutes at rest: mostly 0.1 to 0.6% of one processor core, and 18 to 25 MB of private memory. Arranging takes more while it is open. The app rests while a full-screen window covers it, and works less on battery.

## Good to know

- Widgets are drawn *behind* the icons. If icons cover them, move the icons or choose **Tidy up**.
- It uses an undocumented but common way to draw behind desktop icons, so a Windows update can break it until the app is updated.
- Other programs that replace the wallpaper, such as Wallpaper Engine, use the same place. Run one at a time.
- The Do Not Disturb button also relies on an undocumented part of Windows. When it fails, the Windows settings page opens instead.

## Take part

[How to add a widget, a service or a language](docs/extending.md) · [Contributing](CONTRIBUTING.md) · [Security](SECURITY.md)

Weather by [Open-Meteo](https://open-meteo.com/) (CC BY 4.0). Shabbat times by [Hebcal](https://www.hebcal.com/) (CC BY 4.0). Exchange rates by [Frankfurter](https://frankfurter.dev/). This project is not connected to any of the services it mentions; their names belong to their owners.

[MIT licence](LICENSE)
