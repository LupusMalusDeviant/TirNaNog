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

Der Dienst schreibt dann jedes Signal jeder Sitzung **mit seiner Nutzlast** nach
`%LOCALAPPDATA%\TirNaNog\sessions\<Sitzung>\signale.jsonl`. Die Nutzlast kann Eingaben und Antworten
enthalten; deshalb nur für die Abnahme einschalten und die Dateien vor dem Weitergeben ansehen. Ohne die
Variable wird keine Nutzlast irgendwohin geschrieben. „Aus der Liste entfernen" löscht den Ordner der
Sitzung mit.

## Projekte und Worktrees (Stufe C)

In der Oberfläche: links in der Leiste „Projekte". Dieselben Handgriffe an der Befehlszeile:

```powershell
tirnanog project add X:\CodingAdventures2\TirNaNog        # merkt den Ordner; nennt die Kennung
tirnanog project ls                                       # Zweig (mit * bei ungesicherten Änderungen), Sitzungen, Ordner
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

## Wo was liegt

| Was | Ort |
|---|---|
| Datenbank der Sitzungen, Projekte, Quellen und vom Hub angelegten Worktrees | `%LOCALAPPDATA%\TirNaNog\tirnanog.db` |
| Protokoll des Dienstes (nur Ereignisse, nie Umgebungen) | `%LOCALAPPDATA%\TirNaNog\logs\dienst.log` |
| Ausgabe einer vom Hub gestarteten Quelle (wird fortgeschrieben) | `%LOCALAPPDATA%\TirNaNog\logs\quelle-<id>.log` |
| Profilordner von WebView2 | `%LOCALAPPDATA%\TirNaNog\webview\` |
| Startdateien und Aufzeichnung je Sitzung | `%LOCALAPPDATA%\TirNaNog\sessions\<Sitzung>\` |

## Ein zweiter Dienst zum Ausprobieren

Mit zwei Umgebungsvariablen laufen Dienst, Befehlszeile und Oberfläche getrennt vom eigentlichen Bestand:

```powershell
$env:TIRNANOG_DATA = "$env:TEMP\tirnanog-probe"; $env:TIRNANOG_PIPE = 'tirnanog-probe'
```

Alles, was danach aus dieser Konsole gestartet wird, benutzt den Probe-Dienst.

## Fallstricke

- **`dist\` lässt sich nicht überschreiben, solange der Dienst daraus läuft.** `publish.ps1` bricht dann mit
  der Prozessnummer ab; erst den Dienst beenden. Die Oberfläche muss ebenfalls zu sein.
- **„vswhere.exe nicht gefunden" beim Veröffentlichen der Befehlszeile:** der Ordner
  `C:\Program Files (x86)\Microsoft Visual Studio\Installer` fehlt im `PATH`. `publish.ps1` ergänzt ihn selbst;
  wer `dotnet publish` von Hand aufruft, muss das auch tun.
- **Im Dialog „Neue Sitzung" ist das erste startbare Profil vorgewählt,** in der Regel Claude Code. Wer nur
  etwas ausprobieren will, wählt „PowerShell".
