#!/bin/bash
# Runs the Mac app on a real desktop with made-up data, takes pictures, and measures what it uses.
# Usage: check.sh DeskWidgets.app folder-for-pictures [quick]
set -u
mkdir -p "$2"
app="$1/Contents/MacOS/DeskWidgets"; out="$(cd "$2" && pwd)" # Whole paths: an app starts in a folder of its own.
export DESKWIDGETS_HOME="$(mktemp -d)"
du -sh "$1"; sw_vers; system_profiler SPDisplaysDataType | grep -E "Resolution|Retina|Chipset"

# Drawn to files first: this needs no desktop.
"$app" --render "$out/en-1.png" || exit 1
if [ "${3:-}" = quick ]; then # Only what it uses.
  "$app" --demo & pid=$!
  for wait in 10 30; do sleep $wait; ps -o rss=,%cpu=,time= -p $pid; footprint $pid | head -16; done
  heap -s $pid 2>/dev/null | head -30; kill $pid; exit
fi
"$app" --render "$out/he-2.png" --lang he --screen 2 --background contour || exit 1
"$app" --render "$out/arrange-add.png" --arrange add
"$app" --render "$out/arrange-move-ar.png" --arrange move --lang ar --screen 2
"$app" --render "$out/welcome-6.png" --welcome 6 --lang he
swiftc -o "$TMPDIR/mouse" "$(dirname "$0")/mouse.swift" || exit 1

log="$DESKWIDGETS_HOME/log.txt"
start() { "$app" --demo --trace "$@" & pid=$!; sleep 8; }
stop() { kill $pid; wait $pid 2>/dev/null; }
shot() { screencapture -x "$out/$1.png"; }
use() { echo "$1"; ps -o rss=,%cpu=,time= -p $pid; footprint $pid 2>/dev/null | grep -i "footprint:" | head -3; }

# Something to see in front of the widgets.
mkdir -p ~/Desktop/"My folder" ~/Desktop/Photos; echo hello > ~/Desktop/notes.txt
shot before
# A question of this machine's own stands in the middle. It is not ours to answer, so it is only moved aside.
"$TMPDIR/mouse" drag 590 135 900 700
start; shot desktop; use "after the start:"
cat "$log"
# A real click on every drawn button that shows now: the log must tell of each one.
grep "button at" "$log" | sed 's/.*button at //' | sort -u | head -3 | while read -r x y; do "$TMPDIR/mouse" click "$x" "$y"; sleep 1; done
sleep 2; shot clicked; echo "clicks heard: $(grep -c "click [0-9]" "$log")"
sleep 30; use "after a while:"; heap -s $pid 2>/dev/null | head -30; stop

# Arranging on the desktop: a widget is taken by the mouse and put elsewhere.
start --open arrange; shot arranging
"$TMPDIR/mouse" drag 100 100 480 420; sleep 2; shot arranged; use "arranging:"
"$TMPDIR/mouse" click 960 523; sleep 2; shot saved; stop
start --open setup --lang he; shot welcome; stop
start --open connect; shot connect; stop
start --open newevent --lang he; shot event; stop

# As a user has it, with widgets that fetch nothing: the values are this machine's own.
home="$DESKWIDGETS_HOME"; touch "$home/welcome-seen"
echo '{"screens":[{"widgets":["clock","system","habits","pomodoro","tools"]}]}' > "$home/layout.json"
: > "$log"; "$app" --trace & pid=$!; sleep 8; shot real-before
grep "button at" "$log" | sed 's/.*button at //' | while read -r x y; do [ "$x" -lt 560 ] && { "$TMPDIR/mouse" click "$x" "$y"; sleep 0.6; }; done
sleep 2; shot real; use "with real values:"; stop
tail -n 60 "$log"; ls -la "$home"; cat "$home/widgets.json" 2>/dev/null
