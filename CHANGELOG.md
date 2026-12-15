# Changelog

Alle nennenswerten Änderungen an TirNaNog stehen hier. Format nach
[Keep a Changelog 1.1.0](https://keepachangelog.com/de/1.1.0/), Versionen nach [SemVer](https://semver.org/lang/de/).
Brechende Änderungen tragen **Breaking** und einen Hinweis zum Upgrade.

## [Unveröffentlicht]

### Hinzugefügt

- Projekt angelegt mit Brokkr 0.2.0.
- Verträge 0001 (Grundriss), 0002 (Dienst-Protokoll) und 0003 (Harness-Adapter), ADR 0001 bis 0007 und
  Plan 0002 (Schaltpult, Meilenstein 1).
- Dienst `tirnanog serve`: Sitzungen in Pseudo-Terminals (ConPTY) unter dem angemeldeten Nutzer, Steuerkanal
  über Named Pipe mit JSON-RPC, Datenkanal je angehängtem Terminal, Ablage in SQLite, Zustände aus Signalen
  der CLI mit Rückfall auf die Ausgabe.
- Abo-Schutz: keine Headless-Starts, Schlüsselvariablen werden für Abo-Profile aus der Umgebung der Sitzung
  entfernt und das wird gemeldet.
- Befehlszeile `tirnanog` (kurz `tnn`): `serve`, `ls`, `new`, `send`, `stop`, `signal`, jeweils mit `--json`.
- Oberfläche `TirNaNog.App` (WPF, WebView2, xterm.js) im Layout „Leitstand": Posteingang nach Dringlichkeit,
  ein Terminal in der Mitte, teilbar in zwei, Kontext der Sitzung, Dialog für neue Sitzungen.
- `scripts/publish.ps1`: baut Befehlszeile (Native AOT) und Oberfläche nach `dist/` und signiert beide.
- Stufe B: Adapter für Claude Code, Codex, OpenCode und AGY mit Zustand aus der CLI selbst – Hooks nur für
  den einen Start (Claude Code, Codex), Meldungen im Terminal-Strom (AGY OSC 7501, Codex OSC 9) und der
  Ereignisstrom des lokalen OpenCode-Dienstes. Fortsetzen beendeter Sitzungen bei allen vier.
- `tirnanog serve --stop` und `hub.shutdown`: beendet den Dienst und seine Sitzungen geordnet.
- `TIRNANOG_RECORD_SIGNALS=1`: zeichnet die Signale einer Sitzung als Testdaten auf.
- Oberfläche: der Fenstertitel nennt die Zahl der wartenden Sitzungen, das Symbol in der Taskleiste blinkt,
  sobald eine dazukommt.
- Vertrag 0004 (Projekte, Worktrees, Profile und Modell-Quellen) für Stufe C, abgenommen am 2026-12-09.
- Stufe C, erster Teil: Projekte im Dienst (`project.list|add|update|remove`) mit Git-Stand und Erkennung von
  Brokkr-Projekten; Worktrees (`worktree.list|create|remove`) auf Zweigen `tnn/<name>` neben dem Projekt;
  Sitzungen wahlweise in einem neuen oder vorhandenen Worktree. Der Dienst ruft `git` nur mit einer festen
  Liste von Aufrufen auf, entfernt keinen Worktree von selbst und löscht nie einen Zweig.
- Befehlszeile: `project ls | add <ordner> [--name <text>] | rm <projekt>` und
  `new --project <id> [--worktree [<name>]]`.
- Oberfläche: Leiste links zum Wechsel der Ansicht und die neue Ansicht „Projekte" (gewählte Variante B) mit
  Liste, Seite des Projekts, Tabelle der Worktrees und Sitzungen des Projekts. Der Dialog „Neue Sitzung"
  startet im Hauptordner, in einem vorhandenen oder in einem neuen Worktree und zeigt Zweig und Ordner vorher.
- Vertrag 0004: Nachträge N1 bis N10 aus dem Bau und Befund B1 bis B7 zur Bindung der CLIs an lokale
  Quellen, beide abgenommen am 2026-12-09.
- Stufe C, zweiter Teil: Modell-Quellen im Dienst (`source.list|add|update|remove|refresh|start|stop`) für
  Ollama, `llama-server` und Strata. Der Dienst fragt eine Quelle nur lesend an festen Pfaden auf diesem
  Rechner, startet sie auf Zuruf ohne Fenster und ohne Schlüsselvariablen, schreibt ihre Ausgabe nach
  `logs\quelle-<id>.log`, stoppt nur, was er selbst gestartet hat, und erkennt eine von ihm gestartete
  Quelle nach einem Neustart wieder. Ein installiertes Ollama wird einmal von selbst eingetragen.
- Befehlszeile: `source ls | start <quelle> | stop <quelle>`.
- Vertrag 0004: Nachträge N11 bis N24 aus dem Bau der Modell-Quellen, abgenommen am 2026-12-09.
- Oberfläche: die neue Ansicht „Quellen" (gewählte Variante B) mit Liste, Seite der Quelle, Tabelle der
  Modelle (auf diesem Rechner oder über die Quelle im Netz, geladen, Größe), „Nutzbar mit" je CLI und
  „Start durch den Hub". Starten, Stoppen, Neu fragen, Eintragen, Bearbeiten und Entfernen; ein gesperrter
  Handgriff nennt seinen Grund.
- Stufe C, dritter Teil: eigene Profile im Dienst (`profile.create|update|remove`, Mitteilungen
  `profile.changed` und `profile.removed`) aus CLI, Quelle, Modell, Argumenten und Umgebung. Ein Profil sagt,
  worüber es läuft (dein Abo, lokal, über die Quelle ins Netz) und ob es startbar ist, mit Grund; das folgt
  dem Stand der Quelle. Der Dienst lehnt ab, was ohne Terminal startet, die Zustimmung des Nutzers
  überspringt, ein Modell an der Anzeige vorbei nennt, Zugangsdaten trägt oder die CLI an einen anderen
  Anbieter lenkt.
- Bindung der CLIs an eine Quelle: Claude Code über die Anthropic-Schnittstelle, Codex über Responses,
  OpenCode über Chat Completions; AGY und die Shell binden nicht. Noch an keiner laufenden CLI geprüft.
- Befehlszeile: `profile ls`.
- Oberfläche: die neue Ansicht „Profile" (gewählte Variante A) mit Liste (eigene, dann eingebaute), Seite
  des Profils („Läuft über", „Start", Sitzungen mit diesem Profil) und einem Dialog zum Anlegen, Bearbeiten
  und Kopieren, der mit den Regeln des Dienstes prüft und vorher sagt, worüber das Profil liefe. „Neue
  Sitzung" auf der Seite eines Profils öffnet den Dialog mit diesem Profil vorbelegt.
- Vertrag 0004: Nachträge N25 bis N43 aus dem Bau der Profile und die Ansicht „Profile" (Variante A),
  abgenommen am 2026-12-09; F1 und F2 mit a) entschieden, F3 bleibt bis Schritt 20 offen.
- Profile: `-c`, `--config` und `--settings` in den Argumenten werden abgelehnt (Vertrag 0004, N43): die
  Konfiguration für den Start setzt der Hub selbst.
- Verbrauch je Abo im Dienst und in der Befehlszeile (Stufe D, Schritt 22, ohne Oberfläche): `tirnanog usage
  [--refresh]` zeigt je CLI jedes Zeitfenster mit Prozent, Zeit des Zurücksetzens und Alter des Stands. Der
  Dienst liest dafür das Ende der Sitzungsdateien von Codex, startet `agy usage --json` (beim Start einer
  AGY-Sitzung, alle zehn Minuten, solange eine läuft, und auf Wunsch; nie öfter als einmal in 60 Sekunden)
  und nimmt von Claude Code an, was eine Abo-Sitzung des Hubs über ihre Statuszeile übergibt (`tirnanog
  statusline`; nur wenn der Nutzer keine eigene Statuszeile hat). OpenCode steht als „nennt kein
  Kontingent" da. Kein Anbieter wird vom Hub selbst gefragt, keine Anmeldedatei gelesen, kein Verlauf
  gehalten. Neu im Protokoll: `usage.list`, `usage.refresh`, `usage.changed`. Die Statuszeile von Claude
  Code ist an keiner laufenden Sitzung geprüft.
- Auskunftsbefehle des Dienstes (auch `--version`) laufen ohne die Schlüsselvariablen.
- Verbrauch je Abo in der Oberfläche (Stufe D, Schritt 22, gewählte Variante A): eine Leiste im Kopf des
  Fensters mit einem Feld je CLI, in jeder Ansicht sichtbar; gelb ab 80 %, rot ab 95 %, gestrichelt bei
  einem alten Stand. Ein Klick zeigt die Zeitfenster mit Balken, wann sie sich zurücksetzen, von wann und
  woher der Stand ist, und „Neu lesen". Der Kopf nennt die Fassung des Dienstes dafür ohne den Stand des
  Quelltexts.
- Vertrag 0005: Nachträge N1 bis N18 aus dem Bau von Schritt 22, abgenommen am 2026-12-10.
- Vertrag 0006 „Abgleich" für Stufe E, abgenommen am 2026-12-10: Skills von `~/.claude/skills` als Kopien in
  einen Zielordner, den die anderen CLIs lesen, und ein MCP-Eintrag für Bifröst je CLI über deren eigenen
  `mcp`-Befehl – beides erst nach Anzeige und Freigabe, ohne dass der Hub einen Token anfasst.
- Skill-Abgleich in Dienst und Befehlszeile (Stufe E, Schritt 25): `tirnanog skills` zeigt je Skill aus
  `~/.claude/skills`, wie er im Ordner der anderen CLIs steht und woran er hängt, das es nur in Claude Code
  gibt; `tirnanog skills sync` schreibt nach Rückfrage genau den gezeigten Plan, `skills exclude` nimmt
  einen Skill aus. Der Hub fasst im Ziel nur an, was er selbst gelegt hat, und schreibt nie in die Quelle.
  Protokoll: `skills.status`, `skills.apply`, `skills.exclude`, Mitteilung `skills.changed`, Fehler
  `-32013` bis `-32015`.
- Ansicht „Abgleich" in der Oberfläche (Schritt 25): eine Tabelle der Skills mit Stand, Aktion und
  Hinweisen, Filter mit Zahlen darüber, darunter der Plan und „Schreiben …" mit Rückfrage. Je Zeile
  „Überschreiben …", „Ausnehmen" und „Wieder aufnehmen". Ein Eintrag sagt jetzt mit `excluded`, ob sein
  Skill ausgenommen ist, auch solange er noch im Ziel liegt.
- MCP-Eintrag je CLI in Dienst und Befehlszeile (Stufe E, Schritt 26): `tirnanog mcp set <url>` legt den
  einen Eintrag fest (Name, Adresse, Name der Variable mit dem Token), `tirnanog mcp --check` fragt Claude
  Code, Codex und AGY, wie er dort steht, und nennt die Namen ihrer anderen Einträge; `mcp apply <cli>`
  und `mcp remove <cli>` führen nach Rückfrage genau die gezeigte Befehlszeile der CLI aus. Den Token
  kennt der Hub nie: Claude Code und Codex bekommen den Namen der Variable, für AGY und OpenCode zeigt
  der Hub den Befehl mit `<TOKEN>` zum Selbstausführen. OpenCode liest der Hub nicht (sein `mcp list`
  zeigt eigene Einträge nicht an). Protokoll: `mcp.get`, `mcp.check`, `mcp.set`, `mcp.apply`,
  `mcp.remove`, Mitteilung `mcp.changed`; `capabilities.mcp`. An echten Konfigurationen noch nicht
  ausgeführt.
- MCP-Eintrag in der Ansicht „Abgleich" (Schritt 26, gewählte Variante A): unter den Skills je CLI Stand,
  andere Einträge und Hinweis; die gewählte Zeile zeigt die Befehlszeile mit „Eintragen …", „Ersetzen …"
  oder „Entfernen …" (jeweils mit Rückfrage) und „Kopieren" für Befehle zum Selbstausführen. „Neu lesen"
  fragt die CLIs. Die Ansicht rollt als Ganzes, wenn das Fenster niedriger als 640 Punkte ist.
- Vertrag 0006: Nachträge N19 bis N27 aus dem Bau von Schritt 26 sowie N28 und N29 aus dem Bau
  des MCP-Teils der Ansicht, alle abgenommen am 2026-12-10.
- Stufe E, Schritt 27 abgenommen am 2026-12-10: der Skill `brokkr` liegt nach dem ersten echten Abgleich in
  `~/.agents/skills`; Codex hat ihn von dort geladen, Claude Code hat ihn für dieselbe Aufgabe gewählt.
  Ergebnisse, die offenen Punkte (OpenCode, AGY) und ein Befund zu `tirnanog send` bei Codex stehen in
  Plan 0002.
- Vertrag 0007 „Gates" für Stufe F, abgenommen am 2026-12-11: der Hub zeigt an der Sitzung, welches Gate
  sperrt und warum; Brokkr meldet es über `tirnanog signal --event gate`. Der Hub setzt nichts durch.
- Stufe F, Schritt 30: jede Sitzung führt ihre offenen Sperren (`gates`), der Dienst nimmt die Meldung
  eines Gates an und legt sie mit der Sitzung ab, `session.clearGate` nimmt eine Sperre aus der Anzeige.
  Befehl `tirnanog gates [<sitzung>] [--clear <gate>]` und Spalte `GATE` in `tirnanog ls`. Im Fenster steht
  die Sperre als Zeile an der Sitzung und als Abschnitt „Gate" im Kontext, mit Grund, Weg, Alter und
  „Erledigt"; der Kontext rollt, wenn er länger ist als das Fenster.
- Stufe F, Schritte 28 und 29: die Git-Hooks und die Meldung an den Hub sind in Brokkr gebaut (Vertrag 0011
  dort). Vertrag 0007 hält den Stand fest und klärt mit Nachtrag N14, dass `pre-commit` für `policy-guard`
  ein `allow` meldet. Plan 0002 bekommt die Prüfliste für die Abnahme in Schritt 31.
- Runbook `docs/runbooks/abnahme-am-rechner.md`: ein Ablaufzettel, der die Abnahmen der Schritte 15, 20 und
  23 (vier CLIs mit Zustand, Sitzungen mit lokaler Quelle, Verbrauch gegen die Anzeige der CLI) in einem
  Durchgang am Rechner abarbeitet.
- Prüfung am Probedienst vom 2026-12-11: ein Trockenlauf der Git-Hooks von Brokkr gegen den Hub (Vertrag
  0007) und die Punkte der Abnahmen zu den Schritten 9, 15, 17 und 19, die ohne Abo-Sitzung gehen. Plan
  0002 nennt je Schritt, was geprüft ist und was beim Nutzer bleibt.
- Vertrag 0005 „Verbrauch" für Stufe D: woher der Hub je CLI den Stand des Abos nimmt, ohne selbst einen
  Anbieter zu fragen. Abgenommen am 2026-12-10, V1 bis V6 entschieden.
- Vertrag 0008 „CLI-Verzeichnis", abgenommen am 2026-12-11 (V1 bis V7 jeweils a): weitere CLIs über eine
  Beschreibung aufnehmen, jede CLI über den Hub installieren, aktualisieren, entfernen und abschalten, und
  Quellen im Netz (etwa Mammouth, Open WebUI) als Art „kompatibel". Die Verträge 0001 bis 0006 nennen die
  Änderung in ihrer Statuszeile. Dazu Plan 0003 mit den Schritten in vier Stufen und der Befund zu den
  Installationswegen (Nachträge N1 bis N5, zur Abnahme). Gebaut ist davon nichts.
- Plan 0003, Schritt 10: am Probedienst belegt, dass `npm` (ein Skript) und `winget` (ein App-Alias) im
  Pseudo-Terminal des Dienstes laufen wie in einer Konsole – als Verwaltungssitzung liefen nur
  `npm --version` und `winget --version`. Der Befund steht in Vertrag 0008.
- Plan 0003, Schritt 12: Befund, wie Claude Code, Codex und OpenCode auf eine Quelle mit Grundpfad und
  Schlüssel zeigen. Codex und OpenCode nehmen den Namen der Variable, Claude Code braucht den Wert unter
  `ANTHROPIC_AUTH_TOKEN`; Codex spricht nur noch `openai-responses`. Vertrag 0008 bekommt dazu die
  Nachträge N58 bis N63 (zur Abnahme). Gebaut ist davon nichts.
- Plan 0003, Schritt 14: Modell-Quellen der Art `compatible` – ein Endpunkt auf diesem Rechner oder im
  Netz, der eine der drei Sprachen spricht, mit Grundpfad und dem Namen einer Schlüsselvariable. Eine
  Quelle im Netz bekommt vom Hub keine Anfrage und wird weder gestartet noch gestoppt; das Modell tippt
  der Nutzer, und das Profil läuft als „remote". Den Schlüssel speichert der Hub nicht: Codex und OpenCode
  bekommen den Namen der Variable, für Claude Code setzt der Dienst den Wert nur in die Umgebung des
  gestarteten Prozesses. Anlegen geht bisher nur über `source.add`; die Oberfläche folgt mit Schritt 17.
  Vertrag 0008 bekommt dazu die Nachträge N64 bis N72 (zur Abnahme).
- Plan 0003, Schritt 17: die Ansicht „CLIs" in der Oberfläche (Vertrag 0008, V8, Variante A „Liste und
  Seite"). Links die CLIs in den Gruppen „Eingebaut", „Katalog" und „Eigene", rechts die Seite der
  gewählten: Schalter „An", „Installieren …", „Aktualisieren …", „Nach Updates sehen", „Entfernen …",
  „Vergessen …", der Plan mit dem genauen Befehl vor der Freigabe, was die CLI kann und über welche Wege
  der Hub sie verwaltet. „+ CLI" nimmt eine eigene Beschreibung auf. Ein freigegebener Befehl läuft als
  Sitzung; sie heißt „Verwaltung · <Weg>". Nach einem Aktualisieren stehen alte und neue Fassung da.
- Plan 0003, Schritt 17: „Quellen" bietet die Art „Kompatibel" an – Grundpfad, Sprachen, Werkzeugaufrufe
  und der Name der Schlüsselvariable, nie ihr Wert. Eine Quelle im Netz trägt „im Netz", hat keine Knöpfe
  zum Starten, Stoppen oder Fragen und zeigt unter „Verbindung", wohin die Aufrufe gehen. Im Profil trägt
  man das Modell für eine solche Quelle von Hand ein. Profile und Sitzungen zeigen „Netz" und „eigene
  Anmeldung" in der Warnfarbe; im Kontext der Sitzung steht es hinter dem Profil. Vertrag 0008 bekommt
  dazu die Nachträge N73 bis N84 (zur Abnahme).
- Plan 0003, Schritte 18 und 19: ein mitgelieferter Katalog mit sechs CLIs – GitHub Copilot CLI, Kimi Code,
  Qwen Code, Grok Build, Crush und goose. Sie stehen in „CLIs" unter „Katalog" und lassen sich von dort
  über `npm` oder `winget` installieren, aktualisieren und entfernen. Copilot, Kimi und Qwen lassen sich an
  eine Quelle binden, die OpenAI Chat Completions spricht; Grok, Crush und goose richtet man dafür selbst
  ein. Die Beschreibungen liegen unter `src/TirNaNog/clis` und kommen beim Bauen neben das Programm.
  Vertrag 0008 bekommt dazu die Nachträge N85 bis N91 (zur Abnahme).
- Claude Code an einer Modell-Quelle bekommt das Modell auch für den „auto mode"
  (`CLAUDE_CODE_AUTO_MODE_MODEL`, Vertrag 0008, N59).
- Korrektur zu Schritt 8: eine beendete Verwaltungssitzung behält, was in ihrem Terminal stand (Vertrag
  0008, Regel 13). `session.attach` an eine solche Sitzung liefert die Ausgabe und schließt den Kanal, und
  die Oberfläche zeigt sie. Die Ausgabe liegt im Speicher des Dienstes, bis die Sitzung entfernt wird oder
  der Dienst endet. Vertrag 0008 bekommt N57 (zur Abnahme).
- Plan 0003, Schritt 9: die Befehle zur Verwaltung. `tirnanog cli install <cli>`, `update <cli>` und
  `remove <cli>` zeigen Weg, Befehlszeile und was bleibt, fragen „Ausführen? [j/N]" und lassen genau die
  gezeigte Zeile als sichtbare Sitzung im Hub laufen; ohne Terminal und ohne `--yes` läuft nichts.
  `--way <weg>` wählt den Weg. `cli check <cli>` fragt den Paketverwalter nach der neuesten Fassung,
  `cli way <cli> <weg>` nennt dem Hub den Weg, `cli way <cli> --clear` nimmt die Angabe zurück. `cli ls`
  hat die Spalten WEG und NEU; `ls` zeigt bei einer Verwaltungssitzung `-` als Profil. Ist der Weg
  unbekannt, nennt der Plan `cli way` nur, wenn die CLI ein Paket nennt. Vertrag 0008 bekommt N51 bis N56
  (zur Abnahme).
- Plan 0003, Schritt 8: die Verwaltung im Dienst (Vertrag 0008, Regeln 8 bis 13, 15 und 17). `harness.plan`
  zeigt die Befehlszeile und führt nichts aus; `harness.run` startet sie nur, wenn sie Wort für Wort die
  gezeigte ist, als sichtbare Sitzung im Benutzerordner (`Session.maintenance`), ohne Schlüsselvariablen
  und ohne einen Schalter, der eine Rückfrage überspringt. In eine Verwaltungssitzung tippt der Hub nichts,
  je CLI läuft höchstens eine, und Aktualisieren und Entfernen warten, bis keine Sitzung der CLI mehr läuft.
  Nach dem Ende liest der Dienst die CLI neu und merkt sich nach einem gelungenen Installieren den Weg.
  `harness.setWay` nennt den Weg von Hand, `harness.check` fragt den Paketverwalter ohne Terminal nach der
  neuesten Fassung. Die Liste der CLIs nennt `way`, `ways`, `latest` und für die eingebauten CLIs ihre
  Seite. Befehle der Befehlszeile dafür gibt es noch nicht. Vertrag 0008 bekommt N42 bis N50 (zur Abnahme).
- Plan 0003, Schritt 7: die Regeln der Verwaltung im Kern (`MaintenanceRules`, Vertrag 0008, Regeln 8 bis
  12 und 15) – je Weg (`npm`, `winget`, eigener Befehl) genau ein Muster zum Installieren, Aktualisieren
  und Entfernen, die Form der Paketnamen und der Plan, der die Befehlszeile zeigt oder sagt, warum der Hub
  nichts ausführt. Kein Muster trägt einen Schalter, der eine Rückfrage überspringt; ein Architekturtest
  hält das fest. Ausgeführt wird davon noch nichts. Die Nachträge N1 bis N5 hat der Nutzer am 2026-12-11
  abgenommen; Vertrag 0008 bekommt N34 bis N41 (zur Abnahme).
- Plan 0003, Schritt 4: eine CLI lässt sich im Hub ab- und wieder anschalten (`harness.setEnabled`,
  `tirnanog cli enable <cli>` und `disable <cli>`; Vertrag 0008, Regel 14). Abgeschaltet wird sie nicht
  gesucht und nicht gefragt, ihre Profile starten nicht und sagen warum, sie hat kein Feld im Kopf, ist kein
  Ziel des Skill-Abgleichs und fehlt in der MCP-Übersicht. Laufende Sitzungen laufen weiter, beendete lassen
  sich erst nach dem Anschalten fortsetzen. Auf der Platte ändert das nichts. Die Oberfläche liest CLIs,
  Profile und Verbrauch neu, wenn der Dienst eine Änderung an einer CLI meldet. Vertrag 0008 bekommt die
  Nachträge N28 bis N33 (zur Abnahme).
- Plan 0003, Schritt 3: der Dienst führt ein Verzeichnis der CLIs. Er liest den Katalog neben dem Programm
  (`clis\<id>.json`, umlegbar mit `TIRNANOG_CLIS`) und hält eigene Beschreibungen in der Ablage;
  `harness.describe` nimmt eine auf, `harness.forget` nimmt sie wieder heraus, `harness.changed` und
  `harness.removed` melden es. `Harness` nennt Herkunft, `enabled`, Webseite und bei einer ungültigen
  Beschreibung den Grund. Eine installierte beschriebene CLI hat das Profil `<id>-eigen` („eigene Anmeldung
  der CLI"). Neu in der Befehlszeile: `tirnanog cli ls | add <datei> | forget <cli>`. Installiert, aktualisiert
  oder entfernt wird damit nichts. Vertrag 0008 bekommt die Nachträge N19 bis N27 (zur Abnahme).
- Plan 0003, Schritt 2: ein Adapter, der sich aus einer Beschreibung füllt (`DescribedAdapter`,
  Vertrag 0008, Regeln 4 bis 7) – finden, Fassung mit den genannten Argumenten lesen, interaktiv starten,
  fortsetzen, Modell-Schalter, Bindung an eine Quelle mit Platzhaltern, Skill-Ordner. Der Abo-Schutz nimmt
  dazu die Schlüsselvariablen der Beschreibung aus jeder Sitzung. Der Dienst lädt noch keine Beschreibung.
  Vertrag 0008 bekommt die Nachträge N14 bis N18 (zur Abnahme).
- Plan 0003, Schritt 1: der Kern liest und prüft die Beschreibung einer CLI (`HarnessDescription`,
  Vertrag 0008, Regeln 1 und 3) – Form, verbotene Schalter, Platzhalter, kein Schlüssel in der Datei – und
  kennt die Abrechnung `unknown` („eigene Anmeldung der CLI"). Benutzt wird die Beschreibung noch von
  nichts. Vertrag 0008 bekommt dazu die Nachträge N6 bis N13 (zur Abnahme).
- Abnahme am Rechner, Station A (Claude Code) am 2026-12-11: Zustände aus den Hooks, Nachfrage unter
  „Braucht dich", Abo-Schutz und Verbrauch gegen `/usage` sind an einer echten Abo-Sitzung belegt; Plan 0002
  hält das Ergebnis fest. Der Ablaufzettel sagt jetzt, dass Claude Code im „auto mode" nicht nachfragt und
  dass eine gezeigte Sitzung „bereit" statt „fertig" heißt, und nennt die Knöpfe der umgebauten Oberfläche.
- Programmsymbol der Oberfläche: zwei Terminals nebeneinander auf blauer Kachel (gewählte Variante 1). Es
  steht an der Exe, in der Taskleiste und in der Titelleiste jedes Fensters. Vorlage ist
  `src/TirNaNog.App/tirnanog.svg`; `scripts/icon.ps1` erzeugt daraus `tirnanog.ico` mit 16 bis 256 Pixel.
- Vertrag 0009 „Schlüsselspeicher", abgenommen am 2026-12-12 (V1 b), V2 bis V6 jeweils a): der Schlüssel
  einer Quelle lässt sich künftig im Hub eintragen, verschlüsselt hinter einem Passwort und auf jedem
  System gleich. ADR 0008 begründet die Ausnahme vom Grundsatz „der Hub speichert keine Zugangsdaten";
  die Verträge 0001, 0004 und 0008 verweisen darauf. Plan 0004 nennt die Schritte. Gebaut ist noch nichts.
- Plan 0004, Schritt 1: die Regeln des Schlüsselspeichers im Kern (`SecretRules`) – Form von Schlüssel und
  Passwort, Vorrang des gespeicherten Schlüssels vor der Variable, Wartezeit nach falschen Passwörtern und
  der feste Name `TIRNANOG_SOURCE_KEY`. Gespeichert und verschlüsselt wird damit noch nichts.
- Plan 0004, Schritt 2: der Schlüsselspeicher in der Ablage des Dienstes (`SecretStore`). Schlüssel liegen
  mit AES-256-GCM verschlüsselt unter einem Hauptschlüssel, der nur verpackt unter dem Passwort des Nutzers
  abgelegt ist (PBKDF2, 600 000 Runden); nach jedem Start ist der Speicher zu. Am Dienst hängt er noch
  nicht. Vertrag 0009 bekommt dazu die Nachträge N1 bis N6 (zur Abnahme).
- Plan 0004, Schritt 3: der Schlüsselspeicher am Dienst. Neue Methoden `source.setKey`, `source.clearKey`,
  `secrets.status`, `secrets.setPassword`, `secrets.unlock`, `secrets.lock` und `secrets.reset`, die
  Mitteilung `secrets.changed` und an jeder Quelle die Felder `key`, `keySetAt` und `keyProblem`.
  `source.remove` löscht den gespeicherten Schlüssel mit. Keine Antwort, Mitteilung oder Protokollzeile
  trägt einen Schlüssel oder ein Passwort. Eine Sitzung bekommt den gespeicherten Schlüssel noch nicht
  (Schritt 4); Befehlszeile und Oberfläche kennen den Speicher noch nicht (Schritte 5 und 6). Vertrag 0009
  bekommt dazu die Nachträge N7 bis N11 (zur Abnahme), darunter den neuen Fehler `-32019`.
- Plan 0004, Schritt 4: der gespeicherte Schlüssel beim Start einer Sitzung. Er gilt vor der Variable der
  Quelle. Claude Code und beschriebene CLIs bekommen ihn unter ihrem eigenen Namen, Codex und OpenCode
  lesen ihn aus `TIRNANOG_SOURCE_KEY`; aus jeder anderen Sitzung fällt diese Variable heraus. Ist der
  Speicher zu oder der Wert nicht lesbar, ist das Profil nicht startbar und sagt, warum. Vertrag 0009
  bekommt dazu die Nachträge N12 bis N15 (zur Abnahme). Befehlszeile und Oberfläche kennen den Speicher
  noch nicht (Schritte 5 und 6).
- Plan 0004, Schritt 5: der Schlüsselspeicher an der Befehlszeile. `tirnanog secrets` zeigt den Stand,
  `secrets password`, `unlock`, `lock` und `reset [--yes]` bedienen ihn; `tirnanog source key <quelle>`
  speichert den Schlüssel einer Quelle, `--clear` löscht ihn. Schlüssel und Passwort fragt der Befehl
  verdeckt am Terminal ab oder liest sie als Zeile von der Standardeingabe; als Argument weist er sie mit
  Exit 2 ab. `tirnanog source ls` hat die neue Spalte `SCHLÜSSEL`. Vertrag 0009 bekommt dazu die Nachträge
  N16 bis N19 (zur Abnahme). Die Oberfläche kennt den Speicher noch nicht (Schritt 6).
- Plan 0004, Schritt 6: der Schlüsselspeicher in der Oberfläche. Der Dialog einer Quelle der Art
  „Kompatibel" hat das verdeckte Feld „Schlüssel" mit Stand, „Schlüssel entfernen" und dem eingeklappten
  Weg über eine Umgebungsvariable; die Karte der Quelle zeigt denselben Stand. Über der Liste in „Quellen"
  steht der Schlüsselspeicher mit „Aufschließen …" oder „Zuschließen" und „Passwort ändern …". Neu sind die
  Dialoge „Passwort für den Schlüsselspeicher", „Aufschließen" und „Passwort ändern". Ein Profil am
  geschlossenen Speicher lässt sich starten: nach „Starten" fragt die Oberfläche nach dem Passwort.
  Vertrag 0009 bekommt dazu die Nachträge N20 bis N27 (zur Abnahme). `dist\` ist noch die alte Fassung
  (Schritt 7).
- Plan 0004, Schritt 7: `dist\` enthält den Schlüsselspeicher. Die ausgelieferte Befehlszeile (Native AOT,
  signiert) hat an einem Probedienst einen Speicher angelegt, einen Schlüssel gespeichert, zugeschlossen,
  aufgeschlossen, das Passwort geändert und nach einem Neustart des Dienstes eine Sitzung mit dem
  gespeicherten Schlüssel gestartet. Der Nachweis steht in Vertrag 0009. Offen sind die Abnahme am Rechner
  (Schritt 8) und die der Nachträge (Schritt 9).
- Plan 0005 „Bauumgebung in Docker" als Vormerkung für später: je Projekt ein Container, in dem die
  Agenten bauen und testen. Noch ohne Vertrag; der Plan nennt die sechs Fragen, die davor zu klären sind.
- Ein Projekt sagt, dass `git` zuletzt nicht geantwortet hat (Plan 0006, Punkt 51; Vertrag 0004, N53): das
  neue Feld `gitUnanswered` am Projekt, und `project.changed`, wenn es wechselt. Die Ansicht „Projekte"
  zeigt dann unter den Marken „git antwortet gerade nicht. Gezeigt wird der zuletzt gelesene Stand." und in
  der Liste ein Warnzeichen vor der Zeile zum Git-Stand; `tirnanog project ls` hängt ein Fragezeichen an den
  Zweig (`main * ?`). Ein Projekt, dessen Stand noch nie gelesen werden konnte, heißt „Git-Stand unbekannt"
  statt „kein Git-Repo". `protocol` bleibt `2`.

### Geändert

- Ein Release wird am Rechner des Nutzers signiert, nicht mehr in der CI. Der Workflow auf einem Tag `v*`
  prüft nur noch die Version und legt den Entwurf an; er baut, signiert und liefert nichts und verlangt kein
  Secret für das Zertifikat. Das Windows-Archiv entsteht mit `scripts\publish.ps1 -Out … -Archive …` und wird
  von Hand angehängt (`docs/runbooks/signing.md`); ein Archiv gibt es nur noch von Programmen, deren
  Signatur einen Zeitstempel trägt. `scripts\sign.ps1` nimmt das Zertifikat nur aus dem Benutzer-Speicher.
  Linux-Archive trägt ein Release nicht, solange der Dienst dort nicht läuft (Plan 0006, Punkte 10, 11
  und 49).
- Die Beispiele in den Verträgen 0002 und 0004, im Runbook zum Bauen und in einem Test nennen erfundene
  Pfade statt des Ordners, in dem das Projekt beim Nutzer liegt (Plan 0006, Punkte 12 und 50).
- Ein `mcp`-Befehl, der mit 0 endet und ein Kind zurücklässt, das seine Ausgabe offen hält, gilt als
  gelungen statt als „nicht geantwortet": der Rechnerzugang gibt in diesem Fall den Exitcode ohne Ausgabe
  (`CommandResult.Output` ist dann `null`), und mit einem anderen Exitcode heißt die Meldung „gescheitert
  (Exitcode n)". Im Protokoll steht `mcp.run: <cli> exit 0, Ausgabe nicht zu Ende`. Ein Auskunfts- oder
  Lesebefehl gibt ohne vollständige Ausgabe weiter nichts (Vertrag 0006, N38; Plan 0006, Punkt 52).
- Die Aufzeichnung der Signale (`TIRNANOG_RECORD_SIGNALS=1`) hält von der Nutzlast nur noch die Werte, die
  der Hub auswertet; von jedem anderen Feld stehen Name und Art, etwa `"prompt":"(text)"`. Bisher stand die
  ganze Nutzlast in `signale.jsonl`, auch Eingaben und Ausgaben der Werkzeuge. Jeder Adapter nennt dafür
  die Felder, die er liest (Befund 12 des Reviews; Plan 0006, Schritt 5; Vertrag 0003, Nachtrag vom
  2026-12-13 zu B5).
- OpenCode ist kein Abo mehr: ohne Quelle läuft es über seine „eigene Anmeldung" statt über „dein Abo",
  denn an OpenCode bindet man selbst Anbieter an, mit Abo oder mit Schlüssel. „Abo" heißen nur noch Claude
  Code, Codex und AGY. Das eingebaute Profil heißt „OpenCode (eigene Anmeldung)"; seine Kennung bleibt
  `opencode-abo`. Am Text eines Profils, dessen Quelle das Modell ins Netz weiterreicht, steht jetzt, dass
  das Konto dort auch ein Abo sein kann. Vertrag 0004 bekommt dazu N44, Vertrag 0008 N92 (zur Abnahme).
- Die Beschreibung einer CLI nennt bis zu 64 Schlüsselvariablen statt 16 (Vertrag 0008, N86).
- `session.create`: `projectId` muss ein bekanntes Projekt nennen (sonst `-32007`); bisher freier Text. Mit
  `projectId` darf `cwd` leer sein, die Sitzung startet dann im Ordner des Projekts.
- Eine Sitzung, die der Nutzer beendet, ist `exited` mit dem Hinweis „vom Nutzer beendet", gleich mit
  welchem Exitcode; bisher `failed`, wenn der Prozess abgebrochen werden musste.
- `done` endet nicht mehr durch ein Signal `idle`, sondern erst, wenn der Nutzer hinsieht oder neue Arbeit
  beginnt.
- Abo-Schutz: `--prompt` und die Unterbefehle `e`, `review`, `acp`, `serve`, `api`, `queue`, `app-server`,
  `exec-server`, `mini` sind als Headless-Start verboten, auch in der Form `--schalter=wert`.
- Oberfläche: eine wartende Sitzung gilt nur noch als gesehen, wenn die Ansicht „Sitzungen" zu sehen ist;
  bisher auch dann, wenn „Projekte" ihr Terminal verdeckte.
- Abo-Schutz: die Schlüsselvariablen werden für jede Sitzung aus der Umgebung entfernt, nicht mehr nur für
  Abo-Profile (Vertrag 0004, Regel 21).
- Eine Sitzung nennt, worüber sie bei ihrem Start lief (`billing`, `sourceId`, `model`); die Oberfläche
  zeigt das statt des heutigen Stands ihres Profils, auch im Kontext der Sitzung.
- Oberfläche: Profile kommen und gehen mit den Mitteilungen des Dienstes; bisher wurden sie einmal beim
  Verbinden geholt.
- Oberfläche im Entwurf „Ruhige Karten" (gewählte Richtung A): Liste, Terminal und Kontext sind drei
  abgerundete Karten auf dunklerem Fenstergrund, ebenso Kopf und Abschnitte in Projekten, Profilen, Quellen
  und Abgleich. Neue Palette (neutrales Grau, helles Blau als Akzent), Schrift in vier Größen (12, 14, 16,
  22), Knöpfe 32 hoch, Marken als Pillen. Der Zustand steht in der Liste als Punkt mit Wort, eine Sperre im
  Kontext als getönte Fläche, die Angaben zur Sitzung als Raster. Der Dialog „Neue Sitzung" zeigt je Profil
  einen Wahlpunkt und rechts, worüber es läuft. Das Terminal trägt dieselben Töne (`web/terminal.css`,
  `web/terminal.js`); alle Farben der Oberfläche stehen weiter in `Theme.xaml`.
- Oberfläche: die Titelleiste des Systems trägt die Farbe des Fensters (`WindowTone`, über
  `DwmSetWindowAttribute`). Eine eigene Titelleiste mit Kopf darin ist nicht gebaut.
- Oberfläche: die Marke in der Liste der Profile ist kurz („Netz", „eigene Anmeldung"), damit der Name
  daneben lesbar bleibt; welche Quelle ins Netz reicht, steht auf der Seite des Profils. Der Dialog
  „Quelle" ist nie höher als der Bildschirm.

### Behoben

- Tests mit einem Skript an der Stelle von `git` oder einer CLI scheiterten auf dem Windows-Rechner der CI,
  in drei Läufen drei verschiedene. Dem Testprozess gingen dort die Arbeitsfäden aus: er beginnt mit einem
  je Kern, und jeder Aufruf eines Skripts belegt beim Lesen zwei. Er beginnt jetzt mit 32
  (`ThreadPoolMinThreads` in der Projektdatei der Tests). Dazu wiederholt `WorktreeGitAnswerTests` Aufrufe,
  denen `git` antworten soll, wenn die kurze Frist bei ihnen abläuft; und wo Tests gleich nach einem Aufruf
  null offene Leseaufträge erwarteten, warten sie höchstens eine Sekunde darauf, weil der Dienst erst einen
  Augenblick nach der Rückkehr herunterzählt. Am Dienst ändert sich nichts
  (Plan 0006, Punkte 66, 69 und 72).
- Zwei Tests mit einer wirklichen Shell im ConPTY (`EndToEndTests`, `ConPtyTests`) sagen bei abgelaufener
  Frist, was sie bis dahin gelesen haben; vorher blieb nach einem roten Lauf offen, ob die Shell langsam
  war oder nichts schrieb. `EndToEndTests` wartet 60 s statt 30. Die Ursache des einen roten Laufs in der
  CI ist offen (Plan 0006, Punkt 73).
- Antwortete `git` einem Worktree-Befehl nicht, hieß es „Kein Git-Repo, oder git fehlt" (Plan 0006,
  Punkte 55 und 59; Vertrag 0004, N54). Dafür gibt es jetzt den eigenen Fehlercode `-32020` mit der Meldung
  „git antwortet nicht: <Ordner>" – bei `worktree.list`, `worktree.create`, `worktree.remove` und
  `session.create` mit Worktree; `-32008` heißt wieder nur „kein Repo, oder `git` fehlt". Das Projekt trägt
  danach `gitUnanswered`, und der Dienst liest seinen Stand mit dem nächsten Takt neu. Die Ansicht
  „Projekte" schreibt unter „Worktrees" „git antwortet gerade nicht. Die Worktrees lassen sich im
  Augenblick nicht lesen.", lässt eine schon geladene Tabelle stehen und lädt neu, sobald das Projekt
  meldet, dass `git` wieder antwortet – auch wenn die Mitteilung kam, während ein Laden noch lief. Eine
  Meldung unter „Worktrees" bleibt jetzt stehen, bis ein Laden gelingt. `protocol` bleibt `2`.
- Ein Test zur verschwindenden Pipe wurde auf einem ausgelasteten Rechner rot, obwohl der Code stimmte:
  dem Aufräumen der Pipe blieben 750 ms, bevor der Client nachfragte. Der Client des Tests wartet jetzt
  5 Sekunden (Plan 0006, Punkt 53).
- Verdrängte der Dienst die weitergelesene Ausgabe des ältesten Befehls und ließ sich deren Lesen nicht
  anhalten, wartete der Aufruf bis zu zwei Sekunden je Leitung, und der Befehl fiel danach aus der Zählung:
  der Dienst konnte mehr Leitungen lesen, als die Grenze erlaubt. Jetzt gilt eine Frist für beide
  Leitungen, und wer in ihr nicht endet, behält seinen Platz, bis er zu Ende ist (Vertrag 0006, N37 g;
  Plan 0006, Schritt 40). Die Frist gilt auch, wenn ein Aufruf mehrere Befehle verdrängt: nach ihr wird
  nur noch abgebrochen, nicht mehr gewartet (Punkt 46).
- Endeten zwei Befehle zugleich, deren Ausgabe der Dienst weiterliest, zählte ein Befehl nicht mit, solange
  ein Aufruf auf das Ende seiner Leser wartete; ließen sich die Leser nicht anhalten, konnte der Dienst
  danach mehr Leitungen lesen, als die Grenze erlaubt. Jetzt wird der Reihe nach verdrängt (Vertrag 0006,
  N37 h; Plan 0006, Punkt 48).
- War in der Ablage die Tabelle der gespeicherten Schlüssel beschädigt, bekam ein Schlüssel in falscher
  Form bei `source.key.set` einen inneren Fehler (`-32603`) statt der Auskunft, was an ihm falsch ist
  (`-32011` mit `field: "key"`). Jetzt prüft der Dienst die Anfrage, bevor er die Ablage liest (Vertrag
  0009, N29 g; Plan 0006, Schritt 41).
- Nannte Windows auf die Nachfrage nach der Pipe des Dienstes einen unerwarteten Fehler (etwa zu wenig
  Speicher), galt die Pipe als fehlend: `tirnanog serve --stop` hätte „Es läuft kein Dienst" gemeldet, ein
  Befehl einen zweiten Dienst zu starten versucht. Jetzt heißt nur „nicht gefunden", dass kein Dienst da
  ist (Vertrag 0002, dritter Nachtrag vom 2026-12-14; Plan 0006, Schritt 42).
- Die Tests in `ProjectGitAnswerTests` hängen nicht mehr daran, dass das Skript an der Stelle von `git`
  beim Anlegen des Projekts innerhalb von zwei Sekunden antwortet. Auf dem Windows-Rechner der CI tat es
  das einmal nicht, und ein Test war rot; am Dienst lag es nicht (Plan 0006, Schritt 43). Zwei Lücken, die
  der Umbau ließ, sind geschlossen: ein Schweigen, das mit unverändertem Stand endet, und ein halber Stand
  in einem wiederholten Versuch fallen wieder auf (Schritt 44).
- Die Tests zu `signal` und `statusline` hängen nicht mehr daran, dass der Dienst ihrer Vorrichtung in
  einer halben und einer ganzen Sekunde antwortet. Unter fremder Last auf dem Rechner tat er das zweimal
  nicht, und je ein Test war rot. Die Fristen der Befehle im Programm sind unverändert; nur die Tests
  geben ihnen mehr Zeit, wo nicht die Frist selbst geprüft wird (Plan 0006, Schritt 45).
- Fünf Befunde aus dem Review vor dem Push (Plan 0006, Schritte 35 bis 39):
  - Konnte der Dienst keinen neuen Zuhörer anlegen und ging in der Pause sein einziger Client, stand die
    Pipe leer; ein zweiter Dienst konnte sie nehmen, und der erste stieg dazu. Jetzt bleibt die Instanz der
    zuletzt angenommenen Verbindung offen, bis wieder ein Zuhörer steht (Vertrag 0002, zweiter Nachtrag vom
    2026-12-14).
  - Standen in den Argumenten eines Profils zwei Schalter für Zugangsdaten direkt hintereinander, blieb der
    Wert dahinter in der Anzeige stehen. Jetzt ist er geschwärzt (Vertrag 0004, N52 a).
  - Ein leerer Name in der Nutzlast eines Signals umging den Filter der Aufzeichnung
    (`TIRNANOG_RECORD_SIGNALS`): ein Wert darunter stand in `signale.jsonl`, obwohl der Hub ihn nicht
    auswertet (Vertrag 0003).
  - Wurde an einer besetzten Pipe genau beim Ablauf der Frist eine Instanz frei, galt die Pipe als fehlend:
    `tirnanog serve --stop` hätte „Es läuft kein Dienst" gemeldet. Jetzt gilt sie als vorhanden (Vertrag
    0002, zweiter Nachtrag vom 2026-12-14).
  - Ließ sich ein `git`, das nicht antwortete, nach der Frist nicht beenden, wurde der letzte bekannte
    Git-Stand des Projekts verworfen. Jetzt bleibt er stehen (Vertrag 0004, N52 b).
- Der Takt des Dienstes las den Git-Stand eines Projekts unter Last noch ein zweites Mal, gleich nachdem
  die Liste der Projekte oder das Anlegen ihn gelesen hatte: er hatte das Projekt vorher für fällig
  gehalten und kam erst danach an die Reihe. Jetzt entscheidet sich in dem Augenblick, in dem das Lesen
  beginnt, ob es noch nötig ist (Vertrag 0004, N51 e; Plan 0006, Schritt 34).
- Der Testlauf dauert unter Windows 35 s statt 55 s. Die Testklassen, die am längsten warten, beginnen
  zuerst (`tests/TirNaNog.Tests/Support/LongClassesFirst.cs`), und `HostCommandTests` ist geteilt: was
  nach einem Befehl im Dienst zurückbleibt, prüft `HostLeftoverTests`. An der Last des Laufs ändert sich
  nichts (Plan 0006, Schritt 34).
- Eine Pipe, die es gibt, an der aber keine Instanz frei ist, galt unter Windows als fehlender Dienst:
  `tirnanog serve --stop` meldete „Es läuft kein Dienst" mit Exitcode 0, und Befehle und Oberfläche
  starteten einen zweiten Dienst, der die Pipe nicht belegen kann. Jetzt gilt sie als belegt, wie eine
  Pipe, an der niemand antwortet: die Meldung sagt das, der Exitcode ist 1, und gestartet wird nichts.
  Vorher wartet der Client so lange auf eine freie Instanz, wie ein Dienst für seine Antwort Zeit hätte
  (Vertrag 0002, Nachtrag vom 2026-12-14; Plan 0006, Schritt 25).
- Der Dienst las den Git-Stand eines Projekts unter Umständen zweimal zugleich: beim Anlegen neben seinem
  Sekundentakt, und nach einem Start für die Liste der Projekte neben dem Takt – also jedes Mal, wenn die
  Oberfläche mit dem Dienst startet. Jetzt wartet, wer dazukommt, auf das laufende Lesen und nimmt dessen
  Stand. Dazu: eine Änderung, die während eines Lesens gemeldet wurde, ging mit dessen Ende verloren, und
  das Projekt zeigte bis zu 30 Sekunden den Stand von davor; sie wird jetzt danach gelesen (Vertrag 0004,
  N51; Plan 0006, Schritt 33).
- Tests, die ein Skript an der Stelle von `git` oder einer CLI starten, scheiterten auf einem ausgelasteten
  Rechner: die Frist von einer halben Sekunde lief auch bei Aufrufen ab, die antworten sollten. Die Fristen
  stehen jetzt an einer Stelle (`tests/TirNaNog.Tests/Support/Limits.cs`): eine großzügige, wo eine Antwort
  erwartet wird, und zwei Sekunden, wo der Test das Ablaufen abwartet. Am Dienst ändert sich nichts
  (Plan 0006, Schritt 32).
- Tests, die unter Linux ein Skript schreiben und gleich starten, scheiterten gelegentlich an „Text file
  busy", wenn ein anderer Test im selben Augenblick einen Prozess abspaltete. Solche Dateien schreibt und
  kopiert jetzt ein Kindprozess, an einer Stelle für alle Testklassen
  (`tests/TirNaNog.Tests/Support/Executable.cs`). Am Dienst ändert sich nichts (Plan 0006, Schritt 26).
- Ließen sich die ungesicherten Änderungen eines Ordners nicht feststellen – `git status` antwortete nicht
  oder endete mit einem Fehler, etwa bei einem beschädigten Index –, galt der Ordner als „sauber". Jetzt
  zeigt die Liste der Worktrees dann „ungesichert", `worktree.remove` ohne `force` lehnt ab und nennt den
  Grund, und ein Projekt behält seinen letzten bekannten Git-Stand (Vertrag 0004, N50; Plan 0006,
  Schritt 30).
- Antwortete `git` nicht in der Frist, verlor ein Projekt seinen Git-Stand, als wäre der Ordner kein Repo
  mehr; blieb nur die Frage nach den Änderungen ohne Antwort, zeigte es „sauber". Jetzt gilt der letzte
  bekannte Stand weiter, bis `git` wieder antwortet, einen halben Stand gibt es nicht, und das Protokoll des
  Dienstes nennt es einmal je Schweigen (Vertrag 0004, N49; Plan 0006, Schritt 28).
- Ließ `git` ein Kind zurück, das seine Ausgabe offen hielt – ein Hook etwa, der etwas im Hintergrund
  startet –, wartete der Dienst ohne Frist, bis das Kind endete, und mit ihm alles, was auf den Stand des
  Projekts oder auf einen Worktree wartete. Jetzt gilt die Frist auch für die Ausgabe: ein lesender Aufruf
  gibt dann keine Antwort, ein `worktree add` oder `worktree remove` behält den Exitcode von `git`, und was
  das Kind noch schreibt, liest der Dienst abseits weiter (Vertrag 0004, N48; Plan 0006, Schritt 27).
- Ließ ein Befehl ohne Terminal (Fassung, Verbrauch, `mcp`) ein Kind zurück, das seine Ausgabe offen hielt,
  blieb das Lesen im Dienst hängen, solange das Kind lebte – unter Windows mit je einem Faden, den der
  Dienst für alles andere braucht: nach 20 solchen Befehlen antwortete ein gewöhnlicher Befehl 20 Sekunden
  lang nicht. Jetzt bricht der Aufruf sein Lesen ab, und was das Kind noch schreibt, liest der Dienst
  abseits weiter, für höchstens 16 Befehle zugleich; das Kind beendet er weiter nicht. Die Leser eines
  Befehls schließt der Aufruf selbst (Vertrag 0006, N37; Plan 0006, Schritt 24).
- Gab ein `mcp`-Befehl einer CLI kein Ergebnis – er überschritt die Frist, oder ein Kind hielt seine
  Ausgabe offen –, meldete der Hub einen Fehler und zeigte weiter den Stand von vorher, auch wenn der
  Befehl seinen Eintrag geschrieben oder entfernt hatte. Jetzt liest der Dienst danach neu; die Meldung
  sagt, was dasteht, und der Bericht zeigt es (Vertrag 0006, N36; Plan 0006, Schritt 23).
- Scheiterte das Annehmen von Verbindungen an einem Fehler, den der Dienst nicht kannte, blieb er taub
  stehen: der Prozess lief weiter, nahm aber nichts mehr an, und im Protokoll stand nichts. Jetzt schreibt
  er die Art des Fehlers ins Protokoll, legt einen neuen Zuhörer an und nimmt weiter an; seine Sitzungen
  überleben das. Erst nach fünf Fehlschlägen in Folge endet er, und `tirnanog serve` meldet das und endet
  mit 1 (Vertrag 0002, zweiter Nachtrag vom 2026-12-13; Plan 0006, Schritt 22).
- Hielt jemand die Pipe des Dienstes, ohne auf die Anmeldung zu antworten – ein Dienst, der hängt, oder ein
  fremdes Programm unter demselben Namen –, warteten jeder Befehl und die Oberfläche ohne Ende. Die Antwort
  auf `hub.hello` hat jetzt eine Frist. Läuft sie ab, melden Befehle und Oberfläche „Die Pipe … ist belegt,
  aber dort antwortet kein Dienst" und starten keinen zweiten Dienst; `tirnanog serve --stop` endet dann mit
  1 statt mit „Es läuft kein Dienst" (Vertrag 0002, Nachtrag vom 2026-12-13; Plan 0006, Schritt 21).
- `tnn.cmd`, die Kurzform für die Windows-Eingabeaufforderung, lag auch im Ordner und im Archiv für Linux.
  Sie geht jetzt nur mit, wenn für Windows gebaut wird; sonst liegt das Shell-Skript `tnn` neben dem
  Programm, das auch über einen Verweis aus einem anderen Ordner das Programm neben sich ruft (Vertrag
  0001, Nachtrag vom 2026-12-13; Plan 0006, Schritt 19).
- Ein Befehl ohne Terminal (Auskunft, `mcp`-Befehle), dessen Prozess in der Frist endete, dessen Ausgabe
  aber ein zurückgelassener Kindprozess offen hielt, ließ den Dienst ohne Frist warten – bei einem
  `mcp`-Befehl unter der Sperre des Abgleichs. Ist die Ausgabe nach dem Ende des Prozesses nicht noch
  einmal innerhalb der Frist zu Ende, gibt es jetzt kein Ergebnis; den Kindprozess beendet der Dienst nicht
  (Vertrag 0006, N35; Plan 0006, Schritt 17).
- Ein gespeichertes Profil, dessen Umgebung die Regeln nicht erfüllt – nur durch eine von Hand geänderte
  Ablage möglich –, startete, und `profile.list` gab den Wert jeder Variable an jeden Client zurück. Der
  Dienst misst die Umgebung jetzt wie die Argumente bei jeder Auswertung an den Regeln: ein solches Profil
  startet nicht, der Grund nennt den Namen der Variable, und der Wert einer Variable, deren Name nach
  Zugangsdaten aussieht, steht in Antworten und Mitteilungen als `***` (Vertrag 0004, N47; Plan 0006,
  Schritt 16).
- `source.key.set` und `source.key.clear` antworteten für eine unbekannte Quelle, eine Quelle, die keinen
  Schlüssel haben kann, und einen Schlüssel in falscher Form mit `-32603` („innerer Fehler") statt mit
  `-32011`, wenn der Schlüsselspeicher seinen Stand nicht nennen konnte, etwa weil seine Tabelle in der
  Ablage fehlt. Der Dienst prüft jetzt erst die Anfrage und liest den Stand danach, unter derselben Sperre
  und bevor er etwas speichert oder löscht (Vertrag 0009, N29 f; Plan 0006, Schritt 15).
- Der Dienst nahm keine Verbindung mehr an, wenn ein Client die Pipe öffnete und wieder schloss, bevor der
  Dienst auf dieser Instanz wartete: kurz nach dem Start oder zwischen zwei Verbindungen. Windows meldet
  das beim Warten als Fehler („Die Pipe wird gerade geschlossen"), und die Annahmeschleife fing nur den
  Abbruch. Der Prozess lief danach weiter und hielt die Pipe, war aber für Oberfläche und Befehlszeile
  nicht mehr zu erreichen – auch nicht für `serve --stop`; seine Sitzungen ließen sich nur noch mit dem
  Prozess beenden. Der Dienst verwirft eine solche Verbindung jetzt, legt einen neuen Zuhörer an und nimmt
  weiter an; in `dienst.log` steht das einmal je Lauf (Plan 0006, Schritt 14).
- Der Release-Workflow hätte nichts Brauchbares gebaut: er suchte das Programm unter dem Namen
  `tir-na-nog` statt `tirnanog`, rief `publish.ps1` mit einem Parameter auf, den es nicht gibt (das Skript
  nahm ihn stillschweigend hin und baute nach `dist\`), und hätte eine einzelne Datei ohne
  SQLite-Bibliothek, Katalog und Oberfläche hochgeladen. Er baut jetzt je Plattform den ganzen Ordner,
  signiert unter Windows beide Programme und hängt ein Archiv an den Entwurf
  (`tirnanog-<Version>-win-x64.zip`, `…-linux-x64.tar.gz`, `…-linux-arm64.tar.gz`; die Linux-Archive
  enthalten nur die Befehlszeile, der Dienst läuft dort noch nicht). `scripts/publish.ps1` weist
  unbekannte Parameter ab, prüft den Ordner auf Vollständigkeit und packt ihn mit `-Archive` (mit
  `-PackOnly` ohne zu bauen) – nur, wenn beide Programme die Signatur des Hauses tragen;
  `scripts/publish.sh` sucht `tirnanog` und packt mit einem zweiten Argument. `ci/release.gitlab-ci.yml`
  ist mit angeglichen (Befund 6 des Reviews; Plan 0006, Schritt 9). Der Workflow selbst ist noch nie
  gelaufen.
- MCP-Abgleich: ein `mcp add` oder `mcp remove` einer CLI, das mit einem Fehler endete, galt als gelungen,
  wo der Stand danach nichts entschied – `tirnanog mcp apply opencode` meldete „Ausgeführt.", und
  `tirnanog mcp remove` meldete „Entfernt.", wenn der Stand danach nicht lesbar war. Der Dienst liest jetzt
  den Exitcode: ein solcher Befehl ist nur mit 0 gelungen, die Meldung nennt den Exitcode und was der
  Befehl hinterlassen hat (nie seine Ausgabe), und nach dem Entfernen muss der Stand lesbar sein. Scheitert
  in Claude Code das Entfernen vor dem Ersetzen, läuft das Eintragen nicht mehr (Befund 11 des Reviews;
  Plan 0006, Schritt 8; Vertrag 0006, N34).
- Ein Profil, das schon mit einem Schalter für Zugangsdaten in der Ablage lag (älter als die Regel N45),
  startete weiter, und `profile.list` gab den Wert zurück. Ein gespeichertes Profil wird jetzt bei jeder
  Auswertung an den Regeln für Argumente gemessen und startet nicht, solange es sie verletzt; der Wert
  hinter einem solchen Schalter steht in Antworten und Mitteilungen als `***`. Das Profil bleibt, bis du es
  änderst oder löschst. Nach dem Ändern oder Löschen überschreibt die Ablage den freigegebenen Platz; bisher
  blieb der Wert in der Datei lesbar (Plan 0006, Schritt 7; Vertrag 0004, N46).
- Meldungen zu Argumenten nennen einen Schalter nur noch bis zum Gleichheitszeichen oder ersten Leerraum;
  `--dangerously-… wert` in einer Zeile wiederholte bisher den Wert. `--print wert`, `--settings wert`,
  `--model wert` und `--permission-mode bypassPermissions` als ein Argument werden jetzt wie der Schalter
  selbst abgewiesen, auch in einer Beschreibung (Vertrag 0004, N46 e).
- Tests: der End-to-End-Test lief auf dem wirklichen Rechner. Sein Dienst nahm den Benutzerordner und die
  Variablen des Nutzers, fand dessen CLIs und las deren Sitzungsdateien für den Verbrauch; seine Shell war
  die PowerShell des Nutzers und schrieb jede getippte Zeile in dessen Verlauf. Der Test bekommt jetzt
  einen eigenen Benutzerordner und Katalog, sieht vom Rechner nur die Shell und keine Variable, und die
  Shell startet ohne Profilskript und ohne Verlauf (Befund 14 des Reviews; Plan 0006, Schritt 6).
  `Hub.OpenDefault` nimmt dafür den Rechner auch als Argument.
- Steuerkanal und Datenkanal des Dienstes waren unter Windows über den Netzweg `\\rechner\pipe\…`
  erreichbar, für jeden, der sich dort als derselbe Nutzer anmeldet. Beide Pipes nehmen jetzt nur Clients
  von diesem Rechner an (Befund 7 des Reviews; Plan 0006, Schritt 1; Vertrag 0002, Nachtrag vom 2026-12-12).
  Sie gehören außerdem der Kennung des Nutzers selbst: lief der Dienst mit erhöhten Rechten, hatte bisher
  jeder Administrator des Rechners Zugriff. Oberfläche und Befehlszeile prüfen den Besitzer entsprechend.
- Argumente an ein Skript (`.cmd`, `.bat`, etwa die CLIs aus npm) kommen wörtlich an: `cmd.exe` führt
  nichts mehr aus, was hinter `&` oder `|` steht, und ersetzt `%NAME%` nicht. Ein Argument mit
  Zeilenumbruch oder Anführungszeichen und eine Zeile über 8.191 Zeichen werden abgewiesen, bevor etwas
  startet (Befund 9 des Reviews; Plan 0006, Schritt 2; Vertrag 0001, Nachtrag vom 2026-12-12).
- Die Freigabe eines MCP-Eintrags gilt nur dem Gezeigten: legte ein anderer Client zwischen Anzeige und Ja
  eine andere Adresse fest, führte der Dienst eine Befehlszeile aus, die niemand gesehen hatte, und
  `tirnanog mcp remove` konnte einen Eintrag ohne Rückfrage entfernen, wenn der Stand erst im Dienst lesbar
  wurde. `mcp.apply` nennt jetzt die gezeigte Befehlszeile, `mcp.remove` den gezeigten Eintrag; passt das
  nicht mehr, läuft nichts (`-32013`). **Breaking:** die Protokollfassung ist `2`. Ein laufender Dienst
  eines älteren Baus muss beendet werden, **bevor** die Dateien getauscht werden, und zwar mit der
  bisherigen Befehlszeile (`tirnanog serve --stop`): die neue erreicht ihn nicht mehr und meldet wie die
  Oberfläche nur, dass die Fassung nicht passt. Läuft er nach dem Tausch noch, bleibt das Beenden seines
  Prozesses (Befund 10 des Reviews; Plan 0006, Schritt 3; Vertrag 0006, Nachträge N30 bis N33 vom
  2026-12-12).
- Ein gespeicherter Schlüssel bleibt nicht mehr ohne seine Quelle zurück und geht nicht an eine andere:
  endete der Dienst beim Entfernen einer Quelle zwischen zwei Schritten, lag ihr Schlüssel weiter im
  Speicher, und eine spätere Quelle gleichen Namens – auch mit anderer Adresse – bekam ihn. Jetzt geht erst
  der Schlüssel, dann die Quelle, und eine neue Quelle beginnt ohne gespeicherten Schlüssel (Befund 8 des
  Reviews; Plan 0006, Schritt 4; Vertrag 0009, Nachtrag N29 vom 2026-12-12).
- Anlegen und Entfernen einer Quelle und das Setzen und Löschen ihres Schlüssels laufen nacheinander: eine
  neue Quelle ist erst zu sehen, wenn der Schlüssel unter ihrer Kennung gelöscht ist, und ein Entfernen
  trifft keine Quelle mehr, die inzwischen unter derselben Kennung entstanden ist (Vertrag 0009, N29 d).
- Ein Aufruf, der im Dienst an der Ablage scheitert, bekommt jetzt eine Fehlerantwort (`-32603`) statt
  keiner; bisher wartete der Aufrufer, bis seine Verbindung endete (Vertrag 0009, N29 e).
- Aus dem ersten Lauf der CI (Plan 0006): 35 Tests des MCP-Abgleichs scheiterten unter Linux, weil der
  nachgestellte Rechner der Tests den Programmnamen aus einem Windows-Pfad nicht erkannte; das Programm
  selbst war nicht betroffen. Vier Fehlalarme von gitleaks stehen in `.gitleaksignore`.
- Aus dem Review vor dem ersten Push (die übrigen Befunde stehen in Plan 0006):
  - `ANTHROPIC_AUTH_TOKEN` gehört jetzt zu den Schlüsselvariablen des Abo-Schutzes. Stand die Variable in
    der Umgebung des Dienstes, lief ein Abo-Profil von Claude Code still über die API-Abrechnung (Vertrag
    0003, Nachtrag vom 2026-12-12).
  - Die Frage nach der Fassung in der Beschreibung einer CLI konnte ein beliebiger Befehl sein und lief
    beim Aufnehmen ohne Rückfrage. Sie ist jetzt genau ein Argument: `--version`, `-version`, `-v`, `-V`
    oder `version` (Vertrag 0008, N93). Eine eigene Beschreibung mit mehr Argumenten an dieser Stelle ist
    ungültig, bis sie geändert ist.
  - Profile und Beschreibungen nahmen Schalter für Zugangsdaten wie `--api-key <wert>` an und speicherten
    den Wert im Klartext. Solche Schalter sind jetzt ungültig, auch wenn Schalter und Wert als ein Argument
    in einer Zeile stehen (Vertrag 0004, N45, und Vertrag 0008, N94).
  - Eine Quelle, die mit `ANTHROPIC_AUTH_TOKEN` als Schlüsselvariable gespeichert ist, bleibt beim Laden
    bestehen und behält ihre Kennung; neu eintragen lässt sich der Name nicht (Vertrag 0003).
  - `--password=<wert>` und `--key=<wert>` wurden abgewiesen, die Fehlermeldung wiederholte aber den Wert.
    „Unbekannte Option" nennt jetzt nur den Namen (Vertrag 0009, N28).
- Der Hinweis „braucht dich" nach der Abweisung eines Gates hielt nur bis zum nächsten Zustandswechsel der
  Sitzung, also wenige Sekunden. Er bleibt jetzt, bis die Sitzung angesehen wird (Vertrag 0007, Regel 6
  und N4).
- Vorleseprogramme hörten an den Zeilen der Worktree-Tabelle den Namen des Typs statt Ordner, Zweig und
  Stand; das Eingabefeld im Dialog „Projekt umbenennen" hatte keinen Namen.
- `session.sendText` und `tirnanog send`: bei Codex blieb der Text im Eingabefeld stehen, statt abgeschickt
  zu werden. Codex puffert schnell getippten Text als Einfügen und liest ein Enter währenddessen und bis
  120 ms danach als Zeilenwechsel; für 4729 Zeichen dauert das 2,7 Sekunden. Der Codex-Adapter nennt jetzt
  die Taste „Ende" (`IHarnessAdapter.BeforeSubmit`, Vertrag 0003, Nachtrag S1, abgenommen am 2026-12-11), die der
  Dienst hinter den Text schreibt; damit hängt das Absenden nicht mehr von der Zeit ab. Für alle CLIs ist
  der Abstand vor dem Enter 300 ms statt 80 ms, und ein Enter ohne Text geht sofort.
