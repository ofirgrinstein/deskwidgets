# Contributing

Ideas, fixes, translations and new widgets are welcome.

1. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download) on Windows 10 (2004 or later) or Windows 11.
2. `scripts\build.cmd` builds, `dotnet test tests/DeskWidgets.Tests` runs the tests.
3. To try your build next to an installed copy, set `DESKWIDGETS_HOME` to an empty folder, stop the installed copy and run `dist\app\DeskWidgets.exe`. It then uses its own settings.
4. `DeskWidgets.exe --render out.png --demo --lang en --screen 1` draws a screen to a file with made-up data. Use it for pictures in pull requests, never a photo of your own desktop.
5. `installer\build.ps1` makes the installer, `dist\DeskWidgets-Setup.exe`. It needs [Inno Setup](https://jrsoftware.org/isdl.php) 6.7 or later. CI installs, updates and removes with it on every change.

How the parts fit together, and how to add a widget, a service or a language: [docs/extending.md](docs/extending.md).

A few rules keep the app small:

- No packages in the app itself. The .NET library is enough.
- No timer faster than the displayed information changes, and no work while a screen is covered.
- New widgets that use the network say so in [docs/privacy.md](docs/privacy.md).
- Every text goes through `Lang.T`. A test fails when its Hebrew translation is missing.
- Never commit real links, names or data. `.gitignore` covers the app's own files.
