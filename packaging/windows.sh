#!/usr/bin/env bash
# Builds the Windows downloads: the setup, and the zip that unzipped copies update themselves with.
# Usage: packaging/windows.sh [version]. Set OFFICIAL=true for the real app; otherwise it is NetOdometer Dev.
# INNO can name a folder that already has Inno Setup's tools.
set -euo pipefail
[[ -z ${GITHUB_ACTIONS:-} ]] || trap 'echo "::error::Line $LINENO failed: $BASH_COMMAND"' ERR
cd "$(dirname "$0")/.."
official=${OFFICIAL:-false}
version=${1:-$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props)}
out=artifacts/windows-$version
downloads=artifacts/downloads${1:+-$1} # a version given by hand is only for trying things
if [[ $official == true ]]; then
  name="NetOdometer" exe=NetOdometer.exe id=io.github.n-teddy.netodometer file=NetOdometer
else
  name="NetOdometer Dev" exe=NetOdometer.Dev.exe id=io.github.n-teddy.netodometer.dev file=NetOdometer-Dev
fi
mkdir -p "$out" "$downloads"
dotnet publish src/NetOdometer -c Release -r win-x64 --self-contained -p:Official="$official" -p:DebugType=none -p:Version="$version" -o "$out/NetOdometer"

if [[ -z ${INNO:-} ]]; then
  INNO=artifacts/inno/tools
  if [[ ! -e $INNO/ISCC.exe ]]; then
    curl -sSfL --retry 3 -o artifacts/inno.zip https://api.nuget.org/v3-flatcontainer/tools.innosetup/6.7.3/tools.innosetup.6.7.3.nupkg
    echo "f780898e402ff80612cc8d9fcb8c6e02932bd1cb4c900ffdaa31f9341cfb49f4 *artifacts/inno.zip" | sha256sum -c -
    if command -v 7z > /dev/null; then 7z x -y -oartifacts/inno artifacts/inno.zip > /dev/null; else unzip -q -o artifacts/inno.zip -d artifacts/inno; fi
  fi
fi
MSYS2_ARG_CONV_EXCL='*' "$INNO/ISCC.exe" /Qp "/DName=$name" "/DExe=$exe" "/DId=$id" "/DVersion=$version" \
  "/DSource=$(pwd -W)/$out/NetOdometer" "/DOutput=$(pwd -W)/$downloads" "/DOutputName=$file-$version-windows-setup" packaging/windows.iss
if command -v 7z > /dev/null; then (cd "$out" && 7z a "../../$downloads/$file-$version-windows-x64.zip" NetOdometer > /dev/null); fi
ls -l "$downloads"
