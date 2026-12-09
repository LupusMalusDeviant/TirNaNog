# Vertrag 0004 – Projekte, Worktrees, Profile und Modell-Quellen

Status: **Abgenommen** · 2026-12-09 · E1 bis E5 entschieden, jeweils a)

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
- Keine Zugangsdaten in Profilen oder Quellen.

## Schnittstelle

### Datentypen

```jsonc
// Project
{
  "id": "tirnanog",                        // aus dem Ordnernamen, eindeutig gemacht mit -2, -3, …
  "name": "TirNaNog",
  "path": "X:\\CodingAdventures2\\TirNaNog",
  "exists": true,                          // false: Ordner fehlt (Laufwerk nicht da); Projekt bleibt stehen
  "git": {                                 // null: kein Git-Repo, oder git fehlt
    "branch": "docs/architektur-vertraege",  // null bei losgelöstem HEAD
    "head": "2ee09f6",
    "dirty": true
  },
  "brokkr": { "version": "0.2.0", "vorlage": "dotnet-cli" },   // aus .brokkr/lock.json; sonst null
  "worktreeRoot": null,                    // null: Vorgabe aus E1
  "sessions": 2,                           // laufende Sitzungen in diesem Projekt
  "lastUsedAt": "2026-12-09T10:31:00Z"
}

// Worktree
{
  "path": "X:\\CodingAdventures2\\TirNaNog.worktrees\\profile-pflege",
  "branch": "tnn/profile-pflege",          // null bei losgelöstem HEAD
  "head": "2ee09f6",
  "main": false,                           // true: der Hauptordner des Projekts
  "managed": true,                         // true: vom Hub angelegt
  "dirty": false,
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
  "apis": ["ollama", "openai", "anthropic"],   // was die Quelle spricht; bestimmt, welche CLI sie nutzen kann.
                                           // Je Art fest hinterlegt und mit der Bindung geprüft (offener Punkt 1)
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
    weiterreicht (`remote: true`), `remote` (E4).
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

`LaunchRequest` bekommt dafür `Source` (oder `null`) und `Model`. Geplant ist diese Bindung; **keine Zeile
davon ist an einer laufenden CLI geprüft**, nur die Schalter stehen in den Hilfetexten der installierten
Fassungen:

| CLI | braucht | geplanter Weg |
|---|---|---|
| Claude Code | `anthropic` | Umgebung `ANTHROPIC_BASE_URL` und Platzhalter-Token, Modell über `--model` |
| Codex | `ollama` oder `openai` | `--oss --local-provider ollama -m <modell>`; sonst Anbieter über `-c` |
| OpenCode | `openai` | Anbieter-Eintrag in einer Konfigurationsdatei im Sitzungsordner; vermutlich nur mit `--standalone`, weil der Hintergrunddienst eine gemeinsame Konfiguration hat |
| AGY | offen | `--model` gibt es; ob ein eigener Endpunkt möglich ist, ist nicht bekannt |
| `generic` | – | keine Quelle |

Wie bei Stufe B (Planschritt 10) wird die Bindung je CLI vor dem Bau an der Dokumentation der installierten
Fassung geprüft und hier nachgetragen; das ist eine Vertragsänderung und kommt erneut zur Abnahme.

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
| `-32009` | Worktree: Anlegen oder Entfernen gescheitert (`data.detail`: Meldung von `git`), ungesicherte Änderungen (`data.files`), laufende Sitzung darin, oder nicht vom Hub angelegt |
| `-32010` | Profil ungültig (`data.field`, `data.reason`), eingebaut, oder in Benutzung |
| `-32011` | Quelle unbekannt, ungültig (`data.field`), oder von einem Profil benutzt |
| `-32012` | Quelle lässt sich nicht starten oder stoppen (`data.reason`: kein Programm, Port belegt, nicht vom Hub gestartet) |

- `session.create` mit einem nicht startbaren Profil bleibt `-32003` mit dem Grund aus `reason`.
- Scheitert das Anlegen des Worktrees bei `session.create`, entsteht keine Sitzung. Scheitert danach der
  Start der CLI, bleibt der Worktree stehen (er ist leer und sauber) und wird in der Fehlermeldung genannt.
- Ein `git`-Aufruf, der länger als 10 Sekunden braucht, wird abgebrochen; für die Auskunft gilt dann der
  letzte bekannte Stand, das Anlegen meldet `-32009`.
- Verschwindet ein Projektordner, bleibt das Projekt mit `exists: false` stehen; neue Sitzungen darin
  scheitern mit `-32004`.
- Ändert sich der Endpunkt einer Quelle, sind die Profile, die sie nennen, bis zur nächsten Abfrage nicht
  startbar.
- Pfade mit mehr als 240 Zeichen lehnt `worktree.create` ab, bevor `git` läuft.

## Offene Punkte

**Entschieden mit der Abnahme am 2026-12-09: in allen fünf Punkten gilt a).** Die Fassung b) ist jeweils
verworfen und steht nur noch zum Nachlesen da. Damit gilt: Worktrees liegen neben dem Projekt, der Hub
stoppt nur selbst gestartete Quellen, diese laufen über das Ende des Dienstes hinaus weiter, Modelle im
Netz sind erlaubt und als `remote` gekennzeichnet, und ein Abo-Profil darf ein Modell nennen.

- **E1 – Wo liegen Worktrees?**
  a) Neben dem Projekt: `<Projektordner>.worktrees\<name>`, also etwa
     `X:\CodingAdventures2\TirNaNog.worktrees\profile-pflege`. Gleiches Laufwerk wie das Projekt, nichts im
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
