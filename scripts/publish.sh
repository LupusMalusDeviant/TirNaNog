#!/bin/sh
# Baut tir-na-nog als Native-AOT-Datei für eine Plattform nach artifacts/<rid>/.
#   scripts/publish.sh [linux-x64]
# Braucht clang und zlib (Debian/Ubuntu: apt-get install clang zlib1g-dev).
set -eu
cd "$(dirname "$0")/.."

RID="${1:-linux-x64}"
dotnet publish src/TirNaNog/TirNaNog.csproj -c Release -r "$RID" -o "artifacts/$RID" --nologo
BIN="artifacts/$RID/tir-na-nog"
[ -f "$BIN" ] || { echo "== publish: ROT ($RID, $BIN fehlt)"; exit 1; }

# Passt die Plattform zum Rechner, muss die Datei auch starten.
HOST_RID="$(dotnet --info | sed -n 's/^ *RID: *//p' | head -n 1)"
if [ "$RID" = "$HOST_RID" ]; then
  "$BIN" --version > /dev/null || { echo "== publish: ROT ($BIN startet nicht)"; exit 1; }
fi
echo "== publish: $BIN ($(wc -c < "$BIN") Bytes)"
