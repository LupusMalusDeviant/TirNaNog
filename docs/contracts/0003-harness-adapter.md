# Vertrag 0003 – Harness-Adapter und Zustandsmodell

Status: **Abgenommen** · 2026-12-09 · Änderung für Stufe B und Bau-Punkte B8 abgenommen am 2026-12-09 ·
geändert durch Vertrag 0004 (abgenommen am 2026-12-09): `Billing` mit `remote`, Schlüsselvariablen fallen
bei jedem Profil weg, ein Modell kommt nur aus dem Profil, `IHarnessAdapter.Bind` · geändert durch Vertrag
0005 (abgenommen am 2026-12-10): die Einstellungsdatei für Claude Code enthält neben `hooks` auch
`statusLine` (nur wenn der Nutzer keine eigene hat), die Adapter deuten ihre Verbrauchsquelle · geändert
durch Vertrag 0006 (abgenommen am 2026-12-10): der Adapter nennt, woraus seine CLI Skills liest, und seine
MCP-Bindung (Befehlszeilen und Deutung der Leseausgabe); er schreibt weiter nichts und startet nichts ·
Nachtrag S1 (Tasten vor dem Enter, `BeforeSubmit`) abgenommen am 2026-12-11 · ergänzt durch Vertrag 0007
(abgenommen am 2026-12-11): der Ereignisname `gate` ist vergeben; kein Adapter deutet ihn, und er zählt
nicht in die Rangfolge der Zustandsquellen · geändert durch Vertrag 0008 (abgenommen am 2026-12-11): eine
CLI ohne Signale kommt über eine Beschreibung in den Hub statt über einen Adapter im Code; der Satz, der
Adapter `generic` starte jedes Programm eines Profils, entfällt zugunsten dieser Beschreibungen; `Billing`
bekommt `unknown`; die eingebauten Adapter nennen ihre Installationswege · Nachtrag vom 2026-12-13 zu B5
(die Aufzeichnung hält nur, was der Hub auswertet; `IHarnessAdapter.SignalFields`; ergänzt am 2026-12-14
um den leeren Namen) zur Abnahme, unten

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
    /// (Die `mcp`-Befehle einer CLI führt nicht der Adapter aus, sondern nach Freigabe der Dienst über
    /// `IHost`; der Adapter nennt nur ihre Befehlszeilen – Vertrag 0006, Nachtrag N25, abgenommen am 2026-12-10.
    /// Für die ändernden Befehle nimmt er `IHost.Run`, das auch den Exitcode liefert – Vertrag 0006, N34.)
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

## Änderung für Stufe B – abgenommen am 2026-12-09

Vom Nutzer am 2026-12-09 abgenommen, mit den Entscheidungen E1 a, E2 a und E3 „Taskleiste und Fenstertitel"
(siehe B6). Wo dieser Abschnitt dem Text darüber widerspricht, gilt dieser Abschnitt.

Stand 2026-12-09, Planschritt 10. Geprüft an Dokumentation und installierter Fassung von Claude Code 2.1.340,
Codex 0.175.0 (im Vertrag stand 0.174.0), OpenCode 2.2.5 und AGY 1.5.27 (Googles Antigravity CLI). **Keine
CLI wurde dafür mit einem Modell gestartet;** was nur eine laufende Sitzung zeigen kann, steht unten unter
„Nicht nachgewiesen" und gehört in die Abnahme (Planschritt 15).

Der Abschnitt ersetzt die Tabelle „Abbildung je CLI" und ergänzt Schnittstelle und Regeln.

### B1 Drei Wege, auf denen ein Signal ankommt

Die Annahme „jede CLI ruft einen Hook auf" hält nur für zwei der vier. Ein Signal bleibt, was es war –
Ereignisname und unveränderte Nutzlast, gedeutet von `Interpret` –, es kommt aber auf drei Wegen:

| Weg | Wer liefert | Für |
|---|---|---|
| **Hook** | Die CLI ruft `tirnanog signal --event <Name>` auf, Nutzlast auf der Standardeingabe. | Claude Code, Codex |
| **Terminal-Strom** | Die CLI schreibt ihren Zustand als Steuerfolge in ihre Ausgabe; der Dienst liest sie mit, weil ihm das Pseudo-Terminal gehört. | AGY (OSC 7501 „Program Status"), Codex ergänzend (OSC 9) |
| **Ereignisstrom** | Der lokale Server der CLI meldet Ereignisse; der Dienst hört zu. | OpenCode |

Alle drei gelten als Quelle `signal`. Der Adapter bleibt ohne Ein- und Ausgabe: er erkennt Steuerfolgen in
Bytes, die ihm der Dienst reicht, und beschreibt den Ereignisstrom; lesen und verbinden tut der Dienst.

### B2 Schnittstelle

```csharp
public interface IHarnessAdapter
{
    // … wie bisher, dazu:

    /// Erkennt Signale im Ausgabestrom; null, wenn die CLI dort keine sendet. Je Sitzung ein Leser,
    /// weil eine Steuerfolge über zwei Stücke der Ausgabe reichen kann.
    IStreamSignals? CreateStreamSignals();

    /// Beschreibt den Ereignisstrom des lokalen Servers der CLI; null, wenn es keinen gibt.
    EventFeed? Feed { get; }
}

public interface IStreamSignals
{
    IReadOnlyList<Signal> Read(ReadOnlySpan<byte> output);
}

public sealed record LaunchRequest(
    string SessionId, string Token, string Cwd, Profile Profile, string DataDir, int Cols, int Rows,
    string SignalProgram);                  // neu: voller Pfad von tirnanog.exe

public sealed record LaunchSpec(
    string Program, IReadOnlyList<string> Arguments,
    IReadOnlyDictionary<string, string?> Environment,
    IReadOnlyList<string> Notices,
    IReadOnlyList<LaunchFile> Files,        // neu: legt der Dienst vor dem Start ab
    string? HarnessSessionId);              // neu: Kennung, die der Adapter der CLI vorgibt

/// Pfad unter DataDir\sessions\<SessionId>\ und Inhalt.
public sealed record LaunchFile(string RelativePath, string Content);
```

Dazu drei Regeln:

6. **Hook-Befehle nennen keinen Pfad.** Der Dienst stellt den Ordner von `tirnanog.exe` an den Anfang von
   `PATH` der Sitzung; der Hook heißt überall `tirnanog signal --event <Name>`. Damit ist gleich, welche Shell
   die CLI für Hooks nimmt und ob im Pfad Leerzeichen stehen.
7. **Ein Hook gibt nichts aus und entscheidet nichts.** `tirnanog signal` schreibt nichts auf die
   Standardausgabe; keine CLI darf daraus eine Freigabe oder Ablehnung lesen können.
8. **`done` endet nicht durch ein Signal `idle`.** Meldet eine CLI nach dem Ende eines Zuges noch „ruhig",
   bleibt `done` mit `attention` stehen, bis der Nutzer hinsieht oder neue Arbeit beginnt. (Ändert den
   Übergang `done -> idle`: er gilt nur noch für `session.markSeen`.)

Aus Stufe A übernommen: Sobald eine CLI ein Signal geliefert hat, deutet der Dienst ihre Ausgabe nicht mehr
(Punkt 1 unten); `LaunchSpec.Files` (Punkt 3 unten).

### B3 Abbildung je CLI

Verbindlich ist wieder die rechte Spalte. `Detail` nennt höchstens Werkzeug und den Anfang des Anlasses
(120 Zeichen); die Nutzlast selbst wird nie protokolliert.

**Claude Code 2.1.340** – Start `claude --settings <Datei> --session-id <uuid>`, Fortsetzen
`claude --settings <Datei> --resume <uuid>` (`--settings` gilt nur für den einen Start). Die Datei liegt im
eigenen Datenordner und enthält nur den Schlüssel `hooks`; die Hooks des Nutzers bleiben daneben bestehen.

| Ereignis | Zustand |
|---|---|
| `SessionStart` | `idle`; `session_id` wird als Kennung gemerkt |
| `UserPromptSubmit` | `working` |
| `PreToolUse`, `PostToolUse`, `PostToolUseFailure` | `working`, Detail `tool_name` |
| `PermissionRequest` | `blocked`, Detail `tool_name` (kommt sofort; auch Plan-Freigaben) |
| `Notification` mit `permission_prompt`, `elicitation_dialog`, `agent_needs_input` | `blocked`, Detail `message` (Rückfall, etwa 6 s später) |
| `Notification` mit `idle_prompt` | `done` (Rückfall nach einem Abbruch: der löst kein `Stop` aus) |
| `Stop` | `done` |
| `StopFailure` | `done`, Detail `error` |
| alles andere, auch `SubagentStop` und `SessionEnd` | keine Änderung |

**Codex 0.175.0** – Start `codex --no-daemon -c hooks.<Ereignis>=[…]` je Ereignis, Fortsetzen
`codex resume <uuid>` mit denselben Schaltern. `--no-daemon`, weil der gemeinsame Hintergrunddienst von Codex
Umgebung und Schalter der einzelnen Sitzung nicht übernimmt. `notify` wird **nicht** benutzt: es kennt nur
das Ende eines Zuges und würde den Eintrag der Codex-Desktop-App für die Sitzung verdrängen.

| Ereignis | Zustand |
|---|---|
| `SessionStart` | `idle`; `session_id` wird gemerkt (kommt erst mit der ersten Eingabe) |
| `UserPromptSubmit` | `working` |
| `PreToolUse`, `PostToolUse` | `working`, Detail `tool_name` |
| `PermissionRequest` | `blocked`, Detail `tool_name` |
| `Stop` | `done` |
| `Interrupt` | `idle` |
| OSC 9 im Terminal-Strom: „Approval requested …", „Codex wants to …", „Plan mode prompt …", „Question …" | `blocked`, Detail der Text (deckt Rückfragen und Plan-Freigaben, die `PermissionRequest` nicht meldet) |

Codex führt fremde Hooks nur aus, wenn der Nutzer ihnen vertraut hat – **Entscheidung E1**.

**AGY 1.5.27** – Hooks nur für eine Sitzung gibt es nicht (`--settings` liest keinen Schlüssel `hooks`; Hooks
stehen dort nur in dauerhaften Dateien, und ein Ereignis für eine Freigabe fehlt). AGY meldet seinen Zustand
selbst im Terminal-Strom. Start `agy --settings <Datei>` mit `AGY_CLI_OSC7501=on` in der Umgebung,
Fortsetzen `agy --settings <Datei> --conversation <id>`.

| Meldung (OSC 7501) | Zustand |
|---|---|
| `state=working` | `working`, Detail `msg` |
| `state=blocked` | `blocked`, Detail `kind` (`permission`, `question`, `auth`) und `msg` |
| `state=done` | `done` |
| `state=error` | `done`, Detail `msg` |
| `state=idle` | `idle` (beendet `done` nicht, Regel 8) |

Die Kennung zum Fortsetzen liefert ein Titel-Befehl in der Sitzungs-Einstellungsdatei
(`title: tirnanog signal --event title`): AGY ruft ihn bei jedem Zustandswechsel auf und gibt
`conversation_id` mit; `tool_confirmation_pending: true` zählt zusätzlich als `blocked`. Er ersetzt für diese
Sitzung einen eigenen Titel-Befehl des Nutzers (heute ist keiner eingetragen).

**OpenCode 2.2.5** – Start und Fortsetzen `opencode --session ses_<Kennung> <Ordner>`; die Kennung gibt der
Hub vor. Die Namen aus der alten Tabelle („beschäftigt", „ruhig") gibt es in 2.x nicht mehr.

| Ereignis des Servers | Zustand |
|---|---|
| `session.execution.started` | `working` |
| `permission.asked` | `blocked`, Detail `action` und erste `resources` |
| `form.created` | `blocked`, Detail Titel der Rückfrage |
| `permission.replied`, `form.replied`, `form.cancelled` | `working` |
| `session.execution.succeeded` | `done` |
| `session.execution.failed` | `done`, Detail Fehlermeldung |
| `session.execution.interrupted` | `idle` |

Ereignisse von Unter-Sitzungen (`session.created` mit `parentID`) zählen für die Sitzung, die sie gestartet
hat. Wie der Dienst an den Strom kommt, ist **Entscheidung E2**.

**`generic`** – unverändert.

### B4 Abo-Schutz, erweiterte Verbotsliste

An jeder Stelle der Argumente verboten: `-p`, `--print`, `--prompt` (AGY: Alias für `--print`; OpenCode:
schickt ohne Tastendruck einen Zug ab). Als erstes Argument verboten: `exec`, `e`, `run`, `review`, `acp`,
`serve`, `api`, `queue`, `app-server`, `exec-server`, `mini`. Der Hub selbst gibt nie einen Anfangstext mit.

### B5 Aufzeichnen für Testdaten

Die Testdaten unter `tests/…/Signale/<cli>/` sind zunächst **aus der Dokumentation gebaut**, nicht
aufgezeichnet, und so beschriftet. Mit `TIRNANOG_RECORD_SIGNALS=1` schreibt der Dienst jedes Signal einer
Sitzung mit Nutzlast nach `DataDir\sessions\<SessionId>\signale.jsonl`. Die Nutzlast kann Eingaben und
Antworten enthalten; deshalb nur auf diesen ausdrücklichen Schalter hin, nie von selbst. Die Aufzeichnungen
aus der Abnahme ersetzen danach die gebauten Testdaten.

**Geändert durch den Nachtrag vom 2026-12-13 (unten, zur Abnahme):** die Aufzeichnung hält von der Nutzlast
nur noch die Werte, die der Hub auswertet; von allem anderen Name und Art.

### B6 Entscheidungen des Nutzers

Gewählt am 2026-12-09: **E1 a** (einmal in Codex vertrauen), **E2 a** (am Hintergrunddienst mithören),
**E3 Taskleiste und Fenstertitel** (das Symbol in der Taskleiste blinkt, der Fenstertitel nennt die Zahl der
Sitzungen mit `attention`; keine Windows-Benachrichtigung). Die anderen Zeilen bleiben als verworfene Wege
stehen.

**E1 – Codex: Wie dürfen die Hooks des Hubs laufen?**

| | Weg | Folge |
|---|---|---|
| a | Einmal in Codex vertrauen: Codex zeigt beim ersten Start seinen eigenen Dialog, der Nutzer bestätigt, Codex merkt sich das selbst. | Der Hub schreibt nichts und umgeht nichts. Vorschlag. Nicht erprobt, ob das Vertrauen über Sitzungen hält. |
| b | `--dangerously-bypass-hook-trust` bei jedem Start. | Kein Dialog, aber für diese Sitzung laufen auch alle anderen ungeprüften Hooks (Projekt, Plugins), und Codex zeigt eine Warnung. |
| c | Keine Hooks, nur OSC 9. | Kein Vertrauen nötig; „fertig" und „wartet" nur über Meldungstexte, `working` nur aus der Ausgabe, keine Kennung zum Fortsetzen. |

**E2 – OpenCode: Woher kommen die Ereignisse?**

| | Weg | Folge |
|---|---|---|
| a | Der Dienst hört am gemeinsamen Hintergrunddienst von OpenCode (`127.0.0.1`). Adresse und lokales Passwort stehen in `~/.local/state/opencode/service.json`; der Dienst liest sie, hält das Passwort nur im Speicher und protokolliert es nie. | Alle Zustände, nichts wird geschrieben. Vorschlag. Ändert den Satz „der Hub fasst keine Zugangsdaten an" in Vertrag 0001 zu: „… außer dem lokalen Passwort eines CLI-eigenen Dienstes auf diesem Rechner, nur lesend, nur im Speicher". |
| b | Eigener OpenCode-Server je Sitzung (`--standalone`) mit einem Plugin, das nur für diesen Start über eine Umgebungsvariable geladen wird. | Keine Passwortdatei. An 2.2.5 nicht erprobt; Sitzungen laufen dann getrennt vom Hintergrunddienst. |
| c | Vorerst nur die Ausgabe-Deutung. | `blocked` und `done` gibt es für OpenCode dann nicht. |

**E3 – Hinweis bei `blocked` und `done`** (Planschritt 14): Taskleiste und Fenstertitel, Windows-Benachrichtigung
oder beides.

### B7 Nicht nachgewiesen

Aus Dokumentation oder Quelltext gelesen, an keiner laufenden Sitzung gesehen:

1. Claude Code: ob Rückfragen des Agenten `PermissionRequest` auslösen; ob Hooks aus `--settings` die
   Vertrauensfrage des Ordners brauchen; ob `/compact` die Kennung behält; ob Hooks ohne Shell
   (`command` mit `args`) in 2.1.340 laufen – sonst die Shell-Form nach Regel 6.
2. Codex: dass Hooks aus `-c` tatsächlich laufen; ob `Stop` nach einem Fehler kommt; ob ConPTY OSC 9
   durchreicht; ob `-c tui.notification_*` die Meldungen einschaltet.
3. AGY: welche Felder 1.5.27 in OSC 7501 wirklich sendet und ob `AGY_CLI_OSC7501=on` unter ConPTY wirkt; ob
   ein Titel-Befehl aus `--settings` läuft und die Umgebung der Sitzung erbt.
4. OpenCode: die Ereignisse auf der Leitung (Aufbau aus dem Quelltext im Programm gelesen); ob eine
   vorgegebene Kennung `ses_…` angenommen wird; Verhalten, wenn der Hintergrunddienst neu startet.

Trifft einer dieser Punkte nicht zu, fällt die betroffene CLI auf die Ausgabe-Deutung zurück (`stateSource`
zeigt `output`); keine Sitzung bricht deshalb ab.

Seit dem Bau mit einem Auskunftsbefehl geprüft (`codex features list -c …`, kein Modell): Codex 0.175.0 nimmt
alle sieben `-c hooks.<Ereignis>=[…]` und die drei `-c tui.…` in genau der Schreibweise des Adapters an und
weist eine falsche Form (`hooks.Stop=5`) oder einen unbekannten Wert (`tui.notification_method`) ab. Dass
die Hooks dann auch laufen, bleibt Punkt 2.

### B8 Aus dem Bau der Stufe B – abgenommen am 2026-12-09

Beim Bauen entschieden, weil der Text oben die Frage offen ließ. Nichts davon ändert eine Zeile der Tabellen
in B3; es sind die Stellen, an denen die Schnittstelle genauer werden musste. Der Nutzer hat die acht Punkte
am 2026-12-09 abgenommen; die Liste „Bewusst nicht gebaut" darunter bleibt offen.

1. **Eine Meldung darf ohne Zustand kommen.** `StateChange.State` ist `SessionState?`. Ohne Zustand trägt die
   Meldung nur die Kennung der CLI; die nimmt der Automat von jeder Quelle zu jeder Zeit an, ohne den
   Zustand, sein Detail oder seine Quelle anzufassen. Gebraucht vom Titel-Befehl von AGY und beim Start, wenn
   der Adapter die Kennung vorgibt (`LaunchSpec.HarnessSessionId`).
2. **Derselbe Zustand ohne Detail löscht kein Detail.** Zwei Wege können denselben Zustand melden (AGY:
   OSC 7501 mit Anlass, Titel-Befehl ohne). Der genauere bleibt stehen. Ein *neuer* Zustand ohne Detail hat
   wie bisher keines.
3. **Wann die Ausgabe-Deutung endet.** Ein Signal über Hook oder Ereignisstrom beendet sie immer (Punkt 1
   aus Stufe A). Ein Signal aus dem Terminal-Strom beendet sie nur, wenn es etwas anderes als `blocked`
   bedeutet. Grund: läuft bei Codex kein Hook (E1 nicht bestätigt), kommt über OSC 9 nur „wartet auf dich";
   ohne diese Regel bliebe die Sitzung danach für immer `blocked`.
4. **Der Ereignisstrom als Typ.** `EventFeed` nennt die Anmeldedatei relativ zum Benutzerordner
   (`RegistrationFile`), liest daraus das Ziel (`Locate` → `FeedEndpoint` mit Adresse, Benutzer, Passwort)
   und deutet eine Meldung (`Read` → `FeedEvent` mit Kennung der Sitzung, Kennung der Eltern-Sitzung, Signal
   und `OwnOnly`). `FeedEndpoint` zeigt beim Ausgeben nur Schema, Rechner und Port. Der Dienst verbindet sich
   nur mit `http` auf diesem Rechner (`127.0.0.1`, `::1`, `localhost`), ohne Proxy und ohne Weiterleitung;
   alles andere weist er ab und schreibt es einmal ins Protokoll.
5. **Was von Unter-Sitzungen zählt.** Rückfragen und Freigaben (`permission.*`, `form.*`) zählen für die
   Sitzung, die sie gestartet hat, auch über mehrere Stufen. Anfang und Ende eines Zuges
   (`session.execution.*`) zählen nur für die Sitzung selbst (`OwnOnly`) – sonst wäre die Sitzung „fertig",
   sobald ihr erster Helfer fertig ist.
6. **Kennungen werden geprüft, bevor sie ein Argument werden.** Eine Kennung aus einer Nutzlast kommt nur
   dann in `--resume`, `resume`, `--conversation` oder `--session`, wenn sie aussieht wie eine: UUID bei
   Claude Code und Codex, `ses_` und Buchstaben oder Ziffern bei OpenCode, bei AGY Buchstaben, Ziffern,
   `_`, `.`, `-`, höchstens 128 Zeichen, nicht mit `-` beginnend. Sonst ist Fortsetzen nicht möglich
   (`BuildResume` liefert `null`). So kann keine Nutzlast einen Schalter einschleusen.
7. **Die Kennung für OpenCode.** Aus der Kennung des Hubs abgeleitet, in der Form, die OpenCode selbst
   vergibt: `ses_`, zwölf Hex-Zeichen aus der Zeit, vierzehn Zeichen aus der Kennung des Hubs. Spätere
   Sitzungen sortieren hinter früheren.
8. **Einstellungen des Dienstes.** `HubOptions` kennt dazu `SignalProgram` (Pfad von `tirnanog.exe`, sonst
   das laufende Programm), `HomeDir` (Benutzerordner, für die Anmeldedatei) und `RecordSignals`
   (`TIRNANOG_RECORD_SIGNALS=1`). Der Ordner `sessions\<SessionId>\` verschwindet mit `session.remove`.

Bewusst **nicht** gebaut, damit es niemand für erledigt hält:

- Nach dem Verbinden mit dem Ereignisstrom von OpenCode fragt der Dienst den Stand nicht ab. Was vor dem
  Verbinden oder während einer Unterbrechung geschah, fehlt, bis das nächste Ereignis kommt.
- Der Dienst prüft nicht, ob hinter der Adresse aus der Anmeldedatei wirklich OpenCode antwortet; er
  verlässt sich auf Datei und Adresse auf diesem Rechner.
- `SessionStart` nach `/compact` setzt nach der Tabelle `idle`, auch mitten in einem Zug. Vorschlag für
  später: bei `source=compact` nichts ändern – erst, wenn eine Aufzeichnung zeigt, dass es stört.

## Aus Stufe A: abgenommen am 2026-12-09

Fragen, die beim Bau der Stufe A aufgefallen sind. Der Nutzer hat die drei Vorschläge am 2026-12-09
abgenommen; sie sind in den Abschnitt „Änderung für Stufe B" eingegangen (Regeln nach B2, Verbotsliste B4).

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

## Nachtrag aus dem Befund zu `send` – abgenommen am 2026-12-11

Gefunden am 2026-12-10 bei der Abnahme von Schritt 27, gebaut am 2026-12-11 und am selben Tag vom Nutzer
abgenommen.

**S1 Tasten vor dem Enter.** Die Schnittstelle bekommt ein Feld:

```csharp
/// Tasten, die der Dienst zwischen getipptem Text und Enter schickt; null, wenn die CLI nichts braucht.
string? BeforeSubmit { get; }
```

- **Warum.** Codex hat unter Windows kein „bracketed paste" und erkennt Einfügen an der Geschwindigkeit:
  schnell getippter Text wird gepuffert, ein Enter währenddessen und bis 120 ms danach ist ein
  Zeilenwechsel (`paste_burst.rs`). Die Aufnahme dauert umso länger, je länger der Text ist – gemessen
  2,7 Sekunden für 4729 Zeichen, und in dieser Zeit gibt Codex nichts aus. Ein fester Abstand vor dem
  Enter trifft das nicht: mit 80 ms scheiterte schon ein Satz, mit 300 ms der lange Text.
- **Wie.** Eine Taste, die weder Zeichen noch Enter ist, lässt Codex den Puffer sofort übernehmen und hebt
  die Sperre auf (`chat_composer.rs`). Der Codex-Adapter nennt dafür die Taste „Ende" (`ESC [ F`); am Ende
  des Eingabefelds bewegt sie nichts. Der Dienst schreibt sie im selben Zug hinter den Text. Weil die CLI
  ihre Eingabe der Reihe nach liest, kommt das Enter immer erst nach dem ganzen Text an – unabhängig von
  der Zeit.
- **Grenzen.** Die Tasten gehen nur mit, wenn derselbe Aufruf Text tippt **und** absendet. Ein Enter allein
  (`session.sendText` mit leerem Text) bleibt ein Enter: in einer Auswahlliste der CLI würde „Ende" die
  Wahl verschieben. Wer Text ohne Absenden tippt und später nur das Enter schickt, hat die Sperre von
  Codex wieder gegen sich, solange es den Text noch aufnimmt.
- **Die anderen Adapter** nennen `null`. Für sie bleibt es beim Abstand von 300 ms zwischen Text und
  Enter. Ob Claude Code, OpenCode und AGY einen sehr langen Text mit einem Aufruf absenden, ist nicht
  geprüft.
- **Nachweis.** Codex 0.175.0 am 2026-12-11: 4729 Zeichen, „Ende" und Enter ohne Pause – abgeschickt,
  vollständig in der Mitschrift der Sitzung (4729 Zeichen), Antwort „OK". Dieselben 4729 Zeichen mit
  300 ms Abstand und ohne die Taste blieben als „[Pasted Content 4730 chars]" im Eingabefeld stehen.

## Nachtrag vom 2026-12-12 – `ANTHROPIC_AUTH_TOKEN` ist eine Schlüsselvariable (zur Abnahme)

Anlass: das Review vor dem ersten Push (Befund 2), und die Stelle „Bekannt" in Vertrag 0008 (Nachweis zu
Schritt 14). Claude Code zieht `ANTHROPIC_AUTH_TOKEN` der Anmeldung des Abos vor. Stand die Variable in der
Umgebung des Dienstes, lief ein Abo-Profil still über die API-Abrechnung.

- Die Liste der Schlüsselvariablen des Abo-Schutzes (oben und in ADR 0001) hat einen fünften Namen:
  `ANTHROPIC_API_KEY`, `ANTHROPIC_AUTH_TOKEN`, `OPENAI_API_KEY`, `GEMINI_API_KEY`, `GOOGLE_API_KEY`.
- Wie die anderen fällt sie bei jedem Profil weg, auch bei den Befehlen, die der Hub selbst ausführt, und
  bei Quellen, die er startet; war sie gesetzt, nennt die Sitzung das, ohne den Wert.
- Die Bindung von Claude Code an eine Quelle setzt die Variable danach wieder, mit dem Wert für diese
  Quelle (Vertrag 0004, B2: was später kommt, gewinnt). Daran ändert sich nichts.
- Als Name der Schlüsselvariable einer Quelle und als Token-Variable des MCP-Eintrags geht sie damit
  nicht mehr; dort galt das für die anderen vier schon.
- Eine Quelle, die mit diesem Namen schon gespeichert ist, bleibt beim Laden bestehen und behält ihre
  Kennung (zweite Runde des Reviews): fiele sie weg, würde die Kennung frei, und ihr gespeicherter
  Schlüssel hinge an der nächsten Quelle gleichen Namens. Ändern lässt sie sich erst, wenn die Variable
  einen eigenen Namen bekommt oder der Schlüssel im Schlüsselspeicher liegt. Nachweis: `SecretLaunchTests`.

Nachweis: `AdaptersTests` (eine geerbte Variable erreicht keine Abo-Sitzung, bei Claude Code und Codex,
und die Meldung nennt den Wert nicht) und `ProfileBindingTests` (geerbt, entfernt, von der Bindung neu
gesetzt).

## Nachtrag vom 2026-12-13 – die Aufzeichnung hält nur, was der Hub auswertet (zur Abnahme)

Aus Plan 0006, Schritt 5 (Befund 12 des ersten Reviews). B5 schrieb mit `TIRNANOG_RECORD_SIGNALS=1` jedes
Signal **mit seiner ganzen Nutzlast** nach `signale.jsonl`. Die Angaben eines Hooks tragen aber Eingaben
und Ausgaben der Werkzeuge – Befehle, Dateiinhalte, Antworten –, und darin können Zugangsdaten stehen. Die
Aufzeichnungen sind dafür gedacht, als Testdaten ins Repository zu gehen; dort hat so etwas nichts verloren,
auch nicht nach einem Durchsehen von Hand.

Was jetzt gilt:

- **Ein Adapter nennt, was er liest.** `IHarnessAdapter.SignalFields` zählt die Felder der Nutzlast auf, die
  der Adapter auswertet – in `Interpret`, beim Zuordnen eines Ereignisses zu einer Sitzung (`EventFeed`) und
  beim Lesen des Verbrauchs aus der Statuszeile –, als Pfade mit Punkt:

  | CLI | Felder |
  |---|---|
  | Claude Code | `session_id`, `tool_name`, `notification_type`, `message`, `error`, `rate_limits.five_hour.used_percentage`, `rate_limits.five_hour.resets_at`, `rate_limits.seven_day.used_percentage`, `rate_limits.seven_day.resets_at` |
  | Codex | `session_id`, `tool_name`, `text` |
  | AGY | `state`, `msg`, `kind`, `conversation_id`, `session_id`, `tool_confirmation_pending` |
  | OpenCode | `type`, `data.sessionID`, `data.parentID`, `data.action`, `data.resources`, `data.form.sessionID`, `data.form.title`, `data.error.message` |
  | jede andere (Beschreibung, `generic`) | keine |

- **Nur diese Felder stehen mit ihrem Wert in der Aufzeichnung.** Ein Text höchstens 512 Zeichen lang
  (danach `...`), Zahlen und Wahrheitswerte wie sie sind, von einer Liste nur ihr erster Text – mehr liest
  kein Adapter. Das ist dasselbe, was der Hub als Zustand und Detail einer Sitzung ohnehin hält und zeigt.
- **Von jedem anderen Feld stehen Name und Art:** `(text)`, `(zahl)`, `(wahr|falsch)`, `(objekt)`,
  `(liste)`; `null` bleibt `null`. Ein Objekt wird nur dann mit seinen Feldnamen geschrieben, wenn unter ihm
  ein ausgewertetes Feld liegt (bei OpenCode `data` und `data.form`), sonst als `(objekt)`. Die Namen
  bleiben, damit eine Aufzeichnung weiter zeigt, was eine CLI wirklich schickt. Ein Feldname mit Punkt gilt
  nie als Pfad.
- Format, Schalter und Ort bleiben: je Zeile `at`, `way`, `event`, `payload`; nur auf
  `TIRNANOG_RECORD_SIGNALS=1`; `DataDir\sessions\<SessionId>\signale.jsonl`. Eine Aufzeichnung liest sich
  weiter als Testdatei, und der Adapter deutet sie wie die volle Nutzlast.
- Der Befehl `signal` reicht dem Dienst weiter die ganze Nutzlast über die Pipe; der Dienst deutet sie und
  hält sie nirgends fest.

Was bleibt:

- **Ein ausgewerteter Text kann selbst etwas nennen, das nicht in ein Repository gehört** – die Meldung
  einer Rückfrage, ein Fehlertext, bei OpenCode der erste Eintrag von `resources` (ein Befehl oder Pfad).
  Das Durchsehen vor dem Einchecken bleibt deshalb nötig; es betrifft jetzt wenige kurze Felder statt der
  ganzen Nutzlast.
- **Feldnamen der obersten Ebene stehen da.** Sie kommen aus dem Schema der CLI, nicht vom Nutzer. Schickte
  eine CLI dort einmal Namen, die selbst Daten sind, stünden sie in der Aufzeichnung.
- **Die Liste eines Adapters muss zu seinem Code passen.** Liest ein Adapter ein Feld, das er nicht nennt,
  fehlt dessen Wert in jeder Aufzeichnung. Der Test unten merkt das nur für Felder, die in den Testdaten
  vorkommen.
- Die vorhandenen Testdaten unter `tests/…/Signale/` sind aus der Dokumentation gebaut und tragen volle
  Nutzlasten mit erfundenem Inhalt; sie bleiben, wie sie sind.

Nachweis:

- `SignalRecordingTests` und `SignalWaysTests`. Am unveränderten Code rot: eine Nutzlast mit `prompt`,
  `tool_input`, `tool_response` und einem erfundenen Wert darin – der Wert stand in `signale.jsonl`. Jetzt
  steht `detail` mit seinem Wert da, die anderen als `(text)`, `(objekt)`, `(liste)`, `(zahl)`,
  `(wahr|falsch)`. Dazu: ein Feld unter einem Objekt behält seinen Wert, seine Nachbarn nur den Namen; ein
  Name mit Punkt gilt nicht als Pfad – und ein leerer Name auch nicht (Ergänzung vom 2026-12-14 aus dem
  Review vor dem Push, Plan 0006, Schritt 37: er ergab den Pfad der Wurzel, und ein Wert unter
  `{"":{"detail":…}}` stand in der Aufzeichnung, obwohl kein Adapter ihn dort liest; am Stand davor rot,
  jetzt steht für das Objekt unter dem leeren Namen `(objekt)`); von einer Liste steht nur der erste Text;
  ein langer Text wird gekürzt;
  ein Objekt an der Stelle eines ausgewerteten Wertes wird nicht geschrieben; eine Nutzlast, die kein Objekt
  ist, steht nur als ihre Art da.
- Für alle acht Testdateien der vier CLIs: was von jeder Nutzlast übrig bleibt, deutet der Adapter genauso
  wie die volle – derselbe Zustandswechsel, bei OpenCode dieselbe Zuordnung zur Sitzung. Und was von einer
  Statuszeile übrig bleibt, nennt denselben Verbrauch.
- Gegenprobe: sieben Schutzstellen einzeln zurückgenommen (ganze Nutzlast schreiben; `tool_name` bei Claude
  Code nicht nennen; Namen mit Punkt als Pfad; die Felder der Statuszeile nicht nennen; nicht kürzen; die
  ganze Liste; `data.sessionID` bei OpenCode nicht nennen) – jedes Mal scheitern 1 bis 2 der 35 Tests.
- Native AOT: die Befehlszeile aus dem Arbeitsstand, mit `scripts\publish.ps1 -Out` in einen Scratch-Ordner
  gebaut (signiert, „Valid"), als Dienst mit eigenem Datenordner, eigener Pipe und eingeschalteter
  Aufzeichnung. Gestartet wurde nur das Profil `generic-shell` (eine PowerShell), keine CLI mit einem
  Modell. In dieser Shell meldete `tirnanog signal --event PreToolUse` eine Nutzlast mit einem zur Laufzeit
  erfundenen Wert in `prompt`, `tool_input` und `tool_response`. Die Aufzeichnung nennt jedes Feld mit
  seiner Art und den Wert nirgends; das Protokoll des Dienstes auch nicht.
- Nicht geprüft: eine Aufzeichnung aus einer wirklichen Sitzung einer der vier CLIs – die startet nur der
  Nutzer (Plan 0002, Schritt 15). An der AOT-Fassung ist deshalb nur der Fall ohne ausgewertete Felder
  belegt; dass ausgewertete Felder ihren Wert behalten, zeigen die Tests.
