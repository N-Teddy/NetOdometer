#!/usr/bin/env bash
# Builds the Linux or macOS download. Usage: packaging/desktop.sh <linux-x64|linux-arm64|osx-x64|osx-arm64> [version]
set -euo pipefail
cd "$(dirname "$0")/.."
rid=${1:?which system?}
version=${2:-$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props)}
out=artifacts/$rid-$version
downloads=artifacts/downloads${2:+-$2} # a version given by hand is only for trying things
mkdir -p "$out" "$downloads"
dotnet publish src/NetOdometer.Desktop -c Release -r "$rid" --self-contained -p:Official=true -p:Version="$version" -p:PublishSingleFile=true \
  -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o "$out/publish"

if [[ $rid == osx-* ]]; then
  app=$out/NetOdometer.app
  mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
  cp "$out/publish/netodometer" "$app/Contents/MacOS/"
  sips -s format png src/NetOdometer.Shared/Assets/NetOdometer.ico --out "$out/icon.png" >/dev/null
  sips -z 512 512 -s format icns "$out/icon.png" --out "$app/Contents/Resources/NetOdometer.icns" >/dev/null
  cat > "$app/Contents/Info.plist" <<P
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>CFBundleIdentifier</key><string>io.github.n_teddy.netodometer</string>
  <key>CFBundleName</key><string>NetOdometer</string>
  <key>CFBundleExecutable</key><string>netodometer</string>
  <key>CFBundleIconFile</key><string>NetOdometer</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>$version</string>
  <key>CFBundleVersion</key><string>$version</string>
  <key>LSMinimumSystemVersion</key><string>14.0</string>
  <key>NSHighResolutionCapable</key><true/>
</dict></plist>
P
  # Signed without an Apple certificate, so macOS warns the first time the app is opened.
  codesign --force --deep --sign - "$app"
  ditto -c -k --keepParent "$app" "$downloads/NetOdometer-$version-macos-${rid#osx-}.zip"
else
  dir=$out/netodometer
  mkdir -p "$dir"
  cp "$out/publish/netodometer" packaging/linux/install.sh packaging/linux/netodometer.png LICENSE "$dir/"
  chmod +x "$dir/netodometer" "$dir/install.sh"
  tar -C "$out" -czf "$downloads/NetOdometer-$version-$rid.tar.gz" netodometer
fi
ls -l "$downloads"
