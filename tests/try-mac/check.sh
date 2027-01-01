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
for l in zh hi es ar fr; do "$app" --render "$out/$l-3.png" --lang $l --screen 3 --scale 2 --size 2880x1800; done # As sharp as a Mac of today.
"$app" --render "$out/welcome-6.png" --welcome 6 --lang he
clang -fobjc-arc -undefined dynamic_lookup -framework CoreGraphics -framework Foundation -o "$TMPDIR/screen" "$(dirname "$0")/screen.m"
swiftc -o "$TMPDIR/mouse" "$(dirname "$0")/mouse.swift" || exit 1

log="$DESKWIDGETS_HOME/log.txt"
bad=0; must() { if [ "$1" = "$2" ]; then echo "ok: $3"; else echo "::error::$3: $1 instead of $2"; bad=1; fi; }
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
sleep 2; shot clicked; must "$(grep -c "click [0-9]" "$log")" 3 "clicks heard"
sleep 30; use "after a while:"; stop

# Arranging on the desktop: a widget is taken by the mouse and put elsewhere.
start --open arrange; shot arranging
"$TMPDIR/mouse" drag 100 100 480 420; sleep 2; shot arranged; use "arranging:"
"$TMPDIR/mouse" click 780 523; sleep 2; shot saved; stop
start --open setup --lang he; shot welcome; stop
echo -n "https://example.com/pasted.ics" | pbcopy
start --open connect; "$TMPDIR/mouse" key 9 command; sleep 1; shot connect # 9 is V: paste.
echo -n nothing | pbcopy; "$TMPDIR/mouse" key 0 command; "$TMPDIR/mouse" key 7 command; "$TMPDIR/mouse" key 53; sleep 1; stop # A, X: take it all out again. 53 is Escape.
must "$(pbpaste)" "https://example.com/pasted.ics" "copy and paste in a text field"
start --open newevent --lang he; shot event; stop
must "$(grep -c "Exception" "$log")" 0 "errors with made-up data"

# A minute with more painting than in a whole day: the memory must not keep growing. It goes up and down as .NET tidies up,
# so the lowest value of the first half is compared with the lowest of the second.
size() { footprint -f bytes $pid | sed -n 's/.*phys_footprint: \([0-9]*\).*/\1/p' | head -1; }
lowest() { for i in 1 2 3 4 5 6 7; do sleep 4; size; done | tee -a "$TMPDIR/sizes" | sort -n | head -1; }
start --busy; sleep 5; footprint $pid | sed -n 5,20p; early=$(lowest); late=$(lowest); use "after painting all the time:"; footprint $pid | sed -n 5,20p; stop
echo "memory:" $(cat "$TMPDIR/sizes"); must "$(( late < early + 6000000 ))" 1 "memory stays"

# A second screen, twice as sharp, comes while the app runs, and goes again.
start; "$TMPDIR/screen" & second=$!; sleep 6
screencapture -x "$out/two-1.png" "$out/two-2.png"; grep "button at" "$log" | tail -12; stop
start --open arrange --lang he; screencapture -x "$out/two-arrange-1.png" "$out/two-arrange-2.png"; kill $second; sleep 4; shot one-again; stop

# As a user has it: the values are this machine's own, the weather is of a large city, and what changes is saved.
home="$DESKWIDGETS_HOME"; touch "$home/welcome-seen"
echo '{ "city": "London", "currency": "EUR" }' > "$home/config.json"
echo '{"screens":[{"widgets":["clock","system","habits","pomodoro","weather","currency"]}]}' > "$home/layout.json"
: > "$log"; "$app" --trace --open arrange & pid=$!; sleep 8; shot real-arranging
"$TMPDIR/mouse" drag 120 120 420 420; "$TMPDIR/mouse" key 36; sleep 3 # 36 is Return: save.
grep "button at" "$log" | tail -7 | sed 's/.*button at //' | while read -r x y; do "$TMPDIR/mouse" click "$x" "$y"; sleep 0.6; done
sleep 2; shot real; use "with real values:"; stop
must "$(grep -c "Exception" "$log")" 0 "errors with real values"
must "$(grep -c '"y":' "$home/layout.json")" 6 "widgets saved where they were put"
must "$(grep -c "click [0-9]" "$log")" 7 "clicks heard"
must "$(grep -c "job weather ok" "$log")" 1 "weather"
tail -n 40 "$log"; ls "$home"; cat "$home/layout.json"
exit $bad
