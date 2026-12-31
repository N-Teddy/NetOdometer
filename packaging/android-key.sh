#!/usr/bin/env bash
# Makes the key that every Android version has to be signed with. Usage: packaging/android-key.sh <folder>
# Keep the folder private and backed up: without this key, installed copies can never be updated.
set -euo pipefail
cd "${1:?which folder?}"
[[ -e netodometer.p12 ]] && { echo "There is already a key here. Not replacing it."; exit 1; }
openssl rand -hex 24 | tr -d '\r\n' > password.txt
PASSWORD=$(cat password.txt); export PASSWORD
MSYS2_ARG_CONV_EXCL='*' openssl req -x509 -newkey rsa:4096 -sha256 -days 18250 -subj "/CN=NetOdometer" -passout env:PASSWORD -keyout key.pem -out certificate.pem 2>/dev/null
MSYS2_ARG_CONV_EXCL='*' openssl pkcs12 -export -name netodometer -inkey key.pem -in certificate.pem -passin env:PASSWORD -passout env:PASSWORD -out netodometer.p12
rm key.pem certificate.pem # both are inside netodometer.p12
openssl base64 -A -in netodometer.p12 -out netodometer.p12.base64.txt
echo "Made netodometer.p12"
