# Plan 0006 – Befunde aus dem Review vor dem ersten Push

Stand: 2026-12-12 · Anlass: das Codex-Review (gpt-6.3-astra) über den ganzen Stand vor dem ersten Push,
14 Befunde. Entscheidung des Nutzers vom 2026-12-12: die Autorenadresse umschreiben (Befund 1) und die
Befunde 2, 3, 4 und 13 vor dem Push beheben; die übrigen kommen als offene Punkte in diesen Plan.

Erledigt vor dem Push, mit Nachtrag im Vertrag: Befund 2 (`ANTHROPIC_AUTH_TOKEN` im Abo-Schutz, Vertrag
0003), Befund 3 (Frage nach der Fassung, Vertrag 0008 N93), Befund 4 (Zugangsdaten in Argumenten, Vertrag
0004 N45 und Vertrag 0008 N94), Befund 13 (Wert hinter einer unbekannten Option, Vertrag 0009 N28).

Die zweite Runde des Reviews (2026-12-12, über diese Korrekturen) nannte die Befunde 1 und 13 behoben und
drei Restpunkte. Mit Entscheidung des Nutzers vom selben Tag sind sie mit der kleinsten Änderung behoben,
ohne dritte Runde: die Frage nach der Fassung ist genau ein Argument (Befund 3, `version --patch`); der
Name eines Schalters endet auch am Leerraum (Befund 4, `--password wert` in einer Zeile); eine Quelle,
die mit `ANTHROPIC_AUTH_TOKEN` als Schlüsselvariable gespeichert ist, bleibt beim Laden bestehen (Folge
aus Befund 2). Der vierte Punkt der zweiten Runde ist Schritt 7.

## Ziel

Jeder offene Befund ist entweder am Code widerlegt oder behoben, mit einem Test, der den Fehlerfall zeigt,
und wo eine abgenommene Regel sich ändert, mit einem Nachtrag im Vertrag.

Abnahmekriterium: zu jedem Schritt unten steht im zugehörigen Vertrag, was gilt und wie es geprüft ist;
`scripts/verify.ps1` ist grün; ein Folge-Review nennt keinen dieser Befunde mehr.

## Schritte

Erledigt: `[erledigt]` vor die Triage-Marke setzen, am besten mit `brokkr plan done <plan> <schritt>`.

Die Befunde 7 bis 12 und 14 sind **nicht nachgeprüft**: jeder Schritt beginnt damit, die Angabe des Reviews
am Code zu prüfen. Stimmt sie nicht, wird das hier mit der Stelle festgehalten und nichts geändert.

### Sicherheit

1. [erledigt] [Claude-prüfbar] **Befund 7 – die Pipe weist entfernte Clients nicht ab** (mittel).
   `src/TirNaNog.Dienst/HubServer.cs` (`CreateListener`), `src/TirNaNog.Dienst/DataChannel.cs`.
   `PipeOptions.CurrentUserOnly` regelt die Rechte; laut Review setzt die Laufzeit unter Windows
   `PIPE_REJECT_REMOTE_CLIENTS` nicht. Prüfen an der Laufzeit, dann für beide Pipes entfernte Clients
   abweisen. Vertrag 0002.
   *Ergebnis (2026-12-12):* der Befund stimmt. Eine Pipe mit `CurrentUserOnly` war über
   `\\127.0.0.1\pipe\…` erreichbar, und der Dienst sah den Client als entfernt. Beide Pipes entstehen jetzt
   in `src/TirNaNog.Dienst/LocalPipe.cs` mit dem Schalter; Regel, Probe und Tests stehen im Nachtrag vom
   2026-12-12 in Vertrag 0002.
   *Aus dem Review dieses Schrittes (2026-12-12), auf Entscheidung des Nutzers vor dem Push behoben:* die
   Pipes gehören der Kennung des Nutzers statt dem Besitzer des Prozesses (bei erhöhten Rechten wäre das
   die Gruppe der Administratoren), der Client prüft das selbst (`LocalPipeClient`), und ein gescheitertes
   Anlegen trägt den richtigen Fehlercode.
2. [erledigt] [Claude-prüfbar] **Befund 9 – `.cmd` und `.bat` laufen über `cmd.exe`** (mittel).
   `src/TirNaNog.Pty/CommandLine.cs`, `src/TirNaNog.Dienst/SystemHost.cs`, `src/TirNaNog.Core/Mcp.cs`.
   Sonderzeichen der Shell in Argumenten (etwa in einer MCP-Adresse) könnten etwas anderes ausführen als
   angezeigt. Prüfen, welche Zeichen durchkommen; dann entweder ohne Shell starten oder für diesen Weg
   streng prüfen.
   *Ergebnis (2026-12-12):* der Befund stimmt, auf beiden Wegen. `zeige.cmd x&echo INJIZIERT` führte den
   zweiten Befehl aus, ein Anführungszeichen im Argument brach aus seinem Paar aus, `%OS%` wurde ersetzt.
   Ohne `cmd.exe` lässt sich ein Skript unter Windows nicht starten; deshalb baut jetzt eine Stelle
   (`CommandLine.BatchArguments`) die Zeile so, dass `cmd.exe` jedes Argument wörtlich nimmt, und weist
   Zeilenumbruch und Nullzeichen ab. `src/TirNaNog.Core/Mcp.cs` ist unverändert. Regel, Probe und Tests
   stehen im Nachtrag vom 2026-12-12 in Vertrag 0001.
   *Aus dem Review dieses Schrittes (2026-12-12), auf Entscheidung des Nutzers vor dem Push behoben:* ein
   Argument mit Anführungszeichen geht nicht mehr an ein Skript (verdoppelt teilte `CommandLineToArgvW` es
   am Leerzeichen), und eine Zeile über der Grenze von `cmd.exe` (8.191 Zeichen) startet nichts.
   Offen für den Nutzer: Profile von Codex und OpenCode mit einem Anführungszeichen in den Argumenten
   starten damit nicht mehr; ob das so bleiben soll, gehört zur Abnahme des Nachtrags.
3. [erledigt] [Claude-prüfbar] **Befund 10 – die MCP-Rückfrage ist nicht an das gezeigte Ziel gebunden** (mittel).
   `src/TirNaNog/Commands/Mcp.cs`, `src/TirNaNog.Dienst/McpSync.cs`. Der Aufruf schickt nur die CLI und
   den Schalter „ersetzen"; ein anderer Client kann das Ziel dazwischen ändern. Außerdem laut Review:
   `remove` ruft auch ohne Rückfrage auf, wenn der Stand unbekannt ist. Vertrag 0006.
   *Ergebnis (2026-12-12):* der Befund stimmt, in beiden Teilen. Nachgestellt: nach einem `mcp.set` eines
   zweiten Clients führte die Freigabe die Zeile mit der fremden Adresse aus, und `mcp remove` entfernte
   einen Eintrag, nach dem es nie gefragt hatte, sobald der Dienst den Stand lesen konnte. `mcp.apply` nennt
   jetzt die gezeigte Befehlszeile, `mcp.remove` den gezeigten Eintrag; der Dienst führt nur aus, was dazu
   passt, und antwortet sonst mit `-32013`. Ohne gezeigten Eintrag entfernt er nichts. Regeln, Probe und
   Tests stehen in den Nachträgen N30 bis N33 vom 2026-12-12 in Vertrag 0006.
   *Aus dem Review dieses Schrittes (2026-12-12), auf Entscheidung des Nutzers vor dem Push behoben:*
   `mcp.remove` nahm eine Adresse mit angehängter Abfrage, Fragment oder Benutzerangabe als die gezeigte;
   sie muss jetzt selbst eine festlegbare Adresse sein. Und der Umstieg war falsch beschrieben: die neue
   Befehlszeile kann einen Dienst des alten Baus nicht beenden, das muss die alte vor dem Tausch tun.
   Offen für den Nutzer: die Protokollfassung steigt damit auf 2 (N33) – ein noch laufender Dienst des
   alten Baus muss vor dem Tausch der Dateien beendet werden; ob das so gewollt ist, gehört zur Abnahme
   der Nachträge.
4. [erledigt] [Claude-prüfbar] **Befund 8 – Quelle und Schlüssel werden nicht in einem Zug gelöscht** (mittel).
   `src/TirNaNog.Dienst/SourceManager.cs`, `src/TirNaNog.Dienst/SecretManager.cs`. Ein Abbruch dazwischen
   ließe einen Schlüssel ohne Quelle zurück; eine spätere Quelle mit derselben Kennung bekäme ihn.
   Vertrag 0009.
   *Ergebnis (2026-12-12):* der Befund stimmt. Nachgestellt: Quelle „Mammut" mit Schlüssel, ihre Zeile aus
   der Ablage genommen (der Stand nach einem Abbruch), neue Quelle „Mammut" mit anderer Adresse – sie hatte
   den alten Schlüssel. Dasselbe, wenn der Dienst die Zeile einer Quelle beim Start nicht mehr lesen kann.
   Jetzt geht erst der Schlüssel, dann die Quelle; eine neue Quelle beginnt ohne gespeicherten Schlüssel;
   scheitert ein Löschen, geschieht keins von beiden. In einem Zug der Ablage läuft es weiterhin nicht
   (zwei Module, zwei Verbindungen) – die Reihenfolge macht den Abbruch ungefährlich. Nebenbei gefunden und
   behoben: ein zurückgebliebener Schlüssel unter der Kennung einer Quelle anderer Art (Ollama) ging zwar
   an keine Sitzung, ihr Profil startete aber nicht. Regeln, Probe und Tests stehen im Nachtrag N29 vom
   2026-12-12 in Vertrag 0009.
   *Review vor dem Push (2026-12-13), vier Befunde mittlerer Schwere:* behoben sind drei. Eine neue Quelle
   war schon zu sehen, bevor der alte Schlüssel gelöscht war; ein Entfernen konnte die Zeile einer Quelle
   löschen, die inzwischen unter derselben Kennung entstanden war; ein Fehler der Ablage blieb ohne Antwort
   an den Aufrufer (N29 d und e). Der vierte – ein Fehler der Ablage zwischen beiden Schritten kostet den
   Schlüssel – ist Punkt 13. *Zweite Runde:* `source.key.set` prüfte die Quelle noch einmal vor der Sperre;
   jetzt nur noch darunter.
5. [erledigt] [Claude-prüfbar] **Befund 12 – die Aufzeichnung der Signale schreibt ganze Hook-Daten** (mittel).
   `src/TirNaNog.Dienst/SessionManager.cs`, `src/TirNaNog/Commands/Signal.cs`. Bei eingeschalteter
   Aufzeichnung könnten Zugangsdaten aus Werkzeug-Ausgaben in `signale.jsonl` landen. Nur aufzeichnen,
   was der Hub auswertet.
   *Ergebnis (2026-12-13):* der Befund stimmt, und ein vorhandener Test hielt es sogar fest: mit dem Schalter
   stand die ganze Nutzlast in der Datei, auch `prompt`, `tool_input` und `tool_response`. Jetzt nennt jeder
   Adapter die Felder, die er liest (`IHarnessAdapter.SignalFields`); nur sie stehen mit ihrem Wert da, von
   allen anderen Name und Art. Die Aufzeichnung liest sich weiter als Testdatei. Der Befehl `signal` ist
   unverändert: er reicht die Nutzlast an den Dienst, der sie deutet und nirgends festhält. Regeln, Tests,
   Gegenprobe und Probe stehen im Nachtrag vom 2026-12-13 in Vertrag 0003.
6. [erledigt] [Claude-prüfbar] **Befund 14 – der End-to-End-Test unter Windows öffnet den Hub mit dem wirklichen
   Home-Ordner** (mittel). `tests/TirNaNog.Tests/EndToEndTests.cs`, `src/TirNaNog.Dienst/UsageManager.cs`.
   Läuft der Zeitgeber für den Verbrauch, könnte er wirkliche Dateien der CLIs lesen. Home, Variablen und
   Katalog des Tests verlegen.
   *Ergebnis (2026-12-13):* der Befund stimmt, und er reichte weiter als beschrieben.
   - **Gelesen:** der Test öffnete den Dienst mit den Vorgaben von `HubOptions`, also mit dem wirklichen
     Benutzerordner, dem Katalog neben dem Testprogramm und den Variablen des Rechners. Der Dienst fand die
     installierten CLIs (auf dem Rechner des Nutzers alle vier), rief ihre `--version` auf und las beim ersten
     Takt des Zeitgebers das Ende der jüngsten Sitzungsdateien von Codex unter `~\.codex\sessions`. Belegt
     am Code und daran, dass der Dienst des Tests die CLIs als installiert meldete; das Lesen selbst habe ich
     nicht beobachtet.
   - **Geschrieben:** die Shell des Tests war das Profil `generic-shell`, eine PowerShell des Nutzers mit
     dessen Profilskript und PSReadLine. PSReadLine schrieb die getippte Zeile in den wirklichen Verlauf
     (`ConsoleHost_history.txt`): dort stehen 40 Zeilen des Tests, die letzte vom Prüflauf zu Schritt 5.
     Gezählt, nicht gelesen; die Datei ist unverändert geblieben.
   - **Jetzt:** der Test nimmt verlegte Optionen (`HubFixture.Relocated`: Benutzerordner, Skills, Katalog
     und das Programm der Hooks im Datenordner des Tests, keine Aufzeichnung aus der Umgebung) und einen
     Rechner mit Zaun (`FencedHost`): der Dienst findet nur `powershell`, ruft keinen Auskunftsbefehl auf und
     sieht keine Variable. Dafür nimmt `Hub.OpenDefault` den Rechner jetzt auch als Argument; ohne ihn bleibt
     alles wie bisher. Die Shell ist ein eigenes Profil mit `-NoProfile -NonInteractive`: kein Profilskript,
     kein PSReadLine, kein Verlauf. Der Test prüft beides selbst: die Shell meldet, dass PSReadLine nicht
     geladen ist, und der Dienst nennt außer der Shell keine installierte CLI.
   - **Nachweis:** `EndToEndTests`, `MachineFenceTests`. Am unveränderten Stand rot (der Benutzerordner des
     Dienstes war `C:\Users\…` statt des Testordners). Gegenprobe: sechs Stellen einzeln zurückgenommen
     (Benutzerordner nicht verlegt; Katalog nicht verlegt; der Zaun findet jedes Programm; der Zaun reicht
     Variablen durch; der Test öffnet den Dienst auf dem wirklichen Rechner; die Aufzeichnung richtet sich
     nach der Umgebung) – jedes Mal scheitern 1 bis 2 Tests. Nach allen Läufen hat der wirkliche Verlauf
     dieselbe Zeilenzahl und dieselbe Schreibzeit wie davor.
   - **Nicht gegengeprüft:** die Schalter der Shell. Ohne `-NonInteractive` schriebe der Lauf wieder in den
     wirklichen Verlauf; das habe ich nicht absichtlich getan. Für `-NoProfile` gibt es keine Prüfung: auf
     diesem Rechner liegt kein Profilskript.
   - **Was bleibt:** die Shell läuft weiter als der angemeldete Nutzer und erbt die Umgebung des Testlaufs;
     was Windows PowerShell selbst an Startdaten ablegt, liegt außerhalb des Tests. Ein Probedienst
     (`TIRNANOG_DATA`, `TIRNANOG_PIPE`) verlegt nur Daten und Pipe – eine Sitzung des Profils `generic-shell`
     darin schreibt weiter in den Verlauf des Nutzers; so kam bei der Probe zu Schritt 5 eine Zeile hinein.
     Das steht jetzt im Runbook. Die 41 Zeilen im Verlauf habe ich nicht angefasst.
7. [erledigt] [Claude-prüfbar] **Aus der zweiten Runde – gespeicherte Profile mit Zugangsdaten in den Argumenten**
   (mittel). `src/TirNaNog.Dienst/ProfileManager.cs`, `src/TirNaNog.Adapters/CliAdapter.cs`. N45 prüft
   beim Anlegen und Ändern; ein Profil, das schon so in der Ablage liegt, startet weiter, und
   `profile.list` gibt die Argumente zurück. Vorschlag des Reviews: das Profil behalten, die Argumente in
   Antworten schwärzen und den Start sperren, bis es geändert ist. Dazu: die übrigen Meldungen zu
   Argumenten nennen den Schalter bis zum Gleichheitszeichen; steht in derselben Zeile dahinter ein
   Leerraum und ein Wert, wiederholen sie ihn.
   *Ergebnis (2026-12-13):* beides stimmt und ist behoben, nach dem Vorschlag des Reviews. Ein gespeichertes
   Profil wird bei jeder Auswertung an den Regeln für Argumente gemessen und startet nicht, solange es sie
   verletzt – nicht nur bei Zugangsdaten, auch bei einem Headless-Schalter oder übersprungener Zustimmung.
   Der Wert hinter einem Schalter für Zugangsdaten steht in keiner Antwort und Mitteilung mehr (`***`); das
   Profil selbst bleibt in der Ablage, bis der Nutzer es ändert oder löscht. Der Name eines Schalters endet
   in jeder Meldung am Gleichheitszeichen oder am ersten Leerraum, auch bei den Argumenten einer
   Beschreibung. Dabei gefunden: nach `profile.remove` blieb der Wert in einer freien Seite von
   `tirnanog.db` lesbar; die Ablage der Profile überschreibt freigegebenen Platz jetzt. Regeln, Tests,
   Gegenprobe und Probe an der AOT-Fassung stehen in Vertrag 0004, Nachtrag N46 (zur Abnahme). Offen
   bleibt Punkt 16.

### Richtigkeit

8. [erledigt] [Claude-prüfbar] **Befund 11 – gescheiterte MCP-Befehle gelten als gelungen** (mittel).
   `src/TirNaNog.Dienst/SystemHost.cs` (`Query`), `src/TirNaNog.Dienst/McpSync.cs`. Der Exit-Code wird
   nicht gelesen; ein unlesbarer Stand danach zählt als Erfolg. Vertrag 0006.
   *Ergebnis (2026-12-13):* der Befund stimmt und ist behoben. Nachgestellt an der ausgelieferten Fassung
   mit zwei nachgebauten CLIs, deren Befehle mit 1 enden: `mcp apply opencode` meldete „Ausgeführt.",
   `mcp remove codex` bei danach unlesbarem Stand „Entfernt.", beide mit Exitcode 0. Der Rechnerzugang
   gibt jetzt auch den Exitcode zurück (`IHost.Run`); ein Befehl, der eine CLI ändert, ist nur mit 0
   gelungen, und nach einem Scheitern liest der Dienst den Stand neu und nennt ihn in der Meldung.
   `mcp.remove` verlangt danach einen lesbaren Stand. Scheitert das Entfernen vor dem Ersetzen in Claude
   Code, läuft das Eintragen nicht. Der Exitcode eines Lesebefehls entscheidet weiter nichts: Claude Code
   beantwortet die Frage nach einem fehlenden Namen mit 1. Die Exitcodes der echten CLIs sind an
   Wegwerf-Konfigurationen abgelesen (ohne AGY). Regeln, Tests, Gegenprobe und Proben an der AOT-Fassung
   stehen in Vertrag 0006, Nachtrag N34 (zur Abnahme). Offen bleiben die Punkte 17 und 18.

### Vor dem ersten Release

9. [erledigt] [Claude-prüfbar] **Befund 6 – der Release-Workflow baut nichts Brauchbares** (hoch, stimmt).
   `.github/workflows/release.yml`, `scripts/publish.sh`, `scripts/publish.ps1`. Der Workflow sucht
   `tir-na-nog`, das Programm heißt `tirnanog`; er ruft `publish.ps1 -Rid` auf, den Parameter gibt es
   nicht; er erwartet `artifacts/<rid>/`, gebaut wird nach `dist\`; hochgeladen würde eine einzelne Datei
   ohne die SQLite-Bibliothek, den Katalog und die Oberfläche. Er läuft nur bei einem Tag `v*`. Namen,
   Ordner und Parameter angleichen, je Plattform ein Archiv des ganzen Ordners.
   *Ergebnis (2026-12-13):* der Befund stimmt und ist behoben; in einem Punkt lag er anders. Nachgestellt:
   `scripts/publish.sh` baute unter Linux alles und meldete dann „ROT … `tir-na-nog` fehlt". Unter Windows
   scheiterte `publish.ps1 -Rid win-x64` **nicht**: PowerShell nahm den unbekannten Parameter stillschweigend
   hin, und das Skript baute mit seinen Vorgaben nach `dist\`; der Workflow wäre erst beim Signieren an der
   fehlenden Datei gescheitert. Jetzt: `publish.ps1` weist einen unbekannten Parameter ab, prüft den
   gebauten Ordner auf Vollständigkeit und packt ihn mit `-Archive` in ein Zip; mit `-PackOnly` packt es,
   ohne zu bauen, und ein Archiv gibt es nur von Programmen mit der Signatur des Hauses. `publish.sh` sucht
   `tirnanog`, prüft SQLite-Bibliothek und Katalog und packt mit einem zweiten Argument ein `tar.gz`. Der
   Workflow baut unter Windows nach `artifacts/win-x64`, signiert **beide** Programme, packt danach und
   hängt je Plattform ein Archiv an den Entwurf (`tirnanog-<Version>-<Plattform>.zip` bzw. `.tar.gz`); die
   Secrets sieht nur der Signierschritt. Die Datei für GitLab (`ci/release.gitlab-ci.yml`) hatte dieselben
   Fehler und ist mit angeglichen. Nachweis: `ReleaseScriptsTests` (21 Tests am Quelltext, Gegenprobe mit
   16 Veränderungen, jede rot); beide Archive am 2026-12-13 gebaut – Windows am Rechner (32 Dateien, beide
   Programme signiert, entpackt und daraus ein Probe-Dienst mit eigenem Datenordner gestartet: Sitzungen,
   Katalog, `serve --stop`), Linux im Container (Programm, SQLite-Bibliothek, Katalog; `--version` läuft,
   `serve` sagt, dass der Dienst nur unter Windows läuft). **Nicht geprüft:** der Workflow selbst; er läuft
   nur auf einem Tag. Die Linux-Archive enthalten bis zu Punkt 11 nur eine Befehlszeile ohne Dienst; der
   Entwurf des Release sagt das. An Punkt 10 ändert der Schritt nichts: der Workflow erwartet weiter die
   Secrets, und ohne sie entsteht kein Windows-Archiv. Offen bleiben die Punkte 19 und 20.
10. [erledigt] [braucht Nutzer/Unreal/Hardware] Entscheiden, wie ein Release unter Windows signiert wird. Der
    Workflow erwartet die `.pfx` als Secret im Repository (`SIGN_PFX_BASE64`, `SIGN_PFX_PASSWORD`); die
    Hausregel sagt, dass die `.pfx` den Rechner nicht verlässt. Entweder signiert der Nutzer das Release
    auf seinem Rechner, oder er hinterlegt die Secrets selbst.

### Gehört in einen eigenen Vertrag

11. [erledigt] [braucht Nutzer/Unreal/Hardware] **Befund 5 – der Dienst läuft nicht unter Linux und macOS** (hoch,
    stimmt, bekannt). `Hub.OpenDefault` wirft außerhalb von Windows, weil es dort kein ConPTY gibt; die
    Suche nach Programmen kennt nur Windows. Das ist der Kern des vorgeschlagenen Vertrags „entfernte
    Rechner" (PTY für Unix, Start des Dienstes je Plattform). Bis dahin laufen unter Linux nur die Tests
    der plattformneutralen Teile, auch der Schlüsselspeicher. Der Nutzer entscheidet, wann der Vertrag
    entworfen wird.

### Befund 1 – die Autorenadresse (erledigt am 2026-12-12)

Vor dem ersten Push ist die Autoren- und Committer-Adresse aller Commits auf die noreply-Adresse von GitHub
umgeschrieben worden. Baum, Namen, Daten und Texte jedes Commits sind gleich geblieben; nur die Kennungen
haben sich geändert. Wo ein Nachweis eine Kennung von vorher nennt (auch als Fassung eines gebauten
Programms, etwa `0.1.0+4c969d3…`), gilt diese Zuordnung:

| Vorher | Jetzt | Genannt in |
|---|---|---|
| `64e7e4b` | `2dadb17` | Vertrag 0008 (Nachweis), Plan 0002 |
| `df7eec8` | `d5a2ba9` | Vertrag 0008 (Nachweis zu Schritt 19 und 11) |
| `4c969d3` | `674a88f` | Vertrag 0009 (Nachweis zu Schritt 7), Text des Commits `7f9d944` |

Das Programm in `dist\` nannte die Kennung `4c969d3` weiter, bis es am 2026-12-12 aus `7f89ef2` neu gebaut
wurde (`scripts\publish.ps1`, beide Programme signiert und „Valid", `tirnanog --version` nennt
`0.1.0+7f89ef2…`). Die Befehlszeile aus `dist\` wies an einem Probedienst mit eigenem Datenordner ab, was
die Korrekturen abweisen sollen (N28, N45, N93, N94), ohne den erfundenen Wert zu nennen; die Oberfläche
ist gebaut und signiert, aber nicht am Fenster geprüft.
`2ee09f6` in Vertrag 0004 ist ein Beispielwert in einer Antwort des Protokolls, kein Verweis.

### Der erste Lauf der CI (2026-12-12)

Der erste Push hat beide Workflows zum ersten Mal laufen lassen; beide waren rot, keiner wegen des Programms.

- **`ci`, Linux: 35 Tests rot** (`McpSyncTests` 21, `McpCommandTests` 14), Windows grün. Ursache ist die
  Vorrichtung: `tests/TirNaNog.Tests/Support/McpMachine.cs` zog den Programmnamen mit
  `Path.GetFileNameWithoutExtension` aus einem Windows-Pfad (`C:\fake\claude.exe`). Unter Linux trennt
  `Path.*` nur am Schrägstrich, der nachgestellte Rechner erkannte die CLI nicht und antwortete nicht.
  Behoben: der Name wird an beiden Trennzeichen abgeschnitten. Nachweis: `sh scripts/verify.sh` in einem
  Container mit dem .NET-SDK 10 unter Linux, 2378 Tests, 2359 bestanden, 0 fehlgeschlagen, 19 übersprungen
  (nur unter Windows sinnvoll).
- **`security`, gitleaks: 4 Funde**, alle Fehlalarme der Regel `generic-api-key`: ein erfundener Wert in
  `NetworkSourceTests.cs` und drei Bezeichner in der verkleinerten `xterm.js`. Mit Entscheidung des Nutzers
  nennt `.gitleaksignore` genau diese zwei Fingerabdrücke; alles andere meldet gitleaks weiter. Nachweis:
  dasselbe Abbild wie in der CI meldet damit „no leaks found" über 48 Commits.

### Offen aus Befund 1

12. [erledigt] [braucht Nutzer/Unreal/Hardware] Die Beispiele in den Verträgen 0002 und 0004 und in
    `docs/runbooks/bauen-und-starten.md` nennen den Ordner, in dem das Projekt auf dem Rechner des Nutzers
    liegt, ein Test einen Pfad in dessen Benutzerordner. Nichts davon nennt eine Person; ob es trotzdem
    durch erfundene Pfade ersetzt werden soll, entscheidet der Nutzer.

### Offen aus dem Review von Schritt 4

13. [erledigt] [braucht Nutzer/Unreal/Hardware] **Ein Fehler der Ablage zwischen Schlüssel und Quelle kostet den
    Schlüssel** (mittel, aus dem Review vom 2026-12-13). Scheitert bei `source.remove` das Löschen der
    Quelle, nachdem ihr Schlüssel gelöscht ist, bleibt die Quelle ohne Schlüssel; scheitert bei `source.add`
    das Ablegen, ist ein Schlüssel unter der Kennung trotzdem weg; und `source.remove` löscht in der Ablage
    zwei Zeilen nacheinander. Der Reviewer schlägt einen gemeinsamen Zug der Ablage über beide Module vor.
    Vertrag 0009, N29 hält bisher fest, dass es den nicht gibt und die Reihenfolge den Abbruch ungefährlich
    macht („Was bleibt"). Ob der gemeinsame Zug gebaut wird, entscheidet der Nutzer.

15. [erledigt] [Claude-prüfbar] **`source.key.set` und `source.key.clear` fragen den Stand des Speichers, bevor sie die
    Quelle prüfen** (niedrig, aus der dritten Runde des Reviews vom 2026-12-13).
    `src/TirNaNog.Dienst/SecretManager.cs`. Ist die Ablage des Speichers beschädigt (etwa die Tabelle
    `secret_vault` fehlt), antwortet der Aufruf für eine unbekannte oder nicht passende Quelle mit `-32603`
    statt mit `-32011`. Behebung: den Stand erst unter der Sperre lesen, nach der Prüfung der Quelle.
    *Ergebnis (2026-12-13):* der Befund stimmt und ist behoben. Nachgestellt über die wirkliche Pipe mit
    einer Ablage, der im Lauf die Tabelle `secret_vault` genommen wird: eine Quelle der Art Ollama, eine
    unbekannte Quelle und ein Schlüssel in falscher Form bekamen `-32603`. Jetzt prüfen beide Methoden erst
    die Quelle (`set` danach die Form des Schlüssels) und lesen den Stand des Speichers erst dann, unter
    derselben Sperre und vor dem Speichern oder Löschen; die Reihenfolge der Sperren (erst Quellen, dann
    Speicher) ist dieselbe wie beim Speichern selbst. Für eine Quelle, die einen Schlüssel haben kann,
    bleibt es bei `-32603`, und ihr gespeicherter Schlüssel liegt danach unverändert da. Vertrag 0009, N29 f
    (zur Abnahme). Nachweis: drei Tests in `SecretServiceTests`, am Stand davor zwei rot; Gegenprobe mit
    sechs Veränderungen, jede rot (eine erst, nachdem der dritte Test auch prüft, dass der Schlüssel nicht
    ersetzt wurde). **Nicht geprüft:** `source.remove` liest den Stand beim Löschen des Schlüssels weiter
    zuerst (`Forget`); dort ist die Quelle schon geprüft. Kein Lauf an der Native-AOT-Datei: die Änderung
    stellt zwei Aufrufe um und berührt weder Serialisierung noch Reflexion.

### Offen aus Schritt 7

16. [erledigt] [Claude-prüfbar] **Die Umgebung eines gespeicherten Profils wird bei der Auswertung nicht geprüft und
    nicht geschwärzt** (niedrig). `src/TirNaNog.Dienst/ProfileManager.cs`. N46 misst die Argumente eines
    gespeicherten Profils bei jeder Auswertung an den Regeln; für die Umgebung (Regel 23) geschieht das nur
    beim Anlegen und Ändern. Regel 23 gilt seit dem ersten Bau, erreichbar ist der Fall also nur über eine
    von Hand geänderte Ablage. Behebung: `EnvironmentProblem` in derselben Stelle prüfen und den Wert einer
    Variable, die nach Zugangsdaten aussieht, in Antworten schwärzen.
    *Ergebnis (2026-12-13):* der Befund stimmt und ist behoben. Nachgestellt über die wirkliche Pipe mit
    einer Ablage, in der das Profil schon liegt: es startete, und der erfundene Wert stand in der Antwort
    auf `profile.list` und in `profile.changed`. Die Schlüsselvariablen, die der Abo-Schutz kennt, nimmt
    der Adapter beim Start ohnehin heraus (am Code gelesen); für einen Schlüssel unter anderem Namen oder
    eine Variable, die den Endpunkt umstellt (`ANTHROPIC_BASE_URL`), gab es keine solche Sperre. Jetzt
    misst der Dienst die Umgebung bei jeder Auswertung an Regel 23: das Profil startet nicht, der Grund
    nennt den Namen der Variable, und der Wert einer Variable, deren Name nach Zugangsdaten aussieht,
    verlässt den Dienst als `***`. Vertrag 0004, N47 (zur Abnahme). Nachweis: sechs neue Tests in
    `StoredProfileTests` (mit ihren Fällen 12), am Stand davor 11 von 26 der Klasse rot, und zwei in
    `ProfileRulesTests`; Gegenprobe mit neun Veränderungen, jede rot. **Nicht geprüft:** die
    Native-AOT-Datei und das Fenster der Oberfläche. Geschwärzt wird nach dem Namen: der Wert einer
    Variable mit anderem Namen bleibt sichtbar.

### Offen aus Schritt 8

17. [erledigt] [Claude-prüfbar] **Die Frist eines Befehls ohne Terminal gilt nicht für seine Ausgabe** (niedrig, am
    Code gelesen, nicht am Lauf nachgestellt). `src/TirNaNog.Dienst/SystemHost.cs`, `Run`. Endet der Prozess
    in der Frist, wartet der Dienst höchstens noch einmal so lange auf das Ende der Ausgabe – und liest sie
    danach trotzdem zu Ende. Hält ein Kindprozess die Ausgabe offen (etwa ein Hintergrunddienst, den die
    CLI startet), wartet der Dienst ohne Frist, bei einem `mcp`-Befehl unter der Sperre des Abgleichs.
    Behebung: läuft die zweite Frist ab, nichts zurückgeben; mit einem Test, dessen Skript einen
    Kindprozess zurücklässt.
    *Ergebnis (2026-12-13):* der Befund stimmt und ist behoben. Nachgestellt an einem wirklichen Skript,
    dessen Kind die Ausgabe etwa 15 Sekunden hält: `Run` kam erst zurück, als das Kind endete, und gab dann
    ein Ergebnis. Jetzt gibt der Rechnerzugang nichts zurück, wenn die Ausgabe nach dem Ende des Prozesses
    nicht noch einmal innerhalb der Frist zu Ende ist; das Kind beendet er nicht. Vertrag 0006, N35 (zur
    Abnahme). Nachweis: vier neue Testfälle in `HostCommandTests` (drei Formen des Kindes und der Gutfall
    „das Kind schließt in der Frist"), fünf Läufe je 11 Tests, 0 rot; Gegenprobe mit sechs Veränderungen,
    vier unter Windows rot, die übrigen zwei (nur auf eine der beiden Ausgaben warten) im Linux-Container
    rot – unter Windows erbt ein Kind immer beide Leitungen. **Nicht geprüft:** die Native-AOT-Datei, der
    Weg über den Dienst und eine echte CLI. Daraus offen: Punkte 23 und 24.
18. [braucht Nutzer/Unreal/Hardware] **Die Exitcodes von `agy mcp add` und `agy mcp remove` sind nicht
    abgelesen.** Die Konfiguration von AGY lässt sich nicht umlegen, eine Probe träfe die echte (Vertrag
    0006, N34 „Was bleibt"). Endet AGY im Erfolg anders als mit 0, meldet der Hub einen Fehler, obwohl der
    Eintrag steht. Beim ersten wirklichen `tirnanog mcp apply agy` des Nutzers zeigt sich das an der Meldung
    („gescheitert (Exitcode n) … steht danach da").

### Offen aus Schritt 9

19. [erledigt] [Claude-prüfbar] **Im Linux-Ordner liegt `tnn.cmd`** (niedrig). `src/TirNaNog/TirNaNog.csproj` legt
    die Kurzform für die Windows-Eingabeaufforderung auf jeder Plattform neben das Programm; unter Linux
    nützt sie nichts. Behebung: nur für `win-*` mitgeben, unter Linux ein Verweis `tnn` oder nichts –
    sinnvoll zusammen mit Punkt 11.
    *Ergebnis (2026-12-13):* der Befund stimmt und ist behoben. Die Auswertung des Projekts zeigte
    `tnn.cmd` für jede Plattform, und im Linux-Container lag sie neben dem gebauten Programm. Jetzt geht
    sie nur mit, wenn für Windows gebaut wird (Plattform `win-*`, ohne Angabe auf einem Windows-Rechner).
    Sonst liegt an ihrer Stelle das Shell-Skript `tnn` (Entscheidung des Nutzers vom 2026-12-13): es ruft
    das Programm neben sich, reicht die Argumente wörtlich durch und folgt Verweisen, damit ein Verweis
    aus `~/bin` genügt. `scripts/publish.sh` verlangt es, macht es ausführbar und prüft, dass es dieselbe
    Fassung nennt wie das Programm. Vertrag 0001, Nachtrag vom 2026-12-13 (zur Abnahme). Nachweis: sechs
    neue Testfälle in `ReleaseScriptsTests` (im Linux-Container am Stand vor dem Schritt 1 von 23 rot,
    jetzt 27 Tests, 0 rot; unter Windows sind die vier Fälle zum Shell-Skript übersprungen); das
    Linux-Archiv im Container gebaut, gelistet und entpackt (Programm, `tnn`, SQLite-Bibliothek, sechs
    Katalogdateien; `tnn --version` direkt und über einen Verweis im Suchpfad); der Windows-Ordner in den
    Scratch gebaut (`tnn.cmd` liegt da und läuft, `tnn` liegt nicht da, beide Programme „Valid");
    Gegenprobe unter Linux mit sechs Veränderungen, jede rot, und unter Windows mit acht Veränderungen der
    Bedingungen – fünf macht der Test rot, drei zeigt dort nur die Auswertung je Plattform. **Nicht
    geprüft:** ein Bau und ein Lauf unter macOS, eine andere Shell als `dash` und der Workflow selbst
    (Punkt 20). `dist\` ist nicht neu gebaut worden.
20. [braucht Nutzer/Unreal/Hardware] **Der Release-Workflow ist nie gelaufen.** Er läuft nur auf einem Tag
    `v*`. Geprüft sind die Skripte, die er aufruft, und am Quelltext, dass er sie richtig aufruft; nicht
    geprüft ist, was nur der Runner zeigt: ob `windows-latest` die C++-Werkzeuge für Native AOT und die
    Desktop-Teile für die Oberfläche mitbringt, ob `ubuntu-24.04-arm` baut, und der Ablauf mit `gh release`.
    Beim ersten Tag den Lauf ansehen. Scheitert der Windows-Job (etwa ohne die Secrets aus Punkt 10),
    bleibt ein Entwurf ohne Windows-Archiv stehen; veröffentlicht wird er nur von Hand.
    **Seit Punkt 49 (2026-12-15)** baut der Workflow nichts mehr. Ungeprüft bleibt davon nur noch, was er
    noch tut: die Version gegen den Tag prüfen und mit `gh release create` den Entwurf anlegen.

### Aus dem Prüflauf vom 2026-12-13

14. [erledigt] [Claude-prüfbar] **Der Dienst endet, wenn ein Client verbindet und wieder geht, bevor der Dienst auf ihn
    wartet** (niedrig; ein Test scheitert dadurch gelegentlich). `src/TirNaNog.Dienst/HubServer.cs`,
    `RunAsync`. `WaitForConnectionAsync` wirft dann eine `IOException` („Die Pipe wird gerade geschlossen"),
    die Annahmeschleife fängt nur den Abbruch, und der Dienst endet. Das Fenster ist kurz: vor dem ersten
    Warten nach dem Start und nach jeder angenommenen Verbindung, bis der nächste Zuhörer wartet. Gesehen
    einmal in 2449 Tests an `LocalPipeTests.The_control_pipe_belongs_to_the_user_and_admits_nobody_else`,
    der die Pipe öffnet und sofort schließt; in 40 einzelnen Läufen danach nicht. Behebung: eine solche
    Verbindung verwerfen, einen neuen Zuhörer anlegen und weiter annehmen; mit einem Test, der die Lücke
    gezielt trifft.
    *Ergebnis (2026-12-13):* der Befund stimmt und ist behoben; in zwei Punkten lag er anders. **Der Dienst
    endete nicht, er wurde taub:** `RunAsync` wartet nach dem Fehler auf den Sekundentakt, und der endet nur
    mit dem Abbruch. Nachgestellt an der Native-AOT-Datei des Standes davor mit einem Probe-Dienst (eigene
    Pipe, eigener Datenordner): nach den ersten Verbindungen, die sofort wieder gingen, lief der Prozess
    weiter und hielt die Pipe, nahm aber nichts mehr an – `ls` meldete „hat aber seine Pipe nicht
    geöffnet", `serve --stop` meldete „Es läuft kein Dienst", im Protokoll stand kein Ende. **Und die Lücke
    ist nicht selten:** kommen mehrere solche Clients zugleich, treffen sie sie fast jedes Mal (798 bis 800
    von 800 Verbindungen je Lauf), weil ein wartender Client die neue Instanz in dem Augenblick belegt, in
    dem sie entsteht. Jetzt: die Annahmeschleife erkennt genau diesen Fehler (`ERROR_NO_DATA`), legt erst
    den neuen Zuhörer an, schließt dann die verbrauchte Instanz und nimmt weiter an; in `dienst.log` steht
    das einmal je Lauf. Andere Fehler beim Warten behandelt der Schritt nicht (Punkt 22). Am Vertrag 0002
    ändert sich nichts: er sagt schon, dass der Dienst weiterläuft, wenn ein Client abbricht. Nachweis:
    zwei Tests in `HubServiceTests` – einer trifft die Lücke vor dem ersten Warten gezielt (der Dienst
    belegt die Pipe, nimmt aber erst nach dem Kommen und Gehen des Clients an), einer die Lücke zwischen
    zwei Verbindungen mit 8 mal 100 Clients zugleich. Am Stand davor beide rot (3 von 3 und 10 von 10
    Läufen, „Die Pipe wird gerade geschlossen"), danach je 20 von 20 grün; Gegenprobe mit 9 Veränderungen,
    8 davon rot. Die neunte – die verbrauchte Instanz wird nicht geschlossen – bleibt grün: das Schließen
    und die Reihenfolge „erst neu, dann schließen" deckt kein Test, sie sind nur gelesen. Probe an der
    neuen Native-AOT-Datei: 400 Verbindungen, die sofort wieder gingen, danach `ls` und `serve --stop` mit
    Exitcode 0, eine Zeile im Protokoll. **Nicht geprüft:** der Datenkanal eines Terminals hat dieselbe
    Stelle, dort endet nur der eine Kanal (so gewollt: eine Instanz, ein Client); unter Linux gibt es den
    Fehler nicht, dort zeigen die Tests nur, dass der Dienst solche Clients aushält. Offen bleiben die
    Punkte 21 und 22.

### Offen aus Schritt 14

21. [erledigt] [Claude-prüfbar] **Der Client wartet ohne Frist auf die Antwort auf `hub.hello`** (niedrig).
    `src/TirNaNog.Protocol/HubClient.cs`, `ConnectAsync`. Die Frist gilt nur für das Öffnen der Pipe. Hält
    jemand die Pipe, ohne zu antworten – ein Dienst, der hängt, oder ein fremdes Programm unter demselben
    Namen –, wartet jeder Befehl und die Oberfläche ohne Ende; `serve` meldet dann auch nicht „belegt, aber
    dort antwortet kein Dienst". Gesehen in der Gegenprobe zu Schritt 14: unter einer Veränderung, die den
    Dienst still enden ließ und die Pipe offen hielt, hing der Test, bis er von Hand beendet wurde.
    Behebung: dieselbe Frist auch für die Antwort auf `hub.hello`; läuft sie ab, eine `TimeoutException`.
    *Ergebnis (2026-12-13):* der Befund stimmt und ist behoben. Nachgestellt am Stand davor: 5 von 6 Tests
    rot, jeder wartete bis zu seiner eigenen Grenze – das Verbinden, `ls`, `serve --stop` und `serve`.
    Jetzt gilt die Frist des Clients auch für die Antwort; sie beginnt, wenn die Pipe offen ist. Läuft sie
    ab, schließt der Client die Verbindung und meldet einen **eigenen** Fehler (`HubNotAnsweringException`,
    eine `TimeoutException`). Den braucht es, weil alle Aufrufer eine `TimeoutException` bisher als „kein
    Dienst da" lasen: mit der Frist allein hätten Befehle und Oberfläche einen zweiten Dienst gestartet, der
    die Pipe nicht belegen kann, und `serve --stop` hätte „Es läuft kein Dienst" mit Exitcode 0 gemeldet.
    Jetzt starten sie nichts und melden „Die Pipe … ist belegt, aber dort antwortet kein Dienst";
    `serve --stop` endet dann mit 1. Beim ersten Versuch von Befehlen und Oberfläche bleibt die Frist für
    die Pipe 400 ms, die Antwort hat 15 s: ein Dienst belegt seine Pipe, bevor er annimmt, und wer in dem
    Augenblick kommt, soll auf ihn warten. Vertrag 0002, Nachtrag vom 2026-12-13 (zur Abnahme), mit einer
    Abweichung von „Aus Stufe A", Punkt 5, für `serve --stop`. Nachweis: `HubHelloLimitTests` (11 Tests,
    unter Windows und Linux 0 rot); Gegenprobe mit 15 Veränderungen, 14 rot, die fünfzehnte (der Text in
    der Oberfläche) deckt kein Test; Probe an der Native-AOT-Datei gegen eine gehaltene Pipe: `serve --stop`
    nach 1 s, `ls` und `serve` nach 15 s, jeweils Exitcode 1 und die Meldung, kein Prozess blieb zurück.
    **Nicht geprüft:** die Oberfläche am Fenster; ein wirklicher Dienst, der hängt. **Grenze:** die Probe
    zeigt einen Nachbarfall, den der Schritt nicht behebt (Punkt 25). Aufrufe nach der Anmeldung haben
    weiter keine Frist. Im ersten Linux-Lauf war ein Test aus einem anderen Bereich rot (Punkt 26), im
    zweiten keiner.
22. [erledigt] [Claude-prüfbar] **Scheitert die Annahmeschleife an etwas anderem, bleibt der Dienst taub stehen**
    (niedrig; am Lauf gesehen für den Fehler aus Schritt 14, für andere nur gelesen).
    `src/TirNaNog.Dienst/HubServer.cs`, `RunAsync`. Wirft das Warten auf eine Verbindung oder das Anlegen
    des nächsten Zuhörers einen anderen Fehler, verlässt der Dienst die Schleife und wartet im `finally` auf
    den Sekundentakt, der nur mit dem Abbruch endet: der Prozess läuft weiter, hält die Pipe und nimmt
    nichts an; `serve --stop` meldet dann „Es läuft kein Dienst", ein zweiter `serve` „belegt, aber dort
    antwortet kein Dienst". Welcher Fehler das außer dem behobenen auslöst, ist nicht bekannt. Behebung:
    im `finally` erst abbrechen, dann auf den Takt warten, die Art des Fehlers ins Protokoll schreiben, und
    `serve` endet mit einer Meldung statt mit einem unbehandelten Fehler – der Dienst endet dann sichtbar,
    samt seinen Sitzungen. Ob er stattdessen weiter annehmen soll, wäre vorher zu entscheiden.
    *Ergebnis (2026-12-14):* der Befund stimmt und ist behoben. Nachgestellt am Stand davor: dem laufenden
    Dienst wurde der Zuhörer genommen; er lief nach 5 s noch, im Protokoll stand nur die Startzeile, und
    beim Halt kam eine unbehandelte `IOException` aus `RunAsync`. **Entscheidung des Nutzers vom
    2026-12-13:** der Dienst nimmt weiter an, statt beim ersten Fehler zu enden. Jetzt schreibt er nach
    einem Fehlschlag dessen Art ins Protokoll (Typ und Nummer, nie den Text), wartet 200 ms, legt einen
    neuen Zuhörer an und nimmt weiter an; die Sitzungen laufen weiter. Erst nach fünf Fehlschlägen in Folge
    – ohne eine bediente Verbindung dazwischen – endet er wie nach `hub.shutdown`, und `serve` meldet das
    auf der Fehlerausgabe, nennt `dienst.log` und endet mit 1. Im `finally` bricht der Dienst ab, bevor er
    auf den Takt wartet. Vertrag 0002, zweiter Nachtrag vom 2026-12-13 (zur Abnahme). Nachweis: neun neue
    Tests (`HubServiceTests` acht, `ServeCommandTests` einer), beide Klassen zusammen 80 Tests, unter
    Windows und Linux 0 rot; Gegenprobe mit 20 Veränderungen, alle 20 rot. **Unterwegs gefunden:** die
    erste Fassung legte den nächsten Zuhörer erst nach dem Bedienen an. Kein Test sah das; die Probe an der
    Native-AOT-Datei schon – von 400 Verbindungen, die sofort wieder gingen, scheiterten in drei Läufen 19,
    57 und 23, beim Stand davor keine. Die Reihenfolge ist wieder die alte und steht jetzt unter einem
    Test; am Endstand kamen in drei Läufen je 400 von 400 durch, danach `ls` und `serve --stop` mit
    Exitcode 0, kein Prozess blieb zurück. **Nicht geprüft:** ein wirklicher Fehler des Betriebssystems
    beim Annehmen – welcher das außer dem aus Schritt 14 sein kann, ist weiter nicht bekannt. Die Tests
    stellen ihn an der Stelle nach, an der der Dienst den nächsten Zuhörer anlegt (ein geschlossener
    Zuhörer, einer, der schon einen Client hat, ein Anlegen, das wirft); an der Programmdatei lässt sich
    das nicht auslösen, die Probe dort zeigt nur, dass das gewöhnliche Annehmen heil geblieben ist.
    **Grenze:** lässt sich kein Zuhörer anlegen und geht in der Zeit die letzte Verbindung, steht die Pipe
    so lange leer.

### Offen aus Schritt 17

23. [erledigt] [Claude-prüfbar] **Nach einem ändernden Befehl ohne Ergebnis liest der Dienst den Stand nicht neu**
    (niedrig). `src/TirNaNog.Dienst/McpSync.cs`, `Run`. Gibt der Rechnerzugang nichts zurück – der Befehl
    überschritt die Frist und wurde beendet, oder sein Kind hielt die Ausgabe offen (N35) –, meldet der Hub
    „ließ sich nicht starten oder hat nach 15 Sekunden nicht geantwortet" und lässt den gemerkten Stand,
    wie er war. Der Befehl kann seinen Eintrag trotzdem geschrieben haben. Nach einem Exitcode ungleich 0
    liest der Dienst neu und sagt, was dasteht (N34 b); hier nicht. Behebung: auch in diesem Fall neu lesen
    und den Stand in der Meldung nennen. Ob der Rechnerzugang dafür den Exitcode eines Befehls mitgeben
    soll, dessen Ausgabe nicht zu Ende war, wäre eine Änderung an `IHost` und vorher zu entscheiden.
    *Ergebnis (2026-12-14):* der Befund stimmt und ist behoben, ohne Änderung an `IHost`. Nachgestellt am
    Stand davor: sieben neue Tests, alle sieben rot – die Meldung nannte den Stand nicht, und der Bericht
    zeigte den von vorher. Jetzt liest der Dienst nach einem `mcp add` oder `mcp remove` ohne Ergebnis neu
    und merkt sich, was dasteht. Die Antwort bleibt ein Fehler (`-32015`): „… ließ sich nicht starten oder
    hat nach 15 Sekunden nicht geantwortet." und dahinter derselbe Satz wie nach einem Exitcode ungleich 0
    („steht danach da", „steht danach nicht da", „mit einer anderen Adresse", „nicht lesbar"). Gibt das
    Entfernen vor dem Ersetzen kein Ergebnis, läuft das Eintragen weiter nicht. Wo der Hub nie liest
    (OpenCode), läuft auch hier kein Lesebefehl. Vertrag 0006, N36 (zur Abnahme); er ersetzt den letzten
    Satz von N34 b. Nachweis: `McpSyncTests` und `McpCommandTests`, zusammen 112 Tests, unter Windows und
    Linux 0 rot; Gegenprobe mit sieben Veränderungen, alle sieben rot. **Nicht geprüft:** an der
    Native-AOT-Datei und an den echten CLIs – ein `mcp`-Befehl, der wirklich die Frist überschreitet oder
    ein Kind zurücklässt, ist nicht nachgestellt; die Tests gehen über den Dienst mit einem nachgestellten
    Rechner. **Was bleibt:** der Exitcode geht weiter verloren – ein `mcp add`, das schrieb, mit 0 endete
    und ein Kind zurückließ, bleibt ein Fehler, jetzt mit „steht danach da". Ob `IHost` ihn mitgeben soll,
    ist nicht entschieden (Prüfliste, Punkt 7, mit N36). Und der Aufruf dauert im ungünstigsten Fall etwa
    eine Minute statt einer halben, weil nach dem Befehl noch der Lesebefehl seine Frist bekommt.
24. [erledigt] [Claude-prüfbar] **Das Lesen einer Ausgabe, die ein Kind offen hält, bleibt im Dienst anhängig**
    (niedrig; nicht gemessen). `src/TirNaNog.Dienst/SystemHost.cs`, `Run`. Der Aufruf kehrt seit Schritt 17
    zurück, die beiden Leseaufträge enden aber erst, wenn das Kind die Ausgabe schließt. Lässt eine CLI bei
    jedem Auskunftsbefehl einen Dienst zurück, der nie endet, kommt mit jeder Abfrage (Verbrauch, Fassung)
    etwas dazu. Zuerst messen, was die Laufzeit dabei festhält (Fäden, Handles); Behebung dann je nach
    Befund – etwa die Ausgabe in Dateien statt in Leitungen lenken.
    *Ergebnis (2026-12-14):* der Befund stimmt und war schwerer als „niedrig". Gemessen an 20 Befehlen,
    deren Kind 40 Sekunden lebt: unter Windows hielt jedes offene Lesen einen Faden fest, den der Dienst
    für alles andere braucht (17 statt 4, 23 wartende Aufträge), und ein gewöhnlicher Befehl dazwischen
    bekam in 20 Sekunden kein Ergebnis. Unter Linux kein Faden, aber zwei Deskriptoren je Befehl, bis das
    Kind endet. Dazu schloss niemand die Leser: zwei Handles je Befehl bis zum Aufräumen des Speichers.
    Zwei Wege standen zur Wahl – abbrechen und schließen, oder abseits weiterlesen; im Versuch übersteht
    ein `cmd`-Kind unter Windows ein spätes Schreiben in eine geschlossene Leitung nicht. Der Nutzer hat
    „weiterlesen, begrenzt" gewählt. Jetzt bricht der Aufruf sein Lesen ab, und was noch offen ist, liest
    der Dienst abseits weiter (`src/TirNaNog.Dienst/OutputDrain.cs`: unter Windows ein eigener Faden je
    Leitung, sonst ohne Faden), für höchstens 16 Befehle zugleich; darüber schließt er die Leitungen des
    ältesten. Vertrag 0006, N37 (zur Abnahme). Nachweis: dieselbe Messung danach – unter Windows 5 Fäden
    des Dienstes, 0 wartende Aufträge, der gewöhnliche Befehl nach 30 ms (als Native-AOT-Datei 27 ms),
    unter Linux 1 ms und höchstens 115 Deskriptoren bei 120 Befehlen; `HostCommandTests` mit acht neuen
    Tests, 19 zusammen, unter Windows und Linux 0 rot.
    Gegenprobe mit dreizehn Veränderungen: elf machen 1 bis 9 der 19 Tests rot; **zwei bleiben grün** –
    eine zu Ende gelesene Ausgabe nicht schließen, und abseits auf den Fäden des Dienstes lesen statt auf
    eigenen. Für beides steht nur die Messung.
    **Nicht geprüft:** an den echten CLIs und über den Dienst; als Native-AOT-Datei lief das Messprogramm
    mit dem Code des Dienstes, nicht `tirnanog.exe` selbst. **Was bleibt:** solange solche Kinder leben,
    kosten sie zwei Fäden (Windows) oder zwei Deskriptoren (Linux) je Befehl, höchstens 32; unter Windows
    hält die Laufzeit je beendetem Lesefaden einige Handles bis zum nächsten Aufräumen des Speichers
    (120 Befehle mit Kind: 254 → 1016, danach 256); über der Grenze verliert das älteste Kind seinen
    Leser. `Git` liest noch nach dem alten Muster (Punkt 27).

### Offen aus Schritt 21

25. [erledigt] [Claude-prüfbar] **Eine Pipe, die es gibt, die aber keinen Client annimmt, gilt als fehlender Dienst**
    (niedrig; an der Native-AOT-Datei gesehen). `src/TirNaNog.Protocol/LocalPipeClient.cs`,
    `ConnectAsync`. Unter Windows lässt sich eine Pipe nicht öffnen, wenn keine ihrer Instanzen frei ist;
    die Laufzeit wartet dann wie bei einer fehlenden Pipe und meldet nach der Frist dasselbe. So steht es
    um einen Dienst, der nichts mehr annimmt (Punkt 22): der erste Client bekommt seit Schritt 21 „belegt,
    aber dort antwortet kein Dienst", jeder weitere „kein Dienst da" – `serve --stop` meldet „Es läuft kein
    Dienst" mit Exitcode 0, ein Befehl startet einen Dienst, der die Pipe nicht belegen kann, und meldet
    nach 15 s „hat aber seine Pipe nicht geöffnet". Behebung: beim Öffnen unterscheiden, ob es die Pipe
    gibt (unter Windows etwa über `WaitNamedPipe` oder die Liste unter `\\.\pipe\`, ohne dabei selbst eine
    Verbindung aufzubauen), und eine besetzte Pipe wie eine stumme melden. Punkt 22 nimmt dem Fall den
    häufigsten Anlass, behebt ihn aber nicht für ein fremdes Programm unter demselben Namen.
    *Ergebnis (2026-12-14):* der Befund stimmt und ist behoben; Vertrag 0002, Nachtrag vom 2026-12-14 (zur
    Abnahme). Nachgestellt am Stand davor mit einer Pipe, deren einzige Instanz schon einen Client hat:
    4 von 5 Tests rot, in zwei Läufen – das Verbinden endete mit dem Fehler für eine fehlende Pipe,
    `serve --stop` meldete „Es läuft kein Dienst" mit Exitcode 0, `ls` startete einen Dienst und meldete
    nach 15 s „hat aber seine Pipe nicht geöffnet". Jetzt fragt der Client unter Windows nach einer
    abgelaufenen Frist, ob es die Pipe gibt (`WaitNamedPipe`, ohne selbst zu verbinden); gibt es sie, gilt
    sie als belegt wie eine stumme: derselbe Fehler, dieselbe Meldung, Exitcode 1, kein zweiter Dienst.
    **Dazu, über den Befund hinaus:** wer da ist, bekommt vorher die längere Frist – so lange wie die
    Antwort auf `hub.hello`, beim ersten Versuch also 15 s statt 400 ms. Sonst hätte die Korrektur einen
    Fall verschlechtert: ein gesunder Dienst, der für einen Augenblick keine Instanz frei hat, galt bisher
    als fehlend, der Aufrufer startete einen zweiten (der sofort scheitert) und verband sich danach doch;
    mit der Korrektur allein hätte er nach 400 ms „antwortet kein Dienst" gemeldet. Verschwindet die Pipe
    während des Wartens, bleibt es bei „kein Dienst da". Nur der Steuerkanal; der Datenkanal eines
    Terminals bleibt, wie er war. Nachweis: `PipeTakenTests`, fünf Tests, mit `HubHelloLimitTests` 16;
    Gegenprobe mit neun Veränderungen, alle neun rot; Probe an der Native-AOT-Datei aus dem Arbeitsstand
    (in einen Scratch-Ordner gebaut, signiert, „Valid") gegen eine Pipe, deren einzige Instanz ein Skript
    belegt: `serve --stop` nach 1 s, `ls` und `serve` nach 15 s, jeweils Exitcode 1 und die Meldung; ohne
    Pipe davor und danach „Es läuft kein Dienst" mit Exitcode 0; kein Prozess blieb zurück, der Datenordner
    der Probe wurde nicht angelegt. `scripts/verify.ps1`: 2652 Tests, 0 rot, 7 übersprungen;
    `scripts/verify.sh` im Linux-Container: 2652 Tests, 0 rot, 49 übersprungen. **Der erste Linux-Lauf war
    rot** (1 von 2652): der Test „verschwindet die Pipe" – unter Linux kommt die Verbindung zu einer
    besetzten Pipe zustande, und verschwindet die Pipe, bricht sie ab. Den Fall gibt es dort nicht; der Test
    gilt jetzt nur unter Windows. **Nicht geprüft:** die Oberfläche am Fenster; ein wirklicher Dienst, der
    nichts mehr annimmt; ein gesunder Dienst, der länger als 400 ms keine Instanz frei hat. **Was bleibt:**
    verschwindet eine besetzte Pipe, während ein Befehl auf sie wartet, startet er den Dienst erst nach
    den 15 s; und wem die besetzte Pipe gehört, prüft der Client nicht – dazu müsste er verbinden.
26. [erledigt] [Claude-prüfbar] **Tests, die unter Linux ein Skript schreiben und sofort starten, scheitern
    gelegentlich an „Text file busy"** (niedrig; betrifft nur die Tests). Gesehen einmal, im ersten der
    beiden Linux-Läufe zu Schritt 21, an `HostCommandTests.A_command_tells_its_exit_code_and_its_output`:
    der Start gab nach 20 ms kein Ergebnis; in den Läufen der Schritte davor nicht. Ursache ist die Vorrichtung, nicht der Dienst: spaltet ein anderer Test in dem
    Augenblick einen Prozess ab, in dem das Skript noch zum Schreiben offen ist, hält dessen Kind die Datei
    kurz offen, und Linux verweigert den Start (`ETXTBSY`). Probe im Container: allein 0 von 3000 Starts,
    neben sechs Fäden, die Prozesse starten, 792 von 3000. Dieselbe Stelle haben `GitChildTests` (seit Schritt 27), `ProjectGitAnswerTests` und `WorktreeGitAnswerTests` (seit den Schritten 28 und 30, über `Support/FakeGit`), `ReleaseScriptsTests` (das
    nachgestellte `tirnanog` für `tnn`) und jede Klasse, die so vorgeht. Behebung in der Vorrichtung: das
    Skript von einem Kindprozess schreiben lassen (`sh -c`), dessen Dateizugriff kein anderer Test erbt,
    oder den Start bei genau diesem Fehler kurz wiederholen – an einer gemeinsamen Stelle für alle Klassen.
    *Ergebnis (2026-12-14):* behoben, auf dem ersten der beiden Wege. Neu ist
    `tests/TirNaNog.Tests/Support/Executable.cs` mit `Write` und `Copy`: außerhalb von Windows schreibt
    oder kopiert ein Kind (`/bin/sh`) die Datei und setzt ihre Rechte, unter Windows bleibt es beim
    einfachen Schreiben. Alle fünf Stellen gehen jetzt dort durch: `Support/FakeGit`, `GitChildTests`
    (das Skript und der Hook), `HostCommandTests` und `ReleaseScriptsTests` (das nachgestellte `tirnanog`
    und die Kopie von `tnn` – auch eine Kopie hält die Zieldatei zum Schreiben offen). Den Start zu
    wiederholen wäre die schwächere Lösung gewesen: die Tests starten nicht selbst, sondern der Dienst.
    Gemessen im Container, je 3000 Starts gleich nach dem Schreiben: allein 0 Fehlstarts auf jedem Weg;
    neben sechs Fäden, die Prozesse starten, 1012 (selbst geschrieben) und 960 (selbst kopiert), über die
    neue Stelle 0 und 0. Nachweis: `ExecutableTests`, sechs Tests – darunter einer, der neben vier solchen
    Fäden dreihundertmal schreibt oder kopiert und sofort startet, und einer, der im Testordner nach dem
    Setzen der Rechte von Hand sucht, damit es bei der einen Stelle bleibt. Zusammen mit den fünf
    betroffenen Klassen 84 Tests, unter Windows (6 übersprungen) und Linux 0 rot. Gegenprobe unter Linux,
    sieben Veränderungen an der neuen Stelle, alle rot – darunter „der Testprozess schreibt wieder selbst"
    und „kopiert wieder selbst". **Nicht geprüft:** unter macOS; der Fehler selbst war in den Testklassen
    nur einmal zu sehen, belegt ist die Behebung durch die Messung und den Test mit den Störfäden.
    **Was bleibt:** Punkt 32, im Prüflauf zu diesem Schritt gesehen.

### Offen aus Schritt 24

27. [erledigt] [Claude-prüfbar] **`Git` liest die Ausgabe von `git` nach dem Muster, das Schritt 24 im Rechnerzugang
    behoben hat – und wartet danach ohne Frist** (mittel; am Code gelesen, nicht nachgestellt).
    `src/TirNaNog.Dienst/Git.cs`, `Run`. Die beiden Leseaufträge laufen ohne Abbruch, die Leser schließt
    niemand; und nach dem Ende von `git` wartet `Task.WaitAll([output, error], Limit)` zwar mit Frist, das
    Ergebnis des Wartens wird aber nicht angesehen – `output.Result` in der Zeile danach wartet ohne Frist.
    Hält ein Kind von `git` die Ausgabe offen (ein Hook, ein Anmeldehelfer, `git maintenance`, ein
    Dateisystemwächter), steht der Aufruf, bis das Kind endet, und unter Windows hängt bis dahin je Leitung
    ein Faden des Dienstes. Zuerst nachstellen (ein `git` aus einem Skript, das ein Kind zurücklässt), dann
    wie im Rechnerzugang: Frist auch für die Ausgabe, Lesen abbrechen, Offenes an den Abfluss geben.
    *Ergebnis (2026-12-14):* der Befund stimmt und ist behoben. Nachgestellt am Stand davor mit einem
    Skript an der Stelle von `git`, das ein Kind zurücklässt: 3 von 6 neuen Tests rot, jeder Aufruf kam
    erst zurück, als das Kind endete. Am echten `git` kommt der Fall vor: ein Hook `post-checkout`, der
    etwas im Hintergrund startet, hält bei `worktree add` die Ausgabe offen. Jetzt gilt die Frist auch für
    die Ausgabe (höchstens die doppelte Frist, dazu bis zu zwei Sekunden); ein lesender Aufruf gibt dann
    keine Antwort, ein ändernder behält den Exitcode von `git` – sonst stünde nach einem gelungenen
    Anlegen ein Worktree da, den der Hub nicht als seinen kennt. Was das Kind noch schreibt, liest der
    Dienst abseits weiter. Den Mechanismus teilen sich `Git` und der Rechnerzugang jetzt
    (`src/TirNaNog.Dienst/ChildOutput.cs`); am Verhalten des Rechnerzugangs ändert das nichts. Vertrag
    0004, N48 (zur Abnahme). Nachweis: `GitChildTests`, acht Tests, einer davon am echten `git`; zusammen
    mit `HostCommandTests`, `GitTests` und `ArchitectureTests` 72 Tests, unter Windows und Linux 0 rot;
    Gegenprobe mit fünfzehn Veränderungen, vierzehn rot. **Grün bleibt** wie in Schritt 24: eine zu Ende
    gelesene Ausgabe nicht schließen. **Nicht geprüft:** an der Native-AOT-Datei und über den Dienst – die
    Tests rufen `Git` direkt. **Was bleibt:** der Architekturtest zu `Git` prüft Methoden und Eigenschaften
    jetzt getrennt, weil `Git` zwei Zahlen zeigt; ein `worktree add`, das der Dienst nach der Frist
    beendet, kann seinen Worktree schon angelegt haben (nicht untersucht); und Punkt 28.

### Offen aus Schritt 27

28. [erledigt] [Claude-prüfbar] **Antwortet `git` nicht, zeigt ein Projekt keinen Git-Stand – der Vertrag sagt „den
    letzten bekannten"** (niedrig; am Code gelesen, nicht nachgestellt).
    `src/TirNaNog.Dienst/ProjectManager.cs`, `Inspect`. Gibt `Git.Info` nichts zurück – weil `git` die Frist
    überschritt oder, seit N48, weil ein Kind seine Ausgabe offen hielt –, setzt `Inspect` den Stand des
    Projekts auf „keiner": Zweig, Commit und „ungesichert" verschwinden, als wäre der Ordner kein Repo.
    Vertrag 0004 sagt unter „Fehler und Grenzen", für die Auskunft gelte dann der letzte bekannte Stand.
    Zuerst nachstellen (ein `git` aus einem Skript, das nicht antwortet, über den Dienst); dann entweder
    den alten Stand behalten, wenn `git` nicht geantwortet hat – dazu müsste `Git.Info` „kein Repo" von
    „keine Antwort" unterscheiden –, oder den Satz im Vertrag ändern.
    *Ergebnis (2026-12-14):* der Befund stimmt, und er war größer als gelesen; der Code folgt jetzt dem
    Vertrag. Nachgestellt über den Dienst mit einem Skript an der Stelle von `git`: schwieg es, teilte der
    Dienst `git: null` mit, als wäre der Ordner kein Repo mehr. Und schwieg nur die Frage nach den
    Änderungen, teilte er einen halben Stand mit – den neuen Zweig mit `dirty: false`, also „sauber", ohne
    es zu wissen. Jetzt gilt der letzte bekannte Stand weiter, bis `git` wieder antwortet; einen halben
    Stand gibt es nicht, und nach der ersten Frage ohne Antwort werden die übrigen nicht mehr gestellt.
    „Kein Repo", ein fehlendes `git` und ein fehlender Ordner bleiben Antworten. Das Protokoll des Dienstes
    nennt ein Schweigen einmal. `Git.Info` gibt dazu zurück, ob `git` geantwortet hat, und `Hub.Open` nimmt
    einen eigenen Zugriff auf `git` entgegen, damit die Tests über den Dienst gehen. Vertrag 0004, N49 (zur
    Abnahme). Nachweis: `ProjectGitAnswerTests`, elf Tests; zusammen mit `GitChildTests`, `GitTests`,
    `ProjectServiceTests` und `ArchitectureTests` 97 Tests, unter Windows und Linux 0 rot; Gegenprobe mit
    fünfzehn Veränderungen, alle rot (im ersten Lauf vierzehn; für die fünfzehnte kam ein Test dazu).
    **Nicht geprüft:** an der Native-AOT-Datei; mit einem echten `git`, das hängt; an der Oberfläche.
    **Was bleibt:** die Punkte 29 und 30. Sechs Aufrufe in `GitTests` tragen jetzt das zweite Argument von
    `Git.Info`; an dem, was sie prüfen, ändert das nichts.

### Offen aus Schritt 28

29. [erledigt] [braucht Nutzer/Unreal/Hardware] **Soll ein Client sehen, dass der Git-Stand eines Projekts alt ist?**
    Seit Schritt 28 gilt der letzte bekannte Stand weiter, solange `git` nicht antwortet – ohne Grenze, und
    ohne dass `Project` es sagt; nur das Protokoll des Dienstes nennt es. Ein Feld am Datentyp (seit wann
    der Stand gilt, oder dass das letzte Lesen ohne Antwort blieb) wäre eine Änderung an Vertrag 0004 und am
    Protokoll, und die Oberfläche müsste es zeigen. Zu entscheiden: so lassen, oder ein Feld – und welches.
30. [erledigt] [Claude-prüfbar] **Für einen Worktree heißt „`git status` antwortet nicht" weiter „sauber" – und für
    ein Projekt heißt „`git status` endet mit einem Fehler" dasselbe** (niedrig; am Code gelesen, nicht
    nachgestellt). `src/TirNaNog.Dienst/Git.cs`, `Changes` und `Info`; `ProjectManager.cs`, `Describe` und
    `RemoveWorktree`. `Changes` gibt eine leere Liste, wenn der Aufruf nicht antwortet oder scheitert:
    `worktree.list` zeigt dann `dirty: false`, und `worktree.remove` ohne `force` hält den Worktree für
    sauber und ruft `git worktree remove` ohne `--force` – das lehnt `git` bei Änderungen selbst ab, verloren
    geht also nichts, aber die Meldung nennt dann nicht die Dateien. In `Info` wird ein `status`, das mit
    einem Fehler endet (ein beschädigter Index etwa), zu `dirty: false`. Zuerst nachstellen; dann
    entscheiden, was eine Liste zeigt, wenn sie es nicht weiß – `Worktree.dirty` kennt nur ja und nein.
    *Ergebnis (2026-12-14):* der Befund stimmt und ist behoben. Nachgestellt, auch am echten `git`: mit
    einem beschädigten Index endet `git status` mit Exitcode 128, während die übrigen Aufrufe antworten.
    Ein Worktree mit einer neuen Datei stand dann als „sauber" in der Liste, das Entfernen ohne `force`
    ging an `git` weiter (das selbst ablehnte), und ein Projekt mit einer ungesicherten Datei wurde
    „sauber"; am Stand davor 9 von 12 neuen Tests rot. **Entschieden vom Nutzer am 2026-12-14: im Zweifel
    „ungesichert"**, ohne neuen Wert im Datentyp. Jetzt zeigt die Liste dann `dirty: true`;
    `worktree.remove` ohne `force` lehnt der Hub selbst ab, mit dem Grund und dem, was `git` gesagt hat;
    mit `force` wird entfernt wie bisher; und für ein Projekt gilt ein `status`, das scheitert, wie keine
    Antwort – der letzte bekannte Stand bleibt. Die Zeile im Protokoll aus Schritt 28 heißt deshalb jetzt
    „der Git-Stand ließ sich nicht lesen". Vertrag 0004, N50 (zur Abnahme). Nachweis:
    `WorktreeGitAnswerTests`, dreizehn Tests, drei davon am echten `git`; zusammen mit
    `ProjectGitAnswerTests`, `GitChildTests`, `GitTests`, `ProjectServiceTests` und `ArchitectureTests`
    110 Tests, unter Windows und Linux 0 rot; Gegenprobe mit zwölf Veränderungen, alle rot (im ersten Lauf
    elf; für die zwölfte kam ein Test dazu). **Nicht geprüft:** an der Native-AOT-Datei; an der
    Oberfläche; mit einem echten `git status`, das hängt. **Was bleibt:** Punkt 31. Das Skript an der Stelle
    von `git` aus Schritt 28 liegt jetzt in `tests/TirNaNog.Tests/Support/FakeGit.cs` und kennt Worktrees;
    `Git.Changes` hat ein zweites Argument, zwei bestehende Tests tragen es mit, und der Test aus Schritt 27
    erwartet für eine nicht zu Ende gelesene Ausgabe jetzt „nicht feststellbar" statt einer leeren Liste.

### Offen aus Schritt 30

31. [erledigt] [braucht Nutzer/Unreal/Hardware] **Soll die Oberfläche einen Worktree entfernen können, dessen
    Änderungen sich nicht feststellen lassen?** Seit Schritt 30 lehnt der Hub `worktree.remove` ohne `force`
    dann ab und nennt den Grund. Die Oberfläche fragt nur nach `force`, wenn die Ablehnung Dateien nennt
    (Regel 9); in dem Fall nennt sie keine, also zeigt die Oberfläche die Meldung und entfernt nicht. Zu
    entscheiden: so lassen (der Nutzer bringt `git` erst in Ordnung), oder eine eigene Rückfrage ohne
    Dateiliste – das wäre eine Änderung an Regel 9. Am Code gelesen (`ProjectsPane`), nicht an der
    Oberfläche geprüft. Gehört zur selben Frage wie Punkt 29: wie die Oberfläche zeigt, was der Dienst nicht
    weiß.

### Offen aus Schritt 26

32. [erledigt] [Claude-prüfbar] **Die Tests mit einem Skript an der Stelle von `git` geben jedem Aufruf 500 ms; unter
    Last ist das knapp** (niedrig; betrifft nur die Tests). Gesehen einmal, unter Windows im Prüflauf zu
    Schritt 26, während daneben der Linux-Container baute und testete:
    `ProjectGitAnswerTests.A_git_that_leaves_one_question_unanswered_says_so_and_is_not_asked_the_remaining_ones`
    (Frage 2) bekam von dem Skript, das antworten sollte, keinen Stand; der Test lief 1,9 s. Nicht wieder
    gesehen: sechs Läufe der beiden Klassen, zum Teil neben dem Container, und fünf ganze Läufe, vier davon neben dem
    Container, alle 0 rot. Gemessen (ein `cmd`-Skript, das sofort antwortet): allein in der Mitte 27 ms,
    längstens 46 ms; neben dem ganzen Testlauf längstens 167 ms; neben Testlauf und Container längstens
    380 ms, bei 4800 Aufrufen keiner über 500 ms. Die Ursache ist also vermutlich die Vorrichtung – die
    Frist liegt nur beim 1,3-fachen des längsten gemessenen Starts –, nachgestellt ist der Fehler nicht.
    Mit dem Dienst und mit Schritt 26 hat es nichts zu tun: unter Windows schreibt `FakeGit` wie vorher.
    Dieselbe Frist haben `WorktreeGitAnswerTests` und `GitChildTests`. Abzuwägen: eine längere Frist macht
    jeden Test langsamer, der das Schweigen abwartet, denn dort läuft sie ganz ab. In der CI läuft kein
    Container neben den Tests; ein langsamer Runner hätte dieselbe Wirkung.
    *Ergebnis (2026-12-14):* nachgestellt und behoben, in der Vorrichtung. Neben sechzehn rechnenden
    Prozessen auf den sechzehn Kernen des Rechners braucht ein `cmd`-Skript, das sofort antwortet, in der
    Mitte rund 200 ms und längstens zwischen 0,7 und 1,3 s (sechs Messungen); die drei Klassen waren dann in
    3 von 3 Läufen rot, mit 2 bis 6 Tests, `HostCommandTests` in 2 von 2. Vier Ursachen, alle in den
    Tests: (a) die kurze Frist lief auch bei Aufrufen ab, die antworten sollten – der Test sah „keine
    Antwort", ein Worktree ließ sich nicht anlegen; (b) das Kind, das spät noch dreitausend Zeilen
    schreibt, braucht dafür unter Last über eine halbe Minute statt keiner Sekunde, die Grenze war 20 s –
    abgeschnitten wird es nicht, mit einer Grenze von 120 s kam die Marke jedes Mal (41 bis 44 s); (c) ein
    Test löschte den Projektordner, während der Dienst noch darin las (Punkt 33); (d) ein Kind, das nur
    vier Sekunden lebt, war mit der längeren Frist zu knapp bemessen. Behoben so: neu ist
    `tests/TirNaNog.Tests/Support/Limits.cs` mit zwei Fristen – `Answer` (60 s) für Aufrufe, die antworten
    sollen, sie läuft nie ab und kostet nichts; `Silence` (2 s statt 500 ms) für Tests, die das Ablaufen
    abwarten. Wo ein Test beides trennen kann, tut er es jetzt (ein `git`, das scheitert, antwortet; nur
    eines, das schweigt, braucht die kurze Frist). Dazu längere Grenzen, wo sie die Zahl der abgewarteten
    Fristen zählen, etwas längere Kinder, und der Test mit dem Ordner wartet, bis niemand mehr liest.
    Nachweis: neben derselben Last danach 4 von 4 Läufen der vier Klassen grün (51 Tests, 0 rot); die
    Zwischenstände waren noch rot, denn jede der Ursachen (b) bis (d) zeigte sich erst, als die davor behoben
    war. Ohne Last 51 Tests, 0 rot, unter Windows und Linux. Dass die gelockerten Grenzen noch Fehler im
    Dienst finden, zeigen die Gegenproben der Schritte 27, 30 und 28, wiederholt mit den geänderten Tests:
    14 von 15, 12 von 12 und 14 von 14 Veränderungen rot – bei Schritt 27 dieselbe Lücke wie damals, bei
    Schritt 28 lässt sich eine der fünfzehn nicht mehr anwenden, weil Schritt 30 die Stelle geändert hat.
    **Der Preis:** die vier Klassen brauchen unter Windows allein 25, 21, 34 und 48 s statt 9, 10, 18 und
    28 s, der ganze Testlauf 54 s statt 40 s (Punkt 34). **Nicht geprüft:** eine stärkere Last – neben 24
    rechnenden Prozessen braucht ein Skript in der Mitte 0,7 s, und vor der Änderung waren 26 von 32 Tests
    rot; danach ist das nicht gemessen, und aushalten müssen die Tests es nicht. Auch nicht: die Last unter
    Linux, und der bauende Container selbst, neben dem der Fehler zuerst zu sehen war (dort lag der längste
    Start bei 380 ms, weit unter der neuen Frist).

### Offen aus Schritt 32

33. [erledigt] [Claude-prüfbar] **`project.add` und der Takt des Dienstes lesen den Git-Stand eines neuen Projekts
    unter Umständen zugleich** (niedrig). `Add` trägt das Projekt ein und liest erst danach, außerhalb des
    Riegels, seinen Stand; `Tick` – einmal je Sekunde – nimmt jedes Projekt, das noch nicht gelesen ist,
    und liest es im Hintergrund, also auch dieses, solange `Add` noch liest. Folge: bis zu vier
    `git`-Aufrufe mehr je Anlegen, und nach der Antwort auf `project.add` läuft das zweite Lesen noch. Ein
    falscher Stand ist dabei nicht gesehen worden. Am Code gelesen (`ProjectManager.Add` und `Tick`), nicht
    eigens nachgestellt. Aufgefallen in Schritt 32: unter Last löschte ein Test den Ordner mitten in das
    zweite Lesen – erst ließ er sich nicht löschen, weil ein Kind von `git` darin lief, dann meldete das
    Protokoll, der Git-Stand habe sich nicht lesen lassen, bei einer Frist von 60 s. Ohne Last ist das
    Anlegen im Test vermutlich fertig, bevor der Takt zum ersten Mal schlägt. Zu klären: ob `Tick` ein
    Projekt auslassen soll, das gerade angelegt wird; zuerst nachstellen, mit einem `git`, das langsam
    antwortet.

    *Ergebnis (2026-12-14):* nachgestellt und behoben, im Dienst; Vertrag 0004, N51 (zur Abnahme). **Der
    Befund war größer als notiert.** Mit einem Skript an der Stelle von `git`, dessen erste Frage zwei
    Sekunden braucht: beim Anlegen 8 Aufrufe statt 4 – und dasselbe ohne Anlegen: nach einem Start des
    Dienstes lesen die erste `project.list` und der Takt jedes Projekt je einmal (11 Aufrufe statt 4, der
    Takt des Dienstes und der des Tests dazu), zwei Clients mit der Liste zugleich ebenso (8 statt 4). Das
    ist der Fall bei jedem Start der Oberfläche, die den Dienst mitstartet und als Erstes die Liste holt.
    Dazu ein zweiter Fehler an derselben Stelle: eine Marke „hier hat sich etwas geändert", die während
    eines Lesens kam, löschte dieses Lesen an seinem Ende mit; der Stand von davor blieb bis zum nächsten
    Lesen von selbst stehen (30 Sekunden mit verbundenem Client). In einem von drei Läufen gesehen.
    **Jetzt** liest je Projekt nur einer: wer dazukommt, wartet auf das laufende Lesen und nimmt dessen
    Stand; die Marke gilt als eingelöst, wenn ein Lesen beginnt, nicht wenn es endet. Die Frage oben ist
    damit anders beantwortet als gestellt: der Takt lässt das Projekt nicht aus, er wartet – sonst zeigte
    eine Liste, die neben dem Takt kommt, „kein Git-Repo" für ein Projekt, das nur noch nicht gelesen ist.
    Nachweis: `ProjectReadOnceTests`, vier Tests, am Stand davor in drei Läufen 4, 3 und 3 rot, danach
    0 rot in elf Läufen (davor ein roter Lauf an einer Erwartung des Tests selbst, die gestrichen ist: die
    Mitteilung über das neue Projekt kann nach der Antwort ankommen); Gegenprobe mit acht Veränderungen,
    sieben machen Tests rot, die achte ist die
    Vorsorge für ein Lesen, das mit einer Ausnahme endet – das kommt nach dem Code nicht vor und ist nicht
    geprüft. `scripts/verify.ps1`: 2647 Tests, 0 rot, 7 übersprungen; `scripts/verify.sh` im Linux-Container:
    2647 Tests, 0 rot, 48 übersprungen. **Nicht geprüft:** an der Native-AOT-Datei; am echten `git`, wo ein
    Lesen Bruchteile einer Sekunde dauert; an der Oberfläche.
34. [erledigt] [Claude-prüfbar] **Der Testlauf dauert seit Schritt 32 unter Windows 54 s statt 40 s** (niedrig;
    betrifft nur die Tests). Im Prüflauf sind es 60 s statt 42 s, unter Linux 48 s statt 35 s. Die längste
    Klasse bestimmt die Dauer, und das ist jetzt `HostCommandTests`
    mit 48 s: ihre Tests laufen nacheinander, und die meisten warten eine Frist oder das Ende eines Kindes
    ab. Abhilfe wäre, die Klasse zu teilen – der Abschnitt „Was nach einem Befehl im Dienst zurückbleibt"
    in eine eigene –, dann laufen beide Hälften nebeneinander. Dagegen spricht: die Verträge 0004 und 0006
    nennen die Tests unter dem Namen dieser Klasse, und die Hilfen `Script` und `Eventually` müssten an
    eine gemeinsame Stelle.
    *Ergebnis (2026-12-14):* erledigt – der Lauf dauert unter Windows 35 bis 36 s statt 55 s (sechs Läufe,
    2655 Tests, 0 rot; davor zwei Läufe mit 55,3 und 55,9 s). **Die Annahme des Befunds stimmte nur halb:**
    die Klasse ist geteilt, wie vorgeschlagen – `HostLeftoverTests` hat den Abschnitt „Was nach einem
    Befehl im Dienst zurückbleibt" (8 Tests, 34 s), `HostCommandTests` behält den Rest (11 Tests, 16 s),
    die Hilfen stehen in `Support/Scripts.cs` und `Support/Wait.cs`, auch für `GitChildTests` –, aber das
    allein brachte nur 55 → 50 s (drei Läufe). Die Dauer bestimmt nicht die längste Klasse, sondern die,
    die zuletzt endet: es laufen nur so viele Klassen zugleich, wie der Rechner Kerne hat (hier 16 von 93),
    und die Reihenfolge von xUnit ließ lange Klassen erst nach 7 bis 17 s beginnen. Jetzt beginnen die elf
    Klassen zuerst, deren Tests zusammen länger als etwa zehn Sekunden warten
    (`Support/LongClassesFirst.cs`); an der Last ändert das nichts, es sind dieselben Tests mit derselben
    Zahl von Fäden. **Nicht genommen:** mehr Fäden (`-maxThreads 32`: 39 s; unbegrenzt: 37 s, je zwei
    Läufe, 0 rot) – das hebt die Last, und an ihr hingen die Fehlschläge aus Schritt 32.
    **Dabei gefunden und behoben:** ein Prüflauf mit der neuen Reihenfolge war rot (1 von 2653:
    `ProjectReadOnceTests`, 8 Aufrufe von `git` statt 4). Ursache im Dienst, nicht im Test: der Takt hielt
    ein Projekt für fällig und las es in einem eigenen Faden noch einmal, wenn das laufende Lesen bis dahin
    zu Ende war – eine Lücke, die Schritt 33 offen ließ und die unter Last am Anfang des Laufs aufgeht.
    Behoben als Vertrag 0004, N51 e (zur Abnahme); nachgestellt mit einer eingebauten Verzögerung (2 von 4
    rot, mit der Korrektur 4 von 4 grün). Nachweis: `TestOrderTests` (zwei Tests, am wirklichen Namen der
    Sammlung von xUnit), ein fünfter Test in `ProjectReadOnceTests`; Gegenprobe mit 15 Veränderungen am
    Takt, an der Reihenfolge und am Abfluss des Rechnerzugangs (an ihm zeigen die verschobenen Tests, dass
    sie noch greifen): 13 rot, ohne roten Test die zwei unter N51 e genannten. Die Verträge 0004 und 0006
    nennen die neue Klasse an den Stellen, an denen die alte stand. `scripts/verify.ps1`: 2655 Tests, 0 rot,
    7 übersprungen, der Testschritt 41 s statt 63 s; `scripts/verify.sh` im Linux-Container: 2655 Tests,
    0 rot, 49 übersprungen, der Testschritt 35 s statt 48 s. **Nicht geprüft:** die Dauer in der CI – dort
    hat der Rechner weniger Kerne, es laufen weniger Klassen zugleich, und der Gewinn kann kleiner sein.
    **Was bleibt:** drei Klassen brauchen je etwa 35 s (`GitChildTests`, `HubHelloLimitTests`,
    `HostLeftoverTests`); kürzer wird der Lauf nur, wenn man auch sie teilt oder ihre Wartezeiten senkt.
    Und die Liste der langen Klassen pflegt niemand von selbst: fehlt eine neue, wird der Lauf länger,
    nicht falsch.

### Aus dem Review vor dem zweiten Push (2026-12-14)

Codex (gpt-6.3-astra) hat die 24 Commits seit dem ersten Push gelesen und sieben Befunde genannt, alle
„mittel", keiner „hoch"; nachgestellt hat es keinen. Am Code stimmen alle sieben. Drei hielten nach der
Hausregel den Push auf (35 bis 37: Daten oder Sicherheit), zwei waren klein genug zum Mitnehmen (38, 39),
zwei stehen offen (40, 41).

35. [erledigt] [Claude-prüfbar] **Zwei Dienste können dieselbe Pipe bedienen** (mittel; Daten). Ließ sich der nächste
    Zuhörer nicht anlegen, war die gerade angenommene Verbindung die einzige Instanz des Dienstes; ging ihr
    Client in der Pause vor dem nächsten Versuch, stand die Pipe leer, ein zweiter Dienst konnte sie
    nehmen, und der erste stieg dazu. *Ergebnis:* behoben – die Instanz dieser Verbindung bleibt offen, bis
    wieder ein Zuhörer steht (Vertrag 0002, zweiter Nachtrag vom 2026-12-14). Keine eigene Sperre, wie das
    Review sie vorschlug. Nachweis: ein Test in `HubServiceTests`, am Stand davor rot.
36. [erledigt] [Claude-prüfbar] **Zwei Schalter für Zugangsdaten hintereinander lassen einen Wert stehen** (mittel;
    Sicherheit). `--api-key --token wert` zeigte den Wert. *Ergebnis:* behoben (Vertrag 0004, N52 a).
    Nachweis: ein Test in `ProfileRulesTests`, am Stand davor rot.
37. [erledigt] [Claude-prüfbar] **Ein leerer JSON-Name umgeht den Filter der Aufzeichnung** (mittel; Sicherheit).
    *Ergebnis:* behoben, eine Zeile (Vertrag 0003, Ergänzung zum Nachtrag vom 2026-12-13). Nachweis: ein
    Test in `SignalRecordingTests`, am Stand davor rot.
38. [erledigt] [Claude-prüfbar] **Eine Instanz, die beim Ablauf der Frist frei wird, gilt als fehlende Pipe** (mittel).
    Betrifft die Korrektur aus Schritt 25. *Ergebnis:* behoben, eine Zeile (Vertrag 0002, zweiter Nachtrag
    vom 2026-12-14). Nachweis: ein Test in `PipeTakenTests` an der Nachfrage selbst, am Stand davor rot;
    der Augenblick lässt sich von außen nicht herbeiführen.
39. [erledigt] [Claude-prüfbar] **Scheitert das Beenden von `git` nach der Frist, gilt das als Antwort** (mittel) –
    gegen N49. *Ergebnis:* behoben (Vertrag 0004, N52 b). **Ohne Test:** das Scheitern lässt sich ohne
    eigenen Hebel nicht herbeiführen.
40. [erledigt] [Claude-prüfbar] **Das Verdrängen eines zurückgelassenen Lesers kann die Frist überziehen und einen
    Faden hinterlassen** (mittel; `OutputDrain.cs`). Verdrängt wird der älteste Befehl, bevor seine Leser
    stehen; jeder der zwei kann noch einmal zwei Sekunden kosten, und ein Abbruch, der einen Leser zwischen
    seiner Prüfung und dem blockierenden Lesen verfehlt, hält ihn nicht an. Braucht eine gemeinsame
    Frist für beide Leser und eine Buchführung, die bis zum bestätigten Ende reicht – mehr als eine kleine
    Änderung, deshalb nicht in jener Runde.
    *Ergebnis:* behoben (Vertrag 0006, N37 g, zur Abnahme). Das Verdrängen wartet höchstens zwei Sekunden
    auf beide Leser zusammen. Wer in der Frist nicht endet, bleibt gezählt und belegt seinen Platz, bis
    sein letzter Leser zu Ende ist; solange weicht der nächstälteste Befehl, zuletzt der neue selbst. Der
    Abbruch wird mit jedem weiteren Befehl wiederholt. *Nachweis:* drei Tests in der neuen Klasse
    `OutputDrainTests` an Lesern, die sich nicht anhalten lassen (nur unter Windows); am Stand davor 2 und
    3 von 3 rot (4 statt 2 Leitungen, 3 statt 1; das Verdrängen dauerte bis zu 6,2 s), danach vier Klassen
    mit 30 Tests, 0 rot (drei Läufe). Gegenprobe mit sieben Veränderungen, jede rot. Dazu zeigt
    `TirNaNog.Dienst` den Tests sein Inneres, wie es `TirNaNog.Protocol` schon tut. **Nicht geprüft:** dass
    ein wiederholter Abbruch einen verfehlten Leser trifft, und der Wettlauf zwischen dem Ende eines
    Lesers und dem Ende der Frist – beides lässt sich mit den Mitteln der Tests nicht herstellen.
    **Entscheidung des Nutzers offen:** ob der neue Befehl weichen soll, wenn sich ein alter nicht anhalten
    lässt, oder ob die Grenze dann überschritten werden darf. **Entschieden am 2026-12-15:** der neue
    Befehl weicht.
41. [erledigt] [Claude-prüfbar] **Die Prüfung eines Schlüssels hängt an einer heilen Schlüsseltabelle** (mittel, in der
    Wirkung niedrig; `SecretManager.cs`). Ist `source_keys` beschädigt, kommt bei einem ungültigen
    Schlüssel `-32603` statt `-32011` mit `field: "key"`; die Tests beschädigen nur `secret_vault`.
    *Ergebnis:* behoben (Vertrag 0009, N29 g, zur Abnahme). `source.key.set` prüft die Quelle, ohne ihren
    Stand zu lesen – für den fragte der Dienst die Tabelle der Schlüssel –, dann die Form des Schlüssels,
    und liest erst danach aus der Ablage. `source.key.clear` bleibt, wie es ist. Nachweis: zwei Tests in
    `SecretServiceTests` laufen jetzt mit jeder der beiden Tabellen; am Stand davor 1 von 21 rot (zwei
    Läufe), danach fünf Klassen mit 118 Tests, 0 rot (drei Läufe). Gegenprobe mit sechs Veränderungen,
    jede rot. **Nicht geprüft:** die AOT-Fassung an diesem Fall.
42. [erledigt] [Claude-prüfbar] **Ein unerwarteter Fehler bei der Nachfrage heißt weiter „Pipe fehlt"** (mittel; aus dem
    Nachreview zu Schritt 38, `LocalPipeClient.cs`). Meldet Windows auf die Nachfrage weder „nicht gefunden"
    noch „keine Instanz frei" – etwa Ressourcenmangel –, gilt die Pipe als fehlend: `serve --stop` meldete
    „Es läuft kein Dienst", ein Befehl versuchte einen zweiten zu starten (der an der besetzten Pipe
    scheitert). Gewollt ist: nur „nicht gefunden" heißt „kein Dienst da". *Ergebnis:* behoben (Vertrag
    0002, dritter Nachtrag vom 2026-12-14, zur Abnahme). Nachgesehen: für einen Namen von 40 000 Zeichen
    nennt Windows Fehler 8, für den leeren Fehler 87 – beides galt als „Pipe fehlt". Nachweis: ein Test an
    der Regel in `PipeTakenTests` mit acht Fällen, am Stand davor 4 rot; Gegenprobe mit acht
    Veränderungen, sieben rot, die achte ändert das Verhalten nicht. **Nicht geprüft:** ein wirklicher
    Ressourcenmangel an einer Pipe, die es gibt.

### Der Lauf der CI nach dem zweiten Push (2026-12-14)

`security` grün, `ci` unter Linux grün (2659 Tests, 0 rot), unter Windows **rot: 1 von 2659**. Am Programm
lag es nicht.

43. [erledigt] [Claude-prüfbar] **Ein Test hängt an der Geschwindigkeit des Rechners.**
    `ProjectGitAnswerTests.When_only_one_of_the_calls_does_not_answer_no_half_read_state_is_shown` erwartete
    als ersten mitgeteilten Git-Stand `main` und bekam `null`. Die Tests dieser Klasse geben dem Skript an
    der Stelle von `git` zwei Sekunden – die Frist soll später ablaufen, wenn das Skript schweigt; beim
    Anlegen des Projekts muss sie reichen. Auf dem Windows-Rechner der CI reichte sie einmal nicht (der
    Testschritt brauchte dort 9 min 4 s, lokal 41 s). Der Dienst tat dabei das Richtige: ohne Antwort und
    ohne früheren Stand zeigt er keinen (Vertrag 0004, N49 d). Die Klasse lief zum ersten Mal in der CI.
    *Ergebnis:* Die Tests warten jetzt auf den ersten Stand, statt ihn beim Anlegen vorauszusetzen; ein
    fehlender Stand davor zählt nicht, einer danach weiterhin. Das Protokoll wird ab dem ersten Stand
    gezählt, die Antwort nach einem Schweigen an einem neuen Zweig erkannt, und der Test mit den vier
    Fragen liest noch einmal, wenn schon eine Frage vor der stummen die Frist überzog. Am Dienst ändert
    sich nichts. *Nachweis:* mit einem Aufruf, der beim Anlegen einmal länger braucht als die Frist, waren
    vor dem Umbau 5 von 11 Tests rot (zwei Läufe, darunter der aus der CI mit derselben Meldung), danach
    0 von 11 (drei Läufe). Gegenprobe mit den 15 Veränderungen aus Schritt 28 nur gegen diese Klasse:
    14 rot; die fünfzehnte prüft `GitChildTests`, wie zuvor. **Nicht geprüft:** welcher der vier Aufrufe in
    der CI zu langsam war, und ob die Reihenfolge aus Schritt 34 dazu beiträgt, weil die Klassen mit
    vielen Prozessen jetzt zugleich beginnen. **Was bleibt:** dieselbe Annahme kann in anderen Klassen
    stecken, die einem Skript eine kurze Frist geben und zugleich eine Antwort erwarten; gefunden habe ich
    dort keine weitere Stelle mit einem Dienst dahinter (`WorktreeGitAnswerTests` trennt die Fristen
    schon).
44. [erledigt] [Claude-prüfbar] **Zwei Lücken in den umgebauten Tests** (beide niedrig; aus dem Review zu Schritt 43,
    `ProjectGitAnswerTests.cs`). (a) Der Test zum Protokoll erkennt die Antwort nach einem Schweigen an
    einem neuen Zweig; ein Dienst, der ein Schweigen nur bei geändertem Stand als beendet ansieht, fiele
    damit nicht mehr auf. Gewollt ist ein Fall, in dem `git` mit unverändertem Stand wieder antwortet –
    mit der langen Frist und einem Fehler bei `status` statt einem Schweigen. (b) Der Test mit den vier
    Fragen liest noch einmal, wenn eine Frage vor der stummen die Frist überzog, und verwirft dabei, was
    der frühere Versuch ergab; ein halber Stand dort bliebe unbemerkt. Gewollt ist die Prüfung in jedem
    Versuch. *Ergebnis:* beide geschlossen, nur in `ProjectGitAnswerTests`. (a) Ein neuer Test lässt `git`
    an `status` scheitern, mit demselben Stand wieder antworten und noch einmal scheitern; das Protokoll
    muss die zweite Zeile zeigen, mitgeteilt wird nichts. Er braucht keine Frist, die abläuft. (b) Der
    Test mit den vier Fragen prüft in jedem Versuch, dass es keinen Stand und keine Antwort gab.
    *Nachweis:* zwei Fehler im Dienst, je gegen die Tests vor und nach dem Schritt. Ein Schweigen, das nur
    bei geändertem Stand endet: vorher 0 von 11 rot, jetzt 1 von 12 (der neue Test). Eine abgelaufene
    Frist an der ersten Frage als „kein Repo", während die erste Frage einmal langsam ist: vorher blieben
    die Fälle 2 bis 4 der Theorie grün (3 von 11 rot), jetzt sind auch sie rot (6 von 12). Ohne Fehler im
    Dienst, nur mit der langsamen Frage: 0 rot, vorher wie jetzt.

### Aus den Prüfläufen zu Schritt 41 (2026-12-14)

45. [erledigt] [Claude-prüfbar] **Zwei Tests hängen an den kurzen Fristen von `statusline` und `signal`.** Beim Prüfen
    von Schritt 41 waren von fünf vollen Läufen unter Windows zwei rot, je 1 von 2670 und je ein anderer
    Test: `StatuslineCommandTests.Inside_a_subscription_session_the_limits_reach_the_service_and_come_back_as_one_line`
    (die Zeile blieb leer) und `SignalCommandTests.A_signal_from_inside_a_session_changes_its_state` (die
    Sitzung blieb bei „startet"). Beide Befehle dürfen die CLI nie aufhalten und geben dem Dienst deshalb
    nur 1 s und 0,5 s (Verträge 0005 und 0003); läuft die Frist ab, tun sie stillschweigend nichts – und
    genau das sahen die Tests. Der Code beider Befehle ist seit ihrer Stufe unverändert und teilt keinen
    Weg mit Schritt 41. Auf dem Rechner lief in der Zeit die Datenträgerbereinigung von Windows
    (`cleanmgr`, rund zwei Drittel eines Kerns und Plattenlast); nach ihrem Ende war der Prüflauf grün, und
    die Klasse `StatuslineCommandTests` allein war es auch währenddessen (drei Läufe). Das macht fremde Last
    als Ursache plausibel, bewiesen ist es nicht. Offen: die Tests sollten das aushalten – etwa indem der
    nachgestellte Rechner der Tests den Befehlen eine längere Frist gibt, wo nicht gerade die Frist selbst
    geprüft wird. Die Fristen im Programm bleiben, wie die Verträge sie nennen.
    *Ergebnis:* so gemacht. Der Rechnerzugang der Befehlszeile (`CliHost`) kann den beiden Befehlen eine
    andere Frist nennen; das Programm setzt sie nie, dort gelten 0,5 s und 1 s wie bisher. Die Vorrichtung
    der Tests gibt ihnen 60 Sekunden, und der eine Test, der mit einem Dienst die Frist selbst prüft (eine
    Standardeingabe, die nie endet), nimmt das wieder heraus; die zwei Tests ohne Dienst hatten die
    wirkliche Frist ohnehin. *Nachweis:* in beiden Befehlen 1,2 s künstliche Verzögerung vor der Meldung –
    vorher 5 von 20 Tests der beiden Klassen rot (zwei Läufe), darunter die zwei aus den Prüfläufen, danach
    0 von 20 (zwei Läufe). Gegenprobe: ohne die wirkliche Frist wartet der Test zur Standardeingabe 60
    Sekunden und ist rot (1 von 10). **Nicht geprüft:** ob die Datenträgerbereinigung wirklich die Ursache
    der zwei Ausfälle war – nachgestellt ist die Wirkung einer langsamen Antwort, nicht deren Anlass.

### Aus dem Review vor dem dritten Push (2026-12-15)

Zwei Befunde, beide mittel und beide zu Schritt 40 (`OutputDrain.cs`). Beide brauchen Leser, die sich nicht
anhalten lassen; an wirklichen Kindprozessen ist das nicht gesehen worden.

46. [erledigt] [Claude-prüfbar] **Nach Ablauf der Frist wartet das Verdrängen weiter.** Die Frist wurde erst nach
    einer Runde von je 10 ms Warten auf jeden Leser geprüft. Ließ sich keiner von sechzehn Befehlen
    anhalten, kam nach den zwei Sekunden für den ältesten noch ein Warten je Leser der übrigen dazu –
    gegen N37 g, das eine Frist für alles nennt. *Ergebnis:* behoben. Nach der Frist wird nur noch
    abgebrochen, nicht mehr gewartet. *Nachweis:* ein vierter Test in `OutputDrainTests` mit hundert
    Befehlen, die sich nicht anhalten lassen (nur unter Windows); am Stand davor rot, das Verdrängen
    dauerte 5,1 s (zwei Läufe), danach vier Klassen mit 31 Tests, 0 rot (drei Läufe).
47. [erledigt] [braucht Nutzer/Unreal/Hardware] **Enden zwei Befehle zugleich, kann die Grenze überschritten werden.**
    Solange ein Aufruf auf das Ende der Leser wartet, die er verdrängt, zählt deren Befehl nicht mit. Ein
    zweiter Aufruf kann in dieser Zeit seine Leser starten; lässt sich nach Ablauf der Frist auch sein
    Befehl nicht anhalten, bleiben beide gezählt, und der Abfluss liest dauerhaft mehr, als die Grenze
    erlaubt – gegen N37 g. Die Folge sind Fäden über der Grenze, kein falsches Ergebnis. Nicht behoben:
    es braucht eine Zählung der Befehle, die gerade verdrängt werden, und die hängt an der offenen
    Entscheidung aus Schritt 40. Darf die Grenze überschritten werden, wenn sich ein alter Befehl nicht
    anhalten lässt, ist der Befund gegenstandslos; soll der neue Befehl weichen, wird er danach gebaut.
    **Entschieden am 2026-12-15:** der neue Befehl weicht. Gebaut wird das als Punkt 48.

### Entscheidungen des Nutzers vom 2026-12-15

Abgefragt und beantwortet; was daraus zu bauen ist, steht als neuer Punkt darunter.

| Punkt | Entscheidung |
|---|---|
| 10 | Ein Windows-Release wird **am eigenen Rechner signiert**; die `.pfx` bleibt dort, im Repository liegen keine Secrets dafür. Der Nutzer hängt das Archiv von Hand an den Entwurf (`docs/runbooks/signing.md`). Folge: Punkt 49. |
| 11 | Der Vertrag „entfernte Rechner" wird **nach der Abnahme am Rechner** entworfen (`docs/runbooks/abnahme-am-rechner.md`), nicht vorher. Bis der Dienst unter Linux läuft, trägt ein Release **nur das Windows-Archiv**. Folge: Punkt 49. |
| 12 | Die Beispielpfade werden **durch erfundene ersetzt**; die Geschichte des Repositorys wird nicht umgeschrieben. Folge: Punkt 50. |
| 13 | **Bleibt, wie es ist:** kein gemeinsamer Zug der Ablage über Schlüssel und Quelle. Vertrag 0009, N29 gilt weiter. |
| 29 | Das Projekt bekommt ein **Feld „ohne Antwort"** (ja oder nein: das letzte Lesen von `git` blieb ohne Antwort); die Oberfläche zeigt daran einen Hinweis. Folge: Punkt 51. |
| 31 | **Bleibt, wie es ist:** die Oberfläche fragt nicht nach, wenn sich die Änderungen eines Worktrees nicht feststellen lassen. Regel 9 bleibt. |
| 40 (N37 g) | Lässt sich ein alter Befehl nicht anhalten, **weicht der neue**; die Grenze hält. Damit ist N37 g in diesem Punkt abgenommen. Folge: Punkt 48. |
| N37 | Die Grenze von **16 Befehlen passt.** |
| N36 | Der Rechnerzugang soll **den Exitcode mitgeben**, auch wenn die Ausgabe eines Befehls nicht zu Ende war; mit 0 gilt ein MCP-Befehl dann als gelungen. Folge: Punkt 52. |
| N48 c | **Abgenommen:** ein ändernder `git`-Aufruf behält seinen Exitcode. |

48. [erledigt] [Claude-prüfbar] **Die Zählung für zwei zugleich endende Befehle** (aus Punkt 47). Ein Befehl, den ein
    Aufruf gerade verdrängt, zählt mit, bis sein letzter Leser zu Ende ist; ein zweiter Aufruf startet
    seine Leser nur, wenn dann noch Platz ist. Mit einem Test, in dem zwei Aufrufe zugleich verdrängen.
    *Ergebnis:* behoben (Vertrag 0006, N37 h, zur Abnahme), anders als oben skizziert und kleiner: verdrängt
    wird der Reihe nach, immer nur ein Aufruf zugleich. So steht ein Befehl nie außerhalb der Zählung,
    während ein anderer Aufruf zählt. (Dass dabei kein Aufruf mehr als nötig verdrängt, stand hier und
    stimmt nicht: siehe Punkt 56.) Das Warten auf die Reihe gehört zur Frist von zwei Sekunden; ist sie um, bevor der Aufruf an
    der Reihe war, weicht sein eigener Befehl. *Nachweis:* ein fünfter Test in `OutputDrainTests` mit zwei
    Aufrufen zugleich; am Stand davor las der Abfluss danach 4 statt 2 Leitungen (drei Läufe), danach die
    Klasse achtmal allein und dreimal mit drei Nachbarklassen (32 Tests), 0 rot. Gegenprobe mit zehn
    Veränderungen (die sieben aus Schritt 40, die aus Punkt 46, das Verdrängen ohne Reihe und der Zweig
    nach Ablauf der Frist): neun rot. **Nicht geprüft:** der Zweig, in dem die Frist abläuft, bevor ein
    Aufruf an der Reihe war – die zehnte Veränderung trifft ihn, und kein Test wird rot. Dazu müsste ein
    später gekommener Aufruf die Reihe vor einem früheren bekommen; das lässt sich im Test nicht
    herbeiführen. **Dabei gefunden:** die Tests aus Schritt 40 setzten voraus, dass ein Leser schon im
    Lesen steht, wenn der nächste Befehl kommt. War er es nicht, endete er auf die Aufforderung hin, und
    der Test war rot (einmal in drei Läufen gesehen). Die Tests warten jetzt darauf.
49. [erledigt] [Claude-prüfbar] **Der Release-Workflow ohne Signieren und ohne Linux-Archive** (aus den Punkten 10
    und 11). Der Workflow verlangt keine Secrets für die `.pfx` mehr und baut keine Linux-Archive für ein
    Release; die CI prüft Linux weiter. Was vom Workflow bleibt, legt der Schritt fest, und
    `docs/runbooks/signing.md` beschreibt danach nur noch den Weg am eigenen Rechner.
    *Ergebnis:* so gemacht. Der Workflow für GitHub prüft auf einem Tag die Version und legt den Entwurf
    an, die Fassung für GitLab prüft nur die Version; beide bauen, signieren und liefern nichts.
    `scripts\sign.ps1` nimmt das Zertifikat nur noch aus dem Benutzer-Speicher und öffnet ihn nur zum
    Lesen. Dazugekommen: `scripts\publish.ps1` packt nur Programme, deren Signatur einen Zeitstempel trägt
    – bisher brach die CI ohne Zeitstempel ab, und diese Zusage wäre sonst mit ihr verschwunden.
    `scripts/publish.sh` bleibt für den eigenen Gebrauch. *Nachweis:* `ReleaseScriptsTests` umgebaut (27
    Tests, 0 rot, 4 nur unter Linux): keine Pipeline baut, signiert, liefert oder verlangt ein Secret; die
    Version wird weiter geprüft; der Entwurf bleibt ein Entwurf; die Befehle der Runbooks nennen nur
    Parameter, die es gibt, und hängen das Archiv an, das sie bauen. Gegenprobe mit zwölf Rückfällen in
    Workflow, Skripten und Runbook, jeder rot. Am Rechner, alles im Scratch-Ordner: `publish.ps1 -Out …
    -Archive …` baut, signiert und packt (32 Dateien, beide Programme „Valid"); das geänderte `sign.ps1`
    signiert beide mit Zeitstempel; eine Kopie, deren Programme ohne Zeitstempel signiert sind, wird nicht
    gepackt (Exitcode 1, kein Archiv). **Nicht geprüft:** der Workflow selbst (Punkt 20) und die Fassung
    für GitLab, die nie gelaufen ist. **Für den Nutzer:** liegen bei GitHub oder GitLab schon Secrets
    `SIGN_PFX_BASE64` und `SIGN_PFX_PASSWORD`, werden sie nicht mehr gebraucht.
50. [erledigt] [Claude-prüfbar] **Die Beispielpfade ersetzen** (aus Punkt 12): in den Verträgen 0002 und 0004, in
    `docs/runbooks/bauen-und-starten.md` und in dem Test, der einen Pfad im Benutzerordner nennt.
    *Ergebnis:* ersetzt, sieben Stellen und zwei in diesem Plan. Die Beispiele nennen jetzt `X:\Code\TirNaNog`
    (und `…\TirNaNog.worktrees\profile-pflege`) – der Ordnername bleibt, weil die Kennung `tirnanog` in
    denselben Beispielen aus ihm entsteht –, der Test `C:\Users\nutzer\…` und `/home/nutzer/…`, wie die
    aufgezeichneten Signale es schon tun. *Nachweis:* `git grep -i` nach dem Ordner und nach dem Namen des
    Benutzerordners findet im Arbeitsstand nichts mehr (vorher fünf Dateien, zehn Zeilen);
    `ProjectBoardTests` 0 rot. **Was bleibt:** die früheren Commits zeigen die alten Pfade weiter; die
    Geschichte wird nicht umgeschrieben (so entschieden). Kein Test verhindert, dass ein solcher Pfad
    wieder hineingerät.
51. [erledigt] [Claude-prüfbar] **Das Feld „ohne Antwort" am Projekt** (aus Punkt 29). Erst der Nachtrag zu Vertrag
    0004 und zum Protokoll zur Abnahme, dann der Bau. Wie die Oberfläche den Hinweis zeigt, wird vorher an
    zwei Varianten gewählt.
    *Ergebnis:* Vertrag 0004, N53, vom Nutzer am 2026-12-15 abgenommen; für den Hinweis hat er die eigene
    Zeile gewählt (Variante B). Das Projekt trägt `gitUnanswered`; `project.changed` geht je Wechsel
    hinaus, `protocol` bleibt `2`. `project ls` hängt ein Fragezeichen an den Zweig. Die Ansicht „Projekte"
    zeigt unter den Marken den Hinweis mit Warnzeichen und in der Liste das Warnzeichen vor der Zeile zum
    Git-Stand; ein Projekt ohne je gelesenen Stand heißt „Git-Stand unbekannt". Die Zeile der Liste liegt
    jetzt im Modell der Ansicht, damit Tests sie erreichen. Die Tests zu N49, die mitgeteilte Git-Stände
    zählen, zählen denselben Stand hintereinander einmal: dazwischen wechselt jetzt nur das Feld.
    *Nachweis:* `ProjectGitAnswerTests`, `ProjectCommandTests`, `ProjectBoardTests` und
    `ProjectReadOnceTests`, 67 Tests, 0 rot (unter Linux drei Läufe); am Stand vor dem Bau 5 rot.
    Gegenprobe mit 21 Veränderungen, jede macht 1 bis 7 Tests rot. Am laufenden Fenster gegen einen
    Probe-Dienst gesehen: beide Fälle bei 1280 und 940 Pixeln Breite, und der Rückweg. **Nicht geprüft:**
    ein am Fenster wirklich hängendes `git` (die Probe ließ `status` scheitern), ein wirkliches
    Vorleseprogramm, `dist\`. **Was bleibt:** bei 940 Pixeln Breite ist das Ende der Zeile in der Liste
    abgeschnitten, das Warnzeichen bleibt; wie alt der Stand ist, sagt die Ansicht nicht (so entschieden).
52. [erledigt] [Claude-prüfbar] **Der Exitcode eines Befehls, dessen Ausgabe nicht zu Ende war** (aus N36). Erst der
    Nachtrag zu Vertrag 0006 zur Abnahme – er ersetzt N36 b für den Fall, dass ein Exitcode da ist –, dann
    der Bau.
    *Ergebnis:* Vertrag 0006, N38, vom Nutzer am 2026-12-15 abgenommen und danach gebaut. `IHost.Run` gibt
    den Exitcode ohne Ausgabe, wenn der Prozess endete und nur die Ausgabe offen blieb
    (`CommandResult.Output` ist dann `null`); nichts gibt es nur noch, wenn der Befehl nicht startete oder
    nach der Frist beendet wurde. Ein `mcp`-Befehl mit 0 gilt damit als gelungen, mit einem anderen
    Exitcode als „gescheitert (Exitcode n)"; `IHost.Query` gibt ohne vollständige Ausgabe weiter nichts.
    Dazugekommen ist eine Zeile im Protokoll (`mcp.run: <cli> exit 0, Ausgabe nicht zu Ende`).
    *Nachweis:* `HostCommandTests`, `HostLeftoverTests`, `McpSyncTests` und `McpCommandTests`, 138 Tests,
    0 rot, drei Läufe; am Stand davor 10 der neuen und umgestellten Tests rot. Gegenprobe mit elf
    Veränderungen, jede macht 1 bis 9 Tests rot. **Nicht geprüft:** an den echten CLIs und an der
    Native-AOT-Datei. **Was bleibt:** der Aufruf wartet weiter bis zur doppelten Frist, bevor der Exitcode
    zurückkommt – auf eine Ausgabe, die der Abgleich bei einem ändernden Befehl verwirft; das zu streichen,
    ist nicht entschieden.
53. [erledigt] [Claude-prüfbar] **Ein Test zur verschwindenden Pipe hängt an 750 ms** (gesehen beim Prüfen von
    Punkt 52). `PipeTakenTests.A_taken_pipe_that_disappears_while_the_client_waits_counts_as_missing` war
    am 2026-12-15 unter Windows in drei vollen Prüfläufen hintereinander rot („Die Pipe ist belegt, aber
    dort antwortet kein Dienst" statt der abgelaufenen Frist), danach in zwei Läufen grün; allein lief die
    Klasse fünfmal grün, und der Stand vor Punkt 52 lief unter denselben Bedingungen ebenfalls grün. Der
    Test lässt die Pipe nach 450 ms verschwinden, und der Client fragt 1200 ms nach seinem Start, ob es
    sie noch gibt: kommt das Aufräumen auf einem ausgelasteten Rechner mehr als 750 ms zu spät, sieht der
    Client die Pipe noch. Am Code liegt es nicht, an der Vorrichtung: der Test soll das aushalten, etwa
    mit einer längeren Frist für den Client. Was den Rechner in den drei Läufen bremste, ist nicht
    festgestellt.
    *Ergebnis:* der Client des Tests wartet 5 statt 1,2 Sekunden; dem Aufräumen bleiben damit 4,5 Sekunden
    statt 750 ms. Der Test dauert dafür 5 statt 1,3 Sekunden. Am Code ist nichts geändert. *Nachweis:*
    die Verspätung nachgestellt (das Aufräumen kommt erst nach 1,35 s): mit der alten Frist rot, mit
    derselben Meldung wie in den drei Läufen, mit der neuen grün; auch mit 4 s Verspätung grün. Gilt die
    Pipe im Code nach der langen Frist immer als belegt, ist der Test weiter rot. Die Klasse 14 Tests,
    0 rot. **Was bleibt:** eine Frist bleibt es; ein Rechner, der das Aufräumen um mehr als 4,5 Sekunden
    verzögert, macht den Test wieder rot. Ohne Frist ginge es nur, wenn der Client sagte, wann er zum
    zweiten Mal wartet – das wäre eine Änderung am Code für einen Test.

### Aus dem Review vor dem vierten Push (2026-12-15)

Drei Befunde, alle mittel; keiner zu Sicherheit oder Datenverlust. Der dritte traf den eben gebauten
Punkt 51 und ist in seinem neuen Teil behoben (Punkt 54); der Rest steht als offene Punkte hier.

54. [erledigt] [Claude-prüfbar] **Schweigt `git` ganz, lud die Ansicht die Worktrees neu und zeigte „Kein Git-Repo".**
    Mit Punkt 51 gehörte das neue Feld zu dem, woran die Ansicht „Projekte" erkennt, dass sie die Worktrees
    neu laden muss. Fiel `git` für ein gezeigtes Projekt aus, lud sie neu, das Laden scheiterte an
    demselben `git`, und unter „Worktrees" stand „Kein Git-Repo, oder git fehlt" – neben dem richtigen
    Hinweis. *Ergebnis:* das Feld gehört nicht mehr dazu; solange `git` schweigt, bleibt die zuletzt
    geladene Tabelle stehen. *Nachweis:* kein Test – an die Stelle reicht keiner. Am laufenden Fenster
    gegen einen Probe-Dienst gesehen, mit einem `git`, das auf keinen Aufruf antwortet: Hinweis und
    Tabelle stehen nebeneinander, die Meldung kommt nicht. Die Probe zu Punkt 51 hatte nur `status`
    scheitern lassen und den Fehler deshalb nicht gezeigt.
55. [erledigt] [Claude-prüfbar] **Wer ein Projekt erst auswählt, während `git` hängt, liest „Kein Git-Repo, oder git
    fehlt".** `worktree.list` fragt `git`, ob der Ordner ein Arbeitsbaum ist, und unterscheidet eine
    abgelaufene Frist nicht von einem Nein (`-32008`). Das bestand vor Punkt 51; seither steht die Meldung
    neben dem Hinweis, der es besser weiß. Am Fenster gesehen (dieselbe Probe wie Punkt 54). Erst der
    Nachtrag zu Vertrag 0004 zur Abnahme – was `worktree.list` und die Ansicht sagen, wenn `git` nicht
    antwortet –, dann der Bau. *Ergebnis:* Nachtrag N54 (abgenommen am 2026-12-15) und gebaut: die
    Worktree-Befehle antworten mit dem eigenen Code `-32020` „git antwortet nicht: <Ordner>", das Projekt
    trägt danach `gitUnanswered`, der Dienst liest mit dem nächsten Takt neu, und die Ansicht schreibt
    „git antwortet gerade nicht. Die Worktrees lassen sich im Augenblick nicht lesen." *Nachweis:* in
    Vertrag 0004 unter N54 – 27 neue Tests (`WorktreeUnansweredTests`, `WorktreeLoadTests`, einer in
    `ProjectCommandTests`), eine Gegenprobe mit 33 Veränderungen, jede rot gemeldet, und die Ansicht am
    laufenden Fenster gegen einen Probe-Dienst.
56. [Claude-prüfbar] **Ein Aufruf, der auf seine Reihe wartet, zählt beim Verdrängen schon mit** (`OutputDrain`,
    N37 h). Er trägt seinen Befehl ein, bevor er an der Reihe ist. Der Aufruf vor ihm verdrängt deshalb
    für beide, in seiner eigenen Frist: lässt sich ein alter Leser erst kurz vor deren Ende anhalten und
    der nächste nicht mehr, weicht er zuletzt selbst – obwohl die Frist des Wartenden für den zweiten
    gereicht hätte. Verdrängt wird dann einer zu viel, nie einer zu wenig; die Grenze hält. Braucht zwei
    Befehle, die binnen zwei Sekunden enden, und Leser, die sich fast die ganze Frist nicht anhalten
    lassen. Vorschlag aus dem Review: erst eintragen, wenn der Aufruf an der Reihe ist.
57. [Claude-prüfbar] **Der Release-Bau am eigenen Rechner ist nicht an den Tag gebunden** (aus Punkt 49). Die
    CI prüft die Version des Tags; das Archiv entsteht danach aus dem Arbeitsstand, der gerade da ist, und
    `scripts\publish.ps1` packt alles aus dem Ausgabeordner, auch was von einem früheren Bau dort liegt.
    Beide Programme können gültig signiert sein und trotzdem nicht dem Tag entsprechen. Vor dem ersten
    Release (Punkt 20) zu klären: der Bau vom Tag-Commit und von einem sauberen Stand, ein frischer
    Ausgabeordner, und die Fassung, die `tirnanog.exe` meldet, gegen die des Archivs.
58. [erledigt] [Claude-prüfbar] **Nach einem gescheiterten Laden blieb die Tabelle der Worktrees leer** (aus der
    zweiten Runde des Reviews, mittel; entstanden mit Punkt 54). Wurde ein Projekt gewählt, während `git`
    nicht antwortete, scheiterte das Laden (Punkt 55); antwortete `git` danach mit unverändertem Stand,
    verschwand die Meldung, aber nichts lud neu. *Ergebnis:* nach einem gescheiterten Laden lädt die
    Ansicht mit der nächsten Mitteilung zum Projekt noch einmal, auch bei gleichem Stand. *Nachweis:*
    kein Test – an die Stelle reicht keiner. Am laufenden Fenster gegen einen Probe-Dienst gesehen: ein
    Projekt gewählt, während `git` auf keinen Aufruf antwortete (Meldung aus Punkt 55), dann antwortete
    `git` wieder – die Tabelle stand da, die Meldung war weg. Am Stand davor nicht nachgestellt, nur am
    Code nachvollzogen. Der niedrige Befund derselben Runde (ein Satz in Punkt 48 widersprach Punkt 56)
    ist dort berichtigt.
59. [erledigt] [Claude-prüfbar] **Antwortet `git` wieder, während die Ansicht gerade neu lädt, bleibt die Meldung stehen**
    (aus der dritten Runde des Reviews, mittel; die Lücke in Punkt 58). Nach einem gescheiterten Laden
    kann schon eine Mitteilung zu einem anderen Projekt den neuen Versuch auslösen. Kommt die Mitteilung,
    dass `git` wieder antwortet, während dieser Versuch läuft, wird sie übergangen; scheitert der Versuch
    danach noch an seiner Frist, stehen „Kein Git-Repo, oder git fehlt" und die leere Tabelle da, bis sich
    am Projekt etwas ändert oder es neu gewählt wird. Das Fenster dafür ist die Frist eines `git`-Aufrufs
    (zehn Sekunden). Nicht nachgestellt, am Code nachvollzogen. Gehört mit Punkt 55 zusammen: sagt
    `worktree.list`, dass `git` nicht geantwortet hat, statt „kein Repo", kann die Ansicht danach gezielt
    noch einmal laden. Vorschlag aus dem Review: die Rückkehr während eines laufenden Versuchs merken und
    bei dessen Scheitern einmal nachladen. *Ergebnis:* so gebaut, mit Punkt 55 (Vertrag 0004, N54 g): die
    Entscheidung liegt im Modell der Ansicht (`WorktreeLoad`) und nicht mehr im Fenster. Dazu geschlossen
    ist die Lücke daneben, die das Review nicht nannte: fällt `git` nur zwischen zwei Takten aus, bekam das
    Projekt das Feld nie, und keine Mitteilung löste ein neues Laden aus – jetzt setzt der Befehl selbst
    das Feld (N54 c). *Nachweis:* `WorktreeLoadTests` spielt die Reihenfolge durch (Rückkehr während des
    Ladens, dann der Fehler); am Fenster ist nur der kurze Ausfall nachgestellt, diese Reihenfolge nicht.

### Aus dem Review vor dem fünften Push (2026-12-15)

Codex (`gpt-6.3-astra`) hat die Punkte 55 und 59 geprüft und vier mittlere Befunde genannt, alle aus dem
Lesen des Codes, keiner nachgestellt. Keiner hält nach der Regel den Push auf. Entscheidung des Nutzers vom
2026-12-15: die beiden zur Ansicht und zur Kennung beheben, dann pushen.

60. [erledigt] [Claude-prüfbar] **Kamen „schweigt" und „antwortet wieder" in einem Schub, blieb die Tabelle
    leer** (mittel; die Lücke in Punkt 59). Das Fenster reicht mehrere Mitteilungen am Stück herein und
    zeichnet erst danach; das Modell der Ansicht sah den Wechsel dann nicht und wartete nach `-32020` auf
    eine Mitteilung, die schon gekommen war. *Ergebnis:* das Modell merkt sich den zuletzt gemeldeten Stand
    statt des Wechsels. Sagt das Projekt nach einem `-32020` „antwortet", lädt die Ansicht gleich noch
    einmal; sagt es „ohne Antwort", wartet sie auf die Mitteilung. Damit lädt sie auch dann nach, wenn die
    Mitteilung des Dienstes ganz ausblieb (Punkt 62). *Nachweis:* `WorktreeLoadTests`, vier Tests zu dieser
    Stelle; Gegenprobe mit fünf Veränderungen, jede rot gemeldet. Nicht am Fenster nachgestellt.
61. [erledigt] [Claude-prüfbar] **Ein Befehl, der sein Projekt überlebt, teilte es unter der Kennung des
    Nachfolgers mit** (mittel). Wird ein Projekt entfernt und ein anderer Ordner unter derselben Kennung
    angelegt, während ein Worktree-Befehl auf `git` wartet, teilte der Befehl danach das alte Projekt mit,
    und die Oberfläche zeigte unter der Kennung wieder den alten Ordner. Die Schwäche bestand beim Takt
    schon vorher; mit Punkt 55 kam ein zweiter Weg dorthin. *Ergebnis:* mitgeteilt wird nur der Eintrag,
    den der Dienst unter der Kennung gerade führt. *Nachweis:* ein Test in `WorktreeUnansweredTests` über
    den Dienst mit zwei Clients; Gegenprobe: ohne die Prüfung ist er rot.
62. [Claude-prüfbar] **Liest der Takt genau zwischen dem Setzen des Feldes und dem Mitteilen fertig, geht
    die Mitteilung verloren** (mittel; `ProjectManager.Unanswered`). Der Befehl setzt `gitUnanswered` unter
    dem Riegel und teilt danach mit; antwortet `git` einem Lesen genau dazwischen, steht das Feld schon
    wieder auf „antwortet", und keiner der beiden teilt etwas mit. Der Client bekommt `-32020` ohne
    `project.changed`. Für die Ansicht ist die Folge mit Punkt 60 geschlossen (sie lädt dann nach); N54 c
    sagt aber zu, dass mitgeteilt wird. Dazu gehört die Reihenfolge zweier Mitteilungen, die fast
    gleichzeitig entstehen: sie ist nirgends gesichert. Vorschlag aus dem Review: Zustandswechsel und
    Mitteilung je Projekt in eine Reihenfolge bringen. Nicht nachgestellt.
63. [erledigt] [braucht Nutzer/Unreal/Hardware] **„Mitgeteilt, bevor der Fehler zurückkommt" ist auf der Leitung nicht
    gesichert** (mittel; N54 c). Mitteilungen laufen im Dienst über eine Warteschlange, die Fehlerantwort
    wird direkt geschrieben; welche zuerst beim Client ankommt, ist nicht festgelegt. Die Ansicht hält
    beide Reihenfolgen aus. Der Test dazu (`The_project_is_told_as_unanswered_before_the_error_comes_back…`)
    hing damit am Zeitverhalten und wurde im Prüflauf unter Windows vor dem Push einmal rot (2724 Tests,
    1 fehlgeschlagen): der Fehler kam vor der Mitteilung. Zu entscheiden war: N54 c ohne zugesicherte
    Reihenfolge fassen oder die Reihenfolge im Dienst sichern (ein Umbau am Schreiben auf die Pipe).
    *Entscheidung des Nutzers vom 2026-12-15:* ohne Reihenfolge. *Ergebnis:* N54 c sagt, dass mitgeteilt
    wird, und sichert keine Reihenfolge gegenüber dem Fehler zu; der Test heißt
    `The_project_is_told_as_unanswered_and_keeps_its_git_state` und wartet auf die Mitteilung.

Die zweite, enge Runde (`gpt-6.3-astra`) hat die Behebungen geprüft: Punkt 60 für den Schub behoben,
N54 c und der Test stimmen mit dem Dienst überein, Punkt 62 richtig als offen geführt. Zwei mittlere
Befunde kamen dazu, keiner hält den Push auf. Entscheidung des Nutzers vom 2026-12-15: den zur verdeckten
Ansicht beheben, dann pushen, ohne dritte Runde.

64. [erledigt] [Claude-prüfbar] **Verdeckt fragte die Ansicht den Dienst immer wieder** (mittel; ein Fehler
    aus der Behebung von Punkt 60). Wechselte der Nutzer den Reiter, während ein Laden lief und `git` hing,
    sah die verdeckte Ansicht die Mitteilung „ohne Antwort" nicht mehr und lud nach jedem `-32020` gleich
    neu – ein Aufruf von `git` je Frist, bis es wieder antwortete. *Ergebnis:* verdeckt lädt die Ansicht
    nicht nach; das Modell merkt sich das Laden, und der nächste Blick auf das Projekt holt es nach, sobald
    das Projekt sagt, `git` antworte. *Nachweis:* zwei Tests in `WorktreeLoadTests`; Gegenprobe mit zwei
    Veränderungen, beide rot gemeldet. Die Zeile im Fenster selbst (`IsVisible`) erreicht kein Test, und am
    Fenster ist es nicht nachgestellt. Diese Behebung hat kein Review gesehen.
65. [Claude-prüfbar] **Zwischen der Prüfung „ist das noch der geführte Eintrag?" und dem Versand kann das
    Projekt ersetzt werden** (mittel; der Rest von Punkt 61, `ProjectManager.Publish`). Geprüft wird unter
    dem Riegel, mitgeteilt danach. Entfernt ein anderer Client das Projekt genau dazwischen und legt einen
    anderen Ordner unter derselben Kennung an, kommt die alte Mitteilung nach der neuen an, und die
    Oberfläche zeigt wieder den alten Ordner, bis sie neu liest. Das Fenster ist um Größenordnungen enger
    als in Punkt 61 (dort die ganze Frist von `git`). Gehört mit Punkt 62 zusammen: beide verlangen, dass
    Zustandswechsel und Mitteilung je Projekt in einer Reihenfolge laufen. Nicht nachgestellt.

### Aus der CI nach dem fünften Push (2026-12-15)

Der Lauf zu `38b81da` war im Job `verify (windows-latest)` zweimal rot, je mit einem anderen Test (2726
Tests, je 1 fehlgeschlagen); Ubuntu, `brokkr-check` und `security` grün. Keiner der beiden Tests und keine
Datei, die sie prüfen, war in dem Push geändert.

66. [erledigt] [Claude-prüfbar] **Zwei Tests hängen an der Geschwindigkeit des Rechners** (wie Punkt 43).
    (a) `WorktreeGitAnswerTests.A_worktree_whose_changes_cannot_be_read_is_not_removed_without_force(silent:
    True)`: wo `git` schweigen soll, gibt die Klasse ihm zwei Sekunden – für jeden Aufruf, auch für die, die
    antworten sollen. Auf dem Windows-Rechner der CI (Testschritt 8 min 46 s, hier 43 s) lief sie bei der
    Liste der Worktrees ab, und der Dienst sagte zu Recht „git antwortet nicht". (b)
    `HostLeftoverTests.After_a_command_whose_child_keeps_the_output_open_it_is_read_aside_until_the_child_ends(name:
    "ausgabe")`: gleich nach dem Aufruf hingen noch zwei Leseaufträge an ihm (erwartet null). Der Test
    brauchte 4,45 s, das sind die zwei Sekunden des Aufrufs und die zwei, die der Dienst am Ende auf ein
    abgebrochenes Lesen wartet (`ChildOutput`): vermutlich wurde das Abbrechen dort nicht fertig, und der
    Dienst nahm seinen anderen Weg – er schließt die Leitung, sobald ihr Leser zurückkommt, und legt nichts
    beiseite. *Ergebnis:* nur in den Tests. (a) Jeder Aufruf der Klasse, dem `git` antworten soll, wird
    wiederholt, solange der Dienst `-32020` sagt (er hat dann nichts geändert, N54 b), und die Liste, die
    „sauber" zeigen soll, bis sie es tut – längstens 60 s; ein Dienst, der falsch antwortet, bleibt rot,
    nur später. (b) Der Test macht bis zu drei Versuche; einer zählt nicht, wenn nach einer Sekunde noch
    ein Leseauftrag am Aufruf hängt oder abseits nicht gelesen wird, der dritte zählt, wie er ausgeht.
    *Nachweis:* (a) nachgestellt mit einer Liste der Worktrees, die einmal länger braucht als die Frist:
    vorher derselbe Test rot mit der Meldung aus der CI (13 Tests, 1 rot), danach 13 Tests, 0 rot; das
    Skript dafür ist nicht im Repo. Gegenprobe mit den zwölf Veränderungen aus Schritt 30: 12 von 12 rot;
    drei davon brauchen jetzt 142 bis 263 s statt 40 s, weil die Tests auf eine Antwort warten, die nie
    stimmt. (b) **nicht nachgestellt**: die Ursache ist aus der Dauer geschlossen, nicht gesehen. Neben 32
    rechnenden Prozessen waren die beiden Klassen vor der Änderung in 5 von 5 Läufen grün, der ganze
    Testlauf auf zwei Kernen (176 s) und auf einem (347 s) auch – die Langsamkeit der CI ließ sich über die
    Rechenzeit nicht nachstellen. **Der Preis bei (b):** ein Fehler im Dienst, der das Beiseitelegen nur
    manchmal verhindert, fällt seltener auf; einer, der es immer verhindert, weiterhin. **Berichtigt in
    Punkt 69:** die Ursache von (b) war eine andere, die drei Versuche halfen nicht und sind zurückgenommen.
67. [Claude-prüfbar] **Dieselbe Annahme steckt in weiteren Tests** (aus Punkt 66, nicht geändert). (a) Die
    kurze Frist für Aufrufe, die antworten sollen: `WorktreeUnansweredTests` (das Anlegen von Projekt und
    Worktree vor jedem Test) und `ProjectCommandTests.New_with_worktree_says_that_git_does_not_answer`;
    in `WorktreeUnansweredTests` zählen Tests zudem Zeilen im Protokoll und Mitteilungen, ein Wiederholen
    wie in Punkt 66 a reicht dort nicht. (b) Das Nachsehen gleich nach dem Aufruf in `HostLeftoverTests`:
    `Beyond_the_limit…` (`LeftoverReads` 2) und `After_a_command_that_was_ended_for_taking_too_long…`
    (`OpenReads` 0). (c) Ob die zwei Sekunden, die der Dienst auf ein abgebrochenes Lesen wartet, auf
    einem langsamen Rechner zu knapp sind, ist eine Frage an den Dienst, nicht an die Tests; dazu müsste
    der Fall erst gesehen sein. Rot war keiner dieser Tests in der CI.
68. [Claude-prüfbar] **Drei Befunde aus dem Review zu Punkt 66** (Codex, `gpt-6.3-astra`, zu `9977a66`; am
    Code gelesen, keiner hält den Push auf). (a) Mittel: die Grenze von 60 s in `AnsweredAsync` greift erst
    nach der Antwort des Dienstes; bleibt eine Antwort bei offener Pipe ganz aus, wartet der Test ohne
    Grenze. Das galt für dieselben Aufrufe schon vor Punkt 66 – sie bekommen nur das Abbruchzeichen des
    Testlaufs –, die Wiederholung hat es nicht behoben. Vorschlag: ein Abbruchzeichen mit der Frist für
    die ganze Wiederholung. (b) Niedrig: das Wiederholen, bis die Liste „sauber" zeigt, verdeckt eine
    falsche erste Antwort – auch dort, wo `git` nur scheitert und die lange Frist gilt. Vorschlag: nur
    mit der kurzen Frist wiederholen. (c) Niedrig: braucht `worktree add` oder `worktree remove` selbst
    länger als die kurze Frist, sagt der Dienst `-32009`, und das wiederholt der Test zu Recht nicht; die
    Abhängigkeit vom Rechner bleibt dort. *Stand:* (b) ist mit Punkt 69 behoben, (a) und (c) sind offen.
69. [erledigt] [Claude-prüfbar] **Dem Testprozess gehen auf dem Windows-Rechner der CI die Arbeitsfäden
    aus** (die Ursache hinter Punkt 66). Auch der Lauf zu `9977a66` war dort rot, mit einem dritten Test:
    `GitChildTests.After_a_call_whose_child_keeps_the_output_open_it_is_read_aside_until_the_child_ends`,
    wieder „zwei Leseaufträge statt null" nach rund vier Sekunden. Vor dem fünften Push war der Job in
    12 Läufen einmal rot, danach in 3 von 3; der rote Lauf zu `9977a66` lief auf demselben Abbild und
    mit derselben .NET-Fassung wie die grünen davor (`windows-2025-vs2026` 20261207.335.1, .NET 10.0.405),
    der zu `38b81da` auf einem neueren Abbild (20261213.340.1). *Gesehen:* mit höchstens sechs Arbeitsfäden
    (`DOTNET_ThreadPool_ForceMaxWorkerThreads=6`, vier Kerne) wird der Lauf hier rot mit genau diesen
    Meldungen an genau diesen Zeilen – 19 Tests, darunter alle drei Fälle aus Punkt 66 b trotz der drei
    Versuche und der Test aus `GitChildTests`. Alle Testklassen teilen sich einen Prozess; jeder Aufruf
    eines Skripts belegt beim Lesen der zwei Ausgaben zwei Arbeitsfäden, im Dienst dazu den des Aufrufs.
    Der Rechner der CI hat vier Kerne, also beginnt der Prozess mit vier Fäden, und neue kommen etwa
    einer je Sekunde – langsamer als die Fristen. Ein abgebrochenes Lesen wird dann nicht in den zwei
    Sekunden fertig, die der Dienst darauf wartet, und eine Antwort kommt später als die kurze Frist
    (Punkt 66 a). *Ergebnis:* nur an den Tests. Der Testprozess beginnt mit 32 Arbeitsfäden
    (`ThreadPoolMinThreads` in der Projektdatei der Tests). Die drei Versuche aus Punkt 66 b sind
    zurückgenommen, `HostLeftoverTests` ist wieder wie vor Punkt 66; das Wiederholen aus Punkt 66 a bleibt,
    für die Liste, die „sauber" zeigen soll, nur noch mit der kurzen Frist (Punkt 68 b). **Nicht
    gezeigt:** dass die Einstellung den Lauf in der CI grün macht – das zeigt erst die CI. Hier ließ sich
    der Engpass nur mit der harten Deckelung erzeugen, und gegen die hilft ein höherer Beginn nicht; mit
    erzwungenem Beginn bei zwei Fäden blieb der Lauf auf vier Kernen grün (2 von 2), ohne auch. **Nicht
    geklärt:** warum es mit dem fünften Push kippte; er bringt zwölf Tests mit stummem `git` über den
    Dienst (`WorktreeUnansweredTests`), aber gemessen ist der Zusammenhang nicht. Die Versuche mit
    Rechenlast aus Punkt 66 zeigten etwas anderes: neben sechzehn rechnenden Prozessen auf denselben vier
    Kernen wurden 20 Tests rot, weil Skripte ihre zwei Sekunden überzogen.
70. [Claude-prüfbar] **`HostLeftoverTests.With_a_limit_of_zero_nothing_is_read_aside` ist auf zwei Kernen
    mit vier Klassen zugleich manchmal rot** (gesehen beim Nachstellen zu Punkt 69; in der CI nie). Nach
    dem Aufruf hängt noch ein Leseauftrag an ihm (erwartet null): vermutlich ließ sich eines der beiden
    Lesen in den zwei Sekunden nicht abbrechen. Vor der Einstellung aus Punkt 69 in 2 von 4
    Läufen, danach in 2 von 10, immer dieser Test und kein anderer. Ob das am Platz des Tests im Lauf
    liegt oder am Weg mit der Grenze null, ist offen; im Dienst ist der Fall vorgesehen (`ChildOutput`
    schließt die Leitung dann, sobald ihr Leser zurückkommt), der Test lässt ihn nicht zu.
71. [Claude-prüfbar] **Jeder Aufruf von `git` oder einer CLI belegt im Dienst Arbeitsfäden, solange er
    läuft** (aus Punkt 69; eine Frage an den Dienst). Zwei für das Lesen der Ausgaben, einen für den
    Aufruf selbst. Liest der Takt viele Projekte zugleich, oder hängt `git`, können sie auf einem kleinen
    Rechner auch dem Dienst ausgehen; Antworten an Clients warten dann. Nicht nachgestellt, im Betrieb
    nicht gesehen. Zu klären: ob der Dienst gleichzeitige Aufrufe begrenzen oder auf eigenen Fäden lesen
    soll.
72. [erledigt] [Claude-prüfbar] **Der Zähler der offenen Leseaufträge sinkt einen Augenblick nach dem
    Aufruf** (mittel; aus dem Review zu Punkt 69, Codex `gpt-6.3-astra`, am Code gelesen). `ChildOutput`
    wartet am Ende des Aufrufs auf die Leseaufgaben; heruntergezählt wird in einer Fortsetzung dieser
    Aufgaben, und die läuft nach dem Wecken des Wartenden. Der Aufruf kann also zurück sein, bevor der
    Zähler null zeigt – auch wenn das Abbrechen gelang und beide Leitungen richtig beiseitegelegt sind.
    Mehr Arbeitsfäden (Punkt 69) ändern das nicht. Entscheidung des Nutzers vom 2026-12-15: beheben, dann
    pushen, ohne weitere Runde. *Ergebnis:* nur an den Tests. Wo `GitChildTests` und `HostLeftoverTests`
    gleich nach einem Aufruf null erwarteten (sieben Stellen, darunter die zwei aus der CI), warten sie
    jetzt höchstens eine Sekunde darauf (`Limits.Settle`); die Zahl der beiseitegelegten Leitungen wird
    weiter sofort und genau geprüft. Die zwei Stellen, die erst nach einem anderen Warten nachsehen,
    bleiben (eine davon ist Punkt 70). **Nicht gezeigt:** der Fall selbst – er ist nicht nachgestellt; und
    ob er oder der Engpass aus Punkt 69 die Läufe in der CI rot machte, ist nicht getrennt. Diese
    Behebung hat kein Review gesehen.
73. [Claude-prüfbar] **Eine Shell im ConPTY schreibt manchmal lange nichts** (aus dem Lauf der CI zu
    `0023826`; Ursache offen). Der erste Versuch des Jobs `verify (windows-latest)` war rot (2726 Tests,
    2719 bestanden, 1 fehlgeschlagen, 6 übersprungen):
    `EndToEndTests.A_real_shell_runs_in_a_session_and_answers_what_is_typed` – die wirkliche PowerShell in
    der Sitzung zeigte in 30 s nicht, was getippt wurde; der Test brauchte 37,8 s, hier braucht er 1,0 s.
    Die Wiederholung desselben Jobs war grün (2726 / 2720 / 0 / 6), beide Versuche auf demselben Abbild.
    Die drei Tests aus den Punkten 66, 69 und 72 waren in beiden Versuchen grün. Danach hier einmal
    dasselbe Bild an anderer Stelle: `ConPtyTests.Kill_ends_the_whole_process_tree` im Prüflauf rot
    (2726 / 2718 / 1 / 7), die PowerShell im ConPTY schrieb in 20 s ihre Zeile nicht; in zwölf Läufen
    gleich danach nicht wieder (12 von 12 grün, je 2726 Tests). *Nicht bekannt:* ob die Shell nur langsam
    begann oder nichts schrieb – beide Tests verwarfen, was sie bis dahin gelesen hatten. Und ob es mit
    Punkt 69 zusammenhängt: vor den 32 Arbeitsfäden ist keiner der beiden Tests rot gesehen worden, weder
    hier noch in der CI, danach jeder einmal; gemessen ist der Zusammenhang nicht, und zwei
    Fälle tragen keinen Schluss. *Getan (nur an den Tests):* beide sagen bei abgelaufener Frist, was aus
    dem ConPTY kam; `EndToEndTests` wartet 60 s statt 30 (`Limits.Answer`). Die längere Frist ist eine
    Vermutung, die Ausgabe ist der Nachweis beim nächsten Mal. *Nachweis:* mit einer Marke, die nie kommt,
    wird der Test nach 60 s rot und zeigt die ganze Ausgabe der Shell (1 Test, 1 rot); danach
    zurückgenommen. **Offen:** die Ursache. Kommt es wieder, entscheidet die gezeigte Ausgabe, ob es an
    der Frist liegt, am Starten der Shell oder am Weg der Eingabe im Dienst.

## Risiken

- Die Befunde 7 bis 12 und 14 stammen aus einem Lesen des Codes, nicht aus einem Lauf. Einer oder mehrere
  können sich als unzutreffend erweisen; dann wird nichts gebaut.
- Befund 9 kann eine Änderung an der Art erzwingen, wie der Hub `.cmd`-Starter von CLIs aufruft (npm legt
  solche an). Das berührt jede CLI, die über npm installiert ist, und braucht eine Probe mit einer
  Wegwerf-Konfiguration.
- Befund 7 lässt sich über die Schnittstelle von .NET nicht mit einem Schalter beheben; es braucht eine
  Zugriffsregel oder einen eigenen Aufruf von Windows. *Eingetreten und erledigt (Schritt 1):* die
  Zugriffsregel reichte in der Probe nicht, es ist der eigene Aufruf geworden.

## Prüfliste für den Nutzer

**Stand 2026-12-15:** entschieden sind die Nummern 2, 3, 4 und 8 dieser Liste und aus Nummer 7 die Fragen
zu N36, N37, N37 g und N48 (siehe „Entscheidungen des Nutzers vom 2026-12-15"). Offen bleiben die Abnahme
der übrigen Nachträge aus den Nummern 1 und 7 und die Nummern 5 und 6.

1. Die Nachträge abnehmen, die vor dem Push entstanden sind: Vertrag 0003 (Nachtrag vom 2026-12-12),
   Vertrag 0004 N45, Vertrag 0008 N93 bis N95, Vertrag 0009 N28.
2. Schritt 10 entscheiden (Signieren eines Release). Beide Wege stehen in `docs/runbooks/signing.md`.
3. Schritt 11 entscheiden (Vertrag „entfernte Rechner"). Dazu seit Schritt 9: ob ein Release bis dahin
   überhaupt Linux-Archive tragen soll – sie enthalten nur eine Befehlszeile ohne Dienst.
4. Schritt 12 entscheiden (Beispielpfade).
5. Wissen: die Korrekturen aus der zweiten Runde (Commit nach `bfca98b`) hat kein Review mehr gesehen; die
   Markierung für den Push nennt das Review deshalb als übersprungen.
6. Beim ersten Tag `v*` den Lauf des Release-Workflows ansehen (Punkt 20).
7. Die Nachträge abnehmen, die beim Abarbeiten dieses Plans entstanden sind: Vertrag 0001 (Nachtrag vom
   2026-12-13 zur Kurzform je Plattform), Vertrag 0002 (Zeile `-32603`
   unter „Fehler"; Nachtrag vom 2026-12-13 zur Frist der Anmeldung, mit der Abweichung für
   `serve --stop`; zweiter Nachtrag vom 2026-12-13 zum Annehmen, das scheitert; Nachtrag vom 2026-12-14 zur Pipe ohne freie Instanz; zweiter Nachtrag vom 2026-12-14 aus dem Review vor dem Push; dritter Nachtrag vom 2026-12-14: nur „nicht gefunden" heißt „kein Dienst da"), Vertrag 0003 (Nachtrag zu B5, mit der Ergänzung vom 2026-12-14 zum leeren Namen), Vertrag 0004 N46 bis N52 mit der Ergänzung N51 e (bei N48: dass ein ändernder `git`-Aufruf seinen Exitcode behält, anders als im Rechnerzugang; bei N49: die Zeile im Protokoll des Dienstes; N50 folgt deiner Entscheidung vom 2026-12-14), Vertrag 0006 N30 bis N37 (bei N36 dazu: ob der Rechnerzugang den Exitcode eines
   Befehls mitgeben soll, dessen Ausgabe nicht zu Ende war; bei N37: ob die Grenze von 16 Befehlen passt; bei N37 g: ob der neue Befehl weichen soll, wenn sich ein alter nicht anhalten lässt – daran hängt Punkt 47), Vertrag 0009
   N29 a bis g.
8. Punkt 29 entscheiden: ob ein Client sehen soll, dass der Git-Stand eines Projekts alt ist, weil `git`
   nicht antwortet (seit Schritt 28 gilt dann der letzte bekannte Stand weiter). Dazu Punkt 31: ob die
   Oberfläche einen Worktree entfernen können soll, dessen Änderungen sich nicht feststellen lassen.
