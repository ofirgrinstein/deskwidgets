#!/bin/bash
# Runs the Mac app on a real desktop with made-up data, takes pictures, and measures what it uses.
# Usage: check.sh DeskWidgets.app folder-for-pictures
set -u
mkdir -p "$2"
app="$1/Contents/MacOS/DeskWidgets"; out="$(cd "$2" && pwd)" # Whole paths: an app starts in a folder of its own.
export DESKWIDGETS_HOME="$(mktemp -d)"
du -sh "$1"; sw_vers; system_profiler SPDisplaysDataType | grep -E "Resolution|Retina|Chipset"

# Drawn to files first: this needs no desktop.
"$app" --render "$out/en-1.png" || exit 1
"$app" --render "$out/he-2.png" --lang he --screen 2 --background contour || exit 1

# Something to see in front of the widgets.
mkdir -p ~/Desktop/"My folder" ~/Desktop/Photos; echo hello > ~/Desktop/notes.txt
screencapture -x "$out/before.png"
"$app" --demo --trace & pid=$!
sleep 12
screencapture -x "$out/desktop.png"
ps -o rss=,%cpu=,time= -p $pid
footprint $pid 2>/dev/null | head -12
sleep 30
echo "after a while:"; ps -o rss=,%cpu=,time= -p $pid
footprint $pid 2>/dev/null | grep -i footprint
cat "$DESKWIDGETS_HOME/log.txt" 2>/dev/null
kill $pid
