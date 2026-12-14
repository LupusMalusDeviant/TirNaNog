# Vertrag 0002 – Dienst-Protokoll

Status: **Abgenommen** · 2026-12-09 · Ergänzung „Aus Stufe A" abgenommen am 2026-12-09 · offener Punkt 2
entschieden am 2026-12-09 · ergänzt durch Vertrag 0004 (abgenommen am 2026-12-09): weitere Methoden,
Mitteilungen, Befehle und Fehlercodes, `Profile` mit neuen Feldern, `Session.worktree` · ergänzt durch
Vertrag 0005 (abgenommen am 2026-12-10): `usage.list`, `usage.refresh`, `usage.changed`, die Befehle `usage`
und `statusline`, das Ereignis `statusline` in `signal.report` · ergänzt durch Vertrag 0006 (abgenommen am
2026-12-10): `skills.status`, `skills.apply`, `skills.exclude`, `skills.changed`, `mcp.get`, `mcp.check`,
`mcp.set`, `mcp.apply`, `mcp.remove`, `mcp.changed`, die Befehle `skills` und `mcp`, die Fehler `-32013`
bis `-32015`, `capabilities` mit `skills` und `mcp` · ergänzt durch Vertrag 0007 (abgenommen am
2026-12-11): `Session.gates`, `session.clearGate`, der Befehl `gates` und die Spalte `GATE` in `ls`; das
Ereignis `gate` in `signal.report` verarbeitet der Dienst selbst · ergänzt durch Vertrag 0008 (abgenommen am
2026-12-11): `Harness` mit `origin`, `enabled`, `way`, `ways`, `latest`, `homepage` und `problem`;
`harnessId` ist keine feste Liste mehr; `Session.maintenance`; `harness.describe`, `harness.forget`,
`harness.setEnabled`, `harness.setWay`, `harness.check`, `harness.plan`, `harness.run`, `harness.changed`,
`harness.removed`, der Befehl `cli` und die Fehler `-32016` bis `-32018` · Nachtrag vom 2026-12-12 (unten,
**zur Abnahme**): die Pipes nehmen nur Clients von diesem Rechner an · Nachtrag vom 2026-12-12 aus Vertrag
0006, N30 bis N33 (**zur Abnahme**): `mcp.apply` und `mcp.remove` nennen das Gezeigte, `protocol` ist `2` ·
Nachtrag vom 2026-12-13 (unten, **zur Abnahme**): die Anmeldung hat eine Frist; eine Pipe, an der niemand
antwortet, ist kein fehlender Dienst · zweiter Nachtrag vom 2026-12-13 (unten, **zur Abnahme**): scheitert
das Annehmen von Verbindungen, nimmt der Dienst weiter an und endet erst nach fünf Fehlschlägen in Folge ·
Nachtrag vom 2026-12-14 (unten, **zur Abnahme**): eine Pipe ohne freie Instanz ist kein fehlender Dienst ·
zweiter Nachtrag vom 2026-12-14 (unten, **zur Abnahme**): eine Instanz, die beim Ablauf der Frist frei wird,
und ein Dienst ohne Zuhörer, dessen letzter Client geht · dritter Nachtrag vom 2026-12-14 (unten, **zur
Abnahme**): nur „nicht gefunden" heißt „kein Dienst da"

## Zweck

Die eine Schnittstelle zwischen dem Dienst (`tirnanog serve`) und seinen Clients: der WPF-Oberfläche, der
Befehlszeile und später dem Dirigenten. Wer eine Sitzung startet, ansieht, beschreibt oder beendet, tut es
hierüber. Der Vertrag deckt Stufe A und B des Plans 0002 ab; spätere Stufen ergänzen Methoden in eigenen
Verträgen, ohne bestehende zu ändern.

## Schnittstelle

### Transport

- **Steuerkanal:** Named Pipe `\\.\pipe\tirnanog-<SID>`, wobei `<SID>` die Sicherheitskennung des Nutzers ist.
  Zugriff nur für diesen Nutzer. Mehrere Clients gleichzeitig.
- **Rahmung:** JSON-RPC 2.0, eine Nachricht je Zeile (UTF-8, `\n`), keine Zeilenumbrüche innerhalb.
- **Datenkanal:** je angehängtem Terminal eine eigene Named Pipe mit rohen Bytes in beide Richtungen
  (Ausgabe der CLI zum Client, Tastatureingabe zum Dienst). Ihr Name kommt aus `session.attach`.
  Terminal-Bytes laufen nie über den Steuerkanal.
- **Fassung:** `protocol` ist eine ganze Zahl, beginnend bei `1`. Sie steigt nur bei unverträglichen Änderungen.
  Seit dem Nachtrag N33 in Vertrag 0006 (2026-12-12, zur Abnahme) ist sie `2`.

### Datentypen

```jsonc
// Session
{
  "id": "01JEXAMPLE0000000000000000",   // ULID, vom Dienst vergeben
  "title": "Vertrag 0002 schreiben",
  "profileId": "claude-abo",
  "harnessId": "claude",                // claude | codex | opencode | agy | generic
  "projectId": "tirnanog",              // oder null
  "cwd": "X:\\CodingAdventures2\\TirNaNog",
  "state": "working",                   // starting | idle | working | blocked | done | exited | failed
  "stateSince": "2026-12-09T10:31:00Z",
  "stateDetail": "Bash",                // frei, kurz; z. B. Werkzeugname oder Grund der Sperre; oder null
  "stateSource": "signal",              // signal | log | output | process
  "attention": false,                   // true: verlangt den Nutzer und wurde noch nicht angesehen
  "pid": 12345,                         // oder null
  "harnessSessionId": "…",              // Kennung der CLI zum Fortsetzen, oder null
  "createdAt": "2026-12-09T10:30:00Z",
  "lastActivityAt": "2026-12-09T10:31:05Z",
  "endedAt": null,
  "exitCode": null
}

// Harness
{ "id": "claude", "name": "Claude Code", "installed": true, "version": "2.1.340",
  "path": "C:\\Users\\…\\claude.exe",
  "capabilities": { "signals": true, "resume": true, "usage": true } }

// Profile (Stufe A: fest eingebaut, je installiertem Harness eines; Pflege folgt in Stufe C)
{ "id": "claude-abo", "name": "Claude Code (Abo)", "harnessId": "claude",
  "billing": "subscription",            // subscription | local
  "startable": true, "reason": null }   // reason: warum nicht startbar
```

Zeitangaben sind UTC in ISO 8601. Unbekannte Felder werden beim Lesen ignoriert, nie abgelehnt.

### Methoden (Client an Dienst)

| Methode | Parameter | Ergebnis |
|---|---|---|
| `hub.hello` | `{ client, protocol }` | `{ version, protocol, pid, startedAt }` |
| `hub.shutdown` | – | `{ sessions }` (siehe „Aus Stufe A", Punkt 5) |
| `harness.list` | – | `Harness[]` |
| `profile.list` | – | `Profile[]` |
| `session.list` | `{ includeEnded?: bool }` | `Session[]` |
| `session.get` | `{ sessionId }` | `Session` |
| `session.create` | `{ profileId, cwd, title?, projectId?, cols, rows }` | `Session` |
| `session.attach` | `{ sessionId, cols, rows }` | `{ dataPipe, replayBytes }` |
| `session.detach` | `{ sessionId }` | `{}` |
| `session.resize` | `{ sessionId, cols, rows }` | `{}` |
| `session.sendText` | `{ sessionId, text, submit: bool }` | `{}` |
| `session.markSeen` | `{ sessionId }` | `Session` |
| `session.stop` | `{ sessionId, mode: "graceful" \| "kill" }` | `Session` |
| `session.resume` | `{ sessionId, cols, rows }` | `Session` (neue Sitzung, die die alte fortsetzt) |
| `session.remove` | `{ sessionId }` | `{}` (nur beendete Sitzungen) |
| `signal.report` | `{ sessionId, token, event, payload? }` | `{}` |

Festlegungen:

- `hub.hello` ist die erste Nachricht jeder Verbindung. Passt `protocol` nicht, antwortet der Dienst mit
  Fehler `-32001` und beiden Fassungen; danach schließt er die Verbindung.
- `session.create` startet die CLI sofort im angegebenen Ordner und liefert die Sitzung im Zustand `starting`.
- `session.attach`: der Dienst schreibt zuerst `replayBytes` Bytes aus dem Puffer der Sitzung auf den
  Datenkanal (höchstens 4 MiB, beginnend an einer Zeilengrenze), danach die laufende Ausgabe. Ist die Größe
  des Clients eine andere als die bisherige, wird das Terminal auf die neue Größe gestellt, was die CLI zum
  Neuzeichnen bringt. Mehrere Clients dürfen dieselbe Sitzung ansehen; es gilt die zuletzt gesetzte Größe.
- `session.sendText` schreibt `text` als Eingabe in das Terminal, bei `submit: true` gefolgt von Enter. Das
  ist dieselbe Wirkung wie Tippen; es ist der einzige Weg, auf dem der Hub einer CLI etwas „sagt".
  (Vertrag 0003, Nachtrag S1, abgenommen am 2026-12-11: das Enter folgt mit Abstand, und davor gehen die Tasten
  mit, die der Adapter der CLI nennt – bei Codex „Ende" –, damit sie das Enter als Absenden liest. Ein
  Aufruf mit leerem `text` schickt nur das Enter.)
- `session.markSeen` setzt `attention` auf `false`; eine Sitzung in `done` geht damit in `idle` über.
- `session.stop` mit `graceful` sendet Strg+C und wartet bis zu 5 Sekunden, danach wird der Prozessbaum
  beendet; `kill` beendet ihn sofort.
- `signal.report` wird nur von `tirnanog signal` gerufen. `token` ist ein Zufallswert, den der Dienst der
  Sitzung beim Start in die Umgebung gibt (`TIRNANOG_SESSION`, `TIRNANOG_TOKEN`); ohne passenden Wert wird
  das Signal verworfen.

### Mitteilungen (Dienst an Client)

| Mitteilung | Inhalt | Wann |
|---|---|---|
| `session.changed` | `Session` | bei jeder Änderung einer Sitzung, auch beim Anlegen |
| `session.removed` | `{ sessionId }` | nach `session.remove` |
| `hub.notice` | `{ level: "info" \| "warn" \| "error", text, sessionId? }` | z. B. „API-Schlüssel aus der Umgebung entfernt" |

Jeder verbundene Client bekommt alle Mitteilungen. `lastActivityAt` allein löst höchstens eine Mitteilung je
Sekunde und Sitzung aus.

### Befehlszeile

Jeder Befehl ist genau ein Protokollaufruf und kennt `--json` für die rohe Antwort.

| Befehl | Aufruf |
|---|---|
| `tirnanog serve` | startet den Dienst; ein zweiter Start meldet den laufenden und endet mit 0 |
| `tirnanog serve --stop` | `hub.shutdown` |
| `tirnanog ls [--all]` | `session.list` |
| `tirnanog new --profile <id> [--cwd <ordner>] [--title <text>]` | `session.create` |
| `tirnanog send <sitzung> <text> [--no-submit]` | `session.sendText` |
| `tirnanog stop <sitzung> [--kill]` | `session.stop` |
| `tirnanog signal --event <name>` | `signal.report`; liest die Angaben des Hooks von der Standardeingabe |

`tirnanog signal` endet immer mit 0 und schreibt nichts auf die Standardausgabe, damit ein nicht
erreichbarer Dienst nie eine CLI stört.

## Fehler und Grenzen

| Code | Bedeutung |
|---|---|
| `-32600` bis `-32603`, `-32700` | wie in JSON-RPC 2.0 festgelegt; `-32603` auch, wenn ein Aufruf im Dienst an etwas scheitert, das kein Fehler des Protokolls ist, etwa an der Ablage – die Meldung nennt Methode und Art des Fehlers, nicht dessen Text (Vertrag 0009, N29 e, zur Abnahme) |
| `-32001` | Protokollfassung passt nicht (`data`: `{ client, server }`) |
| `-32002` | Sitzung unbekannt |
| `-32003` | Profil unbekannt oder nicht startbar (`data.reason`) |
| `-32004` | Ordner fehlt oder ist nicht lesbar |
| `-32005` | Zustand erlaubt die Aktion nicht (z. B. `sendText` an eine beendete Sitzung) |
| `-32006` | Start der CLI gescheitert (`data.detail`: Meldung des Betriebssystems) |

- Eine Zeile über 1 MiB auf dem Steuerkanal beendet die Verbindung.
- Bricht ein Client ab, laufen seine Sitzungen weiter; seine Datenkanäle werden geschlossen.
- Liest ein Client seinen Datenkanal nicht, hält der Dienst höchstens 4 MiB für ihn vor und verwirft dann die
  ältesten Bytes; die CLI wird nie von einem langsamen Client aufgehalten.
- Der Dienst nimmt nur Verbindungen des Nutzers an, dem er gehört. Es gibt keine weitere Anmeldung.

## Offene Punkte

1. **Bildschirm nach dem Anhängen.** Puffer plus Größenänderung reicht für CLIs, die neu zeichnen. Zeichnet
   eine CLI nicht neu, bräuchte der Dienst einen mitlaufenden Terminal-Zustand. Das wird in Stufe A an den
   vier CLIs geprüft und erst dann entschieden.
2. **Ereignisverlauf – entschieden am 2026-12-09: nicht in Meilenstein 1.** Der Dienst führt die
   Zustandswechsel einer Sitzung nicht als abrufbaren Verlauf (`session.history`); die Statusübersicht der
   Stufe B kommt ohne aus. Zum Nachsehen dienen `dienst.log` und die Aufzeichnung mit
   `TIRNANOG_RECORD_SIGNALS`. Die Frage stellt sich mit Meilenstein 2 (Dirigent) neu.

## Aus Stufe A: abgenommen am 2026-12-09

Beim Bau der Stufe A hat sich gezeigt, was der erste Text offen ließ. Der Nutzer hat alle sechs Punkte am
2026-12-09 abgenommen; sie sind Teil des Vertrags. Die Punkte 5 und 6 waren Fragen und gelten in der Form,
die unter ihnen steht.

1. **Zwei Variablen für Tests und einen zweiten Dienst.** `TIRNANOG_PIPE` ersetzt den Namen der Pipe,
   `TIRNANOG_DATA` den Datenordner. Der Dienst gibt jeder Sitzung `TIRNANOG_PIPE` mit, damit `tirnanog signal`
   den Dienst erreicht, der die Sitzung gestartet hat.
2. **`--json` bei einem Fehler.** Die rohe Antwort ist dann der Fehler: `{"jsonrpc":"2.0","error":{…}}` auf
   der Standardausgabe, die lesbare Meldung zusätzlich auf der Fehlerausgabe, Exit-Code 1.
3. **`tirnanog new` ohne Terminal.** Die Sitzung startet mit 120 × 30 Zeichen; die Oberfläche stellt beim
   Anhängen ihre eigene Größe ein. Ein relativer Ordner bei `--cwd` gilt ab dem Ordner des Aufrufers.
4. **`tirnanog signal` liest die Standardeingabe nur, wenn sie JSON ist,** und nur bis 768 KiB; alles
   andere bleibt weg, das Signal zählt trotzdem. Der Befehl startet den Dienst nie selbst.
5. **Den Dienst beenden.** Methode `hub.shutdown` (keine Parameter, Ergebnis `{ sessions }`: wie viele
   Sitzungen dabei enden). Der Dienst antwortet, beendet die Prozessbäume aller laufenden Sitzungen und
   dann sich selbst. Die Sitzungen stehen beim nächsten Start wie nach einem Absturz als `failed` mit dem
   Hinweis „Dienst beendet" in der Liste und lassen sich fortsetzen, wenn die CLI das kann. Befehl:
   `tirnanog serve --stop`; er startet den Dienst nie, meldet einen nicht laufenden Dienst und endet mit 0.
6. **Zustand nach `session.stop`.** Ein vom Nutzer verlangtes Ende ist `exited` mit dem Hinweis „vom Nutzer
   beendet", gleich mit welchem Exit-Code die CLI geht oder ob der Dienst nach 5 Sekunden nachhelfen musste.
   `exitCode` trägt weiter den wirklichen Wert. Endet die Sitzung von selbst, bevor das Ende wirkt, gilt wie
   bisher der Exit-Code.

## Nachtrag vom 2026-12-12 – die Pipes nehmen nur Clients von diesem Rechner an (zur Abnahme)

Anlass ist Befund 7 des Reviews vor dem ersten Push (Plan 0006, Schritt 1). Unter „Transport" steht für den
Steuerkanal „Zugriff nur für diesen Nutzer". Das war erfüllt, sagte aber nichts darüber, **von wo** der
Nutzer kommt.

- **Was galt.** Steuerkanal und Datenkanal entstanden mit `PipeOptions.CurrentUserOnly`. Das regelt die
  Rechte: Besitzer ist der Nutzer, nur er hat Zugriff. Unter Windows ist eine solche Pipe trotzdem über
  `\\rechner\pipe\name` erreichbar, also über den Dateidienst des Rechners, für jeden, der sich dort als
  derselbe Nutzer anmeldet. Wer das Passwort des Nutzers hat und den Rechner im Netz erreicht, konnte so
  Sitzungen starten und in Terminals tippen.
- **Was jetzt gilt.** Beide Pipes nehmen nur Clients von diesem Rechner an. Der Dienst legt sie unter
  Windows selbst an (`CreateNamedPipe` mit `PIPE_REJECT_REMOTE_CLIENTS`), mit denselben Rechten wie bisher;
  Windows weist einen Client über das Netz schon beim Öffnen ab („Zugriff verweigert"). Für Clients auf
  dem Rechner ändert sich nichts, auch nicht für die Einzelinstanz-Sperre. Außerhalb von Windows bleibt es
  bei `CurrentUserOnly`; dort gibt es diesen Weg nicht.
- **Wem die Pipe gehört.** Besitzer und einzige Zugriffsregel ist die Kennung des Nutzers selbst, nicht der
  „Besitzer" des Prozesses. `CurrentUserOnly` nimmt den Besitzer; läuft der Dienst mit erhöhten Rechten
  („als Administrator"), ist das die Gruppe der Administratoren, und jeder Administrator des Rechners hätte
  Zugriff gehabt (Befund aus dem Review dieses Schrittes). Oberfläche und Befehlszeile prüfen nach dem
  Verbinden entsprechend selbst, dass die Pipe der Kennung des Nutzers gehört, und brechen sonst mit
  „Die Pipe gehört nicht dem angemeldeten Nutzer." ab (`src/TirNaNog.Protocol/LocalPipeClient.cs`).
  Außerhalb von Windows prüft weiter die Laufzeit.
- **Was nicht reicht.** Eine Zugriffsregel, die Anmeldungen über das Netz verweigert (Kennung `NETWORK`),
  hält den Weg über die eigene Adresse des Rechners nicht auf; das hat die Probe gezeigt. Deshalb der
  Schalter von Windows und keine Regel.
- **Grenze im Grundriss.** `TirNaNog.Dienst` ruft dafür eine Windows-Funktion selbst auf
  (`src/TirNaNog.Dienst/LocalPipe.cs`); bisher stand P/Invoke nur in `TirNaNog.Pty`. Der Pipe-Server gehört
  laut Vertrag 0001 zum Dienst, deshalb liegt der Aufruf dort.

Nachweis:

- Probe an der Laufzeit (.NET 10.0.13, Windows 10.0.26300), je eine Pipe mit zufälligem Namen, Client über
  `.`, `127.0.0.1`, `localhost` und den Rechnernamen. Mit `CurrentUserOnly`: alle vier verbunden, über die
  drei Netzwege sah der Dienst einen entfernten Client (`GetNamedPipeClientComputerName`). Mit der Regel
  gegen `NETWORK`: dasselbe. Mit `PIPE_REJECT_REMOTE_CLIENTS`: lokal verbunden, die drei Netzwege
  „Zugriff verweigert".
- `LocalPipeTests`: der Steuerkanal und der Datenkanal eines angehängten Terminals weisen einen Client über
  `\\127.0.0.1\pipe\…` ab und nehmen danach den lokalen an. Gegenprobe: ohne den Schalter scheitern beide
  Tests. Ist der Netzweg auf einem Rechner zu (kein Dateidienst), werden sie übersprungen, nicht grün.
- Native AOT: die Befehlszeile aus dem Arbeitsstand, mit `scripts\publish.ps1 -Out` in einen Scratch-Ordner
  gebaut (keine Warnung, signiert, „Valid"), als Dienst mit eigenem Datenordner und eigener Pipe. Clients
  über `127.0.0.1`, `localhost` und den Rechnernamen: „Zugriff verweigert". Ein roher Client über `.` und
  `tirnanog ls`: verbunden. Ein zweiter `tirnanog serve` auf derselben Pipe meldet den laufenden Dienst.
  `dist\` ist dabei nicht neu gebaut worden.
- `LocalPipeTests`, Besitz: Steuerkanal und Datenkanal haben als Besitzer die Kennung des Nutzers und genau
  eine Zugriffsregel, die ihn zulässt. Ohne erhöhte Rechte sind Besitzer des Prozesses und Nutzer dasselbe;
  den Unterschied zeigt der Test erst in einem Lauf mit erhöhten Rechten. Dasselbe gilt für den Test, dass
  der Client eine Pipe abweist, die der Gruppe der Administratoren gehört: ohne erhöhte Rechte wird er
  übersprungen.
- Nicht geprüft: ein Dienst oder ein Client, der wirklich „als Administrator" gestartet ist, und ob beide
  dann bei gemischten Rechten zueinander finden.
- Nicht geprüft: ein Client von einem **anderen** Rechner. Geprüft ist der Netzweg des eigenen Rechners;
  dass Windows beide gleich behandelt, sagt die Beschreibung des Schalters, nicht ein eigener Lauf.

## Nachtrag vom 2026-12-13 – die Anmeldung hat eine Frist (zur Abnahme)

Anlass ist Plan 0006, Schritt 21. Der Vertrag sagt, dass `hub.hello` die erste Nachricht jeder Verbindung
ist, aber nicht, wie lange ein Client auf die Antwort wartet.

- **Was galt.** Die Frist eines Clients galt nur für das Öffnen der Pipe. Hielt jemand die Pipe, ohne auf
  `hub.hello` zu antworten – ein Dienst, der hängt, oder ein fremdes Programm unter demselben Namen –,
  wartete jeder Befehl und die Oberfläche ohne Ende, auch `tirnanog serve` und `tirnanog serve --stop`.
- **Was jetzt gilt.** Auf die Antwort auf `hub.hello` wartet ein Client höchstens eine Frist lang; sie
  beginnt, wenn die Pipe offen ist. Läuft sie ab, schließt er die Verbindung, und das ist ein eigener
  Fehler: **die Pipe ist belegt, aber dort antwortet kein Dienst.** Bricht der Aufrufer vorher ab, bleibt
  das ein Abbruch.
- **Kein fehlender Dienst.** „Kein Dienst da" heißt weiter: die Pipe ließ sich in der Frist nicht öffnen.
  Nur dann starten Oberfläche und Befehlszeile ihn selbst (Vertrag 0001, „Dienst nicht erreichbar"). Hält
  jemand die Pipe und schweigt, wird **kein** zweiter Dienst gestartet – er könnte die Pipe nicht belegen.
- **Grenze: eine Pipe, die es gibt, die aber keinen Client annimmt.** Unter Windows lässt sich eine Pipe
  auch dann nicht öffnen, wenn es sie gibt, aber keine ihrer Instanzen frei ist – etwa bei einem Dienst,
  der nichts mehr annimmt, nachdem der erste Client gekommen und gegangen ist (Plan 0006, Punkt 22). Das
  unterscheidet der Client nicht von einer fehlenden Pipe: es gilt als „kein Dienst da", wie bisher. Der
  eigene Fehler dieses Nachtrags gilt nur, wenn die Verbindung zustande kam (Plan 0006, Punkt 25).
  *Aufgehoben durch den Nachtrag vom 2026-12-14 (unten): eine solche Pipe gilt seitdem als belegt.*
- **Die Fristen.**

  | Wer | Pipe öffnen | Antwort auf `hub.hello` |
  |---|---|---|
  | Befehle und Oberfläche, erster Versuch | 400 ms | 15 s |
  | Befehle und Oberfläche, nachdem sie den Dienst gestartet haben | 15 s | 15 s |
  | `tirnanog serve`, wenn die Pipe schon belegt ist | 15 s | 15 s |
  | `tirnanog serve --stop` | 1 s | 1 s |
  | `tirnanog signal` | 500 ms | 500 ms, zusammen mit allem anderen höchstens 500 ms |
  | `tirnanog statusline` | 1 s | 1 s, zusammen mit allem anderen höchstens 1 s |

  Beim ersten Versuch hat die Antwort die lange Frist, weil ein Dienst seine Pipe belegt, bevor er
  Verbindungen annimmt: wer in diesem Augenblick kommt, wartet auf ihn, statt ihn für stumm zu halten.
- **Was der Nutzer liest.** Jeder Befehl, der den Dienst braucht, endet mit 1 und
  „Die Pipe … ist belegt, aber dort antwortet kein Dienst. Hängt ein Dienst, muss sein Prozess (tirnanog)
  beendet werden."; die Oberfläche zeigt dasselbe in ihrer Zeile zum Dienst und bietet das erneute
  Verbinden an. `tirnanog signal` und `tirnanog statusline` schweigen wie bei einem fehlenden Dienst.
- **Abweichung von „Aus Stufe A", Punkt 5.** `tirnanog serve --stop` „meldet einen nicht laufenden Dienst
  und endet mit 0". Das gilt weiter, wenn sich die Pipe nicht öffnen lässt. Hält jemand die Pipe und
  schweigt, meldet der Befehl das und endet mit **1**: „es läuft kein Dienst" wäre falsch, und beendet ist
  damit nichts – auch nicht die Sitzungen eines Dienstes, der hängt.
- **Was sich nicht ändert.** Das Protokoll auf der Leitung, `protocol` bleibt `2`. Für Aufrufe **nach**
  der Anmeldung gibt es weiter keine Frist; hängt ein Dienst erst dann, wartet der Befehl wie bisher.

Nachweis:

- Nachgestellt am Stand davor mit `HubHelloLimitTests` in der ersten Fassung (6 Tests, jeder mit einer
  eigenen Grenze, damit er rot wird statt zu hängen): 5 rot, jeder wartete bis zu seiner Grenze (8 oder
  40 Sekunden) – das Verbinden selbst, `ls`, `serve --stop` und `serve`.
- `HubHelloLimitTests`, 11 Tests, unter Windows und im Linux-Container je 0 rot. Den Dienst, der hängt,
  stellt eine Pipe dar, die dem Nutzer gehört: einmal nimmt sie den Client nicht einmal an, einmal liest
  sie die Anmeldung und schweigt. Geprüft: das Ende nach der Frist mit dem eigenen Fehler; dass der Client
  die Verbindung dabei schließt; die eigene Frist für die Antwort in beiden Richtungen; ohne Pipe der
  allgemeine Fehler nach der Frist der Pipe; der Abbruch des Aufrufers bleibt ein Abbruch; ein Dienst, der
  länger braucht als 400 ms, wird abgewartet und kein zweiter gestartet; `ls`, `serve --stop` und `serve`
  mit Meldung, Exitcode und ohne gestarteten Dienst.
- Gegenprobe mit 15 Veränderungen, je gebaut und mit dieser Klasse gelaufen: 14 machen 1 bis 6 von 11
  Tests rot. Die fünfzehnte – die Oberfläche meldet die stumme Pipe wie einen fehlenden Dienst – bleibt
  grün: den Text in der Oberfläche deckt kein Test, er ist nur gebaut und gelesen.
- Probe an der Native-AOT-Datei aus dem Arbeitsstand (mit `scripts\publish.ps1 -Out` in einen
  Scratch-Ordner gebaut, signiert, „Valid"), eigene Pipe und eigener Datenordner, die Pipe von einem Skript
  mit drei Instanzen gehalten, an denen niemand annimmt: `serve --stop` nach 1 s, `ls` nach 15 s und
  `serve` nach 15 s, jeweils Exitcode 1 und die Meldung oben; ohne Pipe meldet `serve --stop` wie bisher
  „Es läuft kein Dienst" mit Exitcode 0. Danach lief kein Prozess des Hubs, der Datenordner der Probe war
  nicht einmal angelegt. `dist\` ist dabei nicht neu gebaut worden.
- Dieselbe Probe zeigt die Grenze: ist keine Instanz mehr frei, meldet `serve --stop` „Es läuft kein
  Dienst" mit Exitcode 0, und `ls` startet einen Dienst, der die Pipe nicht belegen kann, und meldet nach
  15 s „hat aber seine Pipe nicht geöffnet".
- Nicht geprüft: die Oberfläche am Fenster; ein wirklicher Dienst, der hängt (geprüft ist eine Pipe, die
  sich so verhält); unter Linux der Weg über einen wirklichen Dienst, den es dort nicht gibt.

## Zweiter Nachtrag vom 2026-12-13 – scheitert das Annehmen, nimmt der Dienst weiter an (zur Abnahme)

Anlass ist Plan 0006, Schritt 22. Unter „Fehler und Grenzen" steht, was geschieht, wenn ein Client abbricht,
aber nicht, was geschieht, wenn der Dienst selbst keine Verbindung mehr annehmen kann.

- **Was galt.** Scheiterte das Warten auf eine Verbindung oder das Anlegen des nächsten Zuhörers an etwas,
  das der Dienst nicht kannte, verließ er seine Annahmeschleife und blieb stehen: der Prozess lief weiter,
  seine Sitzungen auch, aber er nahm nichts mehr an, und im Protokoll stand dazu nichts. Für einen Fehler
  dieser Art ist das seit Schritt 14 behoben (ein Client, der kam und ging, bevor der Dienst auf ihn
  wartete); für jeden anderen galt es weiter.
- **Entscheidung des Nutzers vom 2026-12-13.** Der Dienst **nimmt weiter an**, statt beim ersten solchen
  Fehler zu enden: seine Sitzungen sollen einen einzelnen Fehler überleben. Erst nach fünf Fehlschlägen in
  Folge endet er, und dann sichtbar.
- **Was jetzt gilt.** Nach einem Fehlschlag schreibt der Dienst dessen Art ins Protokoll, wartet 200 ms,
  legt einen neuen Zuhörer an und nimmt weiter an. Der alte Zuhörer schließt erst, wenn der neue steht: die
  Pipe bleibt belegt, ein zweiter Dienst kann sie nicht nehmen. Lässt sich der neue nicht anlegen, zählt
  auch das als Fehlschlag.
- **In Folge** heißt: ohne eine Verbindung dazwischen, die der Dienst bedient. Jede bediente Verbindung
  setzt die Zählung zurück.
- **Nach dem fünften Fehlschlag in Folge** endet der Dienst wie nach `hub.shutdown`: die Prozessbäume
  seiner Sitzungen enden, die Sitzungen stehen beim nächsten Start als `failed` mit dem Hinweis „Dienst
  beendet" in der Liste und lassen sich fortsetzen, wenn die CLI das kann. `tirnanog serve` schreibt dazu
  „Das Annehmen von Verbindungen ist 5-mal in Folge gescheitert, zuletzt mit …" auf die Fehlerausgabe,
  nennt `logs\dienst.log` und endet mit **1**. Clients sehen das Ende ihrer Verbindung wie bei jedem Ende
  des Dienstes; beim nächsten Befehl oder Verbinden startet er neu.
- **Im Protokoll** steht je Fehlschlag eine Zeile mit der Art des Fehlers (Typ und Nummer, nie sein Text)
  und der wievielte in Folge es ist – höchstens zehn solche Zeilen je Lauf, die zehnte sagt, dass weitere
  nicht mehr dastehen. Das Ende des Dienstes steht dort immer.
- **Was auch gilt.** Verlässt die Annahme ihre Schleife auf irgendeinem anderen Weg mit einem Fehler,
  bleibt der Dienst nicht mehr stehen: er bricht ab, bevor er auf seinen Sekundentakt wartet.
- **Was sich nicht ändert.** Das Protokoll auf der Leitung; der Fall aus Schritt 14 – er zählt nicht als
  Fehlschlag, setzt die Zählung aber auch nicht zurück; der Datenkanal eines Terminals; die Reihenfolge
  beim Annehmen – der nächste Zuhörer steht, bevor eine Verbindung bedient wird. Bedient wird sie auch
  dann, wenn sich der nächste Zuhörer nicht anlegen ließ.
- **Grenze.** Lässt sich kein Zuhörer anlegen und geht in der Zeit die letzte Verbindung, steht die Pipe
  so lange leer; in der Zeit findet ein Client keinen Dienst.
- **Nachweis.** `HubServiceTests` und `ServeCommandTests` (zusammen 80 Tests, neun davon neu, unter Windows
  und Linux 0 rot); Gegenprobe mit 20 Veränderungen, alle 20 rot; Probe an der Native-AOT-Datei: je 400
  Verbindungen, die sofort wieder gingen, in drei Läufen alle verbunden, danach `ls` und `serve --stop`
  mit Exitcode 0.
- **Nicht geprüft:** ein wirklicher Fehler des Betriebssystems beim Annehmen. Die Tests stellen ihn dort
  nach, wo der Dienst den nächsten Zuhörer anlegt; an der Programmdatei lässt er sich nicht auslösen.

## Nachtrag vom 2026-12-14 – eine Pipe ohne freie Instanz ist kein fehlender Dienst (zur Abnahme)

Anlass ist Plan 0006, Schritt 25. Er hebt die Grenze auf, die der Nachtrag vom 2026-12-13 zur Frist der
Anmeldung nennt.

- **Was galt.** Unter Windows lässt sich eine Pipe nicht öffnen, wenn es sie gibt, aber keine ihrer
  Instanzen frei ist. Der Client unterschied das nicht von einer fehlenden Pipe: `tirnanog serve --stop`
  meldete „Es läuft kein Dienst" mit Exitcode 0, und ein Befehl oder die Oberfläche startete einen zweiten
  Dienst, der die Pipe nicht belegen kann, und meldete nach 15 Sekunden „hat aber seine Pipe nicht
  geöffnet". So steht es um einen Dienst, der nichts mehr annimmt, und um ein fremdes Programm unter
  demselben Namen: der erste Client kommt noch hinein, jeder weitere nicht.
- **Was jetzt gilt.** Läuft die Frist für das Öffnen der Pipe ab, fragt der Client unter Windows, ob es
  die Pipe gibt – ohne dabei selbst zu verbinden (`WaitNamedPipe`). Gibt es sie und ist nur keine Instanz
  frei, ist jemand da: **die Pipe ist belegt, aber dort antwortet kein Dienst** – derselbe Fehler wie bei
  einer Pipe, die sich öffnen lässt und schweigt, mit derselben Meldung und denselben Exitcodes. Ein
  zweiter Dienst wird nicht gestartet.
- **Wer da ist, bekommt die längere Frist.** Bevor der Client das meldet, wartet er auf eine freie Instanz,
  insgesamt so lange, wie die Antwort auf `hub.hello` Zeit hätte (die rechte Spalte der Tabelle im
  Nachtrag vom 2026-12-13): beim ersten Versuch von Befehlen und Oberfläche also 15 Sekunden statt 400 ms.
  Ein Dienst, der gerade viele Clients zugleich annimmt, hat für einen Augenblick keine Instanz frei; wer
  dann kommt, soll auf ihn warten, statt ihn für stumm zu halten. Wird eine Instanz frei, geht es weiter
  wie sonst, und die Antwort auf `hub.hello` hat danach ihre eigene Frist.
- **Verschwindet die Pipe in der Zeit,** bleibt es bei „kein Dienst da": der, der sie hielt, ist gegangen,
  und Befehle und Oberfläche starten den Dienst wie sonst. Sie tun das erst, wenn die längere Frist
  abgelaufen ist.
- **Nur der Steuerkanal.** Der Datenkanal eines Terminals hat eine Instanz für einen Client; dort bleibt
  es bei der abgelaufenen Frist.
- **Außerhalb von Windows** gibt es den Fall nicht: dort kommt die Verbindung zustande, sobald jemand die
  Pipe hält, und es bleibt die Antwort aus – das deckt der Nachtrag vom 2026-12-13.
- **Was sich nicht ändert.** Das Protokoll auf der Leitung, `protocol` bleibt `2`. Wem die besetzte Pipe
  gehört, prüft der Client nicht – dazu müsste er verbinden. Gemeldet wird nur, dass sie belegt ist.

Nachweis:

- Nachgestellt am Stand davor mit `PipeTakenTests`: 4 von 5 rot, in zwei Läufen – das Verbinden endete
  mit dem Fehler für eine fehlende Pipe, `serve --stop` mit „Es läuft kein Dienst" und Exitcode 0, `ls`
  mit einem gestarteten Dienst und „hat aber seine Pipe nicht geöffnet".
- `PipeTakenTests`, fünf Tests. Die besetzte Pipe ist eine mit einer einzigen Instanz, die schon einen
  Client hat. Geprüft: das Verbinden endet mit dem Fehler für eine belegte Pipe; wird die Instanz in der
  längeren Frist frei, kommt die Verbindung zustande; verschwindet die Pipe in der Zeit, ist es der Fehler
  für eine fehlende; `ls` meldet die belegte Pipe und startet nichts; `serve --stop` meldet sie und endet
  mit 1. Zusammen mit `HubHelloLimitTests` 16 Tests, unter Windows 0 rot in drei Läufen.
- Im Linux-Container 16 Tests, 0 rot, einer übersprungen, drei Läufe. Übersprungen ist „verschwindet die
  Pipe": dort kommt die Verbindung zu einer besetzten Pipe zustande, und verschwindet die Pipe, bricht sie
  ab – der erste Lauf war an genau diesem Test rot, er gilt jetzt nur unter Windows. Die übrigen vier
  zeigen dort, dass dasselbe herauskommt, auf dem Weg des Nachtrags vom 2026-12-13.
- Gegenprobe unter Windows mit neun Veränderungen am Verbinden, je gebaut und mit `PipeTakenTests`,
  `HubHelloLimitTests`, `ServeCommandTests`, `CliTests` und `HubServiceTests` gelaufen (127 Tests): jede
  macht 1 bis 9 Tests rot. Darunter der Stand von vorher, eine fehlende Pipe, die als belegt gilt,
  vertauschte Fehlernummern, keine längere Frist, und eine verschwundene Pipe, die als belegt gilt.
- Probe an der Native-AOT-Datei aus dem Arbeitsstand (mit `scripts\publish.ps1 -Out` in einen
  Scratch-Ordner gebaut, signiert, „Valid"), eigene Pipe und eigener Datenordner, die einzige Instanz der
  Pipe von einem Skript belegt: `serve --stop` nach 1 s, `ls` nach 15 s und `serve` nach 15 s, jeweils
  Exitcode 1 und „Die Pipe … ist belegt, aber dort antwortet kein Dienst."; ohne Pipe, davor und danach,
  meldet `serve --stop` „Es läuft kein Dienst" mit Exitcode 0. Danach lief kein Prozess des Hubs, der
  Datenordner der Probe war nicht einmal angelegt. `dist\` ist dabei nicht neu gebaut worden.
- Nicht geprüft: die Oberfläche am Fenster; ein wirklicher Dienst, der nichts mehr annimmt (geprüft ist
  eine Pipe, die sich so verhält); ein gesunder Dienst unter so vielen Clients, dass für länger als 400 ms
  keine Instanz frei ist – dass die längere Frist dann trägt, zeigt nur der Test mit der Instanz, die frei
  wird.

## Zweiter Nachtrag vom 2026-12-14 – zwei Lücken an der Pipe aus dem Review vor dem Push (zur Abnahme)

Aus Plan 0006, Schritte 35 und 38. Beide Fälle brauchen einen ungewöhnlichen Augenblick; in beiden hätte am
Ende ein zweiter Dienst neben dem ersten gestanden oder ein laufender als fehlend gegolten.

**Eine Instanz, die genau beim Ablauf der Frist frei wird.** Der Nachtrag oben fragt nach abgelaufener
Frist, ob es die Pipe gibt, und nahm nur „keine Instanz frei" als Ja. Wird zwischen dem letzten Versuch
und der Nachfrage eine Instanz frei, findet die Nachfrage sie – und das galt als „es gibt die Pipe nicht":
`serve --stop` hätte „Es läuft kein Dienst" gemeldet, ein Befehl einen zweiten Dienst gestartet.

- **Was jetzt gilt.** Die Pipe gibt es, wenn die Nachfrage eine freie Instanz findet **oder** keine frei
  ist. Nur „nicht gefunden" heißt weiter „kein Dienst da". Wer da ist, bekommt wie oben die längere Frist;
  in ihr kommt die Verbindung zu der frei gewordenen Instanz zustande.
- Ist die längere Frist nicht länger als die erste, endet der Versuch auch in diesem Fall mit „Die Pipe …
  ist belegt, aber dort antwortet kein Dienst" – gestartet wird nichts.

**Ein Dienst ohne Zuhörer, dessen letzter Client geht.** Nach dem zweiten Nachtrag vom 2026-12-13 bedient
der Dienst eine Verbindung auch dann, wenn sich der nächste Zuhörer nicht anlegen ließ, und versucht es
nach 200 ms wieder. In dieser Zeit war die bediente Verbindung die einzige Instanz, die ihm sicher blieb.
Ging ihr Client und war kein anderer verbunden, stand die Pipe leer: ein zweiter Dienst konnte sie als
erste Instanz nehmen, und der erste stieg beim nächsten Versuch dazu – zwei Dienste auf einem Datenordner.

- **Was jetzt gilt.** Lässt sich der nächste Zuhörer nicht anlegen, bleibt die Instanz der gerade
  angenommenen Verbindung offen, bis wieder einer steht – auch wenn ihr Client vorher geht. Der Satz „die
  Pipe bleibt belegt, ein zweiter Dienst kann sie nicht nehmen" gilt damit auch in diesem Fall.
- Für den Client ändert sich nichts: er ist gegangen, seine Sitzungen sind abgehängt wie sonst. Offen
  bleibt nur der Griff des Dienstes, höchstens bis zum fünften Fehlschlag in Folge oder bis der Dienst
  endet.
- Eine eigene Sperre für die Lebenszeit des Dienstes, wie das Review sie vorschlug, ist das nicht: die
  Pipe bleibt das eine Zeichen dafür, dass ein Dienst läuft.

Nachweis:

- Am Stand davor rot, in zwei Läufen: `PipeTakenTests` – eine Pipe mit einer freien, wartenden Instanz
  galt als nicht vorhanden; `HubServiceTests` – während der Dienst keinen Zuhörer anlegen konnte und sein
  einziger Client gegangen war, ließ sich die Pipe als erste Instanz anlegen, so wie ein zweiter Dienst es
  tut.
- Mit den Korrekturen: die fehlende Pipe gilt als fehlend, die mit freier und die mit besetzter Instanz als
  vorhanden; die Pipe lässt sich in der Lücke nicht als erste Instanz anlegen, und danach nimmt der Dienst
  wieder an. Zusammen mit `HubHelloLimitTests` und den übrigen Tests von `HubServiceTests` 0 rot, drei
  Läufe.
- **Nicht geprüft:** der Augenblick selbst – dass eine Instanz zwischen Fristablauf und Nachfrage frei
  wird, lässt sich von außen nicht herbeiführen; geprüft ist die Nachfrage für sich. Und der Fall, dass
  das Anlegen eines Zuhörers an einem wirklichen Fehler von Windows scheitert; im Test scheitert es, weil
  der Test es so will.

## Dritter Nachtrag vom 2026-12-14 – nur „nicht gefunden" heißt „kein Dienst da" (zur Abnahme)

Aus Plan 0006, Schritt 42; Befund des Nachreviews zum zweiten Nachtrag. Der Satz dort – „Nur ‚nicht
gefunden' heißt weiter ‚kein Dienst da'" – galt im Code nicht ganz: als vorhanden zählte die Pipe nur,
wenn die Nachfrage eine freie Instanz fand oder „keine Instanz frei" nannte. Nannte Windows etwas anderes,
galt sie als fehlend.

- **Was jetzt gilt.** Die Pipe fehlt genau dann, wenn Windows sie auf die Nachfrage als nicht gefunden
  nennt (Fehler 2). In jedem anderen Fall – eine Instanz frei, keine frei, zu wenig Speicher, kein
  Zugriff, irgendein anderer Fehler – gilt sie als vorhanden: der Client bekommt die längere Frist und
  endet, wenn auch die nichts bringt, mit „Die Pipe … ist belegt, aber dort antwortet kein Dienst".
- **Warum so herum.** Im Zweifel startet der Client keinen zweiten Dienst und meldet nicht „Es läuft kein
  Dienst". Der Preis: wer nach einem solchen Fehler wirklich keinen Dienst hat, wartet die längere Frist
  und liest eine Meldung, die von einer belegten Pipe spricht. Eine eigene Meldung für diesen Fall gibt es
  nicht.
- Außerhalb von Windows ändert sich nichts; dort stellt der Client die Nachfrage nicht.

Nachweis:

- Dass Windows andere Fehler nennt, ist nachgesehen: für einen Namen von 40 000 Zeichen nennt die
  Nachfrage Fehler 8 (zu wenig Speicher), für den leeren Namen Fehler 87. Am Stand davor galt eine solche
  Pipe als fehlend (ein vorübergehender Test mit dem langen Namen: rot, mit der Korrektur grün; er ist
  nicht im Bestand, weil er an der Antwort von Windows auf einen unmöglichen Namen hinge).
- `PipeTakenTests`, ein Test an der Regel selbst mit acht Fällen (frei; frei mit einem alten Fehler; nicht
  gefunden; keine Instanz frei; Fehler 8, 5, 87; kein Fehler genannt): am Stand davor 4 rot, in zwei
  Läufen. Mit der Korrektur zusammen mit `HubHelloLimitTests` 25 Tests, 0 rot, drei Läufe.
- Gegenprobe mit acht Veränderungen an der Nachfrage: sieben rot. Die achte gibt das Ergebnis „Instanz
  frei" nicht weiter, nur den Fehler – das ändert am Verhalten nichts, weil nach einer gefundenen Instanz
  nie „nicht gefunden" als Fehler dasteht.
- **Nicht geprüft:** ein wirklicher Ressourcenmangel an einer Pipe, die es gibt – er lässt sich nicht
  herbeiführen; geprüft ist die Regel und die Nachfrage an einem Namen, für den Windows denselben Fehler
  nennt.
