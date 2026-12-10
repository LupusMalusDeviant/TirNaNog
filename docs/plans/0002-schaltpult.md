# Plan 0002 – Schaltpult (Meilenstein 1)

Stand: 2026-12-09 · Verträge: 0001, 0002, 0003, 0004 · Entscheidungen: ADR 0001 bis 0007

## Ziel

Der Nutzer führt alle seine Agent-CLIs aus einem Fenster. Abnahmekriterium für den Meilenstein: je eine
Sitzung von Claude Code, Codex, OpenCode und AGY läuft gleichzeitig, jede zeigt ihren richtigen Zustand, das
Fenster wird geschlossen und wieder geöffnet, und alle vier Sitzungen sind noch da und bedienbar.

Der Meilenstein ist in sechs Stufen geschnitten. Jede Stufe endet benutzbar und mit grünem `brokkr verify`.
Stufe A und B sind durch die Verträge 0001 bis 0003 gedeckt; C bis F beginnen jeweils mit ihrem Vertrag.

Meilenstein 2 (Dirigent: Agenten stoßen andere Sitzungen an, Relay-Rollen ziehen in den Hub um) bekommt einen
eigenen Plan, sobald Stufe B steht.

## Schritte

Erledigt: `[erledigt]` vor die Triage-Marke setzen, am besten mit `brokkr plan done <plan> <schritt>`.

### Stufe A – Ein Terminal lebt

1. [erledigt] [braucht Nutzer/Unreal/Hardware] Verträge 0001 bis 0003 abnehmen; offenen Punkt „CI auf Linux" entscheiden.
2. [erledigt] [braucht Nutzer/Unreal/Hardware] Layout der Oberfläche aus zwei gezeigten Varianten wählen.
3. [erledigt] [Claude-prüfbar] Solution nach Vertrag 0001 aufbauen: `Core`, `Protocol`, `Pty`, `Adapters`, `Dienst`,
   Programm `tirnanog` (Befehlsname umstellen), `App`. Architekturtests für die vier harten Grenzen.
4. [erledigt] [Claude-prüfbar] `Core`: Typen, Zustandsautomat mit Tests für jeden erlaubten und verbotenen Übergang.
5. [erledigt] [Claude-prüfbar] `Pty`: ConPTY-Start, Ein- und Ausgabe, Größenänderung, Puffer, Beenden des Prozessbaums.
   Test: `cmd /c echo` hin und zurück, Größenänderung, Abbruch.
6. [erledigt] [Claude-prüfbar] `Dienst` mit Steuer- und Datenkanal nach Vertrag 0002, Adapter `generic`, SQLite-Ablage.
   Tests gegen das Protokoll ohne Oberfläche, einschließlich Fassungsabgleich und aller Fehlercodes.
7. [erledigt] [Claude-prüfbar] Befehlszeile: `serve`, `ls`, `new`, `send`, `stop`, `signal`.
8. [erledigt] [Claude-prüfbar] `App`: Fenster nach gewähltem Layout, ein Terminal mit WebView2 und xterm.js, Sitzungsliste.
9. [braucht Nutzer/Unreal/Hardware] Abnahme am Bildschirm: PowerShell als `generic`-Sitzung starten, tippen,
   Fenster schließen, wieder öffnen, Sitzung ist da.

### Stufe B – Vier CLIs mit Zustand

10. [erledigt] [Claude-prüfbar] Ereignisnamen je CLI an der Dokumentation der installierten Fassung prüfen und in
    Vertrag 0003 nachtragen (Vertragsänderung, erneut zur Abnahme).
11. [erledigt] [Claude-prüfbar] Adapter Claude Code, mit aufgezeichneten Signalen als Testdaten.
12. [erledigt] [Claude-prüfbar] Adapter Codex, OpenCode, AGY, ebenso.
13. [erledigt] [Claude-prüfbar] Abo-Schutz: Architekturtest gegen Headless-Schalter, Test für entfernte Schlüsselvariablen.
14. [erledigt] [Claude-prüfbar] Oberfläche: Statusübersicht über alle Sitzungen, Hinweis bei `blocked` und `done`,
    mehrere Terminals nebeneinander, Fortsetzen beendeter Sitzungen.
15. [braucht Nutzer/Unreal/Hardware] Abnahme nach dem Kriterium oben, mit echten Abo-Sitzungen aller vier CLIs.
    Dabei offenen Punkt 1 aus Vertrag 0002 (Bildschirm nach dem Anhängen) an jeder CLI prüfen.

### Stufe C – Projekte, Worktrees, Profile, Modell-Quellen

16. [erledigt] [braucht Nutzer/Unreal/Hardware] Vertrag „Projekte und Profile" abnehmen: abgenommen am 2026-12-09 als
    `docs/contracts/0004-projekte-und-profile.md`, mit den Entscheidungen E1 bis E5 (jeweils a) und den
    Änderungen an den Verträgen 0001 bis 0003. Vor dem Bau der drei neuen Ansichten (Projekte, Profile,
    Quellen) stehen je zwei gezeigte Varianten und die Wahl des Nutzers.
17. [Claude-prüfbar] Projekte verwalten, Brokkr-Projekte erkennen, neue Sitzung wahlweise im eigenen Worktree.
    Stand 2026-12-09: Dienst, Protokoll und Befehlszeile sind gebaut und mit Tests belegt (`project ls|add|rm`,
    `new --project … --worktree`). Die Ansicht „Projekte" ist nach der gewählten Variante B gebaut (Leiste
    links, Liste, Seite des Projekts mit Worktrees und Sitzungen, Dialog „Neue Sitzung" mit Worktree-Wahl).
    Die Nachträge N1 bis N10 in Vertrag 0004 sind am 2026-12-09 abgenommen. Offen: die Abnahme am
    Bildschirm (unten).
18. [Claude-prüfbar] Modell-Quellen Ollama, `llama-server`, Strata: Zustand anzeigen, starten, stoppen.
    Stand 2026-12-09: Dienst, Protokoll und Befehlszeile sind gebaut und mit Tests belegt
    (`source.list|add|update|remove|refresh|start|stop`, `tirnanog source ls|start|stop`). Am laufenden
    Ollama dieses Rechners nur lesend geprüft; einen wirklichen Start oder Stopp einer Quelle hat Claude
    nicht ausgelöst (Prüfliste unten). Die Nachträge N11 bis N24 in Vertrag 0004 sind am 2026-12-09
    abgenommen. Die Ansicht „Quellen" ist nach der gewählten Variante B gebaut (Liste links, Seite der
    Quelle mit Modellen, „Nutzbar mit" und „Start durch den Hub", Dialog zum Eintragen und Bearbeiten).
    Offen: die Abnahme am Bildschirm (unten).
19. [Claude-prüfbar] Profile pflegen (Harness, Quelle, Modell, Argumente, Umgebung), Kennzeichnung Abo/lokal.
    Vorher die Bindung je CLI an eine Quelle an der Dokumentation der installierten Fassung prüfen und in
    Vertrag 0004 nachtragen (Vertragsänderung, erneut zur Abnahme – wie Schritt 10). Stand 2026-12-09: geprüft
    und als Befund B1 bis B7 eingetragen; abgenommen am 2026-12-09, B7 in der Fassung a) (Strata bleibt
    startbar mit dem Hinweis „ohne Werkzeugaufrufe"). Das betrifft die Abnahme in Schritt 20.
    Stand 2026-12-09, Bau: Kern (Regeln für Argumente, Umgebung und Abrechnung), die Bindung in den vier
    Adaptern, Dienst (`profile.create|update|remove`, Ablage, Startbarkeit aus dem Stand der Quelle),
    Protokoll und `tirnanog profile ls` sind gebaut und mit Tests belegt. Es wurde keine CLI mit einem
    Modell gestartet; ob eine CLI mit dem, was der Adapter ihr mitgibt, an der Quelle arbeitet, zeigt erst
    Schritt 20. Die Ansicht „Profile" ist nach der gewählten Variante A gebaut (Liste und Seite, Dialog zum
    Anlegen, Bearbeiten und Kopieren, Löschen mit Rückfrage) und an einem Probedienst geprüft: angelegt,
    geändert, kopiert und gelöscht über die Oberfläche, abgelehnte Eingaben mit Grund, ein nicht startbares
    Profil, ein Profil mit laufender Sitzung (ein reines PowerShell-Terminal). Die Nachträge N25 bis
    N43 in Vertrag 0004 sind am 2026-12-09 abgenommen, F1 und F2 mit a) entschieden. Offen: die Proben am
    Bildschirm (Prüfliste unten) und F3 (Schritt 20).
20. [braucht Nutzer/Unreal/Hardware] Abnahme: je eine Sitzung „OpenCode mit Ollama" und „Claude Code mit
    Strata" auf diesem Rechner.

### Stufe D – Abo- und Limit-Übersicht

21. [erledigt] [braucht Nutzer/Unreal/Hardware] Vertrag „Verbrauch" abnehmen (welche Quelle je CLI, wie oft
    gelesen). Vertrag 0005 am 2026-12-10 abgenommen, V1 bis V6 nach Vorschlag entschieden. Quellen: Claude
    Code über die Statuszeile, Codex aus seinen Sitzungsdateien, AGY über `agy usage --json`; OpenCode
    nennt kein Kontingent. Die Statuszeile von Claude Code ist nur aus der Dokumentation belegt, nicht an
    einer laufenden Sitzung.
22. [erledigt] [Claude-prüfbar] Verbrauch je Abo lesen und anzeigen, nur über Auskunftsbefehle und lokale Dateien.
    Stand 2026-12-10: Dienst und Befehlszeile sind gebaut (`usage.list`, `usage.refresh`, `usage.changed`,
    `tirnanog usage`, `tirnanog statusline`), ebenso die Anzeige in der Oberfläche (gewählte Variante A:
    Leiste im Kopf, Einzelheiten auf Klick); `scripts/verify.ps1` mit 1112 von 1112 Tests. Die Nachträge
    N1 bis N18 in Vertrag 0005 sind am 2026-12-10 abgenommen. Was nur der Nutzer zeigen kann, steht in
    Schritt 23.
23. [braucht Nutzer/Unreal/Hardware] Zahlen gegen die Anzeigen der Anbieter vergleichen. Dazu gehört die
    erste Abo-Sitzung von Claude Code aus dem Hub: erst sie zeigt, ob die Statuszeile ankommt.

### Stufe E – Skill- und MCP-Abgleich

24. [erledigt] [braucht Nutzer/Unreal/Hardware] Vertrag „Abgleich" abnehmen; Bifröst-Endpunkt und Zielordner
    je CLI nennen. Vertrag 0006 am 2026-12-10 abgenommen, A1 bis A6 nach Vorschlag entschieden: ein
    gemeinsamer Zielordner `~/.agents/skills` für Codex, AGY und OpenCode; der Eintrag heißt `mcpmcp` und
    zeigt auf die Adresse des heutigen Eintrags in Claude Code; der Token kommt über den Namen einer
    Umgebungsvariable oder der Nutzer führt den Befehl selbst aus.
25. [Claude-prüfbar] Skill-Abgleich von `~/.claude/skills` in die anderen CLIs: Abweichungen anzeigen,
    nach Freigabe schreiben, eigenes Verzeichnis der gelegten Skills führen. Tests gegen Wegwerf-Ordner.
    [Dienst und Befehlszeile erledigt am 2026-12-10: `skills.status`, `skills.apply`, `skills.exclude`,
    `tirnanog skills`; am Probedienst mit den echten Skills gegen ein Wegwerf-Ziel geprüft. Die Nachträge
    N1 bis N14 in Vertrag 0006 sind am 2026-12-10 abgenommen; für die Ansicht „Abgleich" ist Variante A
    gewählt (eine Tabelle, Plan-Leiste unten) und am 2026-12-10 gebaut und am Probedienst geprüft; dazu
    die Nachträge N15 bis N18, abgenommen am 2026-12-10. Offen: der erste Abgleich in das echte Ziel – der ist
    die Freigabe des Nutzers.]
26. [Claude-prüfbar] Bifröst-Eintrag je CLI über deren eigenen `mcp`-Befehl, nach Freigabe.
    [Kern, Adapter, Dienst und Befehlszeile gebaut am 2026-12-10: `mcp.get`, `mcp.check`, `mcp.set`,
    `mcp.apply`, `mcp.remove`, `tirnanog mcp`; am Probedienst mit den echten CLIs gegen umgelegte
    Konfigurationen geprüft (AGY nur gelesen). Die Nachträge N19 bis N27 in Vertrag 0006 sind am
    2026-12-10 abgenommen; der MCP-Teil der Ansicht „Abgleich" ist nach der gewählten Variante A (unter
    den Skills) am 2026-12-10 gebaut und am Probedienst geprüft; die Nachträge N28 und N29 dazu sind am
    2026-12-10 abgenommen. Beim Nutzer: die Adresse festlegen (`tirnanog mcp set`), die Variable für den Token in Windows
    setzen und der erste `mcp apply` in eine echte Konfiguration.]
27. [braucht Nutzer/Unreal/Hardware] Abnahme: derselbe Skill löst in zwei verschiedenen CLIs aus.

### Stufe F – Hausregeln für alle CLIs

28. [braucht Nutzer/Unreal/Hardware] Vertrag für die Git-Hooks in Brokkr abnehmen (eigene Aufgabe dort).
29. [Claude-prüfbar] Brokkr: `pre-commit` und `pre-push` mit denselben Prüfungen wie die heutigen Hooks.
30. [Claude-prüfbar] Hub: Anzeige, welches Gate in welcher Sitzung sperrt.
31. [braucht Nutzer/Unreal/Hardware] Abnahme: ein Push aus Codex ohne Review-Markierung wird abgewiesen.

## Risiken

- **ConPTY und Vollbild-CLIs.** Darstellungsfehler bei einzelnen CLIs (Maus, alternativer Bildschirm,
  Zeichenbreiten) zeigen sich erst mit den echten Programmen. Deshalb steht die Abnahme mit echten CLIs schon
  in Stufe B und nicht am Ende.
- **Signale ändern sich mit CLI-Updates.** Aufgefangen durch den Rückfall auf die Ausgabe (Vertrag 0003) und
  den Fassungsabgleich; trotzdem laufender Pflegeaufwand je Adapter.
- **Native AOT.** Der Dienst ist AOT-übersetzt; Bibliotheken mit Reflexion (JSON, SQLite-Zugriff) müssen dazu
  passen. Was AOT bricht, ist durch `IsAotCompatible` schon beim Build ein Fehler.
- **CI.** WPF und ConPTY laufen nur unter Windows. Entschieden am 2026-12-09 (Vertrag 0001, Punkt 1): Ubuntu
  bleibt in der CI, baut alles und überspringt die 11 Windows-Tests.
- **Bekannter Befund: `brokkr check --strict` ist rot** mit „CHANGELOG.md: von Hand geändert (gehört
  brokkr)". Die `CONTRIBUTING.md` verlangt diese Handeinträge, Brokkr 0.2.0 hat keinen Befehl, den Konflikt
  aufzulösen. Entschieden am 2026-12-09: das ist ein Fehler in Brokkr und wird dort behoben; hier wird nichts
  überschrieben und die Sperrdatei nicht von Hand angepasst. Bis dahin wäre der CI-Job `brokkr-check` rot,
  sobald das Secret `BROKKR_TOKEN` gesetzt ist.
- **Umfang.** Sechs Stufen sind viel für einen Meilenstein. Nach Stufe B ist der Kern benutzbar; C bis F sind
  voneinander unabhängig und können in anderer Reihenfolge oder später kommen.
- **Zulässigkeit unter Abo.** Der Hub lässt die CLIs interaktiv laufen (ADR 0001). Ändert ein Anbieter seine
  Bedingungen, betrifft das den jeweiligen Adapter; der Hub kann eine CLI dann nicht „retten".

## Prüfliste für den Nutzer

1. Verträge 0001, 0002, 0003 lesen und abnehmen oder Änderungen nennen.
2. ADR 0001 bis 0007 von „Vorgeschlagen" auf „Angenommen" setzen lassen oder widersprechen.
3. [erledigt am 2026-12-09] CI auf Linux: Ubuntu bleibt mit abgegrenztem Umfang. Ebenfalls entschieden:
   Dienst startet nur bei Bedarf (Vertrag 0001, Punkt 3), kein Ereignisverlauf in Meilenstein 1
   (Vertrag 0002, Punkt 2), der Brokkr-Befund zum CHANGELOG wird in Brokkr behoben (siehe Risiken).
4. Layout-Variante wählen.
5. Nach Stufe A und Stufe B jeweils am Bildschirm abnehmen (Schritte 9 und 15).

### Abnahme Stufe A am Bildschirm (Schritt 9)

Vorher `scripts\publish.ps1` laufen lassen (siehe `docs/runbooks/bauen-und-starten.md`).

1. `dist\TirNaNog.App.exe` starten, ohne dass ein Dienst läuft. Oben steht nach kurzer Zeit „Dienst 0.1.0 ·
   Prozess …"; kein Konsolenfenster blitzt auf.
2. „Neue Sitzung" → Profil „PowerShell", Ordner eines Projekts, „Starten". Das Terminal zeigt die
   Eingabeaufforderung in diesem Ordner, links steht die Sitzung unter „Ruht" oder „Läuft".
3. Tippen: `Get-ChildItem`, dann etwas Längeres (`1..300`) und mit dem Mausrad zurückblättern. Umlaute
   tippen (`echo äöüß`). Text mit der Maus markieren, Strg+C kopiert, Strg+V fügt ein.
4. Das Fenster größer und kleiner ziehen: der Text bricht neu um, nichts wird abgeschnitten.
5. Eine zweite Sitzung starten, „Mitte teilen": beide Terminals stehen nebeneinander, das aktive trägt oben
   einen blauen Strich. Im Posteingang die andere Sitzung wählen: der Strich wechselt.
6. Die Oberfläche schließen und wieder öffnen: beide Sitzungen sind noch da, mit ihrer bisherigen Ausgabe.
7. In einer Konsole `dist\tirnanog.exe ls` zeigt dieselben Sitzungen; `tirnanog send <sitzung> "echo hallo"`
   erscheint im Terminal der Oberfläche.
8. „Beenden" bei einer Sitzung: nach spätestens fünf Sekunden steht sie unter „Beendet". „Aus der Liste
   entfernen" nimmt sie weg.
9. Urteil zum Aussehen: Farben, Schriftgrößen, Abstände, Breite der drei Spalten. Was stört, wird in
   `src/TirNaNog.App/Theme.xaml` an einer Stelle geändert.

### Abnahme Projekte und Worktrees am Bildschirm (Schritt 17)

Stand 2026-12-09. Am Probe-Dienst gesehen (Bild des Fensters, Wegwerf-Repo, PowerShell-Sitzungen): Leiste,
Liste, Seite des Projekts, Tabelle der Worktrees, Sprung von einer Sitzung des Projekts in ihr Terminal,
Dialog „Neue Sitzung" mit Vorschau von Zweig und Ordner. **Nicht geklickt** und deshalb hier zu prüfen:

1. „+ Projekt": einen Ordner wählen. Erwartet: er steht in der Liste, mit Zweig oder „kein Git-Repo"; im
   Ordner selbst ist nichts dazugekommen.
2. „Neue Sitzung im Worktree …" mit einem Titel starten. Erwartet: die Ansicht wechselt zu „Sitzungen", das
   Terminal steht im Ordner `<Projekt>.worktrees\<name>`, im Kontext steht „eigener Worktree"; `git branch`
   im Projekt zeigt `tnn/<name>`.
3. In der Tabelle „Sitzung darin" bei einem freien Worktree: die Sitzung startet dort.
4. „Entfernen …" bei einem Worktree mit einer neuen, nicht gesicherten Datei. Erwartet: erst die Rückfrage,
   dann eine zweite mit der Liste der Dateien; nach „OK" ist der Ordner weg, der Zweig steht noch.
5. Bei einem Worktree mit laufender Sitzung und bei einem von Hand angelegten gibt es kein „Entfernen …",
   und der Grund steht unter dem Ordner.
6. „Umbenennen" und „Aus der Liste nehmen": der Ordner bleibt, die Sitzungen bleiben und stehen danach ohne
   Projekt im Kontext.
7. Urteil zum Aussehen der Ansicht; was stört, wird in `src/TirNaNog.App/Theme.xaml` geändert.

### Abnahme Modell-Quellen (Schritt 18)

Vorher `scripts\publish.ps1` laufen lassen. Die Punkte 1 bis 6 gehen an der Befehlszeile und genauso in
der Ansicht „Quellen" (links in der Leiste): dort mit den Knöpfen „Starten", „Stoppen" und „Neu fragen".

1. `dist\tirnanog.exe source ls`, während Ollama läuft: eine Zeile `ollama … running` mit der Zahl der
   Modelle und der Adresse `http://127.0.0.1:11434`.
2. `dist\tirnanog.exe source stop ollama`: wird abgelehnt mit „Der Hub hat diese Quelle nicht gestartet
   und stoppt sie deshalb nicht." Ollama läuft weiter.
3. Ollama selbst beenden (Symbol im Infobereich → Beenden), dann `source ls`: `stopped`.
   `source start ollama`, danach mehrmals `source ls`: erst `starting *`, nach wenigen Sekunden
   `running *`. Es erscheint kein Fenster. Was Ollama schreibt, steht in
   `%LOCALAPPDATA%\TirNaNog\logs\quelle-ollama.log`.
4. `dist\tirnanog.exe serve --stop`, dann wieder `source ls`: Ollama läuft noch und trägt weiter den
   Stern (E3 a: eine vom Hub gestartete Quelle überlebt den Dienst und wird wiedererkannt).
5. `source stop ollama`: „ollama  gestoppt", `source ls` zeigt `stopped`, und im Task-Manager ist kein
   `ollama.exe` mehr.
6. Port belegt: Ollama wieder von Hand starten (wie sonst auch). Eine zweite Quelle auf demselben Port gibt
   es nicht (die Adresse ist vergeben); deshalb genügt hier `source start ollama`: „Die Quelle läuft
   bereits." Den Fall „ein fremdes Programm hält den Port" zeigt `source ls` als
   `stopped … (antwortet nicht; Port N hält <programm>)`, sobald eine Quelle auf einem solchen Port
   eingetragen ist: in der Ansicht „Quellen" mit „+ Quelle" eine auf einem Port eintragen, den ein anderes
   Programm hält.
7. In der Ansicht „Quellen" mit „+ Quelle" `llama-server` und Strata eintragen (Programm, Argumente,
   Adresse), starten, stoppen. Bei `llama-server` mit einem großen Modell: bleibt die Quelle „startet",
   solange er lädt? Stimmen die Modelle in der Tabelle, und steht bei Strata „ohne Werkzeugaufrufe"?
8. [erledigt am 2026-12-09] Nachträge N11 bis N24 in Vertrag 0004 abgenommen, Variante B der Ansicht
   gewählt.
9. Urteil zum Aussehen der Ansicht „Quellen": Liste, Seite, Tabelle der Modelle, Dialog. Was stört, wird
   in `Theme.xaml` oder an der Ansicht geändert.

### Abnahme Profile (Schritt 19)

1. [erledigt am 2026-12-09] Variante A der Ansicht „Profile" gewählt (Liste und Seite, wie „Projekte" und
   „Quellen").
2. [erledigt am 2026-12-09] Nachträge N25 bis N42 in Vertrag 0004 abgenommen.
3. [erledigt am 2026-12-09] F1 a): die Betriebsarten bleiben erlaubt. F2 a): `-c`, `--config` und
   `--settings` sind in den Argumenten eines Profils abgelehnt (Nachtrag N43, gebaut). F3 – ob Claude Code
   weitere Modellvariablen braucht – zeigt erst Schritt 20.
4. Vorher `scripts\publish.ps1`. `dist\tirnanog.exe profile ls`: die fünf eingebauten Profile, vier davon
   mit „dein Abo", die Shell mit „lokal"; in der Spalte START „bereit" oder „nein:" mit dem Grund.
5. In der Ansicht „Profile" (links in der Leiste) mit „+ Profil" ein Profil „Claude Code mit Ollama"
   anlegen (Quelle Ollama, ein Modell aus ihrer Liste). Steht dort „lokal" bei einem Modell auf diesem
   Rechner und „über Ollama ins Netz" bei einem `:cloud`-Modell? Ollama beenden: wird das Profil spätestens
   nach 15 Sekunden „nicht startbar" mit dem Grund, ohne dass man etwas drückt?
6. Im Dialog das Argument `--dangerously-skip-permissions` oder die Variable `GITHUB_TOKEN=x` eintragen:
   „Anlegen" ist gesperrt, und darunter steht ein Satz, der sagt warum. Bei AGY ist die Quelle gesperrt,
   mit Grund.
7. „Neue Sitzung" auf der Seite eines Profils: der Dialog „Neue Sitzung" öffnet sich mit diesem Profil
   vorbelegt. Die Sitzung steht danach auf der Seite des Profils und nennt, worüber sie läuft.
8. Ein Profil löschen, mit dem eine Sitzung läuft: „Löschen …" ist gesperrt und nennt die Sitzung. Nach
   ihrem Ende geht es; die beendete Sitzung bleibt in der Liste und lässt sich nicht fortsetzen.
9. Ein eingebautes Profil: „Bearbeiten" und „Löschen …" sind gesperrt, „Kopieren" legt ein eigenes an.
10. Urteil zum Aussehen der Ansicht und des Dialogs; was stört, wird in `Theme.xaml` oder an der Ansicht
    geändert.
11. Der eigentliche Beweis – eine Sitzung mit Quelle arbeitet und spricht nicht das Abo an – ist Schritt 20.

### Abnahme Stufe B am Bildschirm (Schritt 15)

Stand 2026-12-09. Gebaut und mit Tests belegt ist alles, was ohne laufende CLI prüfbar ist; die Testdaten
unter `tests/TirNaNog.Tests/Signale/` sind **aus der Dokumentation gebaut**, nicht aufgezeichnet. Was nur
eine echte Sitzung zeigt, steht in Vertrag 0003 unter B7 und wird hier geprüft. Abo-Sitzungen startet nur
der Nutzer.

Vorher: `dist\tirnanog.exe serve --stop`, `scripts\publish.ps1`, dann in einer Konsole
`$env:TIRNANOG_RECORD_SIGNALS = "1"; dist\tirnanog.exe serve` (zeichnet die Signale auf, siehe Runbook) und
`dist\TirNaNog.App.exe` starten.

1. [erledigt am 2026-12-09] **Vertrag 0003, B8:** die acht Punkte aus dem Bau sind abgenommen.
2. **Claude Code:** neue Sitzung, eine kurze Aufgabe geben, die ein Werkzeug braucht, das nachfragt (etwa
   „lege die Datei probe.txt an"). Erwartet: „arbeitet" mit dem Namen des Werkzeugs, bei der Nachfrage
   „wartet auf dich" unter „Braucht dich", nach der Freigabe wieder „arbeitet", am Ende „fertig". Im Kontext
   steht hinter der Dauer „Signal der CLI".
3. **Codex:** neue Sitzung. Beim ersten Mal zeigt Codex seinen Dialog zum Vertrauen in die Hooks: bestätigen.
   Dann dieselbe Probe wie bei Claude Code. Danach eine zweite Codex-Sitzung starten: kommt der Dialog
   noch einmal? (Entscheidung E1 a setzt voraus, dass Codex es sich merkt.)
4. **AGY:** dieselbe Probe. Erwartet: Zustände wie oben; bei einer Nachfrage steht ihr Anlass im Detail.
5. **OpenCode:** dieselbe Probe. Erwartet: Zustände wie oben. Steht im Kontext „aus der Ausgabe gedeutet", läuft der
   Hintergrunddienst von OpenCode nicht oder nimmt die vorgegebene Kennung nicht an – dann den Inhalt von
   `%LOCALAPPDATA%\TirNaNog\logs\dienst.log` nennen.
6. **Hinweis:** während eine Sitzung arbeitet, in ein anderes Programm wechseln. Wird sie fertig oder fragt
   nach, blinkt das Symbol in der Taskleiste, und der Fenstertitel beginnt mit „(1)". Das Fenster nach vorn
   holen: das Blinken endet; die gezeigte Sitzung gilt als gesehen, die Zahl verschwindet.
7. **Nebeneinander:** „Mitte teilen", links eine Sitzung, rechts eine andere CLI. Beide lassen sich bedienen.
8. **Abnahmekriterium des Meilensteins:** je eine Sitzung aller vier CLIs läuft. Die Oberfläche schließen und
   wieder öffnen: alle vier sind da, mit ihrem Zustand, und lassen sich bedienen. Dabei je CLI ansehen, ob
   der Bildschirm nach dem Wiederanhängen stimmt (offener Punkt 1 aus Vertrag 0002).
9. **Fortsetzen:** eine Sitzung je CLI beenden („Beenden" – sie steht als „beendet: vom Nutzer beendet" in
   der Liste), dann „Fortsetzen". Erwartet: dieselbe Unterhaltung geht weiter.
10. **Dienst beenden:** `dist\tirnanog.exe serve --stop` nennt die Zahl der laufenden Sitzungen. Nach dem
    nächsten Start stehen sie als „fehlgeschlagen: Dienst beendet" da und lassen sich fortsetzen.
11. **Abo-Schutz ansehen:** in einer der Sitzungen `/status` (oder was die CLI dafür hat) zeigt das Abo,
    nicht einen API-Schlüssel. Ist auf dem Rechner eine Schlüsselvariable gesetzt, meldet der Hub beim
    Start, dass er sie für die Sitzung entfernt hat.
12. **Aufzeichnungen:** die Dateien `%LOCALAPPDATA%\TirNaNog\sessions\<Sitzung>\signale.jsonl` ansehen (sie
    enthalten Eingaben und Antworten) und freigeben, was als Testdaten ins Repository darf. Sie ersetzen
    dann die gebauten Testdaten.
