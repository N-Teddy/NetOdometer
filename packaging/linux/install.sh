#!/bin/sh
# Installs NetOdometer for the current user and adds it to the applications menu. No root needed.
set -e
here=$(cd "$(dirname "$0")" && pwd)
apps="${XDG_DATA_HOME:-$HOME/.local/share}"
mkdir -p "$HOME/.local/bin" "$apps/applications" "$apps/icons/hicolor/256x256/apps"
# Written beside the old copy and moved over it, so this also works while NetOdometer is running.
cp "$here/netodometer" "$HOME/.local/bin/netodometer.new"
mv -f "$HOME/.local/bin/netodometer.new" "$HOME/.local/bin/netodometer"
cp "$here/netodometer.png" "$apps/icons/hicolor/256x256/apps/netodometer.png"
cat > "$apps/applications/netodometer.desktop" <<D
[Desktop Entry]
Type=Application
Name=NetOdometer
Comment=Counts the data this computer uses
Exec="$HOME/.local/bin/netodometer"
Icon=netodometer
Categories=Network;Monitor;
Terminal=false
D
echo "NetOdometer is in your applications menu."
