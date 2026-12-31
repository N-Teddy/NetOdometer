#!/usr/bin/env bash
# Offers a file as if it were a newer release, at http://localhost:8000/latest.json.
# Usage: checks/serve-update.sh <file> <version> <address the app downloads from>. Runs until stopped.
set -euo pipefail
file=${1:?file} version=${2:?version} address=${3:?address}
name=$(basename "$file") folder=$(mktemp -d)
cp "$file" "$folder/"
sum=$( (sha256sum "$file" 2>/dev/null || shasum -a 256 "$file") | cut -d' ' -f1)
echo "{\"tag_name\":\"v$version\",\"assets\":[{\"name\":\"$name\",\"size\":$(wc -c < "$file" | tr -d ' '),\"digest\":\"sha256:$sum\",\"browser_download_url\":\"$address/$name\"}]}" > "$folder/latest.json"
exec "$(command -v python3 || command -v python)" -m http.server 8000 --directory "$folder"
