#!/bin/bash
# Small copies of the pictures as text in the log, for whoever can read the log but not download files.
for f in "$1"/*.png; do
  small="${TMPDIR:-/tmp}/$(basename "$f" .png).jpg"
  sips -s format jpeg -s formatOptions 70 --resampleWidth 1600 "$f" --out "$small" >/dev/null || continue
  echo "PICTURE $(basename "$small")"; base64 -b 4000 -i "$small"; echo "END"
done
