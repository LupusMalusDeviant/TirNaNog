# Vertrag 0001 – Grundriss von TirNaNog

Status: **Abgenommen** · 2026-12-09 · offene Punkte 1 und 3 entschieden am 2026-12-09 · Grenzen 3 und 4
erweitert durch Vertrag 0004 (abgenommen am 2026-12-09) · Grenze 4 erweitert durch Vertrag 0006 (abgenommen
am 2026-12-10) · Grenzen 3 und 4 und der Begriff „Modell-Quelle" erweitert durch Vertrag 0008 (abgenommen
am 2026-12-11) · Nachtrag vom 2026-12-12 (unten, **zur Abnahme**): Argumente an ein Skript kommen wörtlich an
· Nachtrag vom 2026-12-13 (unten, **zur Abnahme**): die Kurzform gibt es je Plattform einmal, `tnn.cmd` unter
Windows und das Shell-Skript `tnn` sonst

Das Projekt beginnt mit diesem Vertrag, nicht mit Code. Er legt fest, was TirNaNog tut und wo die Grenzen
seiner Module liegen. Jede spätere Schnittstelle bekommt einen eigenen Vertrag (`brokkr add contract <Name>`).

## Zweck

Tír na nÓg ist **eine Oberfläche für alle Agent-CLIs**. Der Nutzer führt Claude Code, Codex, OpenCode und AGY
(später weitere) aus einer Windows-Anwendung, sieht jede CLI als echtes Terminal und über allen Sitzungen
ihren Zustand, den Verbrauch der Abos, die Projekte und die gemeinsamen Skills und MCP-Server.

Benutzt wird es von einem Nutzer auf einem Windows-Rechner, unter seinem eigenen Login.

**Ausdrücklich nicht Teil davon:**

- Kein eigener Agent, keine eigene Modell-Schleife, kein Aufruf einer Anbieter-API (ADR 0001, ADR 0004).
- Kein Nachbau der CLI-Oberflächen; jede CLI sieht aus wie sie selbst.
- Kein MCP-Gateway (das ist Bifröst) und kein Projekt-Generator (das ist Brokkr); beide werden benutzt.
- Keine Durchsetzung von Hausregeln; der Hub zeigt Gates an, Brokkr setzt sie durch (ADR 0007).
- Kein Mehrbenutzer-Betrieb, kein Zugriff über das Netz in Meilenstein 1.

Entscheidungen dahinter: ADR 0001 bis 0007 in `docs/adr/`.

## Begriffe

| Begriff | Bedeutung |
|---|---|
| Harness | Eine Agent-CLI (Claude Code, Codex, OpenCode, AGY, …) |
| Modell-Quelle | Woher das Modell kommt: ein Abo der CLI oder ein lokaler Endpunkt (Ollama, llama-server, Strata) |
| Profil | Startbare Kombination aus Harness, optionaler Quelle, Modell, Argumenten und Umgebung |
| Projekt | Ein Ordner, in dem Sitzungen laufen; meist ein Git-Repo, oft ein Brokkr-Projekt |
| Sitzung | Eine laufende oder beendete CLI in einem Pseudo-Terminal, an ein Profil und ein Projekt gebunden |
| Zustand | `starting`, `idle`, `working`, `blocked`, `done`, `exited`, `failed` (Vertrag 0003) |
| Signal | Meldung einer CLI über einen Zustandswechsel, über `tirnanog signal` an den Dienst gegeben |

## Module und Grenzen

Zwei Programme, eine Solution. Abhängigkeiten zeigen nur nach unten; Architekturtests halten das fest.

| Modul | Aufgabe | Spricht mit |
|---|---|---|
| `TirNaNog.Core` | Begriffe oben als Typen, Zustandsautomat, Regeln des Abo-Schutzes. Keine Ein-/Ausgabe. | – |
| `TirNaNog.Protocol` | Nachrichten und Datentypen des Dienst-Protokolls (Vertrag 0002), JSON über Quellgenerator. | Core |
| `TirNaNog.Pty` | Pseudo-Terminal unter Windows (ConPTY), Prozessstart, Ausgabepuffer je Sitzung. | – |
| `TirNaNog.Adapters` | Je Harness ein Adapter (Vertrag 0003): erkennen, Start bauen, Signale deuten, Verbrauch lesen. | Core |
| `TirNaNog.Dienst` | Sitzungsverwaltung, Pipe-Server, Signalannahme, Datenhaltung (SQLite). | Core, Protocol, Pty, Adapters |
| `TirNaNog` (Programm) | Befehlszeile `tirnanog` (kurz `tnn`): `serve`, `ls`, `new`, `send`, `stop`, `signal`. Native AOT. | Dienst, Protocol |
| `TirNaNog.App` (Programm) | WPF-Oberfläche: Übersicht, Terminals (WebView2 mit xterm.js), Einstellungen. Client des Dienstes. | Protocol |

Harte Grenzen:

1. **Die Oberfläche kennt keinen Adapter und kein Pseudo-Terminal.** Alles läuft über das Protokoll.
2. **Adapter schreiben nicht in Dateien des Nutzers.** Sie liefern Startangaben und deuten Signale. Was beim
   Start mitgegeben wird, liegt im eigenen Datenordner oder in Argumenten und Umgebung der Sitzung.
3. **Dauerhafte Änderungen außerhalb des eigenen Datenordners** (MCP-Eintrag, Skill-Abgleich) macht nur das
   Abgleich-Modul, und nur nach Anzeige und Freigabe durch den Nutzer.
4. **Sitzungen startet nur `TirNaNog.Pty`**, und nur interaktiv (Abo-Schutz, ADR 0001). Adapter dürfen
   daneben Auskunftsbefehle ohne Modell-Aufruf ausführen (`--version`, `agy usage`), sonst nichts.

Erweitert durch Vertrag 0004 (abgenommen am 2026-12-09): zu Grenze 3 darf der Dienst Git-Worktrees anlegen
und entfernen, wenn der Nutzer sie wählt; zu Grenze 4 darf er Modell-Quellen als Prozesse starten und `git`
für Auskunft und Worktrees aufrufen. Die genauen Regeln stehen dort.

Erweitert durch Vertrag 0005 (abgenommen am 2026-12-10): zu Grenze 2 darf der Dienst die Sitzungsdateien von
Codex lesen, nie schreiben; zu Grenze 4 ist `agy usage --json` der Auskunftsbefehl für den Verbrauch. Der
Dienst fragt dafür keinen Anbieter selbst und liest keine Zugangsdaten.

Erweitert durch Vertrag 0006 (abgenommen am 2026-12-10): das Abgleich-Modul aus Grenze 3 schreibt Skills
nur unter den Zielordner `~/.agents/skills`; zu Grenze 4 führt es nach Freigabe die `mcp`-Befehle der CLIs
aus (eintragen, entfernen) und auf Wunsch deren Lesebefehle. Einen Token fasst es dabei nie an.

Erweitert durch Vertrag 0008 (abgenommen am 2026-12-11): eine Modell-Quelle kann auch ein Endpunkt im Netz
sein; der Hub fragt ihn nie selbst. Zu Grenze 3 darf der Dienst nach Anzeige und Freigabe den Befehl eines
Paketverwalters oder den eigenen Befehl einer CLI zum Installieren, Aktualisieren und Entfernen starten; zu
Grenze 4 geschieht das als sichtbare Sitzung über `TirNaNog.Pty`, und als Auskunftsbefehl kommt der des
Paketverwalters für die neueste Fassung dazu. „Kein Zugriff über das Netz in Meilenstein 1" meint weiter den
Zugriff auf den Hub und bleibt.

Eigener Datenordner: `%LOCALAPPDATA%\TirNaNog\` (Datenbank, Protokolle, Sitzungspuffer, Startdateien).

## Schnittstellen nach außen

| Schnittstelle | Vertrag |
|---|---|
| Named Pipe zwischen Dienst und Clients (Oberfläche, Befehlszeile, später Dirigent) | 0002 |
| Adapter-Schnittstelle und Zustandsmodell | 0003 |
| Befehlszeile `tirnanog` | Teil von 0002 (jeder Befehl ist ein Protokollaufruf) |
| Profile, Projekte, Worktrees, Modell-Quellen | 0004 |
| Abo- und Limit-Übersicht | 0005 |
| Skill- und MCP-Abgleich | 0006 |
| Git-Hooks für Hausregeln | Vertrag in Brokkr, vor Stufe F |
| Anzeige der Gates an der Sitzung | 0007 |
| Beschriebene CLIs, ihre Verwaltung, Quellen im Netz | 0008 |

## Fehler und Grenzen

- **Dienst nicht erreichbar:** Oberfläche und Befehlszeile starten ihn selbst (`tirnanog serve`, abgekoppelt)
  und verbinden sich erneut; scheitert das, zeigen sie den Grund und beenden sich nicht still.
- **Protokollfassung passt nicht:** der Client verweigert die Arbeit mit einer klaren Meldung, welche Seite
  älter ist. Kein stilles Weiterarbeiten.
- **CLI nicht installiert oder nicht angemeldet:** das Profil ist sichtbar, aber nicht startbar, mit Grund.
  Die Anmeldung macht der Nutzer im Terminal der CLI; der Hub fasst keine Zugangsdaten an.
- **Absturz des Dienstes:** die CLIs enden mit (ihre Pseudo-Terminals gehören dem Dienst). Beim nächsten Start
  stehen die Sitzungen als `failed` mit dem Hinweis „Dienst beendet" in der Liste und lassen sich fortsetzen,
  wenn die CLI das kann.
- **Geheimnisse:** der Hub speichert keine Zugangsdaten und schreibt Umgebungsvariablen mit Schlüssel- oder
  Token-Namen nie in Protokolle. Eine Ausnahme vom „nicht anfassen", abgenommen am 2026-12-09 (Vertrag 0003,
  E2): das lokale Passwort eines CLI-eigenen Dienstes auf diesem Rechner (heute nur der Hintergrunddienst
  von OpenCode) liest der Dienst, um dessen Ereignisse zu hören – nur lesend, nur im Speicher, nie in
  Protokoll, Datenbank oder Mitteilung. Eine Ausnahme vom „nicht speichern", abgenommen am 2026-12-12
  (Vertrag 0009, ADR 0008): den Schlüssel einer Quelle, den der Nutzer selbst einträgt, legt der Dienst
  verschlüsselt hinter einem Passwort ab und gibt ihn nur der Sitzung, die an diese Quelle gebunden ist.

## Offene Punkte

1. **CI auf Linux – entschieden am 2026-12-09: Ubuntu bleibt.** Die Brokkr-Vorlage prüft auf Ubuntu und
   Windows. WPF und ConPTY gibt es nur unter Windows. Linux baut die ganze Solution und überspringt die Tests,
   die ConPTY oder die Pipe als Einzelinstanz-Sperre brauchen; Windows prüft alles (Einzelheiten unten,
   „Zu 1"). Verworfen: Ubuntu aus der CI nehmen.
2. **Befehlsname.** Die Vorlage hat `tir-na-nog` erzeugt; gewählt ist `tirnanog` mit Kurzform `tnn`. Der
   Name wird in Stufe A umgestellt.
3. **Start mit Windows – entschieden am 2026-12-09: nur bei Bedarf.** Der Dienst trägt sich nicht in den
   Autostart ein; die Oberfläche startet ihn, wenn keiner läuft. Nach einem Neustart des Rechners stehen die
   Sitzungen als fortsetzbar in der Liste. Das gilt für Meilenstein 1; ein Autostart wäre eine
   Vertragsänderung.

## Aus Stufe A: Stand der offenen Punkte

Stand 2026-12-09, nach dem Bau von Kern, Protokoll, Pseudo-Terminal, Adaptern, Dienst, Befehlszeile und
Oberfläche.

- **Zu 1, CI auf Linux – entschieden am 2026-12-09: so bleibt es.** Gebaut ist der Vorschlag, und er trägt
  weiter als gedacht: die ganze Solution baut unter Linux, auch `Pty`; nur die Tests, die ConPTY oder die Pipe
  als Einzelinstanz-Sperre brauchen, werden dort übersprungen (11 von 306 nach Stufe A, 11 von 491 nach
  Stufe B). Auch die Oberfläche (`TirNaNog.App`)
  baut unter Linux mit (`EnableWindowsTargeting`); gestartet wird sie dort nicht. Ihre Logik ohne Fenster
  (Posteingang, Benennungen) übersetzt das Testprojekt als Quelltext mit und prüft sie auf beiden Systemen.
- **Zu 2, Befehlsname – erledigt.** Das Programm heißt `tirnanog`, daneben liegt `tnn.cmd` als Kurzform
  (seit dem Nachtrag vom 2026-12-13 nur unter Windows, sonst das Shell-Skript `tnn`; siehe unten).
- **Neu: nicht mehr eine einzelne Datei.** SQLite bringt `e_sqlite3.dll` mit; sie liegt neben `tirnanog.exe`.
- **Neu: der Beispielbefehl `greet` der Vorlage ist entfernt;** er steht in keinem Vertrag.

### Oberfläche (Planschritt 8)

Gebaut ist das gewählte Layout „Leitstand": links der Posteingang nach Dringlichkeit (Braucht dich, Läuft,
Ruht, Beendet), in der Mitte ein Terminal, das sich in zwei nebeneinander teilen lässt, rechts der Kontext
der gewählten Sitzung. Was dabei über den ersten Text hinaus festgelegt wurde, hat der Nutzer am
2026-12-09 abgenommen:

1. **Programmname `TirNaNog.App.exe`.** `TirNaNog.exe` ginge unter Windows nicht neben `tirnanog.exe`
   (Dateinamen unterscheiden keine Groß- und Kleinschreibung). Beide Programme liegen in einem Ordner;
   die Oberfläche startet den Dienst aus `tirnanog.exe` daneben, ersatzweise aus dem Pfad in `TIRNANOG_EXE`.
2. **Der Datenordner wird im Protokoll-Modul ausgerechnet** (`DataPaths.Root()`, überschreibbar mit
   `TIRNANOG_DATA`), damit Dienst und Oberfläche denselben nennen. Die Oberfläche legt dort nur `webview\` an
   (Profilordner von WebView2); die Datenbank fasst sie nicht an.
3. **Die Terminal-Seite liegt als Dateien neben dem Programm** (`web\`, xterm.js 6.0.0 und addon-fit 0.11.0,
   Herkunft in `web\xterm\HERKUNFT.md`). WebView2 bekommt sie über einen erfundenen Rechnernamen, der nur
   auf diesen Ordner zeigt; jede andere Adresse wird abgewiesen, die Seite selbst verbietet per
   Content-Security-Policy alles außer den eigenen Dateien. Ein Test hält fest, dass sie nichts aus dem Netz lädt.
4. **Eine Sitzung steht in höchstens einem Terminal der Oberfläche.** Wer sie ein zweites Mal wählt, wird zu
   dem Terminal geführt, das sie schon zeigt (eine Verbindung hat je Sitzung einen Datenkanal, Vertrag 0002).
5. **Gesehen (`session.markSeen`) gilt, was in einem Terminal steht, während das Fenster vorn ist.**
6. **Beendete Sitzungen zeigen keine Ausgabe mehr,** nur Zustand und Anlass: der Dienst hält den Puffer,
   solange die Sitzung läuft. Ob die letzte Ausgabe aufbewahrt werden soll, ist eine offene Frage.
7. **Voraussetzungen auf dem Rechner:** .NET-10-Desktop-Laufzeit und WebView2-Laufzeit (mit Edge vorhanden).
   Fehlt WebView2, sagt die Oberfläche das in der Hinweisleiste.

Die Grenze „Oberfläche kennt keinen Adapter und kein Pseudo-Terminal" prüfen Tests an Projektdatei und
Quelltext (`AppBoundaryTests`); die Typen aus `Core` (Sitzung, Zustand) kommen über `Protocol` mit.

## Nachtrag vom 2026-12-12 – Argumente an ein Skript kommen wörtlich an (zur Abnahme)

Anlass ist Befund 9 des Reviews vor dem ersten Push (Plan 0006, Schritt 2). Er betrifft beide Wege, auf
denen der Hub ein Programm startet: Sitzungen und Wartungsbefehle über `TirNaNog.Pty`, Auskunftsbefehle
(Fassung, Verbrauch, der `mcp`-Befehl einer CLI, der Paketverwalter) über `SystemHost` im Dienst.

- **Was galt.** Ein Skript (`.cmd`, `.bat`) lief über `cmd.exe`, und die Argumente standen so in der
  Zeile, wie ein gewöhnliches Programm sie liest. `cmd.exe` liest anders: `&`, `|`, `<`, `>` und `^` gelten
  außerhalb von Anführungszeichen als Befehl, `\"` schützt ein Anführungszeichen nicht, und `%NAME%` wird
  auch innerhalb ersetzt. Ein Argument `x&befehl` führte deshalb `befehl` aus, ein Argument mit
  Anführungszeichen konnte aus seinem Paar ausbrechen, und `%OS%` kam als `Windows_NT` an. Skripte sind
  auf diesem Rechner die CLIs, die über npm kommen (Codex, OpenCode) und npm selbst. Der kürzeste Weg
  dorthin war eine MCP-Adresse mit `&` in der Abfrage: gezeigt wurde die Adresse, ausgeführt ihr Rest.
- **Was jetzt gilt.** Was der Hub als Argument zeigt, kommt beim Programm als genau dieses Argument an;
  `cmd.exe` führt nichts davon aus und ersetzt nichts darin. Die Zeile für `cmd.exe` baut eine Stelle für
  beide Wege (`CommandLine.BatchArguments` in `src/TirNaNog.Pty/CommandLine.cs`): jedes Argument, das mehr
  trägt als Buchstaben, Ziffern und `# $ * + - . / : ? @ \ _`, steht in Anführungszeichen; vor jedem `%`
  steht eine Ersetzung, die nichts ergibt; `cmd.exe` läuft mit `/v:OFF`, damit `!NAME!` stehen bleibt.
- **Was abgewiesen wird.** Dreierlei lässt sich an ein Skript nicht wörtlich übergeben, und dann startet
  nichts: die Sitzung scheitert mit dem Grund, der Auskunftsbefehl liefert keine Antwort. Für gewöhnliche
  Programme (`.exe`) ändert sich nichts.
  - Ein Argument mit **Zeilenumbruch oder Nullzeichen**.
  - Ein Argument mit **Anführungszeichen**. Windows kennt zwei Leseweisen für eine Befehlszeile. Ein
    verdoppeltes Anführungszeichen liest die C-Laufzeit richtig (so liest node), `CommandLineToArgvW` aber
    teilt das Argument am nächsten Leerzeichen: `sag "hallo welt"` kam als `sag "hallo` und `welt"` an.
    Die andere Schreibweise (`\"`) lässt `cmd.exe` aus dem Paar fallen. Was hinter einem Skript liest,
    weiß der Hub nicht. Das trifft Profile von Codex und OpenCode mit einem Anführungszeichen in den
    Argumenten: sie starten nicht mehr und nennen den Grund.
  - Eine **Zeile über 8.191 Zeichen**. So viel nimmt `cmd.exe`, sein eigener Name eingerechnet; darüber
    bricht es mit „Die Befehlszeile ist zu lang." ab, und das sähe wie eine Antwort des Skripts aus.
    Gemessen wird die fertige Zeile, also mit den Ersetzungen vor jedem `%` (je acht Zeichen).
- **Was unverändert bleibt.** Skripte für PowerShell (`.ps1`) und die Regeln für die MCP-Adresse aus
  Vertrag 0006 (kein Leerraum, kein Anführungszeichen, kein `%`).
- **Grenze.** Der Hub schützt den Weg bis in das Skript. Was das Skript selbst mit seinen Argumenten tut,
  liegt bei ihm: schaltet es die verzögerte Ersetzung ein oder setzt es `%1` ohne Anführungszeichen in
  eigene Befehle, kann es sie wieder deuten. Die Starter von npm reichen ihre Argumente mit `%*` weiter;
  dieser Fall ist geprüft.

Nachweis:

- Probe an `cmd.exe` (Windows 10.0.26300) mit einem Skript, das sein erstes Argument ausgibt. Die bisherige
  Zeile für Sitzungen und die bisherige für Auskunftsbefehle gaben bei `x&echo INJIZIERT` beide erst
  `ERSTES=x` und dann `INJIZIERT` aus; bei einem Argument mit `\"` lief der Befehl hinter dem
  Anführungszeichen.
- `BatchArgumentsTests` (25 Tests, an wirklichen Skripten): sieben Versuche, einen zweiten Befehl
  unterzubringen, je auf beiden Wegen; `%OS%` kommt als `%OS%` an; hinter einem Skript, das wie die Starter
  von npm mit `%*` weiterreicht, liest ein Programm 17 Argumente unverändert (darunter `a&b`, `a|b`,
  `^dach`, `%OS%`, `100%`, `!wert!`, `it's`, `ende\`, eine Adresse mit `&`); Zeilenumbruch,
  Wagenrücklauf und Nullzeichen werden abgewiesen. Am Stand davor scheiterten 13 von 21; Gegenprobe mit
  Anführungszeichen nur bei Leerzeichen: 9 von 25 scheitern.
- Aus dem Review dieses Schrittes (2026-12-12), beide Befunde an `cmd.exe` nachgestellt. Mit verdoppelten
  Anführungszeichen kam `sag "hallo welt"` hinter einem Starter nach npm-Art in zwei Teilen an (gelesen von
  PowerShell, das wie `CommandLineToArgvW` liest); 1.100 Prozentzeichen ergaben eine Zeile von 8.934
  Zeichen, und `cmd.exe` meldete „Die Befehlszeile ist zu lang." mit Code 1. Die Grenze ist ausgemessen:
  mit und ohne die Schalter `/e:ON /v:OFF` lief die Zeile bis genau 8.191 Zeichen einschließlich
  `"cmd.exe" `, ein Zeichen mehr nicht. Tests dazu: fünf Argumente mit Anführungszeichen starten auf beiden
  Wegen nichts (das Skript legte sonst eine Datei an); die längste Zeile läuft auf beiden Wegen, ein
  Zeichen mehr und 1.100 Prozentzeichen starten nichts.
- `ConPtyTests`: im wirklichen Pseudo-Terminal legt ein Argument `x&echo.>datei` an ein Skript keine Datei
  an. `CommandLineTests`: die Zeile im Wortlaut.
- Native AOT: die Befehlszeile aus dem Arbeitsstand, mit `scripts\publish.ps1 -Out` in einen Scratch-Ordner
  gebaut (signiert, „Valid"), als Dienst mit eigenem Datenordner und eigener Pipe. `tirnanog cli ls` nennt
  die Fassungen von Codex und OpenCode, die beide über ihr `.cmd` gefragt werden. Keine Sitzung lief.
- Nicht geprüft: eine wirkliche Sitzung von Codex oder OpenCode über ihr Skript (die startet nur der
  Nutzer) und ein `mcp`-Befehl einer CLI mit einer Adresse, die `&` trägt.

## Nachtrag vom 2026-12-13 – die Kurzform gibt es je Plattform einmal (zur Abnahme)

Aus Plan 0006, Schritt 19. `tnn.cmd` ist ein Skript für die Windows-Eingabeaufforderung und ruft
`tirnanog.exe`. Das Projekt der Befehlszeile legte es für jede Plattform neben das Programm, auch in den
Ordner und das Archiv für Linux; dort nützt es nichts. Der Nutzer hat am 2026-12-13 entschieden, dass
Linux dafür ein eigenes Skript `tnn` bekommt.

- **Unter Windows** liegt wie bisher `tnn.cmd` neben dem Programm, und nur dort: sie geht mit, wenn für
  Windows gebaut wird – mit einer Plattform `win-*`, ohne Angabe einer Plattform auf einem Windows-Rechner.
- **Sonst (Linux, macOS)** liegt das Shell-Skript `tnn` neben dem Programm (`src/TirNaNog/tnn`, für
  `/bin/sh`). Es ruft `tirnanog` aus seinem eigenen Ordner und reicht jedes Argument wörtlich durch.
- **Ein Verweis auf `tnn` aus einem anderen Ordner** (etwa `~/bin/tnn`) führt zum Programm neben dem
  Skript, nicht neben dem Verweis: das Skript folgt Verweisen, auch einem Verweis auf einen Verweis und
  einem mit einem Pfad, der vom Ordner des Verweises aus gemeint ist. `tnn.cmd` kennt das nicht und braucht
  es nicht (unter Windows steht der Programmordner im Suchpfad).
- **Im Archiv ist `tnn` ausführbar**, gleich wie die Datei ausgecheckt wurde: `scripts/publish.sh` setzt
  die Rechte, verlangt die Datei und prüft, dass sie dieselbe Fassung nennt wie das Programm. Im Repository
  steht sie als ausführbar (`100755`).
- **Was das Skript nicht ändert:** der Dienst läuft unter Linux noch nicht (Plan 0006, Punkt 11). `tnn`
  nennt dort wie `tirnanog` Fassung und Hilfe und sagt bei allem anderen, dass der Dienst nur unter Windows
  läuft.

Nachweis:

- Auswertung des Projekts je Plattform (`dotnet msbuild -getItem:None`), vorher: `tnn.cmd` geht für jede
  mit. Jetzt: ohne Angabe (auf diesem Windows-Rechner), `win-x64` und `win-arm64` nur `tnn.cmd`;
  `linux-x64`, `linux-arm64`, `linux-musl-x64` und `osx-arm64` nur `tnn`. Der Katalog geht überall mit
  (sechs Dateien).
- `ReleaseScriptsTests`, sechs neue Testfälle. Im Ordner des Testlaufs liegt der Katalog und von den beiden
  Kurzformen genau die für den Rechner, unter Linux ausführbar; jedes der beiden Skripte zum Bauen verlangt
  die Kurzform seiner Plattform. Das Shell-Skript selbst, unter Linux an einem Ordner wie dem
  ausgelieferten mit einem Programm, das nur seine Argumente zeigt: direkt, über einen Verweis mit ganzem
  Pfad, über einen mit einem Pfad von dort und über einen Verweis auf einen Verweis kommen sechs Argumente
  wörtlich an (darunter eines mit Leerzeichen, eines mit Anführungszeichen, `$HOME` und `*`). Unter Windows
  sind diese vier Fälle übersprungen. Im Linux-Container am Stand vor dem Schritt rot (1 von 23), jetzt
  27 Tests, 0 rot.
- Linux-Container, `scripts/publish.sh linux-x64` mit Archiv, nachdem dem Skript im Quelltext die
  Ausführbarkeit genommen war: im Archiv liegen das Programm, `tnn` (beide `rwxr-xr-x`), die
  SQLite-Bibliothek und sechs Katalogdateien, keine `tnn.cmd`. Aus dem entpackten Archiv nennen `tirnanog
  --version`, `tnn --version` und `tnn --version` über einen Verweis im Suchpfad dieselbe Fassung.
- Windows, `scripts\publish.ps1 -Out` in einen Scratch-Ordner: `tnn.cmd` liegt im Ordner und `tnn` nicht,
  beide Programme „Valid", `tnn.cmd --version` nennt die Fassung.
- Gegenprobe unter Linux, sechs Veränderungen (das Skript folgt keinem Verweis; die Argumente stehen ohne
  Anführungszeichen; ein Pfad von dort wird vom Arbeitsordner aus gelesen; das Skript ruft einen anderen
  Namen; `tnn` geht nicht mit; `tnn.cmd` geht ohne Bedingung mit) – jedes Mal 1 bis 5 der 27 Tests rot.
- Gegenprobe unter Windows, acht Veränderungen der beiden Bedingungen: fünf macht der Test rot (`tnn.cmd`
  nie, umgekehrt, nur nach der Plattform; `tnn` immer, umgekehrt); drei zeigt dort nur die Auswertung je
  Plattform (`tnn.cmd` nur nach dem Rechner, `tnn.cmd` ohne Bedingung, `tnn` nie) – die letzten zwei sind
  unter Linux rot, die erste fiele nur bei einem Bau für Linux auf einem Windows-Rechner auf.
- Nicht geprüft: ein Bau und ein Lauf unter macOS (dort ist nur die Auswertung des Projekts gezeigt), eine
  andere Shell als die des Containers (`dash`) und der Release-Workflow selbst (Plan 0006, Punkt 20).
