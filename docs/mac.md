# DeskWidgets on a Mac

[עברית](mac.he.md)

> The Mac version is not released yet. There is nothing to download until it has been tried on more Macs.

The same widgets, backgrounds, languages and arranging on the desktop as on Windows. You need macOS 13 or later, with an Apple or an Intel processor.

## Install

1. Open `DeskWidgets.dmg` and drag DeskWidgets to Applications.
2. Open DeskWidgets. The app is not signed with a paid Apple account, so macOS says that it cannot check it. Choose **Done**.
3. Open *System Settings > Privacy & Security*, scroll down and choose **Open Anyway**. This is needed once for each version you download.

Everything is then in the icon with the four squares at the top of the screen, near the clock.

To start it with the Mac, choose **Open at login** in that menu.

To remove it, choose **Exit** in its menu and drag the app to the Trash. Your settings are in `~/Library/Application Support/DeskWidgets`.

## What is different

- **Do Not Disturb**: a Mac lets no app read or change it, so the button of the focus timer opens the Mac's own settings.
- **Computer maintenance** is made for Windows, and is not there on a Mac.
- **Desktop icons**: macOS does not tell apps where they are. One column of icons at the right keeps its room. If you have more, arrange the widgets around them by hand.
- **Location**: macOS asks once whether DeskWidgets may use it. If you refuse, the weather is for the rough area of your internet connection, or for the city you write in the settings.

## Build it yourself

On a Mac with Xcode and .NET 10: `dotnet workload install macos`, then `installer/build-mac.sh`.
