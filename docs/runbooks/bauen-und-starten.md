# Bauen, starten, beenden

Stand 2026-12-09 (Stufe B von Plan 0002). Für den eigenen Rechner; ein Installationspaket gibt es noch nicht.

## Bauen

```powershell
scripts\publish.ps1
```

Legt Befehlszeile (`tirnanog.exe`, Native AOT, daneben `e_sqlite3.dll` und `tnn.cmd`) und Oberfläche
(`TirNaNog.App.exe` mit dem Ordner `web\`) in `dist\` und signiert beide Programme mit dem Zertifikat des
Hauses (siehe `signing.md`). Am Ende steht je Programm der Stand der Signatur; erwartet ist `Valid`.

Voraussetzungen: .NET-10-SDK, die C++-Werkzeuge von Visual Studio (der Linker für Native AOT) und für die
Oberfläche die .NET-10-Desktop-Laufzeit sowie die WebView2-Laufzeit von Edge.

## Ein Archiv für ein Release

```powershell
scripts\publish.ps1 -Out artifacts\win-x64 -Archive artifacts\tirnanog-0.1.0-win-x64.zip
```

baut wie oben, aber nach `artifacts\win-x64`, und packt den Ordner ohne Debug-Dateien in das Zip; darin
liegt alles in einem Ordner, der wie das Archiv heißt. Entpacken und `TirNaNog.App.exe` starten genügt. Das
Skript packt nur, wenn der Ordner vollständig ist (beide Programme, `tnn.cmd`, `e_sqlite3.dll`, die
WebView2-Bibliothek, `web\`, `clis\`), `tirnanog.exe --version` läuft und beide Programme die Signatur des
Hauses tragen. Mit `-PackOnly` baut und signiert es nichts und packt den Ordner, wie er ist.

Unter Linux baut `sh scripts/publish.sh linux-x64 artifacts/tirnanog-0.1.0-linux-x64.tar.gz` die
Befehlszeile mit SQLite-Bibliothek, Katalog und der Kurzform `tnn` (braucht `clang` und `zlib1g-dev`). Der
Dienst läuft dort noch nicht: das Programm nennt Fassung und Hilfe und sagt bei allem anderen, dass der
Dienst nur unter Windows läuft. Die Kurzform ist dort ein Shell-Skript; `tnn.cmd` liegt nur im
Windows-Ordner. Ein Verweis auf `tnn` aus einem Ordner im Suchpfad (`ln -s <ordner>/tnn ~/bin/tnn`) genügt,
um es von überall zu rufen.

Auf einem Tag `v<Version>` prüft `.github/workflows/release.yml` die Version und legt einen Release-Entwurf
an; gebaut und signiert wird dort nichts. Das Windows-Archiv entsteht mit dem Befehl oben am eigenen
Rechner und wird von Hand an den Entwurf gehängt, Linux-Archive trägt ein Release bisher nicht (Plan 0006,
Punkt 49; der Ablauf steht in `signing.md`). Der Workflow ist bisher nie gelaufen (Plan 0006, Punkt 20).

## Starten

`dist\TirNaNog.App.exe` starten. Läuft kein Dienst, startet die Oberfläche `tirnanog.exe serve` aus demselben
Ordner unsichtbar im Hintergrund. Die Befehlszeile tut dasselbe: `dist\tirnanog.exe ls`.

Der Dienst läuft weiter, wenn die Oberfläche geschlossen wird, und mit ihm die Sitzungen.

## Den Dienst beenden

```powershell
dist\tirnanog.exe serve --stop
```

Der Befehl sagt, wie viele Sitzungen mit dem Dienst enden. Sie stehen beim nächsten Start als
„fehlgeschlagen: Dienst beendet" in der Liste und lassen sich bei Claude Code, Codex, OpenCode und AGY mit
„Fortsetzen" wieder aufnehmen. Läuft kein Dienst, sagt der Befehl das und startet keinen.

## Zustände der vier CLIs (Stufe B)

Der Dienst erfährt den Zustand einer Sitzung von der CLI selbst und greift dafür in keine ihrer dauerhaften
Einstellungen ein:

| CLI | Woher der Zustand kommt | Was der Dienst dafür mitgibt |
|---|---|---|
| Claude Code | Hooks | `--settings` mit einer Datei im Ordner der Sitzung, die nur Hooks enthält |
| Codex | Hooks, dazu Meldungen im Terminal (OSC 9) | `--no-daemon` und `-c hooks.…`, `-c tui.…` nur für diesen Start |
| AGY | Meldungen im Terminal (OSC 7501), dazu ein Titel-Befehl | `AGY_CLI_OSC7501=on`, `--settings` mit einer Datei, die nur den Titel-Befehl enthält |
| OpenCode | Ereignisse seines Hintergrunddienstes auf diesem Rechner | `--session` mit einer Kennung, die der Hub vorgibt |

**Codex fragt beim ersten Start einmal, ob den Hooks vertraut wird.** Das ist der Dialog von Codex selbst;
bestätigen, dann merkt Codex es sich. Ohne Bestätigung zeigt die Sitzung nur „wartet auf dich" aus den
Meldungen im Terminal, alles andere aus der Ausgabe (im Kontext steht dann „aus der Ausgabe gedeutet").

**OpenCode:** der Dienst liest Adresse und lokales Passwort aus `~/.local/state/opencode/service.json`, hält
das Passwort nur im Speicher und verbindet sich nur mit diesem Rechner. Läuft der Hintergrunddienst von
OpenCode nicht, gibt es für OpenCode-Sitzungen nur die Deutung der Ausgabe.

Der Hinweis, wenn eine Sitzung wartet oder fertig ist: der Fenstertitel beginnt mit der Zahl der wartenden
Sitzungen („(2) Tír na nÓg"), und das Symbol in der Taskleiste blinkt, bis das Fenster nach vorn kommt.

## Signale aufzeichnen

```powershell
$env:TIRNANOG_RECORD_SIGNALS = "1"; dist\tirnanog.exe serve
```

Der Dienst schreibt dann jedes Signal jeder Sitzung nach
`%LOCALAPPDATA%\TirNaNog\sessions\<Sitzung>\signale.jsonl`. Von der Nutzlast stehen nur die Werte da, die der
Hub auswertet (etwa der Name eines Werkzeugs oder die Meldung einer Rückfrage); von jedem anderen Feld der
Name und die Art, zum Beispiel `"prompt":"(text)"`. Eingaben und Ausgaben der Werkzeuge stehen also nicht
darin. Eine Meldung oder ein Befehl kann trotzdem etwas nennen, das nicht weitergegeben werden soll; deshalb
nur für die Abnahme einschalten und die Dateien vor dem Weitergeben ansehen. Ohne die Variable wird nichts
aus einer Nutzlast irgendwohin geschrieben. „Aus der Liste entfernen" löscht den Ordner der
Sitzung mit.

## Projekte und Worktrees (Stufe C)

In der Oberfläche: links in der Leiste „Projekte". Dieselben Handgriffe an der Befehlszeile:

```powershell
tirnanog project add X:\Code\TirNaNog                    # merkt den Ordner; nennt die Kennung
tirnanog project ls                                       # Zweig (* = ungesichert, ? = git antwortet nicht), Sitzungen, Ordner
tirnanog new --profile <id> --project tirnanog            # Sitzung im Ordner des Projekts
tirnanog new --profile <id> --project tirnanog --worktree profil-pflege
tirnanog project rm tirnanog                              # nur der Eintrag; Ordner, Worktrees, Sitzungen bleiben
```

- Ein Worktree entsteht neben dem Projekt in `<Projektordner>.worktrees\<name>` auf dem neuen Zweig
  `tnn/<name>`. Ohne Namen kommt er aus dem Titel der Sitzung, sonst aus Datum und Sitzungskennung.
- Der Dienst entfernt keinen Worktree von selbst und löscht nie einen Zweig. Aufräumen von Hand:
  `git worktree remove <pfad>` und, wenn gewollt, `git branch -d tnn/<name>`.
- Der Dienst ruft `git` nur zum Lesen des Stands und für `worktree add` / `worktree remove` auf; er
  committet, pusht und merged nichts. Fehlt `git`, zeigt `project ls` einen Strich statt des Zweigs, und
  `--worktree` scheitert mit dem Grund.

## Modell-Quellen (Stufe C)

Eine Quelle ist ein Programm auf diesem Rechner, das Modelle anbietet: Ollama, `llama-server`, Strata. Der
Hub zeigt ihren Stand und startet oder stoppt sie auf Zuruf; er fragt sie nur lesend und ruft nie ein Modell
auf.

```powershell
tirnanog source ls              # Zustand, Zahl der Modelle, Adresse; * = vom Hub gestartet, Grund in Klammern
tirnanog source start ollama    # startet das eingetragene Programm ohne Fenster; danach: source ls
tirnanog source stop ollama     # nur, was der Hub gestartet hat
```

- Ein installiertes Ollama trägt der Dienst beim ersten Start einmal ein (Kennung `ollama`). `llama-server`
  und Strata trägt man selbst ein: in der Oberfläche links „Quellen", dann „+ Quelle" (Art, Name, Adresse,
  Programm mit vollständigem Pfad, Argumente). Die Befehlszeile zeigt, startet und stoppt nur.
- Der Dienst startet nie von selbst eine Quelle. Eine Quelle, die er gestartet hat, läuft weiter, wenn er
  endet, und wird beim nächsten Start wiedererkannt.
- `starting` heißt: gestartet, antwortet noch nicht. Nach 120 Sekunden ohne Antwort oder wenn der Prozess
  endet, steht `failed` da, mit den letzten Zeilen der Ausgabe als Grund.
- Ist der Port belegt, startet nichts, und die Meldung nennt das Programm, das ihn hält.
- Die Quelle bekommt die Umgebung des Dienstes ohne die Schlüsselvariablen.

## Profile (Stufe C)

Ein Profil ist das, womit eine Sitzung startet: eine CLI, wahlweise eine Quelle mit einem Modell, eigene
Argumente und Umgebung. Je CLI gibt es ein eingebautes Profil über das Abo; die lassen sich nicht ändern.

```powershell
tirnanog profile ls             # Profil, CLI, läuft über, Quelle, Modell, bereit oder „nein:" mit Grund
tirnanog new --profile <id>     # startet eine Sitzung mit dem Profil
```

- „Läuft über" sagt, wohin die Sitzung spricht: `dein Abo` (ohne Quelle), `lokal` (Modell auf diesem
  Rechner) oder `über die Quelle ins Netz` (die Quelle reicht das Modell weiter, etwa `:cloud` bei Ollama).
- Ein Profil mit Quelle ist nur startbar, solange die Quelle läuft und das Modell führt. Der Hub lädt kein
  Modell nach und wählt nie selbst eines.
- Welche CLI an welche Quelle passt: Claude Code braucht die Anthropic-Schnittstelle, Codex Responses,
  OpenCode Chat Completions. AGY lässt sich an keine Quelle binden, Codex nicht an Strata.
- Abgelehnt wird beim Anlegen, mit einem Satz warum: Schalter und Unterbefehle, die ohne Terminal starten;
  Schalter, die die Zustimmung überspringen (`--dangerously-…`, `--yolo`, `--auto`,
  `--permission-mode bypassPermissions`, `-a never`); Schalter für Konfiguration (`-c`, `--config`,
  `--settings` – die setzt der Hub selbst); ein Anfangstext; `--model` in den Argumenten (das
  Modell hat sein eigenes Feld); Variablen mit Zugangsdaten und solche, die die CLI umlenken
  (`…_BASE_URL`, `CLAUDE_CODE_USE_…`, `OPENCODE_CONFIG…`). Eine Variable entfernen geht immer.
- Keine Sitzung bekommt eine Schlüsselvariable, gleich mit welchem Profil; was entfernt wurde, steht als
  Hinweis an der Sitzung.
- Ein geändertes Profil gilt ab dem nächsten Start. Löschen geht erst, wenn keine Sitzung mehr damit läuft;
  beendete Sitzungen eines gelöschten Profils bleiben stehen und lassen sich nicht fortsetzen.
- Anlegen, Ändern, Kopieren und Löschen geht in der Oberfläche: links „Profile", dann „+ Profil" oder die
  Knöpfe auf der Seite eines Profils. Im Dialog steht eine Variable je Zeile: `NAME=wert` setzt sie, `NAME`
  allein entfernt sie aus der Sitzung. Die Befehlszeile zeigt die Profile nur.

## Verbrauch (Stufe D)

Je Abo, wie viel vom Kontingent verbraucht ist und wann es sich zurücksetzt – so, wie die CLI es selbst
nennt. Der Hub fragt keinen Anbieter und liest keine Anmeldedatei (Vertrag 0005).

```powershell
tirnanog usage                  # der Stand, den der Dienst hat: CLI, Tarif, Fenster, verbraucht, zurück ab, Stand
tirnanog usage --refresh        # liest vorher neu: die Sitzungsdateien von Codex, „agy usage --json"
```

- **Codex:** aus dem Ende der jüngsten Dateien unter `%CODEX_HOME%\sessions` (sonst `~\.codex\sessions`),
  nur lesend. Der Stand ist der des letzten Zugs, auch aus einer Sitzung außerhalb des Hubs.
- **AGY:** aus `agy usage --json`; das ist eine Anfrage der CLI bei ihrem Anbieter, deshalb höchstens
  einmal in 60 Sekunden. Ein früheres `--refresh` zeigt den letzten Stand.
- **Claude Code:** nur aus einer Abo-Sitzung des Hubs, nach ihrer ersten Antwort. Der Hub gibt der Sitzung
  dafür die Statuszeile `tirnanog statusline` mit – außer es steht schon eine eigene in `settings.json`
  (Benutzerordner oder `.claude` im Ordner der Sitzung); dann bleibt deine, und der Stand ist „unbekannt"
  mit diesem Grund. `--refresh` kann Claude Code nicht anstoßen.
- **OpenCode** nennt kein Kontingent.
- STAND zeigt, von wann die Zahlen sind; nach 15 Minuten steht „alt, von …" davor. Ein abgelaufenes
  Fenster verschwindet, statt auf null zu springen: der neue Stand kommt mit der nächsten Antwort der CLI.
- Gespeichert wird je CLI der letzte Stand, kein Verlauf – nur Zahlen, Zeiten, Tarif und Gruppennamen.
- **In der Oberfläche** steht derselbe Stand oben im Kopf, in jeder Ansicht: ein Feld je CLI, gelb ab
  80 %, rot ab 95 %, gestrichelt umrandet, wenn der Stand älter als 15 Minuten ist. Ein Klick klappt die
  Fenster mit Balken, Zeit des Zurücksetzens und Herkunft des Stands auf; „Neu lesen" entspricht
  `tirnanog usage --refresh` für diese eine CLI. Ist das Fenster schmal, zeigt ein Feld nur das vollste
  Zeitfenster.

## Skills abgleichen (Stufe E)

Führend sind die Skills von Claude Code unter `~\.claude\skills`. Der Hub legt Kopien nach
`~\.agents\skills`, wo Codex, AGY und OpenCode lesen – nur auf deinen Befehl, nie von selbst (Vertrag 0006).

```powershell
tirnanog skills                         # je Skill: Stand, Aktion, Dateien, Hinweise; darunter, wer woraus liest
tirnanog skills sync                    # zeigt den Plan, fragt „Schreiben? [j/N]" und schreibt bei Ja
tirnanog skills sync --only sign-binary # nur diesen Skill; --only darf mehrfach stehen
tirnanog skills sync --force brokkr     # einen im Ziel von Hand geänderten Skill überschreiben
tirnanog skills exclude whiskers-mcp    # nicht abgleichen; war er schon gelegt, entfernt ihn der nächste sync
tirnanog skills include whiskers-mcp
```

- **STAND:** „fehlt im Ziel", „gleich", „Quelle geändert" werden abgeglichen. „im Ziel geändert" bleibt
  liegen, bis `--force` den Skill nennt. „fremder Ordner im Ziel" (gleicher Name, nicht vom Hub gelegt)
  und „taugt nicht" fasst der Hub nie an; der Grund steht in der letzten Spalte.
- **HINWEISE** sagen, woran ein Skill hängt, das es nur in Claude Code gibt (dessen Werkzeuge, Pfade unter
  `~\.claude`, Schrägstrich-Befehle). Kopiert wird er trotzdem, unverändert; ob er in der anderen CLI
  trägt, zeigt erst der Versuch.
- Was der Hub gelegt hat, steht in `~\.agents\skills\.tirnanog-skills.json`. Ist die Datei kaputt, schreibt
  der Hub nichts mehr, bis sie gerichtet oder gelöscht ist; nach dem Löschen gilt alles dort als fremd.
- Ohne Terminal (Skript, Leitung) schreibt `skills sync` nur mit `--yes`.
- In der Oberfläche steht dasselbe unter „Abgleich" in der Leiste links: die Tabelle der Skills, Filter
  darüber, unten der Plan und „Schreiben …". Die Ansicht liest, wenn sie aufgeht und auf „Neu lesen"; die
  Knöpfe einer Zeile („Überschreiben …", „Ausnehmen", „Wieder aufnehmen") zeigt die gewählte Zeile.

## MCP-Eintrag je CLI (Stufe E)

Jede CLI bekommt denselben einen Eintrag: das Gateway Bifröst. Der Hub führt dafür den eigenen `mcp`-Befehl
der CLI aus – nur auf deinen Befehl und nur die Zeile, die er vorher zeigt (Vertrag 0006). Den Token kennt
er nie; er nennt den CLIs nur den Namen einer Umgebungsvariable.

```powershell
tirnanog mcp set <url> --token-var BIFROST_TOKEN   # legt nur fest; Name ohne --name: mcpmcp
tirnanog mcp --check                               # fragt die CLIs: Stand, andere Einträge, Befehle
tirnanog mcp apply codex                           # zeigt die Befehlszeile, fragt „Ausführen? [j/N]"
tirnanog mcp apply claude --replace                # einen Eintrag gleichen Namens mit anderer Adresse ersetzen
tirnanog mcp remove codex                          # entfernt nur den eigenen Eintrag
```

- **Vorher:** die Variable mit dem Token in Windows setzen (Benutzervariable) und den Dienst neu starten
  (`tirnanog serve --stop`), damit er und seine Sitzungen sie erben. `tirnanog mcp` sagt, wenn sie in der
  Umgebung des Dienstes fehlt; ihren Wert zeigt es nie.
- **STAND:** „eingetragen", „fehlt", „anders eingetragen" (der Name ist vergeben, die Adresse eine andere:
  nur mit `--replace`), „unbekannt" (nicht lesbar, Grund in der letzten Spalte), „kennt kein MCP" (die
  Shell). `tirnanog mcp` ohne `--check` zeigt den zuletzt gelesenen Stand und fragt keine CLI.
- **Claude Code und Codex** trägt der Hub selbst ein. **AGY und OpenCode** nehmen einen Token nur wörtlich:
  dort steht unter der Tabelle der fertige Befehl mit `<TOKEN>` zum Selbstausführen. Ohne Token trägt der
  Hub bei allen vier ein.
- **OpenCode** liest der Hub nicht (sein `mcp list` zeigt eigene Einträge nicht an): der Stand bleibt
  „unbekannt", eintragen geht nur mit `--replace`, und entfernen muss man von Hand
  (`mcp.servers.<name>` in `~\.config\opencode\opencode.json`).
- Andere MCP-Einträge der CLIs fasst der Hub nicht an; er nennt nur ihre Namen.
- **In der Oberfläche** steht dasselbe in der Ansicht „Abgleich" unter den Skills: „Neu lesen" im Teil
  „MCP-Eintrag" entspricht `mcp --check`; die gewählte Zeile zeigt die Befehlszeile und „Eintragen …",
  „Ersetzen …" oder „Entfernen …" (jeweils mit Rückfrage) oder „Kopieren" für den Befehl zum
  Selbstausführen. Festgelegt wird der Eintrag nur in der Befehlszeile (`mcp set`).
- Ohne Terminal (Skript, Leitung) führen `mcp apply` und `mcp remove` nur mit `--yes` etwas aus.
- Zum Ausprobieren ohne den echten Ordner: `$env:TIRNANOG_SKILLS_TARGET` (und `TIRNANOG_SKILLS_SOURCE`)
  auf einen Wegwerf-Ordner setzen, zusammen mit dem zweiten Dienst unten.

## Wo was liegt

| Was | Ort |
|---|---|
| Datenbank der Sitzungen, Projekte, Quellen und vom Hub angelegten Worktrees | `%LOCALAPPDATA%\TirNaNog\tirnanog.db` |
| Protokoll des Dienstes (nur Ereignisse, nie Umgebungen) | `%LOCALAPPDATA%\TirNaNog\logs\dienst.log` |
| Ausgabe einer vom Hub gestarteten Quelle (wird fortgeschrieben) | `%LOCALAPPDATA%\TirNaNog\logs\quelle-<id>.log` |
| Profilordner von WebView2 | `%LOCALAPPDATA%\TirNaNog\webview\` |
| Startdateien und Aufzeichnung je Sitzung | `%LOCALAPPDATA%\TirNaNog\sessions\<Sitzung>\` |
| Vom Hub gelegte Skills und ihr Verzeichnis (das Einzige außerhalb des Datenordners) | `~\.agents\skills\`, `.tirnanog-skills.json` darin |

## Ein zweiter Dienst zum Ausprobieren

Mit zwei Umgebungsvariablen laufen Dienst, Befehlszeile und Oberfläche getrennt vom eigentlichen Bestand:

```powershell
$env:TIRNANOG_DATA = "$env:TEMP\tirnanog-probe"; $env:TIRNANOG_PIPE = 'tirnanog-probe'
```

Alles, was danach aus dieser Konsole gestartet wird, benutzt den Probe-Dienst.

Verlegt sind damit nur der Datenordner und die Pipe. Der Probe-Dienst sieht weiter den wirklichen
Benutzerordner, die installierten CLIs und die Umgebung dieser Konsole. Eine Sitzung des Profils „PowerShell"
ist darin die eigene PowerShell mit Profilskript und Verlauf: was dort getippt oder mit `tirnanog send`
geschickt wird, steht danach in `ConsoleHost_history.txt`. Wer das nicht will, legt für die Probe ein Profil
mit den Argumenten `-NoProfile -NonInteractive` an; dann lädt die Shell weder das Profilskript noch
PSReadLine.

## Fallstricke

- **`dist\` lässt sich nicht überschreiben, solange der Dienst daraus läuft.** `publish.ps1` bricht dann mit
  der Prozessnummer ab; erst den Dienst beenden. Die Oberfläche muss ebenfalls zu sein.
- **„vswhere.exe nicht gefunden" beim Veröffentlichen der Befehlszeile:** der Ordner
  `C:\Program Files (x86)\Microsoft Visual Studio\Installer` fehlt im `PATH`. `publish.ps1` ergänzt ihn selbst;
  wer `dotnet publish` von Hand aufruft, muss das auch tun.
- **Im Dialog „Neue Sitzung" ist das erste startbare Profil vorgewählt,** in der Regel Claude Code. Wer nur
  etwas ausprobieren will, wählt „PowerShell".
