#!/bin/sh
# Baut die Befehlszeile tirnanog als Native-AOT-Programm für eine Plattform nach artifacts/<rid>/, mit der
# Kurzform tnn daneben, und packt den Ordner auf Wunsch in ein Archiv.
#   scripts/publish.sh [linux-x64] [artifacts/tirnanog-0.1.0-linux-x64.tar.gz]
# Braucht clang und zlib (Debian/Ubuntu: apt-get install clang zlib1g-dev).
# Der Dienst läuft bisher nur unter Windows (ConPTY): unter Linux startet das Programm, nennt Fassung und
# Hilfe und sagt bei allem anderen, dass der Dienst hier nicht läuft (Plan 0006, Punkt 11).
# Das Archiv packt GNU tar (--transform). Ein Release trägt bisher kein Linux-Archiv (Plan 0006, Punkt 49);
# das Skript baut die Befehlszeile für den eigenen Gebrauch und für den Tag, an dem der Dienst dort läuft.
set -eu
cd "$(dirname "$0")/.."

RID="${1:-linux-x64}"
ARCHIVE="${2:-}"
OUT="artifacts/$RID"
dotnet publish src/TirNaNog/TirNaNog.csproj -c Release -r "$RID" -o "$OUT" --nologo

# Was zum Programm gehört: fehlt etwas davon, startet es nicht oder nur halb.
BIN="$OUT/tirnanog"
SHORT="$OUT/tnn"
for needed in "$BIN" "$SHORT" "$OUT/libe_sqlite3.so"; do
  [ -f "$needed" ] || { echo "== publish: ROT ($RID, $needed fehlt)"; exit 1; }
done
# Die Kurzform ist ein Skript: ausführbar muss sie im Archiv sein, gleich wie sie ausgecheckt wurde.
chmod 755 "$SHORT"
ls "$OUT"/clis/*.json > /dev/null 2>&1 || { echo "== publish: ROT ($RID, $OUT/clis/*.json fehlt)"; exit 1; }

# Passt die Plattform zum Rechner, muss das Programm auch starten.
HOST_RID="$(dotnet --info | sed -n 's/^ *RID: *//p' | head -n 1)"
if [ "$RID" = "$HOST_RID" ]; then
  VERSION="$("$BIN" --version)" || { echo "== publish: ROT ($BIN startet nicht)"; exit 1; }
  echo "tirnanog meldet die Fassung $VERSION"
  [ "$("$SHORT" --version)" = "$VERSION" ] || { echo "== publish: ROT ($SHORT ruft das Programm nicht)"; exit 1; }
fi
echo "== publish: $BIN ($(wc -c < "$BIN") Bytes)"

if [ -n "$ARCHIVE" ]; then
  # Im Archiv liegt alles in einem Ordner, der wie das Archiv heißt; Debug-Dateien bleiben draußen.
  TOP="$(basename "$ARCHIVE" .tar.gz)"
  mkdir -p "$(dirname "$ARCHIVE")"
  tar -czf "$ARCHIVE" --exclude='*.pdb' --exclude='*.dbg' --transform "s,^$RID,$TOP," -C artifacts "$RID"
  echo "== publish: $ARCHIVE ($(wc -c < "$ARCHIVE") Bytes)"
fi
