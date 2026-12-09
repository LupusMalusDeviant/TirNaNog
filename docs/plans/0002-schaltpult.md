# Plan 0002 – Schaltpult (Meilenstein 1)

Stand: 2026-12-09 · Verträge: 0001, 0002, 0003 · Entscheidungen: ADR 0001 bis 0007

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

10. [Claude-prüfbar] Ereignisnamen je CLI an der Dokumentation der installierten Fassung prüfen und in
    Vertrag 0003 nachtragen (Vertragsänderung, erneut zur Abnahme).
11. [Claude-prüfbar] Adapter Claude Code, mit aufgezeichneten Signalen als Testdaten.
12. [Claude-prüfbar] Adapter Codex, OpenCode, AGY, ebenso.
13. [Claude-prüfbar] Abo-Schutz: Architekturtest gegen Headless-Schalter, Test für entfernte Schlüsselvariablen.
14. [Claude-prüfbar] Oberfläche: Statusübersicht über alle Sitzungen, Hinweis bei `blocked` und `done`,
    mehrere Terminals nebeneinander, Fortsetzen beendeter Sitzungen.
15. [braucht Nutzer/Unreal/Hardware] Abnahme nach dem Kriterium oben, mit echten Abo-Sitzungen aller vier CLIs.
    Dabei offenen Punkt 1 aus Vertrag 0002 (Bildschirm nach dem Anhängen) an jeder CLI prüfen.

### Stufe C – Projekte, Worktrees, Profile, Modell-Quellen

16. [braucht Nutzer/Unreal/Hardware] Vertrag „Projekte und Profile" abnehmen.
17. [Claude-prüfbar] Projekte verwalten, Brokkr-Projekte erkennen, neue Sitzung wahlweise im eigenen Worktree.
18. [Claude-prüfbar] Modell-Quellen Ollama, `llama-server`, Strata: Zustand anzeigen, starten, stoppen.
19. [Claude-prüfbar] Profile pflegen (Harness, Quelle, Modell, Argumente, Umgebung), Kennzeichnung Abo/lokal.
20. [braucht Nutzer/Unreal/Hardware] Abnahme: je eine Sitzung „OpenCode mit Ollama" und „Claude Code mit
    Strata" auf diesem Rechner.

### Stufe D – Abo- und Limit-Übersicht

21. [braucht Nutzer/Unreal/Hardware] Vertrag „Verbrauch" abnehmen (welche Quelle je CLI, wie oft gelesen).
22. [Claude-prüfbar] Verbrauch je Abo lesen und anzeigen, nur über Auskunftsbefehle und lokale Dateien.
23. [braucht Nutzer/Unreal/Hardware] Zahlen gegen die Anzeigen der Anbieter vergleichen.

### Stufe E – Skill- und MCP-Abgleich

24. [braucht Nutzer/Unreal/Hardware] Vertrag „Abgleich" abnehmen; Bifröst-Endpunkt und Zielordner je CLI nennen.
25. [Claude-prüfbar] Skill-Abgleich von `~/.claude/skills` in die anderen CLIs: Abweichungen anzeigen,
    nach Freigabe schreiben, eigenes Verzeichnis der gelegten Skills führen. Tests gegen Wegwerf-Ordner.
26. [Claude-prüfbar] Bifröst-Eintrag je CLI über deren eigenen `mcp`-Befehl, nach Freigabe.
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
- **CI.** WPF und ConPTY bauen nur unter Windows; die Linux-Prüfung braucht einen abgegrenzten Umfang
  (offener Punkt 1 in Vertrag 0001).
- **Umfang.** Sechs Stufen sind viel für einen Meilenstein. Nach Stufe B ist der Kern benutzbar; C bis F sind
  voneinander unabhängig und können in anderer Reihenfolge oder später kommen.
- **Zulässigkeit unter Abo.** Der Hub lässt die CLIs interaktiv laufen (ADR 0001). Ändert ein Anbieter seine
  Bedingungen, betrifft das den jeweiligen Adapter; der Hub kann eine CLI dann nicht „retten".

## Prüfliste für den Nutzer

1. Verträge 0001, 0002, 0003 lesen und abnehmen oder Änderungen nennen.
2. ADR 0001 bis 0007 von „Vorgeschlagen" auf „Angenommen" setzen lassen oder widersprechen.
3. CI auf Linux: abgegrenzter Umfang oder Ubuntu streichen.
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
