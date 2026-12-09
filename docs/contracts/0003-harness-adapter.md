# Vertrag 0003 – Harness-Adapter und Zustandsmodell

Status: **Abgenommen** · 2026-12-09

## Zweck

Ein Adapter ist alles, was der Dienst über eine bestimmte Agent-CLI wissen muss: ob sie da ist, wie man sie
startet und fortsetzt, und was ihre Signale bedeuten. Der Dienst ruft Adapter auf; sonst niemand. Eine neue
CLI aufzunehmen heißt, einen Adapter zu schreiben und sonst nichts zu ändern.

## Schnittstelle

### Zustände

| Zustand | Bedeutung | Anzeige |
|---|---|---|
| `starting` | Prozess läuft, CLI noch nicht bereit | startet |
| `idle` | wartet auf eine Eingabe, nichts Ungesehenes | bereit |
| `working` | der Agent arbeitet | arbeitet |
| `blocked` | der Agent braucht den Nutzer: Freigabe, Rückfrage, Anmeldung | wartet auf dich |
| `done` | der Agent ist mit seinem Zug fertig, der Nutzer hat es noch nicht gesehen | fertig |
| `exited` | Prozess beendet, Exit-Code 0 | beendet |
| `failed` | Prozess beendet mit Exit-Code ungleich 0, oder Dienst beendet | abgebrochen |

Erlaubte Übergänge; alles andere verwirft der Zustandsautomat und protokolliert es:

```
starting -> idle | working | blocked | exited | failed
idle     -> working | blocked | exited | failed
working  -> blocked | done | idle | exited | failed
blocked  -> working | done | idle | exited | failed
done     -> idle (angesehen) | working | blocked | exited | failed
exited, failed: Endzustände
```

`attention` ist `true` in `blocked` und `done`, bis `session.markSeen` gerufen wird oder der Zustand wechselt.

### Signale

Ein Signal ist das, was `tirnanog signal` meldet: `event` (Name aus der CLI) und `payload` (das JSON, das die
CLI dem Hook mitgibt, unverändert). Der Adapter bildet es auf höchstens einen Zustandswechsel ab.

Quellen eines Zustands nach Vertrauen; eine höhere Quelle wird 30 Sekunden lang nicht von einer niedrigeren
überschrieben:

1. `signal` – Hook, Notify oder Ereignisstrom der CLI
2. `log` – Sitzungsprotokoll der CLI auf der Platte
3. `output` – Deutung der Terminal-Ausgabe
4. `process` – Prozess gestartet oder beendet (gilt immer sofort)

### Adapter

```csharp
public interface IHarnessAdapter
{
    /// "claude", "codex", "opencode", "agy", "generic"
    string Id { get; }

    /// Ist die CLI installiert, wo, in welcher Fassung? Darf nur Auskunftsbefehle ausführen.
    HarnessInfo Detect();

    /// Programm, Argumente, Umgebung für eine neue interaktive Sitzung.
    LaunchSpec BuildLaunch(LaunchRequest request);

    /// Dasselbe zum Fortsetzen; null, wenn die CLI das nicht kann oder die Kennung fehlt.
    LaunchSpec? BuildResume(Session ended, LaunchRequest request);

    /// Signal der CLI -> Zustandswechsel; null, wenn das Signal nichts ändert.
    StateChange? Interpret(Signal signal);

    /// Rückfall: Deutung der Terminal-Ausgabe; null, wenn der Adapter keine hat.
    IOutputHeuristic? Heuristic { get; }
}

public sealed record LaunchRequest(
    string SessionId, string Token, string Cwd, Profile Profile, string DataDir, int Cols, int Rows);

public sealed record LaunchSpec(
    string Program, IReadOnlyList<string> Arguments,
    IReadOnlyDictionary<string, string?> Environment,   // null = Variable entfernen
    IReadOnlyList<string> Notices);                     // für hub.notice, z. B. entfernte Schlüssel

public sealed record StateChange(
    SessionState State, string? Detail, string? HarnessSessionId);

public interface IOutputHeuristic
{
    /// Bekommt die Ausgabe in Stücken; meldet höchstens idle, working oder blocked.
    StateChange? Observe(ReadOnlySpan<byte> output, TimeSpan sinceLastOutput);
}
```

Regeln für jeden Adapter:

1. `BuildLaunch` liefert immer einen **interaktiven** Start. Schalter für Headless-Betrieb (`-p`, `--print`,
   `exec`, `run`) sind verboten; ein Architekturtest prüft die Argumentlisten aller Adapter darauf.
2. Bei `Profile.Billing == subscription` setzt der Adapter `ANTHROPIC_API_KEY`, `OPENAI_API_KEY`,
   `GEMINI_API_KEY` und `GOOGLE_API_KEY` in `Environment` auf `null` und nennt jede tatsächlich gesetzte
   in `Notices`.
3. Der Adapter schreibt selbst nichts. Braucht der Start eine Datei (etwa Einstellungen mit Hooks), gibt er
   ihren Inhalt zurück und der Dienst legt sie unter `DataDir\sessions\<SessionId>\` ab.
4. `Environment` enthält immer `TIRNANOG_SESSION` und `TIRNANOG_TOKEN`.
5. Signale werden pro Sitzung beim Start mitgegeben, nie dauerhaft eingetragen (ADR 0006).

### Abbildung je CLI

Die Wege sind am 2026-12-09 aus `--help` der installierten Fassungen gelesen. Die genauen Ereignisnamen sind
**vor dem Bau des jeweiligen Adapters an der Dokumentation dieser Fassung zu prüfen**; verbindlich ist die
rechte Spalte, also welcher Anlass zu welchem Zustand führt.

| CLI | Signalweg | Anlass → Zustand |
|---|---|---|
| Claude Code 2.1.340 | `--settings` mit Hooks für die Sitzung, `--session-id` | Sitzung bereit → `idle`; Eingabe abgeschickt → `working`; Werkzeug beginnt → `working` mit Werkzeugname; Freigabe oder Rückfrage nötig → `blocked`; Zug beendet → `done` |
| Codex 0.174.0 | `-c` für einen Notify-Eintrag der Sitzung; Sitzungsprotokoll | Zug beendet → `done`; Freigabe nötig → `blocked`; neue Einträge im Protokoll → `working` |
| AGY 1.5.27 | `--settings` für die Sitzung | wie Claude Code, soweit AGY die Ereignisse anbietet |
| OpenCode 2.2.5 | Ereignisse des lokalen Servers | Sitzung beschäftigt → `working`; Freigabe verlangt → `blocked`; Sitzung ruhig → `done` |
| `generic` | nur Ausgabe und Prozess | Ausgabe in den letzten 2 s → `working`; sonst `idle`; nie `blocked` oder `done` |

Der Adapter `generic` startet jedes Programm, das der Nutzer als Profil einträgt. Damit läuft eine CLI ohne
eigenen Adapter sofort, mit gröberem Zustand.

### Prüfbarkeit

- Je Adapter gibt es aufgezeichnete Signale als Testdaten (`tests/…/Signale/<cli>/*.json`) und einen Test,
  der die Folge der Zustände dagegen prüft.
- Der Zustandsautomat wird ohne Adapter getestet: jeder erlaubte Übergang, jeder verbotene.
- `Detect` vergleicht die gefundene Fassung mit der, gegen die der Adapter geprüft wurde; weicht die
  Hauptfassung ab, läuft die Sitzung trotzdem, und die Oberfläche zeigt „Adapter nicht gegen diese Fassung
  geprüft".

## Fehler und Grenzen

- **CLI nicht gefunden:** `Detect` liefert `installed: false`; das Profil ist nicht startbar, mit Grund.
- **Signal ohne Bedeutung oder mit unbekanntem Aufbau:** wird ignoriert und einmal je Sitzung und Ereignisname
  protokolliert. Es bricht nie eine Sitzung ab.
- **Kein Signal seit dem Start:** nach 20 Sekunden gilt für die Sitzung die Ausgabe-Deutung, `stateSource`
  zeigt `output`. Kommt später ein Signal, übernimmt es wieder.
- **Hook-Aufruf langsam:** `tirnanog signal` gibt nach 500 ms auf, damit kein Hook die CLI bremst.
- **Grenze der Erkennung:** Ohne Signal der CLI ist „wartet auf Freigabe" nicht sicher von „arbeitet nicht"
  zu unterscheiden. Der Hub behauptet dann `idle`, nicht `blocked`.

## Offene Punkte

1. **Ereignisnamen je CLI** – siehe oben; werden beim Bau jedes Adapters festgeschrieben und hier nachgetragen.
2. **Codex-Freigaben.** Ob Codex einen Freigabewunsch über Notify oder Hooks meldet, ist zu prüfen; sonst
   bleibt dafür nur die Ausgabe-Deutung.
3. **OpenCode-Hintergrunddienst.** OpenCode 2 läuft selbst mit einem Hintergrunddienst. Ob der Adapter dessen
   Ereignisse abonniert oder die Sitzung mit `--standalone` startet, entscheidet ein Versuch in Stufe B.

## Aus Stufe A: zur Abnahme vorgeschlagen

Fragen, die beim Bau der Stufe A (2026-12-09) aufgefallen sind. Nichts davon ist gebaut; sie gehören vor
Stufe B entschieden, weil erst dort Adapter mit Signalen entstehen.

1. **Vorrang nach 30 Sekunden.** Nach der Regel oben dürfte die Ausgabe-Deutung ein `done` oder `blocked`
   überschreiben, das ein Signal vor mehr als 30 Sekunden gesetzt hat – genau die beiden Zustände, auf die
   der Nutzer wartet. Der Dienst der Stufe A deutet die Ausgabe einer CLI nicht mehr, sobald sie ein Signal
   geliefert hat; damit tritt der Fall nicht ein. Vorschlag: das so in den Vertrag schreiben, statt es der
   Reihenfolge der Regeln zu überlassen.
2. **`--prompt` als Headless-Schalter.** AGY kennt `--prompt` neben `-p`. Vorschlag: in die Liste des
   Abo-Schutzes aufnehmen.
3. **Dateien für den Start.** Regel 3 sagt, dass der Dienst ablegt, was ein Adapter auf der Platte braucht
   (etwa die Einstellungsdatei für `--settings`). `LaunchSpec` hat dafür noch kein Feld. Vorschlag:
   `Files`, eine Liste aus Pfad unter dem Datenordner und Inhalt.
