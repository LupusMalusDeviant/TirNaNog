# Vertrag 0004 – Projekte, Worktrees, Profile und Modell-Quellen

Status: **Abgenommen** · 2026-12-09 · E1 bis E5 entschieden, jeweils a) · Nachträge N1 bis N10 aus dem Bau
von Schritt 17 und Befund B1 bis B7 zur Bindung je CLI abgenommen am 2026-12-09 (B7 in der Fassung a) ·
Nachträge N11 bis N24 aus dem Bau von Schritt 18 abgenommen am 2026-12-09 · Nachträge N25 bis N43 aus dem
Bau von Schritt 19 und Variante A der Ansicht „Profile" abgenommen am 2026-12-09, F1 und F2 entschieden,
jeweils a) · F3 bleibt bis zur Abnahme in Schritt 20 offen · geändert durch Vertrag 0008 (abgenommen am
2026-12-11): eine vierte Art von Quelle (`compatible`) darf im Netz liegen und einen Schlüssel brauchen,
von dem der Hub nur den Namen der Variable kennt; dafür gelten dort die Regeln 19 bis 25 statt der Regeln
12, 13 und 20 hier, und die Regeln 19 und 21 hier sind ergänzt; die offenen Punkte 2 und 4 sind beantwortet
· Nachtrag N45 vom 2026-12-12 und Nachträge N46 und N47 vom 2026-12-13 (ein schon gespeichertes Profil, das
die Regeln für Argumente oder für die Umgebung nicht erfüllt) zur Abnahme, unten · Nachtrag N48 vom
2026-12-14 (die Frist eines `git`-Aufrufs gilt auch für seine Ausgabe) und Nachtrag N49 vom 2026-12-14
(antwortet `git` nicht, gilt der letzte bekannte Git-Stand – und kein halber) und Nachtrag N50 vom
2026-12-14 (lassen sich ungesicherte Änderungen nicht feststellen, heißt das nicht „sauber") und Nachtrag
N51 vom 2026-12-14 (der Stand eines Projekts wird nie zweimal zugleich gelesen; mit der Ergänzung N51 e:
auch nicht gleich danach noch einmal) und Nachtrag N52 vom 2026-12-14 (zwei Schalter für Zugangsdaten
hintereinander; ein `git`, das sich nach der Frist nicht beenden lässt) zur Abnahme, unten · Nachtrag N53
vom 2026-12-15 (ein Projekt sagt mit `gitUnanswered`, dass `git` zuletzt nicht geantwortet hat), abgenommen
am 2026-12-15, unten · Nachtrag N54 vom 2026-12-15 (ein Worktree-Befehl sagt mit `-32020`, wenn `git` ihm
nicht geantwortet hat), abgenommen am 2026-12-15, unten

Deckt Stufe C des Plans 0002 (Schritte 16 bis 20). Entscheidung dahinter: ADR 0004 (Profile aus CLI mal
Modell-Quelle). Der Nutzer hat den Vertrag am 2026-12-09 abgenommen, mit den Änderungen an den Verträgen
0001 bis 0003 und den Entscheidungen E1 bis E5 (unten). Nicht abgenommen ist die Bindung je CLI: sie wird
vor dem Bau geprüft und kommt als Vertragsänderung erneut zur Abnahme.

## Zweck

Bis Stufe B kennt der Hub je installierter CLI ein fest eingebautes Profil und startet Sitzungen in einem
Ordner, den der Nutzer jedes Mal wählt. Dieser Vertrag legt fest, wie der Hub

- **Projekte** führt (Ordner, in denen Sitzungen laufen) und Brokkr-Projekte erkennt,
- eine Sitzung wahlweise in einem eigenen **Git-Worktree** startet,
- **Modell-Quellen** auf diesem Rechner anzeigt, startet und stoppt (Ollama, `llama-server`, Strata),
- **Profile** pflegen lässt: Harness, Quelle, Modell, Argumente, Umgebung.

Aufgerufen wird das von der Oberfläche und der Befehlszeile über das Dienst-Protokoll (Vertrag 0002).

**Ausdrücklich nicht Teil davon:**

- Der Hub ruft kein Modell auf, auch kein lokales: keine Anfrage an `/v1/chat/completions`, `/v1/messages`,
  `/api/generate` oder `/api/chat`. Er fragt Quellen nur nach Zustand und Modell-Liste.
- Kein Herunterladen, Laden oder Entladen von Modellen (`ollama pull` und Ähnliches macht der Nutzer).
- Kein Schreiben in die Konfiguration einer CLI. Wie eine CLI auf eine Quelle zeigt, geht nur über Argumente,
  Umgebung und Dateien im Sitzungsordner (Vertrag 0001, Grenze 2). `ollama launch <cli>` wird deshalb nicht
  benutzt: es trägt sich in die Konfiguration der CLI ein.
- Kein Git über Worktrees hinaus: kein Commit, kein Push, kein Zusammenführen, kein Löschen von Zweigen.
- Keine Quellen auf anderen Rechnern (Vertrag 0001: kein Zugriff über das Netz in Meilenstein 1).
- Keine Zugangsdaten in Profilen oder Quellen. (Seit Vertrag 0009, abgenommen am 2026-12-12: gilt weiter
  für Profile; eine Quelle der Art `compatible` kann einen gespeicherten Schlüssel haben.)

## Schnittstelle

### Datentypen

```jsonc
// Project
{
  "id": "tirnanog",                        // aus dem Ordnernamen, eindeutig gemacht mit -2, -3, …
  "name": "TirNaNog",
  "path": "X:\\Code\\TirNaNog",
  "exists": true,                          // false: Ordner fehlt (Laufwerk nicht da); Projekt bleibt stehen
  "git": {                                 // null: kein Git-Repo, oder git fehlt
    "branch": "docs/architektur-vertraege",  // null bei losgelöstem HEAD
    "head": "2ee09f6",
    "dirty": true
  },
  "gitUnanswered": false,                  // true: git hat zuletzt nicht geantwortet; "git" ist der Stand davor (N53)
  "brokkr": { "version": "0.2.0", "vorlage": "dotnet-cli" },   // aus .brokkr/lock.json; sonst null
  "worktreeRoot": null,                    // null: Vorgabe aus E1
  "sessions": 2,                           // laufende Sitzungen in diesem Projekt
  "lastUsedAt": "2026-12-09T10:31:00Z"
}

// Worktree
{
  "path": "X:\\Code\\TirNaNog.worktrees\\profile-pflege",
  "branch": "tnn/profile-pflege",          // null bei losgelöstem HEAD
  "head": "2ee09f6",
  "main": false,                           // true: der Hauptordner des Projekts
  "managed": true,                         // true: vom Hub angelegt
  "dirty": false,                          // true auch, wenn es sich nicht feststellen lässt (N50)
  "sessionIds": ["01JE…"]                  // laufende Sitzungen darin
}

// ModelSource
{
  "id": "ollama",
  "kind": "ollama",                        // ollama | llama-server | strata
  "name": "Ollama",
  "endpoint": "http://127.0.0.1:11434",    // nur http, nur dieser Rechner
  "program": "C:\\…\\ollama.exe",          // null: der Hub kann die Quelle nicht starten
  "arguments": ["serve"],
  "apis": ["anthropic", "openai-chat", "openai-responses"],   // was die Quelle spricht; bestimmt, welche CLI
                                           // sie nutzen kann. Je Art fest hinterlegt (B1): ollama und llama-server
                                           // alle drei, strata nur anthropic und openai-chat
  "toolCalls": true,                       // false: die Quelle reicht keine Werkzeugaufrufe durch (B7: strata);
                                           // die Oberfläche sagt es an Quelle, Profil und Sitzung
  "state": "running",                      // running | stopped | starting | failed | unknown
  "stateDetail": null,                     // z. B. „Port 8080 belegt von com.docker.backend"
  "version": "0.40.13",
  "managed": false,                        // true: vom Hub gestartet; nur dann darf er stoppen (E2)
  "models": [
    { "name": "qwen3-coder:30b", "loaded": false, "remote": false, "sizeBytes": 18556700000 },
    { "name": "kimi-k3:cloud",   "loaded": false, "remote": true,  "sizeBytes": 308 }
  ],
  "checkedAt": "2026-12-09T10:31:00Z"
}

// Profile (ersetzt die Fassung aus Vertrag 0002; die bisherigen Felder bleiben)
{
  "id": "opencode-ollama",
  "name": "OpenCode mit Ollama",
  "harnessId": "opencode",
  "sourceId": "ollama",                    // null: die CLI läuft mit ihrem eigenen Abo
  "model": "qwen3-coder:30b",              // null: die CLI wählt; Pflicht, wenn sourceId gesetzt ist
  "arguments": [],                         // zusätzlich zu denen des Adapters
  "environment": {},                       // zusätzlich; null als Wert entfernt die Variable
  "billing": "local",                      // subscription | local | remote – abgeleitet, nicht einstellbar
  "builtIn": false,                        // true: fest eingebaut, nicht änder- oder löschbar, aber kopierbar
  "startable": true,
  "reason": null
}
```

`Session` (Vertrag 0002) bekommt ein Feld `worktree`: der Pfad des Worktrees, in dem sie läuft, sonst `null`.
`cwd` ist dann dieser Pfad oder ein Unterordner davon.

### Regeln

**Projekte**

1. Ein Projekt ist ein gemerkter Ordner. Der Hub legt nichts hinein und ändert nichts darin.
2. `session.create` ohne `projectId` ordnet die Sitzung dem Projekt zu, dessen Pfad `cwd` enthält (bei
   mehreren dem längsten); gibt es keines, bleibt `projectId` leer. Ein Ordner wird nur auf Wunsch des
   Nutzers zum Projekt.
3. Git-Auskunft holt der Dienst mit `git` und nur mit diesen Aufrufen: `rev-parse`, `branch --show-current`,
   `status --porcelain`, `worktree list --porcelain`. Fehlt `git`, ist `git` im Projekt `null` und Worktrees
   sind nicht wählbar, mit Grund.
4. Brokkr-Projekte erkennt der Dienst an `.brokkr/lock.json` und liest daraus Fassung und Vorlage. Er ruft
   `brokkr` nicht auf.
5. `project.remove` nimmt nur den Eintrag weg. Ordner, Worktrees und Sitzungen bleiben; die Sitzungen
   verlieren ihre Zuordnung.

**Worktrees**

6. Ein Worktree entsteht nur, wenn der Nutzer ihn für eine Sitzung wählt oder ausdrücklich anlegt. Das ist
   die Anzeige und Freigabe, die Vertrag 0001, Grenze 3 für Änderungen außerhalb des Datenordners verlangt.
7. Anlegen heißt `git worktree add -b <zweig> <pfad> <basis>`. Zweig: `tnn/<name>`; `<name>` kommt vom
   Nutzer oder aus dem Titel der Sitzung (Kleinbuchstaben, Ziffern, Bindestrich, höchstens 40 Zeichen),
   sonst Datum und vier Zeichen der Sitzungskennung. Basis: der Stand des Hauptordners, wenn nichts
   anderes gewählt ist. Gibt es Zweig oder Ordner schon, scheitert der Aufruf; überschrieben wird nichts.
8. Ort: siehe E1.
9. Der Hub entfernt einen Worktree nie von selbst, auch nicht, wenn die Sitzung endet oder aus der Liste
   genommen wird. `worktree.remove` verlangt: vom Hub angelegt (`managed`), keine laufende Sitzung darin,
   keine ungesicherten Änderungen – oder `force: true`, das die Oberfläche erst nach einer Rückfrage mit
   der Liste der betroffenen Dateien sendet. Den Zweig löscht der Hub nie.
10. Fehlt der Ordner eines Worktrees, lässt sich eine beendete Sitzung daraus nicht fortsetzen; die
    Oberfläche nennt den Grund.

**Modell-Quellen**

11. Der Dienst erkennt beim Start, was installiert ist, und legt dafür Quellen an: Ollama (im `PATH`).
    `llama-server` und Strata trägt der Nutzer ein, weil sie Programm, Modell-Datei und Port brauchen.
12. `endpoint` muss `http` auf `127.0.0.1`, `::1` oder `localhost` sein; alles andere wird beim Speichern
    abgelehnt.
13. Zustand und Modelle liest der Dienst nur lesend und nur an diesen Pfaden:

    | Art | Pfade (nur `GET`) |
    |---|---|
    | `ollama` | `/api/version`, `/api/tags`, `/api/ps` |
    | `llama-server` | `/health`, `/v1/models` |
    | `strata` | `/v1/models` |

    Er fragt alle 15 Sekunden, solange ein Client verbunden ist, und sofort bei `source.refresh`. Antwortet
    eine Quelle nicht binnen 2 Sekunden, gilt sie als `stopped`.
14. `source.start` startet `program` mit `arguments` als eigenen Prozess ohne Fenster, unter dem Nutzer,
    mit der Umgebung des Dienstes ohne die Schlüsselvariablen (Vertrag 0003). Die Quelle ist `starting`,
    bis sie antwortet, höchstens 120 Sekunden; danach `failed` mit dem Ende der Ausgabe als Grund. Ist der
    Port schon belegt, startet der Dienst nichts und nennt, wer ihn hält.
15. Eine Quelle ist kein Pseudo-Terminal und keine Sitzung. Was sie schreibt, geht in
    `%LOCALAPPDATA%\TirNaNog\logs\quelle-<id>.log`.
16. Stoppen und Lebensdauer: siehe E2 und E3.
17. Der Dienst startet eine Quelle nie von selbst, auch nicht, wenn eine Sitzung sie braucht. Die Oberfläche
    bietet den Start an.

**Profile**

18. Die eingebauten Profile bleiben: je installierter CLI eines ohne Quelle, dazu `generic`. Eigene Profile
    kommen dazu.
19. `billing` rechnet der Dienst aus und zeigt es an jeder Sitzung: ohne Quelle `subscription` (bei `generic`
    `local`), mit Quelle und Modell auf diesem Rechner `local`, mit einem Modell, das die Quelle ins Netz
    weiterreicht (`remote: true`), `remote` (E4). Seit N44 (2026-12-12): ohne Quelle `subscription` nur bei
    Claude Code, Codex und AGY; OpenCode `unknown`.
20. Ein Profil mit Quelle ist nur startbar, wenn die CLI eine der `apis` der Quelle nutzen kann, die Quelle
    `running` ist und das Modell in ihrer Liste steht. Sonst steht der Grund in `reason`.
21. **Die Schlüsselvariablen werden bei jedem Profil aus der Umgebung der Sitzung entfernt, nicht nur bei
    Abo-Profilen.** Sonst spräche eine CLI, deren Bindung an die Quelle nicht greift, mit einem gesetzten
    Schlüssel still die Anbieter-API an. Nur der Adapter darf beim Binden an eine Quelle einen Platzhalter
    setzen (etwa `ollama` als Token für einen Endpunkt, der keins prüft).
22. `arguments` eines Profils dürfen keinen Headless-Schalter, keinen Headless-Unterbefehl und keinen
    Schalter enthalten, der die Zustimmung des Nutzers überspringt (Listen aus Vertrag 0003, B4). Das gilt
    für alle Profile; Tír na nÓg tippt, es ruft nicht auf.
23. `environment` eines Profils darf keine Variable setzen, deren Name eine Schlüsselvariable ist oder auf
    `KEY`, `TOKEN`, `SECRET`, `PASSWORD` oder `PASSWD` endet. Der Hub speichert keine Zugangsdaten.
    Entfernen (`null`) ist erlaubt.
24. Ein Modell nennt nur das Profil, also der Nutzer. Der Adapter wählt nie von sich aus eines. Ob auch ein
    Abo-Profil ein Modell nennen darf: E5.
25. Ein Profil, mit dem eine Sitzung läuft, lässt sich ändern; die Änderung gilt ab dem nächsten Start.
    Löschen geht erst, wenn keine laufende Sitzung es benutzt. Beendete Sitzungen eines gelöschten Profils
    bleiben in der Liste und lassen sich nicht fortsetzen.

**Bindung: wie eine CLI auf eine Quelle zeigt**

Der Adapter bekommt Quelle und Modell und liefert Argumente, Umgebung und Dateien dazu, oder die Auskunft,
dass er mit dieser Quelle nicht kann:

```csharp
// IHarnessAdapter, neu
SourceBinding? Bind(SourceInfo source, string model);

public sealed record SourceInfo(string Kind, Uri Endpoint, IReadOnlyList<string> Apis);

public sealed record SourceBinding(
    IReadOnlyList<string> Arguments,
    IReadOnlyDictionary<string, string?> Environment,
    IReadOnlyList<LaunchFile> Files);
```

`LaunchRequest` bekommt dafür `Source` (oder `null`) und `Model`. Die Bindung ist an Hilfetexten,
Dokumentation und Quelltext geprüft und am 2026-12-09 abgenommen (Befund B1 bis B7 unten); **an einer
laufenden CLI ist keine Zeile davon geprüft**, das geschieht in der Abnahme (Planschritt 20):

| CLI | braucht | Weg |
|---|---|---|
| Claude Code | `anthropic` | `--model <modell>` und `--settings <datei im Sitzungsordner>`; Umgebung `ANTHROPIC_BASE_URL` (ohne `/v1`), der Platzhalter `ANTHROPIC_AUTH_TOKEN` und die Modell-Variablen für Unteragenten (B2) |
| Codex | `openai-responses` | Ollama an der Standardadresse: `--no-daemon --oss --local-provider ollama -m <modell>`; sonst ein eigener Anbieter über `-c model_providers.…` mit `base_url` und `wire_api="responses"` (B4) |
| OpenCode | `openai-chat` | `--standalone` und die Konfiguration in der Umgebung (`OPENCODE_CONFIG_CONTENT`) mit eigenem Anbieter und `enabled_providers` (B5) |
| AGY | – | keine der drei Quellen; `Bind` liefert nichts, das Profil ist nicht startbar, mit Grund (B6) |
| `generic` | – | keine Quelle |

Eine Quelle mit `toolCalls: false` (Strata, B7 a) bleibt wählbar: das Profil ist startbar und trägt den
Hinweis „ohne Werkzeugaufrufe". Für Codex ist Strata nicht startbar, weil `openai-responses` fehlt.

### Methoden (Client an Dienst)

Zusätzlich zu Vertrag 0002. `protocol` bleibt `1`: es kommen nur Methoden und Felder dazu.

| Methode | Parameter | Ergebnis |
|---|---|---|
| `project.list` | – | `Project[]` |
| `project.add` | `{ path, name? }` | `Project` |
| `project.update` | `{ projectId, name?, worktreeRoot? }` | `Project` |
| `project.remove` | `{ projectId }` | `{}` |
| `worktree.list` | `{ projectId }` | `Worktree[]` (alle des Repos, auch fremde) |
| `worktree.create` | `{ projectId, name?, base? }` | `Worktree` |
| `worktree.remove` | `{ projectId, path, force?: bool }` | `{}` |
| `source.list` | – | `ModelSource[]` |
| `source.add` | `{ kind, name, endpoint, program?, arguments? }` | `ModelSource` |
| `source.update` | `{ sourceId, name?, endpoint?, program?, arguments? }` | `ModelSource` |
| `source.remove` | `{ sourceId }` | `{}` (nur, wenn kein Profil sie nennt) |
| `source.refresh` | `{ sourceId? }` | `ModelSource[]` |
| `source.start` | `{ sourceId }` | `ModelSource` (im Zustand `starting`) |
| `source.stop` | `{ sourceId }` | `ModelSource` |
| `profile.create` | `{ name, harnessId, sourceId?, model?, arguments?, environment? }` | `Profile` |
| `profile.update` | `{ profileId, … wie create }` | `Profile` |
| `profile.remove` | `{ profileId }` | `{}` |

`session.create` bekommt den Parameter `worktree?`: `{ name?, base? }` legt einen neuen an (dann ist
`projectId` Pflicht und `cwd` entfällt), `{ path }` nimmt einen vorhandenen des Projekts.

### Mitteilungen (Dienst an Client)

| Mitteilung | Inhalt | Wann |
|---|---|---|
| `project.changed` | `Project` | nach Anlegen und Ändern, und wenn sich Zweig, Stand oder `dirty` ändern |
| `project.removed` | `{ projectId }` | nach `project.remove` |
| `source.changed` | `ModelSource` | bei jeder Änderung von Zustand oder Modell-Liste |
| `source.removed` | `{ sourceId }` | nach `source.remove` |
| `profile.changed` | `Profile` | nach Anlegen und Ändern, und wenn sich `startable` ändert |
| `profile.removed` | `{ profileId }` | nach `profile.remove` |

Den Git-Stand eines Projekts liest der Dienst neu, wenn eine Sitzung darin den Zustand wechselt, und sonst
höchstens alle 30 Sekunden, solange ein Client verbunden ist.

### Befehlszeile

Wie bisher ist jeder Befehl genau ein Protokollaufruf und kennt `--json`.

| Befehl | Aufruf |
|---|---|
| `tirnanog project ls` | `project.list` |
| `tirnanog project add <ordner> [--name <text>]` | `project.add` |
| `tirnanog project rm <projekt>` | `project.remove` |
| `tirnanog profile ls` | `profile.list` |
| `tirnanog source ls` | `source.list` |
| `tirnanog source start <quelle>` / `stop <quelle>` | `source.start` / `source.stop` |
| `tirnanog new --profile <id> --project <id> [--worktree [<name>]]` | `session.create` |

Profile und Quellen anlegen und ändern geht in Meilenstein 1 nur in der Oberfläche.

### Module

| Modul | Neu |
|---|---|
| `TirNaNog.Core` | Typen `Project`, `Worktree`, `ModelSource`, erweitertes `Profile`; Prüfung von Profil-Argumenten und -Umgebung (Regeln 22, 23) ohne Ein-/Ausgabe |
| `TirNaNog.Adapters` | `Bind` je Harness; je Quellen-Art eine Beschreibung (Pfade aus Regel 13, Deutung der Antworten) |
| `TirNaNog.Dienst` | Ablage (SQLite), `git`-Aufrufe, Abfrage und Start der Quellen |
| `TirNaNog`, `TirNaNog.App` | Befehle und Ansichten; beide weiterhin nur Clients des Protokolls |

Architekturtests, die dazukommen:

- `git` ruft genau eine Klasse auf, und nur mit den Aufrufen aus Regel 3 und `worktree add` / `worktree remove`.
- HTTP spricht außer dem Ereignisstrom (Vertrag 0003) genau eine weitere Klasse: nur `GET`, nur die Pfade
  aus Regel 13, nur an Adressen dieses Rechners.

### Oberfläche

Drei Dinge kommen dazu: die Projekte mit ihren Sitzungen und Worktrees, die Pflege der Profile, die Anzeige
der Quellen mit Start und Stopp. Wo sie im Layout „Leitstand" stehen und wie sie aussehen, legt dieser
Vertrag nicht fest: davor stehen zwei gezeigte Varianten und die Wahl des Nutzers.

Fest steht nur: an jeder Sitzung und in jedem Profil steht, worüber sie läuft – „dein Abo", „lokal" oder
(E4) „über die Quelle ins Netz".

**Gewählt am 2026-12-09 für die Projekte: Variante B, „Projekte als eigene Ansicht".** Eine schmale Leiste
links wechselt die Ansicht (bisher „Sitzungen" und „Projekte"; „Profile" und „Quellen" kommen mit ihren
Schritten dazu). Die Ansicht „Projekte" zeigt links die gemerkten Ordner und rechts die Seite des gewählten
Projekts: Zweig, Stand und Brokkr-Erkennung, die Handgriffe „Neue Sitzung", „Neue Sitzung im Worktree …",
„Umbenennen", „Aus der Liste nehmen", die Tabelle der Worktrees und die Sitzungen des Projekts. Verworfen
ist Variante A (Projekte als Gruppierung im Posteingang).

**Gewählt am 2026-12-09 für die Quellen: Variante B, „Liste und Seite, wie die Projekte".** Die Ansicht
„Quellen" zeigt links die Quellen mit Zustand, Art und Adresse und rechts die Seite der gewählten Quelle:
Zustand, Fassung und ob der Hub sie gestartet hat, die Handgriffe „Starten", „Stoppen", „Neu fragen",
„Bearbeiten", „Entfernen …", darunter in einem Satz, warum ein Handgriff gesperrt ist und wann zuletzt
gefragt wurde; die Tabelle der Modelle (auf diesem Rechner oder über die Quelle im Netz, geladen, Größe);
„Nutzbar mit" je CLI nach der Tabelle zur Bindung; „Start durch den Hub" mit Programm und Protokolldatei.
„+ Quelle" und „Bearbeiten" öffnen einen Dialog für Art, Name, Adresse, Programm und Argumente; lehnt der
Dienst die Eingabe ab, bleibt der Dialog mit dessen Grund offen. Solange die Ansicht zu sehen ist, holt sie
den Stand alle 15 Sekunden mit `source.list`. Verworfen ist Variante A (alle Quellen auf einer Seite).

**Gewählt am 2026-12-09 für die Profile: Variante A, „Liste und Seite, wie Projekte und Quellen".** Die
Ansicht „Profile" steht in der Leiste zwischen „Projekte" und „Quellen". Links stehen erst die eigenen
Profile nach Namen, dann die eingebauten, je mit der Marke, worüber sie laufen („dein Abo", „lokal",
„über <Quelle> ins Netz"), und darunter CLI, Quelle und Modell – oder „nicht startbar:" mit dem Grund.
Rechts die Seite des gewählten Profils: die Handgriffe „Neue Sitzung", „Bearbeiten", „Kopieren",
„Löschen …" (ein gesperrter nennt seinen Grund), ein Satz dazu, wohin eine Sitzung spricht; „Läuft über"
mit CLI, Quelle samt Zustand und Adresse, Modell samt dem, was die Quelle dazu sagt, und der Sprache
zwischen beiden; „Start" mit Argumenten, Umgebung und dem, was der Hub dazutut; die Sitzungen mit diesem
Profil. „Neue Sitzung" öffnet den Dialog „Neue Sitzung" mit dem Profil vorbelegt; gestartet wird erst dort.
„+ Profil", „Bearbeiten" und „Kopieren" öffnen einen Dialog für Name, CLI, Quelle, Modell, Argumente und
Umgebung. Eine Quelle, mit der die gewählte CLI nie reden kann, steht dort mit dem Grund und lässt sich
nicht wählen; die Modelle der gewählten Quelle stehen zum Anklicken da, ein freier Name geht auch. In der
Umgebung setzt `NAME=wert` eine Variable, `NAME` allein entfernt sie. Der Dialog prüft mit denselben
Regeln wie der Dienst und sagt vor dem Anlegen, worüber das Profil liefe; lehnt der Dienst die Eingabe ab,
bleibt er mit dessen Grund offen. Solange die Ansicht zu sehen ist, holt sie den Stand alle 15 Sekunden
mit `profile.list` und `source.list`. Verworfen ist Variante B (Tafel aus CLI und Quelle).

## Änderungen an bestehenden Verträgen

Mit diesem Vertrag am 2026-12-09 abgenommen:

- **0001, Grenze 3:** neben dem Abgleich-Modul darf der Dienst Worktrees anlegen und entfernen, nach den
  Regeln 6 bis 9. **Grenze 4:** der Dienst darf neben Sitzungen Modell-Quellen als Prozesse starten
  (Regel 14) und `git` für Auskunft und Worktrees aufrufen.
- **0002:** die Methoden, Mitteilungen und Befehle oben; `Profile` mit den neuen Feldern; `Session.worktree`;
  `session.create` mit `worktree`; die Fehlercodes unten.
- **0003:** `Billing` bekommt `remote` (E4); die Schlüsselvariablen fallen bei jedem Profil weg (Regel 21);
  der Test „kein Adapter gibt ein Modell mit" wird zu „ein Modell kommt nur aus dem Profil" (Regel 24);
  `IHarnessAdapter.Bind` und die neuen Felder in `LaunchRequest`.

## Fehler und Grenzen

| Code | Bedeutung |
|---|---|
| `-32007` | Projekt unbekannt, oder Ordner ist schon ein Projekt |
| `-32008` | Kein Git-Repo, oder `git` fehlt |
| `-32020` | `git` hat einem Worktree-Befehl nicht geantwortet (N54); geändert hat der Befehl nichts |
| `-32009` | Worktree: Anlegen oder Entfernen gescheitert (`data.detail`: Meldung von `git`), ungesicherte Änderungen (`data.files`), laufende Sitzung darin, oder nicht vom Hub angelegt |
| `-32010` | Profil ungültig (`data.field`, `data.reason`), eingebaut, oder in Benutzung |
| `-32011` | Quelle unbekannt, ungültig (`data.field`), oder von einem Profil benutzt |
| `-32012` | Quelle lässt sich nicht starten oder stoppen (`data.reason`: kein Programm, Port belegt, nicht vom Hub gestartet) |

- `session.create` mit einem nicht startbaren Profil bleibt `-32003` mit dem Grund aus `reason`.
- Scheitert das Anlegen des Worktrees bei `session.create`, entsteht keine Sitzung. Scheitert danach der
  Start der CLI, bleibt der Worktree stehen (er ist leer und sauber) und wird in der Fehlermeldung genannt.
- Ein `git`-Aufruf, der länger als 10 Sekunden braucht, wird abgebrochen; für die Auskunft gilt dann der
  letzte bekannte Stand, das Anlegen meldet `-32009`. *Was gilt, wenn `git` selbst endet, ein Kind von ihm
  aber die Ausgabe offen hält, steht in N48 (unten); was „der letzte bekannte Stand" im Einzelnen heißt,
  in N49.*
- Verschwindet ein Projektordner, bleibt das Projekt mit `exists: false` stehen; neue Sitzungen darin
  scheitern mit `-32004`.
- Ändert sich der Endpunkt einer Quelle, sind die Profile, die sie nennen, bis zur nächsten Abfrage nicht
  startbar.
- Pfade mit mehr als 240 Zeichen lehnt `worktree.create` ab, bevor `git` läuft.

## Nachträge aus dem Bau von Schritt 17 – abgenommen am 2026-12-09

Beim Bau von Projekten und Worktrees (Dienst und Befehlszeile, 2026-12-09) hat sich gezeigt, was der Text
oben offen lässt oder ungenau sagt. So ist es gebaut und mit Tests belegt, und der Nutzer hat alle zehn
Punkte am 2026-12-09 abgenommen. Wo ein Nachtrag dem Text oben widerspricht, gilt der Nachtrag.

| Nr. | Stelle | Nachtrag |
|---|---|---|
| N1 | `session.create` | `cwd` darf leer sein, wenn `projectId` genannt ist: die Sitzung startet dann im Ordner des Projekts, mit `worktree` im Worktree. Ohne `projectId` bleibt `cwd` Pflicht. |
| N2 | `session.create` | `projectId` ist kein freier Text mehr (so stand es in Vertrag 0002): ein unbekanntes Projekt ist `-32007`, und es startet nichts. |
| N3 | `session.create` mit `worktree: { path }` | Der Pfad muss ein Worktree des Projekts sein, sonst `-32009`. Ein zusätzlich genanntes `cwd` muss darin liegen, sonst `-32602`. `worktree` ohne `projectId` ist `-32602`. |
| N4 | `project.add` | Der Pfad muss vollständig sein (`-32602`), der Ordner muss es geben (`-32004`). Die Befehlszeile löst einen Ordner relativ zum Aufrufer auf, bevor sie ihn schickt. |
| N5 | `project.update` | Ein leeres `worktreeRoot` setzt auf die Vorgabe aus E1 zurück; ein leerer `name` ist `-32602`. |
| N6 | `Project.git.head` | Kann `null` sein: ein Repo ohne Commit hat einen Zweig und keinen Stand. |
| N7 | Regel 3 | Die Aufrufe wörtlich: `rev-parse --is-inside-work-tree`, `rev-parse --short HEAD`, `branch --show-current`, `status --porcelain`, `worktree list --porcelain -z`. Dazu nur `worktree add -b tnn/<name> <pfad> [<basis>]` und `worktree remove [--force] <pfad>`. Jeder andere Aufruf scheitert, bevor `git` startet. `git` läuft mit `GIT_TERMINAL_PROMPT=0` (fragt nie nach Zugangsdaten) und `GIT_OPTIONAL_LOCKS=0` (die Auskunft schreibt nichts ins Repo). |
| N8 | Regel 7, `base` | Die Basis ist ein schlichter Name eines Zweigs, Tags oder Commits: ohne Leerzeichen, ohne `~ ^ : ? * [ \`, kein Strich am Anfang, kein `..`, höchstens 200 Zeichen. Ausdrücke wie `HEAD~1` lehnt der Dienst mit `-32602` ab, damit nichts als Schalter bei `git` ankommt. |
| N9 | Regel 9, `managed` | Welche Worktrees der Hub angelegt hat, merkt er sich am Pfad, nicht am Projekt: das bleibt über einen Neustart des Dienstes und über `project.remove` hinaus bestehen. |
| N10 | `project.changed` | Kommt auch, wenn sich die Zahl der laufenden Sitzungen oder `exists` ändert. Der Stand wird im Hintergrund gelesen; `project.add` liest ihn einmal sofort. |

Befehlszeile dazu: `new --project <id>` ohne `--cwd` startet im Ordner des Projekts; `--worktree` verlangt
`--project` und schließt `--cwd` aus.

## Nachträge aus dem Bau von Schritt 18 – abgenommen am 2026-12-09

Beim Bau der Modell-Quellen (Dienst und Befehlszeile, 2026-12-09) hat sich gezeigt, was die Regeln 11 bis 17
offen lassen oder ungenau sagen. So ist es gebaut und mit Tests belegt, und der Nutzer hat alle vierzehn
Punkte am 2026-12-09 abgenommen. Wo ein Nachtrag dem Text oben widerspricht, gilt der Nachtrag; N13 ändert
Regel 14.

| Nr. | Stelle | Nachtrag |
|---|---|---|
| N11 | Regel 13, `source.list` | Ist der Stand älter als 15 Sekunden, fragt `source.list` die Quellen erst und antwortet dann. So zeigt `tirnanog source ls` auch als einziger Client den Stand von jetzt. |
| N12 | Regel 13, Takt | Eine Quelle im Zustand `starting` fragt der Dienst alle 2 Sekunden, auch ohne verbundenen Client: sonst bliebe eine gestartete Quelle `starting`, bis wieder jemand hinsieht. |
| N13 | Regel 14, 120 Sekunden | Die Frist gilt für eine Quelle, die schweigt. Antwortet sie mit „lädt das Modell" (`llama-server`: `/health` mit 503), bleibt sie `starting`, auch länger als 120 Sekunden: ein großes Modell braucht so lange, und sie lebt nachweislich. Endet der gestartete Prozess vorher, ist sie sofort `failed` mit dem Ende der Ausgabe. |
| N14 | Regel 14, Grund | Das „Ende der Ausgabe" sind die letzten drei nicht leeren Zeilen seit diesem Start, höchstens 300 Zeichen. Der Grund eines gescheiterten Starts bleibt stehen, bis die Quelle antwortet oder neu gestartet wird. |
| N15 | Regel 13, Zustände | Antwortet auf der Adresse etwas, das nicht wie die Quelle antwortet, ist sie `failed` mit dem Grund (etwa „antwortet nicht wie Ollama"), nicht `running`. Schweigt sie und hält ein fremder Prozess den Port, ist sie `stopped` mit „antwortet nicht; Port N hält X". Vor der ersten Abfrage ist der Zustand `unknown`. Bei `stopped` sind `models` leer und `version` `null`. |
| N16 | `ModelSource.endpoint` | Die Adresse braucht einen ausdrücklichen Port, hat keinen Pfad, keine Abfrage und keine Zugangsdaten, und jede Adresse gehört höchstens einer Quelle (`-32011`, `data.field` = `endpoint`). `OLLAMA_HOST` liest der Dienst nicht. |
| N17 | `ModelSource.program`, `arguments` | `program` ist der vollständige Pfad einer vorhandenen Datei (`-32011`, `program`). In `source.update` heißt ein fehlendes `program` „unverändert", ein leeres „entfernt". Ein Argument, das einen Zugang trägt (Name beginnt mit `api-key` oder endet auf `token`, `secret`, `password`, `passwd`, `key`), wird abgelehnt (`-32011`, `arguments`): der Hub speichert keine Zugangsdaten. |
| N18 | `source.update`, `source.remove` | Solange der Hub eine Quelle gestartet hat, lassen sich Adresse, Programm und Argumente nicht ändern und die Quelle nicht entfernen (`-32012`): erst stoppen. Eine Quelle, die ein Profil benutzt, lässt sich nicht entfernen (`-32011`). |
| N19 | Regel 11, Ollama | Das gefundene Ollama legt der Dienst genau einmal an (Kennung `ollama`, Argumente `serve`). Entfernt der Nutzer es, kommt es nicht von selbst wieder. |
| N20 | `source.start` | Ablehnungen mit Grund in `data.reason` (`-32012`): kein Programm eingetragen, Programm fehlt, startet bereits, läuft bereits, Port belegt (mit dem Namen des Halters). Scheitert der Start selbst, ist die Quelle `failed` mit dem Grund. |
| N21 | Regel 15, Protokoll | Die Datei `quelle-<id>.log` wird fortgeschrieben, nicht ersetzt: frühere Läufe bleiben lesbar. Das Protokoll des Dienstes nennt Kennung und Prozessnummer, nie die Argumente. |
| N22 | `ModelSource`, `SourceModel` | Neu sind `toolCalls` (aus B1) und `checkedAt`. `sizeBytes` kann `null` sein (`llama-server`, Strata), `loaded` ist bei diesen beiden immer `true`. |
| N23 | Module | Der Start ohne Fenster und die Frage, wer einen Port hält, liegen in `TirNaNog.Pty` (`DetachedProcess`, `LocalPorts`), weil nur dort native Aufrufe stehen. Im Dienst darf dafür `SourceProcesses` Prozesse erkennen und beenden, und `HttpSourceProbe` ist neben `HttpFeedTransport` die zweite benannte Klasse, die HTTP spricht – nur `GET`, nur die Pfade aus Regel 13, nur dieser Rechner, ohne Weiterleitung. Beides prüfen die Architekturtests. |
| N24 | Befehlszeile | `tirnanog source ls \| start <quelle> \| stop <quelle>`, je mit `--json`. `ls` markiert mit `*`, was der Hub gestartet hat, und nennt den Grund in Klammern. Anlegen, Ändern und Entfernen gibt es bisher nur im Protokoll; die Oberfläche bekommt sie mit der Ansicht „Quellen". |

## Nachträge aus dem Bau von Schritt 19 – abgenommen am 2026-12-09

Beim Bau der Profile (Kern, Adapter, Dienst und Befehlszeile, 2026-12-09) hat sich gezeigt, was die Regeln
18 bis 25 offen lassen. So ist es gebaut und mit Tests belegt. Der Nutzer hat die Nachträge und die nach
Variante A gebaute Ansicht „Profile" (Abschnitt „Oberfläche") am 2026-12-09 abgenommen und F1 und F2
entschieden; N43 kommt aus der Entscheidung zu F2. Wo ein Nachtrag dem Text oben widerspricht, gilt der
Nachtrag. An einer laufenden CLI ist keine Zeile der Bindung geprüft (Planschritt 20).

| Nr. | Stelle | Nachtrag |
|---|---|---|
| N25 | `Session` | Neu sind `billing`, `sourceId` und `model`: worüber die Sitzung bei ihrem Start lief. Ändert sich das Profil danach, bleibt der Stand der laufenden Sitzung stehen (Regel 25). Sitzungen aus einer Fassung vor Schritt 19 tragen hier `null`; die Oberfläche zeigt dann, was ihr Profil heute sagt. |
| N26 | Module, `IHarnessAdapter` | Der Adapter sagt mit `SourceApi`, welche Sprache seine CLI zu einer Quelle spricht (`null`: keine), bindet mit `Bind(quelle, modell)` und nennt mit `ModelArguments(modell)` den Schalter für ein Modell ohne Quelle (`null`: die CLI hat keinen). `LaunchRequest` trägt Quelle und Modell. Kann ein Adapter die Quelle nicht binden, baut er keinen Start: lieber kein Start als einer, der still etwas anderes anspricht als angezeigt (`-32003`). |
| N27 | Regel 22, Zustimmung | Als Schalter, der die Zustimmung des Nutzers überspringt, gelten in `arguments`: alles, was mit `--dangerously-` beginnt, dazu `--allow-dangerously-skip-permissions`, `--yolo`, `--auto` und die Paare `--permission-mode bypassPermissions`, `--ask-for-approval never`, `-a never` (auch in der Form `--schalter=wert`). Siehe F1 und N43. |
| N28 | Regel 22, Anfangstext | Abgelehnt sind auch `-i` und `--prompt-interactive` und jedes Argument ohne Schalter davor (ein „Anfangstext"): ein Profil gibt der CLI keinen Auftrag mit. Ein Unterbefehl aus der Headless-Liste (0003 B4) ist als bloßes Wort an jeder Stelle abgelehnt, auch hinter einem Schalter, weil der Hub nicht weiß, ob dieser einen Wert nimmt. |
| N29 | Regel 24 | `--model` und `-m` sind in `arguments` abgelehnt: das Modell steht im Feld `model`, sonst stünde in der Anzeige etwas anderes als im Start. |
| N30 | Regel 23, Umgebung | Über die Regel hinaus abgelehnt: jede Variable `TIRNANOG_*` (setzen wie entfernen; die gehören dem Hub) und, beim Setzen, alles, was die CLI an einen anderen Anbieter lenkt: Namen auf `_BASE_URL` oder `_API_BASE` und Namen, die mit `CLAUDE_CODE_USE_`, `GOOGLE_GENAI_USE_` oder `OPENCODE_CONFIG` beginnen. Wohin eine Sitzung spricht, sagt allein die Quelle des Profils. Entfernen (`null`) bleibt erlaubt. Namen bestehen aus den Buchstaben A bis Z, Ziffern und `_` und beginnen nicht mit einer Ziffer. |
| N31 | `Profile`, Name und Grenzen | Der Name ist ohne Rücksicht auf Groß- und Kleinschreibung eindeutig, auch gegenüber den eingebauten Profilen, und höchstens 60 Zeichen lang. Die Kennung entsteht aus dem Namen (Kleinbuchstaben, Ziffern, `-`; bei Gleichheit mit `-2`, `-3` …) und ändert sich beim Umbenennen nicht. Höchstens 64 Argumente und 64 Variablen, je Text 2000 Zeichen, keine Steuerzeichen. Ein Modellname hat höchstens 200 Zeichen, keinen Leerraum und beginnt nicht mit `-`. |
| N32 | `profile.update` | Ein fehlendes Feld heißt „unverändert", ein leeres `sourceId` oder `model` heißt „entfernt"; `arguments` und `environment` werden, wenn genannt, ganz ersetzt. Geprüft wird danach das ganze Profil wie bei `profile.create`. Auch `harnessId` lässt sich ändern. |
| N33 | E5, Modell ohne Quelle | Ein Modell ohne Quelle gibt es nur, wo die CLI einen Schalter dafür hat: Claude Code `--model`, Codex `-m`, AGY `--model`. OpenCode 2.2.5 hat keinen, die Shell kein Modell; dort ist `model` ohne Quelle abgelehnt (`-32010`, `model`). |
| N34 | Regel 19, `billing` | Mit Quelle kommt `billing` aus dem Merkmal `remote` des Modells in der Liste der Quelle. Führt die Quelle das Modell gerade nicht (sie läuft nicht), gilt der zuletzt gesehene Wert; er ist mit dem Profil gespeichert. Nie gesehen heißt `local`, und das Profil ist dann ohnehin nicht startbar. |
| N35 | Regel 20, Stand der Quelle | `profile.list`, `profile.create`, `profile.update` sowie `session.create` und `session.resume` mit einem Profil mit Quelle fragen die Quellen erst, wenn ihr Stand älter als 15 Sekunden ist (wie N11). So scheitert ein Start von der Befehlszeile nicht daran, dass gerade keine Oberfläche verbunden war. |
| N36 | Regel 20, Grund | Ein Profil nennt genau einen Grund, in dieser Reihenfolge: die CLI ist dieser Fassung unbekannt; die CLI hat keinen Schalter für das genannte Modell; die Quelle gibt es nicht mehr; die CLI lässt sich an keine Quelle binden; die CLI braucht eine Sprache, die die Quelle nicht spricht; die CLI ist nicht installiert; die Quelle startet noch, ist noch nicht gefragt oder läuft nicht; die Quelle führt das Modell nicht. Was sich nie von selbst ändert, steht vor dem, was der Nutzer beheben kann. Ein Profil, das seine CLI nie binden kann (AGY mit Quelle, Codex mit Strata), lässt sich anlegen und ist nicht startbar. |
| N37 | Regel 21, Reihenfolge | Die Umgebung einer Sitzung entsteht in fester Folge: Umgebung des Profils, dann werden die Schlüsselvariablen entfernt, dann die Variablen der Bindung, zuletzt die des Hubs (`TIRNANOG_SESSION`, `TIRNANOG_TOKEN`). Später gewinnt. Die Meldung lautet für jedes Profil gleich: die Variable wurde aus der Umgebung der Sitzung entfernt, weil der Hub keine Schlüsselvariable in eine Sitzung lässt. Das ändert Vertrag 0003, der das Entfernen nur für Abo-Profile nannte. |
| N38 | Fehler | `-32010` nennt in `data.field` eines von `name`, `harnessId`, `sourceId`, `model`, `arguments`, `environment`, `profileId` (Profil unbekannt) und in `data.reason` den Satz für den Nutzer. Ohne `field`: ein eingebautes Profil ändern oder löschen, und ein Profil löschen, mit dem eine Sitzung läuft (der Grund nennt sie). `session.resume` für eine Sitzung, deren Profil gelöscht ist: `-32003` „Das Profil dieser Sitzung gibt es nicht mehr; sie lässt sich nicht fortsetzen." |
| N39 | Regel 25, Fortsetzen | Eine fortgesetzte Sitzung startet mit dem Profil, wie es jetzt ist, und trägt danach dessen Stand in `billing`, `sourceId` und `model`. |
| N40 | Bindung, Einzelheiten | Claude Code: `ANTHROPIC_AUTH_TOKEN` trägt den Platzhalter `tirnanog-lokal`; das Modell steht zusätzlich in `ANTHROPIC_DEFAULT_OPUS_MODEL`, `…_SONNET_MODEL`, `…_HAIKU_MODEL`, `…_FABLE_MODEL` und `CLAUDE_CODE_SUBAGENT_MODEL`, damit kein Nebenauftrag ein Modell des Abos anspricht. Codex: `--oss --local-provider ollama` nur für eine Quelle der Art `ollama` auf Port 11434, sonst ein eigener Anbieter `tirnanog` über `-c`, immer mit der Adresse der Quelle. OpenCode: der Anbieter heißt `tirnanog` (`@ai-sdk/openai-compatible`), `model` und `small_model` nennen beide das Modell des Profils, `enabled_providers` lässt nur ihn zu. Die Argumente des Profils stehen vor denen der Bindung. |
| N41 | Mitteilungen | `profile.changed` kommt auch, wenn sich nur `startable`, `reason` oder `billing` ändern, weil die Quelle ihren Stand gewechselt hat; es kommt nur bei einer Änderung, nicht bei jeder Abfrage der Quelle. |
| N42 | Befehlszeile | `tirnanog profile ls [--json]` zeigt Profil, CLI, „läuft über" (`dein Abo`, `lokal`, `über die Quelle ins Netz`), Quelle, Modell und `bereit` oder `nein: <Grund>`. |
| N43 | Regel 22, Konfiguration | Aus F2 a): `-c`, `--config` und `--settings` sind in `arguments` abgelehnt, auch in der Form `--schalter=wert`. Darüber ließe sich abschalten, wann die CLI fragt, oder die Bindung an die Quelle umlenken; der Adapter setzt diese Schalter für den Start selbst (Signale, Bindung). `-c` heißt bei Claude Code „letzte Unterhaltung fortsetzen" und ist damit ebenfalls abgelehnt: fortgesetzt wird über den Hub. |

**Fragen an den Nutzer. Entschieden am 2026-12-09: F1 a) und F2 a); die anderen Fassungen sind verworfen
und stehen nur noch zum Nachlesen da. F3 ist keine Wahl und bleibt bis Schritt 20 offen.**

- **F1 – Welche Betriebsarten bleiben in einem Profil erlaubt?** Gebaut ist: erlaubt bleiben
  `--permission-mode auto`, `acceptEdits` und `plan` (Claude Code), `--approve-for-me` (Codex) und
  `--mode auto`, `accept-edits`, `plan` (AGY). Sie überspringen die Zustimmung nicht ganz, sondern lassen
  die CLI in Grenzen selbst entscheiden.
  a) So lassen. b) Auch diese ablehnen: ein Profil ändert nie, wann die CLI fragt; das stellt man in der
  Sitzung um.
- **F2 – Umgehung über die Konfiguration.** Nicht geprüft ist, was ein Schalter für Konfiguration trägt:
  `-c approval_policy="never"` oder `-c sandbox_mode=…` (Codex) und `--settings {…}` (Claude Code) kommen
  heute durch.
  a) `-c`, `--config` und `--settings` in `arguments` ganz ablehnen (der Adapter setzt sie selbst).
  b) Nur die bekannten Schlüssel ablehnen (`approval_policy`, `sandbox_mode`, `model_provider`,
  `model_providers.*`). c) So lassen und in der Anleitung nennen.
- **F3 – Weitere Modellvariablen von Claude Code.** Die installierte Fassung kennt außerdem
  `CLAUDE_CODE_AUTO_MODE_MODEL` und `CLAUDE_CODE_BG_CLASSIFIER_MODEL`. Gesetzt sind sie nicht, weil ihre
  Wirkung nur aus dem Namen geraten wäre. Ob eine Sitzung mit Quelle ohne sie irgendwo ein Modell des Abos
  anfragt, zeigt erst die Abnahme in Schritt 20 (im Protokoll der Quelle und in der Sitzung nachsehen).

## Nachtrag vom 2026-12-12 – OpenCode ist kein Abo (N44, zur Abnahme)

Anlass: der Hinweis des Nutzers vom 2026-12-12. Claude Code gehört fest zu Anthropic, Codex zu OpenAI, AGY
zu Google; ohne Quelle laufen sie über das Abo dort. OpenCode gehört zu keinem Anbieter: es ist eine CLI,
an die der Nutzer selbst Anbieter anbindet, mit Abo oder mit Schlüssel. Der Hub hat es bisher trotzdem
„Abo" genannt.

| Nr. | Betrifft | Was gilt |
|---|---|---|
| N44 | Regel 19, `billing` | Ohne Quelle ist `billing` nur bei CLIs `subscription`, die fest zu einem Anbieter mit Abo gehören: Claude Code, Codex, AGY. OpenCode bekommt ohne Quelle `unknown`, angezeigt als „eigene Anmeldung" (Vertrag 0008, Regel 6): ob dahinter ein Abo steht oder ein Schlüssel, den OpenCode selbst gespeichert hat, sieht der Hub nicht. Mit Quelle ändert sich nichts. Das eingebaute Profil heißt „OpenCode (eigene Anmeldung)"; seine Kennung bleibt `opencode-abo`, damit gespeicherte Sitzungen und Befehle weiter gelten. Der Abo-Schutz (Regel 21) gilt unverändert für jedes Profil. Die Statuszeile des Hubs und ein Kontingent gab es bei OpenCode schon bisher nicht (Vertrag 0005). |

Dazu in der Oberfläche: führt eine Quelle ein Modell, das sie ins Netz weiterreicht, sagt der Text am
Profil, dass das Konto bei der Quelle auch ein Abo sein kann (etwa bei Ollama).

Offen für den Nutzer: ob die Kennung `opencode-abo` umbenannt werden soll. Das ginge nur mit einem Alias
für gespeicherte Sitzungen und wäre ein eigener Schritt.

## Nachtrag vom 2026-12-12 – keine Zugangsdaten in den Argumenten eines Profils (N45, zur Abnahme)

Anlass: das Review vor dem ersten Push (Befund 4). Regel 23 hält Zugangsdaten aus der Umgebung eines
Profils heraus; für die Argumente (Regel 22) fehlte dieselbe Prüfung. Ein Profil mit `--api-key <wert>`
wurde angenommen, der Wert lag im Klartext in der Ablage und kam mit `profile.list` zurück.

| Nr. | Betrifft | Was gilt |
|---|---|---|
| N45 | Regel 22 | Ein Schalter für Zugangsdaten ist in den Argumenten eines Profils ungültig: `--api-key`, `--apikey` und Schalter, deren letztes Wort `token`, `secret`, `password`, `passwd` oder `key` ist – dieselbe Prüfung wie für die Argumente einer Quelle. `--max-tokens` ist keiner. Die Meldung nennt den Schalter, nie den Wert, und verweist auf den Schlüsselspeicher. Geprüft wird beim Anlegen und Ändern; ein Profil, das schon so gespeichert ist, ändert der Hub nicht von selbst. |

Der Name eines Schalters endet am Gleichheitszeichen oder am ersten Leerraum: `--password wert` in einer
Zeile der Oberfläche ist ein Argument und gilt wie `--password` (zweite Runde des Reviews).

Nachweis: `ProfileRulesTests`, sieben Formen (`--schalter wert` als zwei Argumente und als eines,
`--schalter=wert`, hinter anderen Argumenten, mit Unterstrich), jeweils ohne den Wert in der Meldung.

Ein Profil, das schon mit solchen Argumenten gespeichert ist, behandelt N46.

## Nachtrag vom 2026-12-13 – ein gespeichertes Profil, das die Regeln für Argumente nicht erfüllt (N46, zur Abnahme)

Aus Plan 0006, Schritt 7 (zweite Runde des Reviews vor dem ersten Push). N45 prüft beim Anlegen und Ändern.
Ein Profil, das älter ist als die Regel, lag weiter mit `--api-key <wert>` in der Ablage: es startete, und
`profile.list` gab den Wert an jeden Client zurück.

| Nr. | Betrifft | Was gilt |
|---|---|---|
| N46 a | Regel 20, Regel 22 | **Ein gespeichertes Profil wird bei jeder Auswertung an Regel 22 gemessen**, nicht nur beim Anlegen und Ändern. Erfüllen seine Argumente sie nicht, ist es nicht startbar; der Grund lautet „Dieses Profil startet nicht, bis seine Argumente geändert sind:" und dann die Meldung der Regel. Dieser Grund geht allen anderen vor. Das gilt für jede Regel zu Argumenten – Zugangsdaten, Headless-Schalter, übersprungene Zustimmung, Konfiguration, Anfangstext, Modell –, gleich ob das Profil älter ist als die Regel oder die Ablage von Hand geändert wurde. `session.create` antwortet mit `-32003` und diesem Grund; gestartet wird nichts. |
| N46 b | Datentyp `Profile` | **Der Wert hinter einem Schalter für Zugangsdaten verlässt den Dienst nicht.** In jeder Antwort und Mitteilung (`profile.list`, `profile.changed`, die Antwort auf `profile.update`) steht an seiner Stelle `***`: im selben Argument hinter dem Gleichheitszeichen oder dem Leerraum (`--api-key=***`, `--api-key ***`), sonst das ganze nächste Argument – auch wenn es mit einem Strich beginnt. Der Schalter selbst bleibt stehen, damit der Nutzer sieht, was er entfernen muss; alle anderen Argumente bleiben, wie sie sind. |
| N46 c | Regel 22 | **Der Hub ändert das Profil nicht von selbst** (wie N45): in der Ablage bleibt es, wie es ist, bis der Nutzer es ändert oder löscht. `profile.update` ohne `arguments` prüft die gespeicherten Argumente mit und wird abgewiesen; mit den geschwärzten Argumenten zurückgeschickt ebenso (der Schalter steht noch darin). Erst mit Argumenten ohne den Schalter ist das Profil wieder startbar. |
| N46 d | Ablage | **Was ein Profil enthielt, ist nach dem Ändern oder Löschen aus der Datei verschwunden.** Die Ablage der Profile überschreibt freigegebenen Platz (`PRAGMA secure_delete`); ohne das blieb der Wert nach `profile.remove` in einer freien Seite von `tirnanog.db` lesbar. |
| N46 e | Regel 22; Vertrag 0008, N94 | **Der Name eines Schalters endet in jeder Meldung am Gleichheitszeichen oder am ersten Leerraum**, nicht nur bei Zugangsdaten. Bisher wiederholte die Meldung zu `--dangerously-… wert` in einer Zeile den Wert. Folge: `--print wert`, `--settings wert`, `--model wert` und `--permission-mode bypassPermissions` als ein Argument gelten jetzt wie der Schalter selbst und werden abgewiesen. Dasselbe gilt für die Argumente einer Beschreibung. |

Was bleibt:

- **Der Wert liegt weiter im Klartext in der Ablage, bis der Nutzer das Profil ändert oder löscht.** Der Hub
  zeigt ihn nicht mehr und startet nichts damit; entfernen muss ihn der Nutzer. Verworfen: das Profil beim
  Start des Dienstes von selbst bereinigen – der Hub schriebe dann ungefragt um, was der Nutzer festgelegt
  hat (N45).
- **Geschwärzt wird nur hinter Schaltern, die N45 erkennt.** Ein Wert hinter einem Schalter mit anderem Namen
  oder ein Wert ohne Schalter davor bleibt sichtbar; die Meldung „… steht ohne Schalter davor" nennt die
  ersten 40 Zeichen eines solchen Arguments.
- **Die Umgebung eines Profils wird nicht geschwärzt.** Regel 23 gilt seit dem ersten Bau; ein Profil mit
  Zugangsdaten in der Umgebung kann nur durch eine von Hand geänderte Ablage entstehen. Es startet dann
  weiter – die Umgebung wird bei der Auswertung nicht noch einmal geprüft. *Seit N47 (unten) gilt das
  nicht mehr.*
- `secure_delete` gilt für die Tabelle der Profile. Was vor diesem Nachtrag gelöscht wurde, kann noch in
  freien Seiten der Datei stehen, bis SQLite sie neu beschreibt.
- Die Oberfläche zeigt den Grund und die geschwärzten Argumente wie jedes andere Profil; ein eigener Hinweis
  im Dialog ist nicht gebaut und nicht am Fenster geprüft.

Nachweis:

- `StoredProfileTests`, über die echte Pipe mit einer Ablage, in der das Profil schon liegt. Am unveränderten
  Stand rot: das Profil startete, und der erfundene Wert stand in der Antwort. Jetzt, in fünf Formen des
  Schalters: nicht startbar, Grund und Fehler nennen den Schalter und nie den Wert, kein Pseudo-Terminal
  startet, und keine Mitteilung nennt den Wert – auch nicht, wenn eine Quelle sich meldet, die das Profil
  nennt. Dazu: nur der Wert ist geschwärzt; eine Änderung ohne saubere Argumente wird abgewiesen, eine mit
  ihnen macht das Profil startbar; nach dem Ändern und nach dem Löschen steht der Wert in keiner Datei des
  Datenordners; vier andere Regelverstöße sperren den Start ebenso; ein Profil, das die Regeln erfüllt,
  bleibt unberührt.
- `ProfileRulesTests` und `HarnessDescriptionTests`: neun und fünf Formen von „Schalter und Wert in einer
  Zeile", die Meldung nennt jeweils den Schalter und nicht den Wert; das Trennen von Name und Wert; das
  Schwärzen in allen Formen.
- Gegenprobe: acht Schutzstellen einzeln zurückgenommen (keine Prüfung bei der Auswertung; `profile.list`
  ungeschwärzt; `profile.changed` ungeschwärzt; kein `secure_delete`; der Wert im nächsten Argument bleibt;
  der Wert im selben Argument bleibt; der Name endet nur am Gleichheitszeichen; ein Wert mit Strich vorn
  gilt nicht als Wert) – jedes Mal scheitern 1 bis 14 der 286 Tests.
- Native AOT: ein Scratch-Bau von vor N45 (`4c969d3`, heute `674a88f`) legte in einem Probedienst mit eigenem
  Datenordner zwei Profile der Shell mit `--api-key <wert>` und `--password=<wert>` an; der Wert stand danach
  in der Ablage. Die Fassung aus dem Arbeitsstand (signiert, „Valid") öffnete denselben Datenordner:
  `profile ls` nennt beide als nicht startbar mit dem Schalter im Grund, `profile.list` über die Pipe gibt
  `--api-key | ***` und `--password=***` zurück, `tirnanog new --profile alt-eins` wird abgewiesen und
  `ls --all` zeigt keine Sitzung. Umbenennen ohne Argumente: `-32010`. Mit sauberen Argumenten: startbar.
  Das zweite Profil gelöscht. Danach steht der Wert in keiner der zwei Dateien des Datenordners. In keiner
  Antwort, Mitteilung oder Ausgabe stand der Wert. Es wurde keine Sitzung gestartet.

## Nachtrag vom 2026-12-13 – ein gespeichertes Profil, das die Regeln für die Umgebung nicht erfüllt (N47, zur Abnahme)

Aus Plan 0006, Schritt 16. N46 misst die Argumente eines gespeicherten Profils bei jeder Auswertung an
Regel 22; für die Umgebung (Regel 23) geschah das nur beim Anlegen und Ändern. Regel 23 gilt seit dem ersten
Bau, erreichbar war der Fall also nur über eine von Hand geänderte Ablage. Ein solches Profil startete, und
`profile.list` gab den Wert jeder Variable an jeden Client zurück.

| Nr. | Betrifft | Was gilt |
|---|---|---|
| N47 a | Regel 20, Regel 23 | **Ein gespeichertes Profil wird bei jeder Auswertung an Regel 23 gemessen**, nicht nur beim Anlegen und Ändern. Erfüllt seine Umgebung sie nicht, ist es nicht startbar; der Grund lautet „Dieses Profil startet nicht, bis seine Umgebung geändert ist:" und dann die Meldung der Regel. Er steht hinter dem Grund aus N46 a und vor allen anderen. Das gilt für jede Regel zur Umgebung – Zugangsdaten, eine Variable des Hubs, eine Variable, die die CLI auf einen anderen Anbieter oder Endpunkt umstellt, ein ungültiger Name, ein zu langer Wert. `session.create` antwortet mit `-32003` und diesem Grund; gestartet wird nichts. |
| N47 b | Datentyp `Profile` | **Der Wert einer Variable, deren Name nach Zugangsdaten aussieht, verlässt den Dienst nicht.** In jeder Antwort und Mitteilung steht an seiner Stelle `***`. Der Name bleibt stehen, damit der Nutzer sieht, was er entfernen muss; ein Eintrag ohne Wert („entfernen") und alle anderen Variablen bleiben, wie sie sind. |
| N47 c | Regel 23 | **Der Hub ändert das Profil nicht von selbst** (wie N46 c): `profile.update` ohne `environment` prüft die gespeicherte Umgebung mit und wird abgewiesen; mit der geschwärzten Umgebung zurückgeschickt ebenso (der Name steht noch darin). Erst mit einer Umgebung ohne die Variable ist das Profil wieder startbar. |

Was bleibt:

- **Geschwärzt wird nach dem Namen der Variable** (Regel 23: eine Schlüsselvariable des Abo-Schutzes, oder
  ein Name, der auf `KEY`, `TOKEN`, `SECRET`, `PASSWORD` oder `PASSWD` endet). Der Wert einer Variable mit
  anderem Namen bleibt sichtbar, auch wenn er Zugangsdaten enthält – etwa eine Adresse mit Nutzer und
  Passwort hinter `…_BASE_URL`; das Profil startet trotzdem nicht. Die Meldung zu einem ungültigen Namen
  nennt dessen erste 40 Zeichen.
- **Der Wert liegt weiter im Klartext in der Ablage, bis der Nutzer das Profil ändert oder löscht** (wie
  N46).
- **Vor N47 fiel beim Start schon weg, was der Abo-Schutz kennt** (am Code gelesen, nicht am Lauf
  gezeigt): die Schlüsselvariablen der CLIs nimmt der Adapter nach der Umgebung des Profils wieder heraus
  (Regel 21). Für alles andere – einen Schlüssel unter einem anderen Namen, eine Variable, die den
  Endpunkt umstellt – gab es keine solche Sperre; am Lauf gezeigt ist, dass die Sitzung startete.
- Die Oberfläche zeigt den Grund und die geschwärzte Umgebung wie bei jedem anderen Profil; am Fenster ist
  das nicht geprüft.

Nachweis:

- `StoredProfileTests`, über die echte Pipe mit einer Ablage, in der das Profil schon liegt. Am Stand davor
  11 von 26 rot: das Profil startete, und der erfundene Wert stand in Antwort und Mitteilung. Jetzt, für
  vier Namen von Variablen: nicht startbar, Grund und Fehler nennen den Namen und nie den Wert, kein
  Pseudo-Terminal startet, und keine Mitteilung nennt den Wert – auch nicht, wenn eine Quelle sich meldet,
  die das Profil nennt. Dazu: nur der Wert der einen Variable ist geschwärzt; eine Änderung ohne saubere
  Umgebung wird abgewiesen, eine mit ihr macht das Profil startbar, und der Wert steht danach in keiner
  Datei des Datenordners; vier andere Regelverstöße sperren den Start ebenso, ihr Wert bleibt sichtbar; ein
  Profil, dessen Umgebung die Regeln erfüllt, bleibt unberührt und reicht sie in den Start.
- `ProfileRulesTests`: das Schwärzen selbst – ohne solche Variable dieselbe Umgebung, sonst nur deren Wert,
  ein Eintrag ohne Wert bleibt, Namen ohne Rücksicht auf Großschreibung.
- Gegenprobe: neun Veränderungen (keine Prüfung bei der Auswertung; ungeschwärzt; startbar trotz Grund; der
  Grund nennt die Umgebung nicht; geschwärzt nur zusammen mit den Argumenten; jede Variable geschwärzt;
  auch der Eintrag ohne Wert; Großschreibung unterschieden; immer eine neue Umgebung) – jedes Mal scheitern
  1 bis 9 der 135 Tests.
- Nicht an der Native-AOT-Datei geprüft.

## Nachtrag vom 2026-12-14 – die Frist eines `git`-Aufrufs gilt auch für seine Ausgabe (N48, zur Abnahme)

Aus Plan 0006, Schritt 27. Die Frist von 10 Sekunden („Fehler und Grenzen") galt dem Prozess. Endete `git`
in der Frist, wartete der Dienst noch einmal so lange auf das Ende der Ausgabe – und las sie danach
trotzdem zu Ende, ohne Frist. Ein Kind, das `git` zurücklässt, erbt die Ausgabe und hält sie offen: ein
Hook etwa, der etwas im Hintergrund startet (`post-checkout` läuft bei `git worktree add`). Der Aufruf
stand dann, bis das Kind endete, und unter Windows hing so lange an jeder der beiden Leitungen ein Faden,
den der Dienst für alles andere braucht (Vertrag 0006, N37). Die Leser eines Aufrufs schloss niemand.

| Nr. | Betrifft | Was gilt |
|---|---|---|
| N48 a | Fehler und Grenzen | **Ist die Ausgabe nach dem Ende von `git` nicht noch einmal innerhalb der Frist zu Ende, wartet der Dienst nicht weiter.** Ein Aufruf kostet höchstens die doppelte Frist und dazu bis zu zwei Sekunden, in denen sein Lesen aufhört. |
| N48 b | Regeln 3 und 7 | **Ein lesender Aufruf gibt dann keine Antwort** – wie einer, der die Frist überschreitet: kein Stand, keine Liste der Worktrees, keine Liste der Änderungen. Eine Ausgabe, die nicht zu Ende gelesen ist, deutet der Dienst nicht, auch nicht den Teil, der schon da ist. |
| N48 c | Regeln 8 und 9 | **Ein ändernder Aufruf (`worktree add`, `worktree remove`) behält den Exitcode von `git`.** Mit 0 gilt er als gelungen: der Worktree ist angelegt oder entfernt, und der Hub führt ihn so. Mit einem anderen Exitcode scheitert er wie bisher (`-32009`); die Meldung nennt dann den Exitcode statt des Textes von `git`. Ginge der Exitcode verloren, stünde nach einem gelungenen Anlegen ein Worktree da, den der Hub nicht als seinen kennt und deshalb nie entfernt. |
| N48 d | – | **Das Kind beendet der Dienst nicht.** Was es noch schreibt, liest er abseits weiter und wirft es weg, wie in Vertrag 0006, N37 b und c: für höchstens 16 `git`-Aufrufe zugleich, darüber schließt er die Leitungen des ältesten. Die Grenze zählt für `git` eigens, neben der des Rechnerzugangs. |
| N48 e | – | **Die Leser eines Aufrufs schließt der Aufruf selbst**, nicht erst das Aufräumen des Speichers. |
| N48 f | Regel 3 | **`Git` nimmt die Frist im Konstruktor entgegen** (ohne Angabe 10 Sekunden) und zeigt zwei Zahlen, die Tests ablesen: wie viele Leseaufträge noch an den Fäden des Dienstes hängen und wie viele Leitungen abseits gelesen werden. Wege zu `git` sind weiter nur die sechs Methoden; der Architekturtest prüft das jetzt für Methoden und Eigenschaften getrennt. |

Was bleibt:

- **c weicht vom Rechnerzugang ab.** Dort gibt ein Befehl, dessen Ausgabe nicht zu Ende ist, kein Ergebnis,
  auch keinen Exitcode (Vertrag 0006, N35 a; ob `IHost` ihn mitgeben soll, ist offen). Bei `git` trägt das
  Ergebnis den Exitcode schon, und an ihm hängt, ob der Hub einen Worktree führt.
- **Ein `worktree add`, das der Dienst nach der Frist beendet, kann seinen Worktree schon angelegt haben.**
  Das war vor diesem Nachtrag so und ist nicht untersucht.
- Für die Auskunft heißt „keine Antwort", was es im Code schon für einen Aufruf hieß, der die Frist
  überschreitet: das Projekt zeigt keinen Git-Stand, bis ein Aufruf wieder antwortet. „Fehler und Grenzen"
  sagt dazu „der letzte bekannte Stand" – das passt nicht zusammen und ist nicht untersucht (Plan 0006,
  Punkt 28). *Seit N49 behoben: der letzte bekannte Stand gilt weiter.*
- Solange solche Kinder leben, kosten sie wie in Vertrag 0006, N37: unter Windows zwei Fäden je Aufruf,
  unter Linux bis zu zwei Deskriptoren, durch die Grenze höchstens 32.
- Welche Hooks oder Helfer auf dem Rechner des Nutzers ein solches Kind zurücklassen, ist nicht bekannt.

Nachweis:

- `GitChildTests`, acht Tests. Sieben mit einem Skript an der Stelle von `git`, das ausgibt, ein Kind
  zurücklässt und endet: ein lesender Aufruf gibt keine Antwort und wartet nicht auf das Kind; ein
  ändernder behält den Exitcode (0 und 128) und sagt beim Scheitern, womit `git` endete; danach hängt kein
  Lesen an den Fäden des Dienstes, die offenen Leitungen werden abseits gelesen, und das endet mit dem
  Kind; ein Kind, das später gut hundert Kilobyte schreibt, kommt damit zu Ende; schließt das Kind die
  Ausgabe in der Frist, kommt die ganze Antwort; ein `git`, das selbst nicht endet, wird wie bisher
  beendet. Am Stand davor, nur mit der Frist als Parameter: 3 von 6 rot, und die Klasse brauchte 63 statt
  18 Sekunden, weil jeder Aufruf auf sein Kind wartete.
- Einer am echten `git`: ein Wegwerf-Repo mit einem Hook `post-checkout`, der ein Kind zurücklässt, das
  zwölf Sekunden lebt. `worktree add` gilt als gelungen, der Ordner steht, der Aufruf kommt in unter zehn
  Sekunden zurück, und eine Leitung wird abseits weitergelesen – der Fall kommt mit echtem `git` also vor.
- Unter Windows und im Linux-Container 0 rot, je drei Läufe zusammen mit `HostCommandTests` (seit Plan 0006,
  Schritt 34, auf `HostCommandTests` und `HostLeftoverTests` verteilt), `GitTests`
  und `ArchitectureTests`.
- Gegenprobe unter Windows, fünfzehn Veränderungen an `Git`, an der gemeinsamen Klasse und am
  Rechnerzugang. Vierzehn machen 1 bis 12 der Tests von `GitChildTests` und `HostCommandTests` rot, darunter:
  nach der zweiten Frist trotzdem zu Ende lesen; einem lesenden Aufruf den Exitcode mit leerer Ausgabe
  geben; einem ändernden den Exitcode nehmen; beim Scheitern nichts sagen; das Lesen nicht mit dem Aufruf
  beenden; auf die Ausgabe gar nicht warten. Die ersten beiden treffen auch den Test am echten `git`.
  **Eine bleibt grün:** eine zu Ende gelesene Ausgabe nicht schließen (e) – wie in Vertrag 0006, N37 zeigt
  das nur die Messung dort.
- **Nicht geprüft:** an der Native-AOT-Datei und über den Dienst – die Tests rufen `Git` direkt. Dass ein
  Projekt oder ein Worktree über `project.list` und `worktree.create` so ankommt, wie b und c sagen, ist
  nicht nachgestellt. *Für die Auskunft zum Projekt seit N49 über den Dienst geprüft.*

## Nachtrag vom 2026-12-14 – antwortet `git` nicht, gilt der letzte bekannte Git-Stand (N49, zur Abnahme)

Aus Plan 0006, Schritt 28. „Fehler und Grenzen" sagt seit der Abnahme: wird ein `git`-Aufruf nach der Frist
abgebrochen, gilt für die Auskunft der letzte bekannte Stand. Der Dienst hielt das nicht ein, auf zwei
Weisen:

- Antwortete schon die erste Frage (ist der Ordner ein Arbeitsbaum?) nicht, verschwand der Stand: das
  Projekt zeigte `git: null`, und das heißt nach dem Datentyp „kein Git-Repo, oder git fehlt".
- Antwortete nur eine der drei Fragen danach nicht, zeigte das Projekt einen halben Stand. Blieb die Frage
  nach den Änderungen ohne Antwort, stand `dirty: false` da – „sauber", obwohl es niemand wusste.

Beides ist nachgestellt (siehe Nachweis). Der Satz in „Fehler und Grenzen" bleibt, wie er abgenommen ist;
dieser Nachtrag sagt, was er im Einzelnen heißt.

| Nr. | Betrifft | Was gilt |
|---|---|---|
| N49 a | Fehler und Grenzen; Datentyp `Project` | **Hat `git` beim Lesen des Stands nicht geantwortet, bleibt `git` am Projekt, wie es zuletzt gelesen wurde.** „Nicht geantwortet" heißt: der Aufruf wurde nach der Frist beendet, oder seine Ausgabe war nicht zu Ende gelesen (N48 b). Eine Mitteilung `project.changed` gibt es deswegen nicht. |
| N49 b | Regel 3 | **Einen halben Stand gibt es nicht.** Der Stand entsteht aus vier Aufrufen (Arbeitsbaum, Commit, Zweig, Änderungen); antwortet einer davon nicht, gilt das ganze Lesen als ohne Antwort, und die Aufrufe danach entfallen. Ein Lesen kostet bei einem `git`, das schweigt, damit eine Frist (im Fall von N48 a die doppelte) statt bis zu drei. |
| N49 c | Datentyp `Project` | **Eine Antwort bleibt eine Antwort.** Sagt `git`, der Ordner sei kein Arbeitsbaum, fehlt `git` oder lässt es sich nicht starten, ist `git` am Projekt `null` wie bisher; fehlt der Ordner, ebenso, mit `exists: false`. Auch ein Aufruf, der mit einem Fehler endet, hat geantwortet: ein Repo ohne Commit hat einen Zweig und keinen `head`. *Die Frage nach den Änderungen ist seit N50 c ausgenommen.* |
| N49 d | – | **Gab es noch keinen Stand, gibt es auch keinen letzten:** bei einem eben angelegten Projekt und nach einem Neustart des Dienstes bleibt `git` so lange `null`, bis ein Lesen antwortet. In der Ablage steht der Stand nicht. |
| N49 e | Mitteilungen | **Der Dienst versucht es im gewohnten Takt wieder** – wenn eine Sitzung im Projekt den Zustand wechselt, sonst alle 30 Sekunden, solange ein Client verbunden ist. `project.list` fragt `git` dafür nicht eigens: die Liste wartet nicht jedes Mal von neuem auf ein `git`, das schweigt. |
| N49 f | Protokoll des Dienstes | **Im Protokoll steht es einmal je Schweigen:** „Projekt `<id>`: der Git-Stand ließ sich nicht lesen; der letzte bekannte gilt weiter." *(Wortlaut seit N50 e.)* Die nächste solche Zeile kommt erst, nachdem `git` für das Projekt wieder geantwortet hat. |
| N49 g | Regel 3 | **`Git` sagt beim Stand dazu, ob `git` geantwortet hat**, und der Dienst lässt sich mit einem eigenen Zugriff auf `git` öffnen (ohne Angabe das `git` des Rechners); so prüfen die Tests den Fall über den Dienst. Die Aufrufe von `git` sind dieselben wie in N7. |

Was bleibt:

- **Der Client sieht nicht, dass der Stand alt ist.** `Project` hat kein Feld dafür; eines wäre eine
  Änderung am Datentyp und am Protokoll (Vertrag 0002) und ist nicht gebaut. Wie alt der Stand werden darf,
  ist nicht begrenzt: er gilt, bis `git` wieder antwortet (Plan 0006, Punkt 29).
- **Nur die Auskunft zum Projekt ist geändert.** Die Liste der Worktrees zeigt für einen Worktree weiter
  `dirty: false`, wenn die Frage nach seinen Änderungen ohne Antwort bleibt, und `worktree.remove` ohne
  `force` ruft dann `git worktree remove` ohne `--force` – das lehnt `git` bei Änderungen selbst ab. Am
  Code gelesen, nicht nachgestellt (Plan 0006, Punkt 30). *Seit N50 behoben.*
- **Antwortet die Frage nach den Änderungen mit einem Fehler** (ein beschädigter Index etwa), zeigt das
  Projekt `dirty: false`. Das war vor diesem Nachtrag so und fällt unter c; es steht mit in Punkt 30.
  *Seit N50 c gilt dann der letzte bekannte Stand.*
- Ein Lesen, das nicht antwortet, hält den Takt für alle Projekte so lange auf, wie es dauert – wie bisher.

Nachweis:

- `ProjectGitAnswerTests`, elf Tests. Sechs über den Dienst, mit dem echten Client und einem Skript an der
  Stelle von `git`, das antwortet, schweigt oder „kein Repo" sagt: schweigt `git`, zeigt `project.list`
  den Stand von davor, es gibt keine Mitteilung, und die Liste fragt `git` nicht noch einmal; schweigt nur
  die Frage nach den Änderungen, wird kein halber Stand mitgeteilt; sagt `git` „kein Repo", geht der Stand;
  verschwindet der Ordner, geht er auch, und das Protokoll nennt kein Schweigen; ein Projekt, für das `git`
  nie geantwortet hat, hat keinen Stand, bis es antwortet; das Protokoll nennt ein Schweigen einmal und das
  nächste erst nach einer Antwort. Fünf an `Git` selbst: für jede der vier Fragen, dass ihr Schweigen als
  „keine Antwort" zurückkommt und die Fragen danach nicht mehr gestellt werden; und dass ein fehlendes
  `git` und „kein Repo" Antworten sind. Dazu in `GitChildTests`: eine Ausgabe, die ein Kind offen hält
  (N48 b), ist für den Stand „keine Antwort".
- Am Stand davor nachgestellt, über den Dienst: mitgeteilt wurde erst der Stand, dann `git: null`, dann
  wieder ein Stand; und im zweiten Fall der neue Zweig mit `dirty: false`, obwohl das Skript eine
  ungesicherte Änderung meldet, sobald es antwortet.
- Zusammen mit `GitChildTests`, `GitTests`, `ProjectServiceTests` und `ArchitectureTests` 97 Tests, unter
  Windows und im Linux-Container 0 rot, je drei Läufe.
- Gegenprobe unter Windows, fünfzehn Veränderungen an `Git`, an der Projektverwaltung und am Öffnen des
  Dienstes; jede macht 1 bis 11 Tests rot. Darunter: den Stand auch bei Schweigen überschreiben (wie
  vorher); ein Schweigen bei jeder der vier Fragen einzeln übergehen; „kein Repo" und einen ganzen Stand
  als Schweigen werten; einen verschwundenen Ordner als Schweigen werten; das Protokoll jedes Mal, nie
  wieder oder gar nicht schreiben lassen; das Projekt nach einem Schweigen als ungelesen führen. Der erste
  Lauf ließ eine grün (Schweigen nur bei der Frage nach dem Zweig); dafür kam der Test je Frage dazu.
- **Nicht geprüft:** an der Native-AOT-Datei; mit einem echten `git`, das hängt (ein Repo auf einem
  Netzlaufwerk, das nicht antwortet, etwa) – das Skript schweigt nur; an der Oberfläche.

## Nachtrag vom 2026-12-14 – lassen sich ungesicherte Änderungen nicht feststellen, heißt das nicht „sauber" (N50, zur Abnahme)

Aus Plan 0006, Schritt 30. Nach den Änderungen eines Ordners fragt der Dienst mit `git status --porcelain`.
Antwortete das nicht in der Frist oder endete es mit einem Fehler, nahm der Dienst „keine Änderungen" an:

- `worktree.list` zeigte den Worktree mit `dirty: false`.
- `worktree.remove` ohne `force` hielt ihn für sauber und rief `git worktree remove` ohne `--force`.
- Ein Projekt, dessen `status` mit einem Fehler endete, zeigte `dirty: false`.

Nachgestellt, auch am echten `git`: mit einem beschädigten Index endet `git status` mit Exitcode 128, während
`rev-parse`, `branch` und `worktree list` weiter antworten. Ein Worktree mit einer neuen Datei stand dann als
„sauber" in der Liste, und ein Projekt mit einer ungesicherten Datei wurde „sauber". Verloren ging dabei
nichts: `git worktree remove` ohne `--force` lehnt in dem Fall selbst ab.

Der Nutzer hat am 2026-12-14 entschieden: **im Zweifel „ungesichert"**, ohne neuen Wert im Datentyp. (Zur
Wahl standen außerdem ein dritter Wert „unbekannt" für `dirty` und „nur das Entfernen absichern".)

| Nr. | Betrifft | Was gilt |
|---|---|---|
| N50 a | Datentyp `Worktree` | **`dirty` ist `true`, wenn der Worktree ungesicherte Änderungen hat – oder wenn es sich nicht feststellen lässt.** Nicht feststellen lässt es sich, wenn `git status` in der Frist nicht antwortet, seine Ausgabe nicht zu Ende gelesen ist (N48 b) oder es mit einem Fehler endet. `false` heißt: `git status` hat geantwortet und nichts genannt. Ein Worktree, dessen Ordner fehlt, hat keine Änderungen (wie bisher). |
| N50 b | Regel 9 | **`worktree.remove` ohne `force` scheitert mit `-32009`, wenn sich die Änderungen nicht feststellen lassen.** Regel 9 verlangt „keine ungesicherten Änderungen"; wer es nicht weiß, hat es nicht gezeigt. Die Meldung sagt das, `data.detail` trägt, was `git` gesagt hat (oder dass es nicht geantwortet hat), `data.files` fehlt. `git worktree remove` wird dafür nicht aufgerufen; der Worktree bleibt stehen und bleibt `managed`. |
| N50 c | N49 b und c | **Für den Stand eines Projekts gilt ein `status`, das mit einem Fehler endet, wie keine Antwort:** der letzte bekannte Stand bleibt (N49 a), einen halben gibt es nicht. Für die drei Fragen davor bleibt ein Fehler eine Antwort (ein Repo ohne Commit hat keinen `head`). |
| N50 d | Regel 9 | **Mit `force: true` wird entfernt wie bisher**, auch wenn niemand die Änderungen kennt: damit hat der Aufrufer gesagt, dass er sie nicht braucht. |
| N50 e | N49 f | **Die Zeile im Protokoll des Dienstes heißt** „Projekt `<id>`: der Git-Stand ließ sich nicht lesen; der letzte bekannte gilt weiter." – so stimmt sie auch für c. |
| N50 f | Regel 3 | **`Git` gibt für die Änderungen „nicht feststellbar" zurück** statt einer leeren Liste, und dazu, was `git` gesagt hat. Die Aufrufe von `git` sind dieselben wie in N7. |

Was bleibt:

- **Die Oberfläche unterscheidet „ungesichert" und „nicht feststellbar" nicht** – sie zeigt für beides
  „ungesichert". Und sie fragt nur dann nach `force`, wenn die Ablehnung Dateien nennt (Regel 9): einen
  Worktree, dessen Änderungen sich nicht feststellen lassen, entfernt man in der Oberfläche also nicht, sie
  zeigt die Meldung mit dem Grund. Am Code gelesen (`ProjectsPane`), nicht an der Oberfläche geprüft; ob
  sie dafür eine eigene Rückfrage bekommen soll, ist offen (Plan 0006, Punkt 31).
- **Ein Projekt, dessen `status` nie gelingt** – ein dauerhaft beschädigter Index –, hat nach einem
  Neustart des Dienstes keinen letzten Stand (N49 d) und zeigt `git: null`, obwohl Zweig und Commit lesbar
  wären.
- `worktree.list` fragt für jeden Worktree einzeln nach den Änderungen; antwortet `git status` nicht,
  kostet jeder Eintrag eine Frist, und `worktree.remove` fragt zweimal. Das war vorher so.
- Welche Fehler von `git status` auf dem Rechner des Nutzers vorkommen, ist nicht bekannt; nachgestellt ist
  der beschädigte Index.

Nachweis:

- `WorktreeGitAnswerTests`, dreizehn Tests. Sieben über den Dienst mit einem Skript an der Stelle von
  `git`, je einmal für ein `status`, das schweigt, und eines, das scheitert: die Liste zeigt für Hauptordner
  und Worktree `dirty: true`, wo sie vorher bei sauberem Skript `false` zeigte; `worktree.remove` ohne
  `force` scheitert mit `-32009`, nennt den Grund und in `data.detail`, was `git` gesagt hat, ruft
  `git worktree remove` nicht auf und lässt den Worktree `managed`; mit `force` wird entfernt; und lassen
  sich die Änderungen lesen, lehnt der Hub mit der Dateiliste ab oder entfernt wie bisher. Drei an `Git`
  selbst: „nicht feststellbar" statt einer leeren Liste, mit dem Grund; und ein `status`, das scheitert, ist
  für den Stand keine Antwort.
- Drei am echten `git`. Mit beschädigtem Index eines Worktrees, in dem eine neue Datei liegt: die Liste
  zeigt `dirty: true`, das Entfernen ohne `force` lehnt der Hub ab, `data.detail` nennt den Index, die
  Datei steht noch. Mit beschädigtem Index des Hauptordners: das Projekt behält den Stand von davor. Und ein
  Worktree, dessen Ordner von Hand gelöscht ist, steht weiter in der Liste, mit `dirty: false`.
- Am Stand davor: 9 von 12 rot. Die Liste zeigte `false`, wo niemand es wusste; das Entfernen ohne `force`
  ging an `git` weiter; das Projekt wurde `dirty: false`.
- Zusammen mit `ProjectGitAnswerTests`, `GitChildTests`, `GitTests`, `ProjectServiceTests` und
  `ArchitectureTests` 110 Tests, unter Windows und im Linux-Container 0 rot, je drei Läufe.
- Gegenprobe unter Windows, zwölf Veränderungen an `Git` und an der Projektverwaltung; jede macht 1 bis 8
  Tests rot. Darunter die drei Stellen von vorher (leere Liste statt „nicht feststellbar"; ein Worktree,
  dessen Änderungen niemand kennt, heißt „sauber"; ohne `force` wird trotzdem entfernt; ein `status`, das
  scheitert, heißt für den Stand „sauber") und die Gegenrichtung (ein sauberer Ordner gilt als nicht
  feststellbar; mit `force` wird nicht mehr entfernt; ein Worktree ohne Ordner heißt „ungesichert"). Der
  erste Lauf ließ die letzte grün; dafür kam der Test am gelöschten Ordner dazu.
- **Nicht geprüft:** an der Native-AOT-Datei; an der Oberfläche (was sie bei der neuen Ablehnung zeigt, ist
  am Code gelesen); mit einem echten `git status`, das hängt – das Skript schweigt nur.

## Nachtrag vom 2026-12-14 – der Stand eines Projekts wird nie zweimal zugleich gelesen (N51, zur Abnahme)

Aus Plan 0006, Schritt 33. Den Stand eines Projekts liest der Dienst an drei Stellen: bei `project.add`, für
`project.list` (ein Projekt, das seit dem Start des Dienstes noch nicht gelesen ist) und im Takt (N10,
N49 e). Die drei wussten nichts voneinander:

- Bei `project.add` las der Takt dasselbe Projekt daneben noch einmal, sobald er in die Zeit des ersten
  Lesens fiel; nach der Antwort lief das zweite Lesen noch.
- Nach einem Start des Dienstes lasen die erste `project.list` und der Takt jedes Projekt je einmal, zwei
  Clients mit der Liste zur selben Zeit ebenso. Das ist der Fall, der bei jedem Start der Oberfläche
  eintreten kann: der Dienst startet mit ihr, und sie fragt als Erstes nach der Liste.
- Eine Marke „hier hat sich etwas geändert" (eine Sitzung im Projekt wechselt den Zustand), die während
  eines Lesens kam, löschte dieses Lesen an seinem Ende mit – obwohl es begonnen hatte, bevor sich etwas
  änderte. Der Stand von davor blieb dann stehen, bis der Dienst nach 30 Sekunden von selbst wieder las,
  und ohne verbundenen Client länger.

Nachgestellt mit einem Skript an der Stelle von `git`, dessen erste Frage zwei Sekunden braucht: beim
Anlegen 8 Aufrufe statt 4, bei Liste und Takt nach einem Start 11 statt 4, bei zwei Listen 8 statt 4; die
verlorene Marke in einem von drei Läufen.

| Nr. | Betrifft | Was gilt |
|---|---|---|
| N51 a | N10, N49 e | **Der Stand eines Projekts wird nie zweimal zugleich gelesen.** Wer dazukommt, während gelesen wird – der Takt neben `project.add`, `project.list` neben dem Takt, eine zweite `project.list` –, wartet auf das laufende Lesen und nimmt dessen Stand. `git` wird dafür nicht noch einmal gerufen. |
| N51 b | `project.list` | **Die Liste zeigt für ein Projekt, das gerade zum ersten Mal gelesen wird, den gelesenen Stand** – sie wartet darauf wie bisher auf ihr eigenes Lesen, und zeigt nicht „kein Git-Repo", weil ein anderer noch liest. |
| N51 c | N10, N49 e | **Eine Marke gilt als eingelöst, sobald ein Lesen beginnt, nicht wenn es endet.** Was während eines Lesens markiert wird, ist danach noch markiert und wird im nächsten Takt gelesen. Wer nur wartet (a), löst keine Marke ein. |
| N51 d | N49 e | **Antwortet `git` bei einem Lesen nicht, bleibt es beim gewohnten Takt** (N49 e): die Marke ist mit dem Versuch eingelöst, der nächste folgt beim nächsten Wechsel einer Sitzung oder nach 30 Sekunden. Das war vorher so. |
| N51 e | N51 a | **Ob gelesen werden muss, entscheidet sich in dem Augenblick, in dem das Lesen beginnt.** Wer sich vorher entschieden hat – der Takt hält ein Projekt für fällig und liest es danach in einem eigenen Faden – und erst an die Reihe kommt, wenn ein anderer das Projekt inzwischen gelesen hat, liest nicht noch einmal; der Takt teilt dann nur mit, was der andere gelesen hat. Ergänzung aus Plan 0006, Schritt 34 (unten). |

Was bleibt:

- **Wer wartet, wartet so lange wie der, der liest** – im ungünstigsten Fall vier Fristen von `git` und
  viermal die Frist für die Ausgabe (N48). `project.list` und `project.add` warteten bisher ebenso lange,
  auf ihr eigenes Lesen. Der Takt liest die Projekte nacheinander; wartet er bei einem, kommen die übrigen
  entsprechend später an die Reihe, wie bisher bei einem `git`, das langsam antwortet.
- **`worktree.list`, `worktree.create` und `worktree.remove` rufen `git` weiter für sich**, auch neben
  einem Lesen des Projekts. Das sind andere Fragen (N7), und sie ändern den Stand des Projekts nicht.
- Dass ein Lesen mit einer Ausnahme endet, kommt nach dem Code nicht vor (`Git` meldet einen Fehlstart als
  Antwort, die Datei von Brokkr wird mit Fang gelesen). Für den Fall ist vorgesorgt – die Wartenden werden
  trotzdem entlassen –, geprüft ist es nicht.

Nachweis:

- `ProjectReadOnceTests`, vier Tests über den Dienst mit einem Skript an der Stelle von `git`, das eine
  Frage zwei Sekunden lang nicht beantwortet; gezählt werden seine Aufrufe. Beim Anlegen mit einem Takt
  daneben: 4 Aufrufe. Nach einem Start mit einem Projekt in der Ablage, Liste und Takt zugleich: 4 Aufrufe,
  die Liste zeigt den Stand. Zwei Clients mit der Liste zugleich: 4 Aufrufe, beide zeigen den Stand. Und
  eine Marke während des Lesens, mit einem Takt, der danach dazukommt: das Anlegen antwortet mit dem alten
  Zweig, danach wird einmal neu gelesen und der neue Zweig mitgeteilt, weitere Takte lesen nichts mehr –
  8 Aufrufe.
- Am Stand davor: 3 bis 4 von 4 rot, in drei Läufen.
- Gegenprobe unter Windows, acht Veränderungen an der Stelle, die liest; sieben machen 1 bis 10 Tests rot.
  Darunter die beiden Stände von vorher (niemand wartet, jeder liest selbst; die Marke wird am Ende des
  Lesens gelöscht) und: die Marke wird nie gelöscht; auch wer nur wartet, löscht sie; wer dazukommt, wartet
  nicht und nimmt, was gerade dasteht; nach dem Lesen bleibt stehen, dass gelesen wird; das Ende des Lesens
  wird den Wartenden nicht gemeldet – dabei blieb der Testlauf stehen und wurde nach 15 Minuten
  abgebrochen, zwei Tests waren bis dahin rot. Ohne roten Test blieb die achte: die Vorsorge für ein
  Lesen, das mit einer Ausnahme endet (oben unter „Was bleibt").
- Zusammen mit `ProjectGitAnswerTests`, `ProjectServiceTests`, `ProjectCommandTests` und
  `WorktreeGitAnswerTests` 81 Tests, unter Windows 0 rot; im Linux-Container mit `ProjectGitAnswerTests`
  und `ProjectServiceTests` 48 Tests, 0 rot, drei Läufe.
- **Nicht geprüft:** an der Native-AOT-Datei; am echten `git` – dort dauert ein Lesen auf diesem Rechner
  Bruchteile einer Sekunde, und das doppelte Lesen fällt nur als doppelte Arbeit auf; an der Oberfläche.

### Ergänzung N51 e – nicht gleich danach noch einmal (aus Plan 0006, Schritt 34; zur Abnahme)

N51 a schließt aus, dass zwei zugleich lesen. Es blieb eine Lücke davor: der Takt stellt fest, welche
Projekte fällig sind, und liest sie danach in einem eigenen Faden. Kommt dieser Faden erst an die Reihe,
wenn das laufende Lesen – von `project.list` oder `project.add` – schon zu Ende ist, findet er niemanden
mehr, auf den er warten könnte, und las das Projekt ein zweites Mal. Auf einem Rechner unter Last ist das
eine Frage von Sekundenbruchteilen bis Sekunden.

Gesehen in einem Prüflauf zu Schritt 34 (1 von 2653 rot: `ProjectReadOnceTests`, 8 Aufrufe von `git`
statt 4), nachdem die Testklassen, die am längsten warten, an den Anfang des Laufs gerückt waren und die
Last dort stieg. Nachgestellt am Stand davor mit einer eingebauten Verzögerung von 2,5 s im Faden des
Takts: 2 von 4 Tests rot, in zwei Läufen, mit derselben Meldung.

Jetzt gilt N51 e: was der Aufrufer für nötig hielt, wird unter demselben Riegel noch einmal gefragt, unter
dem das Lesen beginnt – für den Takt „markiert, noch nie gelesen oder die 30 Sekunden sind um", für
`project.list` und `project.add` „noch nie gelesen". Mitgeteilt wird im Takt weiterhin, ob er selbst
gelesen hat oder nicht.

Nachweis:

- Mit der Korrektur und derselben eingebauten Verzögerung: 4 von 4 grün, zwei Läufe. Die Verzögerung ist
  danach wieder entfernt.
- Ein fünfter Test in `ProjectReadOnceTests`: nach einem Start ohne Client liest der Takt des Dienstes
  einmal, was noch nie gelesen ist, und danach nichts mehr. Das galt schon; geprüft war es nicht.
- Gegenprobe unter Windows mit acht Veränderungen am Takt und an der neuen Stelle, je gebaut und mit
  `ProjectReadOnceTests`, `ProjectServiceTests` und `ProjectGitAnswerTests` gelaufen (48 Tests, dann 49):
  sechs machen 1 bis 13 Tests rot – darunter der Stand von vorher mit dem verspäteten Faden (2 rot), eine
  Marke oder die Zeit, die ein Projekt nicht fällig machen, und ein nie gelesenes Projekt, das der Takt
  nicht liest (erst mit dem fünften Test rot).
- **Ohne roten Test** blieben zwei: dass auch `project.list` und `project.add` unter dem Riegel noch
  einmal fragen. Zwischen ihrer Entscheidung und dem Lesen liegt kein Wechsel des Fadens; die Lücke ist
  dort so schmal, dass sie sich nicht nachstellen ließ. Die Vorsorge steht, geprüft ist sie nicht.
- Der ganze Testlauf danach sechsmal unter Windows: 2655 Tests, 0 rot.
- **Nicht geprüft:** ohne eingebaute Verzögerung lässt sich der Fall nicht gezielt herbeiführen – dass er
  unter Last nicht mehr eintritt, zeigen nur die Läufe ohne roten Test.

## Nachtrag vom 2026-12-14 – zwei Befunde aus dem Review vor dem Push (N52, zur Abnahme)

Aus Plan 0006, Schritte 36 und 39.

| Nr. | Betrifft | Was gilt |
|---|---|---|
| N52 a | N46 b | **Stehen zwei Schalter für Zugangsdaten direkt hintereinander, bleibt kein Wert stehen.** `--api-key --token wert` zeigte `--api-key *** wert`: der zweite Schalter galt als Wert des ersten und wurde selbst nicht mehr als Schalter angesehen. Jetzt entscheidet die Liste, wie sie gespeichert ist: was auf einen Schalter ohne eigenen Wert folgt, ist ein Wert – auch wenn es selbst wie ein solcher Schalter aussieht, und dann zusätzlich das Argument dahinter. Gezeigt wird `--api-key *** ***`. Im Zweifel ist ein Argument zu viel geschwärzt, nie eines zu wenig. |
| N52 b | N48, N49 a | **Lässt sich `git` nach abgelaufener Frist nicht beenden, hat es trotzdem nicht geantwortet.** Scheiterte das Beenden – ganz oder für einen Teil des Prozessbaums –, kam der Aufruf als „`git` ließ sich nicht starten" zurück. Das ist nach N49 c eine Antwort, und der letzte bekannte Stand wurde verworfen. Jetzt bleibt es bei „nicht geantwortet" (N49 a). Beendet wird `git` weiterhin, soweit es geht; was davon übrig bleibt, endet von selbst oder nicht – der Dienst versucht es nicht noch einmal. |

Nachweis:

- N52 a: ein Test in `ProfileRulesTests` mit drei Formen (zwei Schalter und ein Wert; dasselbe mit einem
  Argument dahinter, das stehen bleibt; ein zweiter Schalter mit eigenem Wert im selben Argument). Am Stand
  davor rot: der Wert stand im Klartext da.
- N52 b: **kein Test.** Dass das Beenden scheitert, lässt sich ohne einen eigenen Hebel im Code nicht
  herbeiführen; die Änderung ist ein Fang um den einen Aufruf. `GitChildTests` und `ProjectGitAnswerTests`
  laufen unverändert grün.

## Nachtrag vom 2026-12-15 – ein Projekt sagt, dass `git` zuletzt nicht geantwortet hat (N53, abgenommen am 2026-12-15)

Anlass ist Plan 0006, Punkt 51 (aus Punkt 29). Seit N49 gilt der letzte bekannte Git-Stand weiter, solange
`git` nicht antwortet – ohne Grenze, und ohne dass ein Client es erfährt: nur das Protokoll des Dienstes
nennt es. Ein Projekt zeigt dann „Zweig main", auch wenn dieser Stand Stunden alt ist; und ein Projekt,
dessen Stand noch nie gelesen werden konnte, zeigt „kein Git-Repo" (N49 d). Der Nutzer hat am 2026-12-15
entschieden: das Projekt bekommt ein Feld „ohne Antwort", ja oder nein, und die Oberfläche zeigt daran
einen Hinweis. Den Nachtrag hat er am selben Tag abgenommen und für den Hinweis die zweite von zwei
gezeigten Formen gewählt (eine eigene Zeile, N53 g); danach wurde gebaut.

```jsonc
// Project, ergänzt
{
  "git": { "branch": "main", "head": "2ee09f6", "dirty": true },   // wie bisher: der zuletzt gelesene Stand
  "gitUnanswered": true                    // neu. true: das letzte Lesen des Git-Stands blieb ohne Antwort
}
```

| Nr. | Betrifft | Was gilt |
|---|---|---|
| N53 a | Datentyp `Project` | **`gitUnanswered` ist `true`, wenn das letzte Lesen des Git-Stands ohne Antwort blieb** – in genau den Fällen, in denen nach N49 a, N49 b und N50 c der letzte bekannte Stand weitergilt (die Frist lief ab, ein Kind hielt die Ausgabe offen, `git status` scheiterte). `git` am Projekt ist dann der zuletzt gelesene Stand, oder `null`, wenn es noch keinen gab (N49 d). |
| N53 b | Datentyp `Project` | **Sonst ist es `false`:** nach jedem Lesen, das geantwortet hat – auch mit „kein Arbeitsbaum" oder weil `git` fehlt (N49 c) –, solange noch nie gelesen wurde, und wenn der Ordner fehlt (dann wird `git` nicht gefragt). |
| N53 c | – | **Wie alt der Stand ist, sagt das Feld nicht.** Es ist ja oder nein, wie entschieden; eine Zeitangabe gibt es nicht. |
| N53 d | Mitteilungen, N49 e | **`project.changed` geht hinaus, wenn das Feld wechselt** – in beide Richtungen, und auch dann, wenn `git` am Projekt gleich blieb. Einmal je Wechsel, nicht bei jedem weiteren Versuch ohne Antwort. |
| N53 e | Vertrag 0002, Fassung | **`protocol` bleibt `2`.** Das Feld kommt dazu und ändert nichts Bestehendes: ein älterer Client überliest es, und ein neuerer Client liest ein fehlendes Feld eines älteren Dienstes als `false`. |
| N53 f | Befehlszeile | **`tirnanog project ls` hängt in der Spalte ZWEIG ein Fragezeichen an:** `main ?`, `main * ?`, und nur `?`, wenn es noch keinen Stand gab (statt des Strichs für „kein Repo"). |
| N53 g | Oberfläche, Ansicht „Projekte" | **Die Ansicht zeigt einen Hinweis** in der Zeile des Projekts in der Liste und im Kopf seiner Seite; die Sprachausgabe nennt ihn mit. Gewählt ist die eigene Zeile: im Kopf steht unter den Marken, mit einem Warnzeichen davor, „git antwortet gerade nicht. Gezeigt wird der zuletzt gelesene Stand." (ohne je gelesenen Stand: „… Der Git-Stand ist noch nicht gelesen."); in der Liste steht das Warnzeichen vor der Zeile zum Git-Stand, und sie endet auf „· zuletzt gelesen". Der Wortlaut sagt, was der Hub weiß – nicht „veraltet", denn ob sich etwas geändert hat, weiß er nicht. Fehlt der Ordner, steht kein Hinweis. |
| N53 h | Oberfläche | **Gab es noch keinen Stand, heißt es nicht mehr „kein Git-Repo"**, sondern „Git-Stand unbekannt"; und wo ein Worktree nicht wählbar ist, nennt der Hinweis `git`, das nicht antwortet, statt eines fehlenden Repos. Wählbar wird dadurch nichts: ohne Stand gibt es weiter keine Worktrees (wie bisher bei `git: null`). |

Was bleibt:

- **Die Liste der Worktrees sagt es nicht.** `Worktree` hat kein solches Feld; dort gilt N50 (im Zweifel
  „ungesichert"). Der Hinweis steht am Projekt.
- **Ohne verbundenen Client liest der Dienst nicht im Takt** (N49 e). Das Feld sagt, wie das letzte Lesen
  ausging – nicht, dass eben gelesen wurde.
- **Ein Stand, der gelesen wurde und seither alt ist, trägt keinen Hinweis:** antwortet `git`, gilt der
  Stand als gelesen, bis zum nächsten Takt.
- **Die Tabelle der Worktrees lädt nicht neu, nur weil das Feld wechselt:** solange `git` schweigt, bleibt
  die zuletzt geladene stehen (Plan 0006, Punkt 54). Wer ein Projekt erst auswählte, während `git` gar nicht
  antwortete, las unter „Worktrees" „Kein Git-Repo, oder git fehlt"; das regelt seit dem 2026-12-15 der
  Nachtrag N54 unten.

Nachweis:

- **Dienst** (`ProjectGitAnswerTests`, mit einem Skript an der Stelle von `git`): das Feld nach einem Lesen
  ohne Antwort, mit und ohne letzten Stand; nach der nächsten Antwort; nach „kein Repo"; bei fehlendem
  Ordner; die Mitteilung einmal je Wechsel und nicht je Versuch; der Name `gitUnanswered` auf der Leitung
  und ein Projekt ohne das Feld.
- **Befehlszeile** (`ProjectCommandTests`): `project ls` gegen einen Dienst, dessen `git` an `status`
  scheitert – `main * ?` und `?` –, und die Spalte für ein Projekt mit und ohne das Feld.
- **Ansicht** (`ProjectBoardTests`): die Zeile der Liste, der Hinweis, die Zeile zu den Worktrees und was
  die Sprachausgabe für eine Zeile nennt.
- Mit `ProjectReadOnceTests` vier Klassen, 67 Tests, 0 rot; am Stand vor dem Bau waren 5 der neuen und
  ergänzten Tests rot. Gegenprobe mit 21 Veränderungen an Dienst, Datentyp, Befehlszeile und Ansicht: jede
  macht 1 bis 7 Tests rot.
- **Am laufenden Fenster** gegen einen Probe-Dienst (eigener Datenordner, eigene Pipe; vor dem wirklichen
  `git` stand ein Programm, das `status` scheitern ließ): ein Projekt mit zuletzt gelesenem Stand und eines
  ohne zeigten Warnzeichen, Zeile und Hinweis wie in N53 g und h, bei 1280 und bei 940 Pixeln Breite;
  `project ls` zeigte `main * ?` und `?`; nachdem `git` wieder antwortete, war beides weg. Was UI Automation
  für die Zeilen nennt, enthält „git antwortet nicht".

Nach dem Review vor dem Push kam eine zweite Probe dazu, mit einem `git`, das auf keinen Aufruf antwortet:
am gezeigten Projekt stehen Hinweis und zuletzt geladene Tabelle der Worktrees nebeneinander (Plan 0006,
Punkt 54).

Nicht geprüft: ein wirkliches Vorleseprogramm; die ausgelieferte Fassung in `dist\`.
Bei 940 Pixeln Breite schneidet die Liste das Ende der Zeile ab („· zu…"); das Warnzeichen davor bleibt.

## Nachtrag vom 2026-12-15 – ein Worktree-Befehl sagt, wenn `git` ihm nicht geantwortet hat (N54, abgenommen am 2026-12-15)

Anlass sind Plan 0006, Punkte 55 und 59 (aus dem Review vor dem vierten Push). Vor jedem Worktree-Befehl
fragt der Dienst `git`, ob der Ordner ein Arbeitsbaum ist. Lief dabei die Frist ab, sagte er dasselbe wie
bei einem Nein: `-32008`, „Kein Git-Repo, oder git fehlt". Die Ansicht „Projekte" zeigte das unter
„Worktrees" – seit N53 neben dem Hinweis, der es besser weiß –, und sie konnte nicht wissen, wann sich ein
neuer Versuch lohnt.

| Nr. | Betrifft | Was gilt |
|---|---|---|
| N54 a | Fehlercodes | **Ein neuer Code `-32020`: `git` hat nicht geantwortet.** Die Meldung nennt den Ordner („git antwortet nicht: <Ordner>"). `-32008` heißt wieder nur, was es sagt: `git` hat geantwortet, und der Ordner ist kein Arbeitsbaum – oder `git` fehlt. |
| N54 b | `worktree.list`, `worktree.create`, `worktree.remove`, `session.create` mit `worktree` | **`-32020` kommt, wenn eine der beiden Fragen vor dem Befehl ohne Antwort bleibt:** die Frage nach dem Arbeitsbaum oder die Liste der Worktrees. Geändert hat der Befehl dann nichts: kein Worktree ist angelegt oder entfernt, keine Sitzung entstanden. |
| N54 c | N53 a, Datentyp `Project` | **Ein solcher Befehl zählt als Lesen ohne Antwort.** Das Projekt bekommt `gitUnanswered: true` – mitgeteilt mit `project.changed`; in welcher Reihenfolge Mitteilung und Fehler beim Client ankommen, ist nicht zugesichert (geändert am 2026-12-15, abgenommen) –, und der Dienst liest den Stand mit dem nächsten Takt neu, nicht erst nach 30 Sekunden. Antwortet `git` dann, wechselt das Feld zurück und wird wieder mitgeteilt (N53 d). So folgt auf jedes `-32020` eine Mitteilung, sobald `git` wieder antwortet. |
| N54 d | N49, Protokoll des Dienstes | **Am Git-Stand des Projekts ändert der Befehl nichts** (N49 gilt: der letzte bekannte bleibt). Das Protokoll nennt das Schweigen wie bisher einmal, nicht je Befehl. |
| N54 e | Vertrag 0002, Fassung | **`protocol` bleibt `2`.** Ein älterer Client kennt den Code nicht und zeigt die Meldung des Dienstes; die stimmt dann schon. |
| N54 f | Oberfläche, Ansicht „Projekte" | **Unter „Worktrees" steht bei `-32020`: „git antwortet gerade nicht. Die Worktrees lassen sich im Augenblick nicht lesen."** – nicht mehr „Kein Git-Repo". War schon eine Tabelle geladen, bleibt sie stehen, und es steht nichts darunter: der Hinweis im Kopf (N53 g) sagt es. |
| N54 g | Oberfläche | **Nach einem Laden, das mit `-32020` endete, lädt die Ansicht genau dann neu, wenn das Projekt `gitUnanswered: false` meldet** – auch wenn die Mitteilung kam, während ein Laden noch lief, und auch bei sonst gleichem Stand. Solange `git` schweigt, fragt sie nicht von sich aus wieder. Nach jedem anderen Fehler bleibt es beim nächsten Anlass (Plan 0006, Punkt 58). |
| N54 h | Befehlszeile, Start einer Sitzung im Worktree | **`tirnanog new --project … --worktree` und die Oberfläche zeigen beim Start einer Sitzung im Worktree die Meldung des Dienstes**, also „git antwortet nicht: <Ordner>" statt „Kein Git-Repo, oder git fehlt". Der Exitcode der Befehlszeile bleibt der für einen gescheiterten Befehl. |

Was bleibt:

- **Der Befehl wartet weiter bis zur Frist** (zehn Sekunden je Frage), bevor `-32020` kommt; auch dann,
  wenn das Projekt schon `gitUnanswered: true` trägt. Der Dienst fragt jedes Mal: nur so erfährt er, dass
  `git` wieder antwortet.
- **Ein `git`-Befehl, der selbst ändert und nicht antwortet** (`worktree add`, `worktree remove`), bleibt
  `-32009` mit der Meldung dazu; ob er etwas geändert hat, weiß der Dienst dann nicht. Das regelt dieser
  Nachtrag nicht.
- **`worktree.remove` und die Frage nach ungesicherten Änderungen:** bleibt sie ohne Antwort, gilt N50 (im
  Zweifel „ungesichert", entfernt wird nicht) – ohne `-32020` und ohne das Feld.
- **Kein Hinweis auf das Alter** der stehengebliebenen Tabelle (wie N53 c).

Gebaut am 2026-12-15 (Plan 0006, Punkte 55 und 59). Dazu gehört, was die Tabelle oben nicht eigens nennt:

- **„Während ein Laden noch lief" (N54 g) heißt:** endet ein Laden mit `-32020`, und sagt das Projekt zu
  diesem Zeitpunkt „antwortet", dann ist die Mitteilung schon gekommen, und die Ansicht lädt gleich noch
  einmal. Sagt es „ohne Antwort", wartet sie auf die Mitteilung. Jeder Versuch dauert beim Dienst so lange
  wie die Frist von `git`; ein `git`, das dem Lesen des Standes antwortet und der Liste der Worktrees nie,
  wird so alle paar Sekunden wieder gefragt (Plan 0006, Punkt 60). Verdeckt lädt die Ansicht nicht nach;
  sie holt es beim nächsten Blick auf das Projekt nach, sobald es sagt, `git` antworte (Punkt 64).
- **Die Reihenfolge von Mitteilung und Fehler sichert der Dienst nicht zu** (N54 c, so gefasst am
  2026-12-15): Mitteilungen laufen über eine Warteschlange, die Fehlerantwort wird direkt geschrieben. Die
  erste Fassung sagte „bevor der Fehler zurückkommt"; der Test dazu wurde im Prüflauf unter Windows einmal
  rot (Plan 0006, Punkt 63). In einem sehr engen Zeitfenster kann die Mitteilung ganz ausbleiben; das ist
  offen (Punkt 62). Die Ansicht hält beides aus.
- **Wer das Projekt neu wählt, lädt neu**, auch solange `git` schweigt: das fragt der Nutzer, nicht die
  Ansicht von sich aus. Dasselbe gilt nach einer neuen Verbindung zum Dienst.
- **Eine Meldung unter „Worktrees" bleibt stehen, bis ein Laden gelingt** oder ein anderes Projekt gewählt
  wird – auch die zu einem anderen Fehler. Vorher verschwand sie mit dem nächsten Neuzeichnen.
- **Die Entscheidung „neu laden oder nicht" liegt im Modell der Ansicht** (`WorktreeLoad`), nicht mehr im
  Fenster: dort erreichen Tests sie.

Nachweis: `WorktreeUnansweredTests` über den Dienst mit einem Skript an der Stelle von `git` (`-32020` mit
der Meldung für jeden der vier Befehle und je Frage, und dabei nichts angelegt, nichts entfernt, keine
Sitzung; `-32008` unverändert bei „kein Repo", bei einer Liste, die mit einem Fehler endet, und bei
fehlendem `git`; die Mitteilung mit dem Feld kommt, und der Git-Stand
bleibt; der nächste Takt liest neu, ohne dass die Uhr des Dienstes weitergeht; zwei Befehle in einem
Schweigen sind eine Zeile im Protokoll und eine Mitteilung), ein Test in `ProjectCommandTests` für
`tirnanog new … --worktree`, und `WorktreeLoadTests` für das Modell der Ansicht – darunter die Reihenfolge
aus Punkt 59. Zusammen 27 neue Tests, nach dem Review vor dem Push 32 (Plan 0006, Punkte 60, 61 und 64,
mit zwei weiteren Gegenproben über sechs und zwei Veränderungen, jede rot gemeldet). Gegenprobe: 33 Veränderungen an Dienst, Fehlercode und Modell, jede
gebaut; jede wird von mindestens einem Test rot gemeldet (eine davon erst in einer zweiten Form, die erste
baute nicht), danach der gute Stand wiederhergestellt und grün. Nach der Gegenprobe fielen noch zwei
unbenutzte Überladungen in `Git` weg, die ein Architekturtest gemeldet hatte; die veränderten Stellen
berührt das nicht.

Am laufenden Fenster gegen einen Probe-Dienst, mit einem `git`, das auf keinen Aufruf antwortet (1280
Pixel breit): am gezeigten Projekt bleibt die geladene Tabelle stehen, und darunter steht nichts; ein
Projekt, das währenddessen gewählt wird, zeigt unter „Worktrees" den neuen Satz statt „Kein Git-Repo";
antwortet `git` wieder, steht die Tabelle da, und der Satz ist weg. Dazu ein kurzer Ausfall: `git`
antwortet drei Sekunden lang nicht, während ein Projekt gewählt wird – der Befehl läuft in seine Frist,
das Projekt bekommt das Feld durch den Befehl, der nächste Takt liest, und die Tabelle steht da.

Nicht geprüft: die Reihenfolge aus Punkt 59 am Fenster (nur im Test des Modells); der Start einer Sitzung
im Worktree aus der Oberfläche bei schweigendem `git` (am Code nachvollzogen: das Fenster zeigt die Meldung
des Dienstes); andere Breiten als 1280 Pixel; die ausgelieferte Fassung in `dist\`.

## Befund zur Bindung je CLI – abgenommen am 2026-12-09

Geprüft am 2026-12-09 an den Hilfetexten und Zeichenketten der installierten Fassungen (Claude Code 2.1.340,
codex-cli 0.175.0, OpenCode 2.2.5, agy 1.5.27, Ollama 0.40.13), an der Dokumentation im Netz und am Quelltext
von Strata. **Es wurde keine CLI mit einem Modell gestartet; an einer laufenden Sitzung ist nichts davon
geprüft.** Der Nutzer hat alle sieben Punkte am 2026-12-09 abgenommen, B7 in der Fassung a); die Tabelle im
Abschnitt „Bindung" oben ist danach geschrieben.

| Nr. | Befund | Folge für den Vertrag |
|---|---|---|
| B1 | Codex spricht nur die Responses-API (`wire_api = "chat"` lehnt 0.175.0 ab). Strata bietet nur Chat Completions und `/v1/messages`. | `SourceInfo.Apis` unterscheidet `anthropic`, `openai-chat` und `openai-responses`; die Art `ollama` entfällt. |
| B2 | **Claude Code** (nur `anthropic`): `--model <modell>` und `--settings <datei im Sitzungsordner>`, Umgebung `ANTHROPIC_BASE_URL` (ohne `/v1`) und der Platzhalter `ANTHROPIC_AUTH_TOKEN`. Fehlt der Platzhalter, bleibt das Abo die Anmeldung, und sein Token ginge im Kopf der Anfrage an den lokalen Endpunkt. | Regel 21 bekommt eine Reihenfolge: erst die Schlüsselvariablen entfernen, dann setzt der Adapter seine Platzhalter. Regel 23 (keine Variable auf `…TOKEN` im Profil) gilt weiter für den Nutzer; der Adapter darf genau diesen einen festen Platzhalter setzen, der kein Geheimnis ist. Dazu die Modell-Variablen für Unteragenten (`ANTHROPIC_DEFAULT_*_MODEL`, `CLAUDE_CODE_SUBAGENT_MODEL`), sonst geht eine Claude-Kennung an den lokalen Endpunkt. |
| B3 | **Claude Code**, Vorbehalt: in den Einstellungen dieses Nutzers steht eine Liste erlaubter Modelle. Laut Dokumentation ersetzt Claude Code ein Modell außerhalb der Liste beim Start durch das Standardmodell. Folge wäre ein Fehler am lokalen Endpunkt, keine Kosten. Ob die Datei aus `--settings` die Liste erweitert, ist nicht belegt. | Prüfpunkt für die Abnahme mit einer echten Sitzung (Schritt 20); der Hub ändert die Einstellungen des Nutzers nicht. |
| B4 | **Codex**: mit Ollama an der Standardadresse `--no-daemon --oss --local-provider ollama -m <modell>`, sonst ein eigener Anbieter über `-c model_providers.…` mit `base_url` und `wire_api="responses"`. `--oss` lädt ein Modell nach, das der Quelle fehlt. `-c` steht im Hilfetext als veraltet. | Ein Profil ist nur startbar, wenn die Quelle das Modell in ihrer Liste führt (kein stilles Nachladen). `base_url` wird immer mitgegeben, weil der Anbieter sonst auf die Adresse von OpenAI zurückfällt. |
| B5 | **OpenCode**: nur mit `--standalone`; die Konfiguration kommt über die Umgebung (`OPENCODE_CONFIG_CONTENT`) mit einem eigenen Anbieter und `enabled_providers`, damit die Sitzung nicht auf einen bezahlten Anbieter wechseln kann. Ohne `--standalone` griffe nichts, und die Sitzung liefe still mit der Konfiguration des Nutzers. | Der Weg über eine Datei im Sitzungsordner entfällt (eine `opencode.json` im Projekt würde sie überstimmen). Offen: ob die Signale aus Stufe B im Standalone-Betrieb gleich bleiben. |
| B6 | **AGY** kann nur Endpunkte mit der Gemini-API. Keine der drei Quellen bietet sie. | `Bind` liefert für AGY nichts; ein solches Profil ist nicht startbar, mit Grund. |
| B7 | **Strata** transportiert heute keine Werkzeugaufrufe (nur Text) und hat kein `/v1/responses`. Eine Agent-CLI könnte damit reden, aber nicht arbeiten. | **Entschieden: a)** Profile mit Strata sind startbar und tragen den Hinweis „ohne Werkzeugaufrufe" (`toolCalls: false` an der Quelle). Verworfen: b) nicht startbar, bis Strata Werkzeugaufrufe kann. Für Codex gilt in beiden Fällen „nicht startbar". Betrifft die Abnahme in Schritt 20 („Claude Code mit Strata"). |

Außerdem für die Abnahme wichtig: Ollama führt auf diesem Rechner derzeit nur Modelle im Netz (`:cloud`).
Eine Sitzung darüber wäre nach E4 `remote`; für eine Probe mit `local` braucht es ein lokal geladenes Modell.
Ein `llama-server` mit `/v1/messages` und `/v1/responses` ist an der hier gebauten Fassung nicht geprüft.

## Offene Punkte

**Entschieden mit der Abnahme am 2026-12-09: in allen fünf Punkten gilt a).** Die Fassung b) ist jeweils
verworfen und steht nur noch zum Nachlesen da. Damit gilt: Worktrees liegen neben dem Projekt, der Hub
stoppt nur selbst gestartete Quellen, diese laufen über das Ende des Dienstes hinaus weiter, Modelle im
Netz sind erlaubt und als `remote` gekennzeichnet, und ein Abo-Profil darf ein Modell nennen.

- **E1 – Wo liegen Worktrees?**
  a) Neben dem Projekt: `<Projektordner>.worktrees\<name>`, also etwa
     `X:\Code\TirNaNog.worktrees\profile-pflege`. Gleiches Laufwerk wie das Projekt, nichts im
     Repo selbst, je Projekt änderbar (`worktreeRoot`).
  b) Im Datenordner: `%LOCALAPPDATA%\TirNaNog\worktrees\<projekt>\<name>`. Alles an einem Ort, aber auf
     `C:` und mit langen Pfaden; Builds landen auf dem Systemlaufwerk.
- **E2 – Welche Quellen darf der Hub stoppen?**
  a) Nur die, die er selbst gestartet hat. Ein Ollama, das mit Windows gestartet ist, zeigt er als laufend,
     und „Stoppen" ist mit Grund gesperrt.
  b) Jede Quelle, die er kennt. Bequemer, aber er beendet dann Prozesse, die er nicht gestartet hat und die
     vielleicht ein anderes Programm gerade benutzt.
- **E3 – Was passiert mit vom Hub gestarteten Quellen, wenn der Dienst endet?**
  a) Sie laufen weiter. Der Dienst merkt sich Prozesskennung und Startzeit und erkennt sie beim nächsten
     Start als seine wieder. Ein Modell muss nach einem Neustart des Dienstes nicht neu geladen werden.
  b) Sie enden mit dem Dienst, wie die Sitzungen. Einfacher und ohne zurückbleibende Prozesse, aber jedes
     `serve --stop` kostet das Laden des Modells.
- **E4 – Modelle, die eine Quelle ins Netz weiterreicht.** Dein Ollama führt solche (`kimi-k3:cloud`,
  `deepseek-v4-pro:cloud`): sie rechnen bei ollama.com unter deinem Ollama-Konto, nicht auf diesem Rechner.
  Der Hub kann nicht sehen, wie das abgerechnet wird.
  a) Erlauben, mit eigener Kennzeichnung `remote` („über Ollama ins Netz") an Profil und Sitzung.
  b) Ausblenden: Profile gibt es nur für Modelle auf diesem Rechner.
- **E5 – Darf ein Abo-Profil ein Modell nennen?** Etwa „Claude Code (Abo), anderes Modell".
  a) Ja. Das Modell steht im Profil, das du selbst anlegst, und geht über den eigenen Schalter der CLI. Es
     bleibt dein Abo; ob ein bestimmtes Modell beim Anbieter Zusatzkosten auslöst, sieht der Hub nicht.
  b) Nein, wie bisher: Abo-Sitzungen starten immer mit dem Modell, das die CLI selbst wählt; umgestellt
     wird in der Sitzung.

Weiter offen:

1. **Bindung je CLI** – siehe oben; wird vor dem Bau geprüft und nachgetragen. AGY kann danach „nicht
   kombinierbar" heißen.
2. **Quellen mit Zugangsschutz.** `llama-server` und Strata können einen Schlüssel verlangen. Weil der Hub
   keine Zugangsdaten speichert, gehen in Meilenstein 1 nur Quellen ohne Schutz auf diesem Rechner.
3. **Strata und Port 8080.** Die Vorgabe von `tiersrv` ist `127.0.0.1:8080`; dort lauscht auf diesem Rechner
   Docker. Der Endpunkt gehört deshalb zur Quelle und wird nicht geraten.
4. **Kimi, Qwen, GLM** als eigene CLIs (ADR 0004) sind weitere Harness-Adapter nach Vertrag 0003 und nicht
   Teil dieses Vertrags.
