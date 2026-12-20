#!/bin/sh
# Renders each step of screens.html to a PNG next to this folder. Usage: sh src/export.sh
cd "$(dirname "$0")/.."
EDGE="/c/Program Files (x86)/Microsoft/Edge/Application/msedge.exe"
SRC="file:///$(cygpath -m "$PWD/src/screens.html")"
for i in 1 2 3 4 5; do
  "$EDGE" --headless=new --disable-gpu --hide-scrollbars --allow-file-access-from-files \
    --force-device-scale-factor=1 --window-size=960,2142 --virtual-time-budget=4000 \
    --screenshot="$(cygpath -w "$PWD/step-$i.png")" "$SRC#s$i" 2>/dev/null
done
ls -la step-*.png
