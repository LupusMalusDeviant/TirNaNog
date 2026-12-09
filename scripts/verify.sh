#!/bin/sh
# Der Pruefbefehl von TirNaNog: lokal und in der CI derselbe (Vertrag 0003).
# Gruen heisst: Format, Build mit Warnungen als Fehler und alle Tests bestanden.
set -eu
cd "$(dirname "$0")/.."

tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

# Ignoriert das Repo bin/ und obj/ nicht (uebernommene Repos), geht die Bauausgabe in einen Wegwerfordner:
# der Arbeitsbaum bleibt nach dem Prueflauf sauber. Exit 1 von check-ignore heisst: nicht ignoriert.
ignored() { git check-ignore -q "$1" 2>/dev/null; [ $? -ne 1 ]; }
if command -v git >/dev/null 2>&1 && { ! ignored bin/x || ! ignored obj/x; }; then
  ArtifactsPath="$tmp/artifacts"
  export ArtifactsPath
fi

# Testlauf mit sichtbarer Ausgabe; die Kopie in $tmp/test.log dient der Zaehlung, der Exit-Code bleibt der des Laufs.
run_tests() {
  { rc=0; "$@" 2>&1 || rc=$?; echo "$rc" > "$tmp/test.rc"; } | tee "$tmp/test.log"
  return "$(cat "$tmp/test.rc")"
}

# Meldet die Testzahlen in einer Zeile, die brokkr verify liest. Summiert ueber alle Zusammenfassungen:
# Microsoft.Testing.Platform (mehrzeilig), sonst dotnet test mit Terminal-Logger, sonst VSTest je Projekt.
# Farbcodes (ESC [ ... m), die dotnet test in der CI auch in eine Pipe schreibt, fallen vor dem Zaehlen weg.
count_tests() {
  awk '
    function num(key,   r) { r = substr($0, index($0, key) + length(key)); sub(/^ */, "", r); sub(/[^0-9].*/, "", r); return r + 0 }
    function out(x) { printf "== tests: total=%d passed=%d failed=%d skipped=%d\n", x[1], x[2], x[3], x[4] }
    BEGIN { csi = sprintf("%c", 27) "\\[[0-9;?]*[A-Za-z]" }
    { gsub(csi, "") }
    /Test run summary:/ { m = 1; next }
    m && $1 == "total:" { a[1] += $2; sa = 1 }
    m && $1 == "succeeded:" { a[2] += $2 }
    m && $1 == "failed:" { a[3] += $2 }
    m && $1 == "skipped:" { a[4] += $2 }
    m && $1 == "duration:" { m = 0 }
    /Test summary: total: [0-9]+[;,] failed: [0-9]+[;,]/ {
      b[1] += num("total:"); b[2] += num("succeeded:"); b[3] += num("failed:"); b[4] += num("skipped:"); sb = 1
    }
    /Failed: +[0-9]+, Passed: +[0-9]+, Skipped: +[0-9]+, Total: +[0-9]+/ {
      c[1] += num("Total:"); c[2] += num("Passed:"); c[3] += num("Failed:"); c[4] += num("Skipped:"); sc = 1
    }
    END { if (sa) out(a); else if (sb) out(b); else if (sc) out(c) }' "$tmp/test.log"
}

echo "== format"
dotnet format TirNaNog.slnx --verify-no-changes
echo "== build"
dotnet build TirNaNog.slnx -c Release --nologo
echo "== test"
# Die Zusammenfassung von dotnet test ist lokalisiert; gezaehlt wird die englische.
export DOTNET_CLI_UI_LANGUAGE=en
status=0
run_tests dotnet test --solution TirNaNog.slnx -c Release --no-build || status=$?
count_tests
[ "$status" -eq 0 ] || exit "$status"
echo "== verify: gruen"
