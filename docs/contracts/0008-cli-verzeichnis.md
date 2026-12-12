# Vertrag 0008 – CLI-Verzeichnis: beschriebene CLIs, ihre Verwaltung und Quellen im Netz

Status: **Abgenommen** · 2026-12-11 · V1 bis V7 entschieden, jeweils a) · die Nachträge N1 bis N5 aus dem
Befund zu Teil B und N58 bis N63 aus dem Befund zu Teil C abgenommen am 2026-12-11 · V8 (die Anzeige)
entschieden am 2026-12-12: Variante A · offen: die Nachträge N6 bis N57 aus dem Bau der Schritte 1 bis 4
und 7 bis 10, N64 bis N72 aus dem Bau von Schritt 14, N73 bis N84 aus dem Bau von Schritt 17, N85 bis
N91 aus dem Bau von Schritt 19, N92 und N93 bis N95 aus dem Review vor dem ersten Push (zur Abnahme, unten)

Der Nutzer will jede Coding-CLI frei führen können: weitere CLIs über den Hub installieren, deaktivieren,
aktualisieren und löschen, und sie mit beliebigen Modell-Quellen verbinden (genannt: Ollama, Open WebUI,
Mammouth). Dieser Vertrag legt fest, wie das geht, ohne die Vorgabe des Projekts zu verletzen: Tír na nÓg
tippt, es ruft nicht auf. Der Nutzer hat ihn am 2026-12-11 abgenommen, mit den Änderungen an den Verträgen
0001 bis 0006 und den Entscheidungen V1 bis V7 (unten). Die Schritte stehen in Plan 0003.

## Zweck

Heute ist der Hub auf vier CLIs und drei Arten von Quellen festgelegt. Jede weitere braucht neuen Code im
Hub. Dieser Vertrag macht daraus drei Dinge, die der Nutzer selbst ändern kann:

- **Teil A – Beschriebene CLIs.** Eine CLI ohne eigenen Adapter wird durch eine Beschreibung aufgenommen:
  eine kleine Datei, die sagt, wie sie heißt, wie man sie startet und fortsetzt, wie sie auf eine Quelle
  zeigt und woraus sie Skills liest.
- **Teil B – Verwaltung.** Jede CLI, auch die vier eingebauten, lässt sich über den Hub installieren,
  aktualisieren, entfernen, abschalten und wieder anschalten.
- **Teil C – Quellen im Netz.** Eine neue Art von Quelle für jeden Endpunkt, der eine der drei bekannten
  Sprachen spricht, auch auf einem anderen Rechner und auch mit Schlüssel.

Aufgerufen wird das von der Oberfläche und der Befehlszeile über das Dienst-Protokoll (Vertrag 0002).

**Ausdrücklich nicht Teil davon:**

- Der Hub lädt nichts herunter und führt keinen Installer selbst aus. Er startet den Befehl eines
  Paketverwalters, den der Nutzer gesehen und freigegeben hat, sichtbar in einem Terminal.
- Keine Installation und kein Update von selbst: kein Zeitgeber, kein Nachziehen beim Start.
- Keine Prüfung von Paketen. Der Hub bürgt für keine CLI; er zeigt Paketname, Weg und Herkunft.
- Kein Festhalten einer Fassung und kein Zurückrollen.
- Kein Zustand aus Signalen für beschriebene CLIs. Genaues „wartet auf dich", Verbrauch und die Statuszeile
  brauchen weiter einen Adapter im Code (Vertrag 0003). Eine Beschreibung ersetzt ihn nicht.
- Der Hub ruft weiterhin kein Modell auf und fragt keine Quelle im Netz, auch nicht nach ihrer Modell-Liste.
- Der Hub speichert weiterhin keine Zugangsdaten. Von einem Schlüssel kennt er höchstens den **Namen** der
  Umgebungsvariable, in der er steht.
- Anmelden bei einer CLI oder einem Dienst macht der Nutzer im Terminal der CLI.
- Open WebUI als Programm (installieren, starten) ist nicht gemeint. Es kommt nur als Quelle vor: seine
  Adresse wird eingetragen wie jede andere.

## Befund: was es heute gibt

Gelesen am 2026-12-11 im Code und auf diesem Rechner; ausgeführt wurden nur `--version` der Programme und
die Suche im `PATH`. Nichts wurde installiert oder geändert.

**Im Code**

- Alles, was der Dienst über eine CLI weiß, steht hinter einer Schnittstelle (`IHarnessAdapter`). Die vier
  Adapter leiten von einer gemeinsamen Klasse ab (`CliAdapter`), die finden, interaktiv starten und den
  Abo-Schutz anwenden kann. Die Liste der Adapter ist fest (`AdapterCatalog.Create`).
- Vertrag 0003 sagt: „Der Adapter `generic` startet jedes Programm, das der Nutzer als Profil einträgt."
  Gebaut ist `generic` als PowerShell; ein Profil kann kein Programm nennen. Teil A löst das ein.
- Quellen sind auf diesen Rechner beschränkt (Vertrag 0004, Regel 12) und auf die Arten `ollama`,
  `llama-server` und `strata`. Quellen mit Zugangsschutz sind dort offener Punkt 2.
- Die Abrechnung eines Profils kennt `subscription`, `local` und `remote`.

**Auf diesem Rechner**

| Programm | Gefunden unter | Daraus lesbarer Weg |
|---|---|---|
| Claude Code 2.1.341 | `~\.local\bin` | keiner (eigener Installer; in demselben Ordner liegt auch `uv`) |
| Codex 0.177.1 | Ordner der globalen `npm`-Pakete | `npm` |
| OpenCode 2.2.5 | Ordner der globalen `npm`-Pakete | `npm` |
| AGY 1.5.28 | eigener Ordner unter `%LOCALAPPDATA%` | keiner |

Paketverwalter: `winget` 1.30.320, `npm` 11.12.1 und `uv` 0.11.16 sind da; `pnpm`, `bun`, `scoop` und `pipx`
nicht. Von zehn weiteren Coding-CLIs, nach denen gesucht wurde, ist keine installiert.

**Zu den genannten Diensten** (aus deren Dokumentation im Netz, am 2026-12-11 über eine Suche gelesen; an
keinem laufenden Dienst geprüft):

- **Mammouth** bietet eine OpenAI-kompatible Adresse für Chat Completions (`https://api.mammouth.ai/v1`), mit
  Schlüssel. Das Abo enthält ein monatliches Guthaben für diese Adresse; die genannten Beträge sind nicht
  nachgeprüft. Darüber hinaus wird nach Verbrauch gezahlt. Das ist **kein Abo im Sinn von ADR 0001**.
- **Open WebUI** ist eine Weboberfläche. Sie bietet daneben eine eigene OpenAI-kompatible Adresse unter
  `/api` (etwa `/api/chat/completions`), mit eigenem Schlüssel; die Dokumentation nennt auch eine
  Anthropic-kompatible.
- **Ollama** ist schon eine Quelle (Vertrag 0004).

## Schnittstelle

### Teil A – Beschriebene CLIs

Eine Beschreibung ist eine JSON-Datei. Das Beispiel ist erfunden:

```jsonc
{
  "schema": 1,
  "id": "beispiel",                       // Kleinbuchstaben, Ziffern, Bindestrich; 1 bis 24 Zeichen
  "name": "Beispiel-CLI",                 // 1 bis 40 Zeichen, eine Zeile
  "homepage": "https://beispiel.example/cli",   // https; oder null
  "program": "beispiel",                  // Name, wie die Shell ihn fände, oder voller Pfad
  "version": { "arguments": ["--version"] },
  "launch": { "arguments": [] },          // interaktiver Start
  "resume": { "arguments": ["--continue"] },   // setzt die letzte Unterhaltung im Ordner fort; oder null
  "model": { "arguments": ["--model", "{model}"] },   // eigener Schalter für ein Modell; oder null
  "source": {                             // wie die CLI auf eine Quelle zeigt; null: gar nicht
    "api": "openai-chat",                 // anthropic | openai-chat | openai-responses
    "arguments": ["--model", "{model}"],
    "environment": { "OPENAI_BASE_URL": "{base}", "OPENAI_API_KEY": "{key}" }
  },
  "keyVariables": ["BEISPIEL_API_KEY"],   // weitere Schlüsselvariablen, die diese CLI liest
  "skills": ["~/.agents/skills"],         // woraus sie Skills des Nutzers liest; sonst leer
  "install": [ { "way": "npm", "package": "@beispiel/cli" } ],   // Wege aus Teil B; sonst leer
  "update": { "arguments": ["update"] },  // eigener Befehl der CLI zum Aktualisieren; oder null
  "uninstall": null                       // eigener Befehl der CLI zum Entfernen; oder null
}
```

Platzhalter, nur in `model`, `source.arguments` und den Werten von `source.environment`:

| Platzhalter | Wert |
|---|---|
| `{model}` | das Modell des Profils |
| `{endpoint}` | die Adresse der Quelle ohne Pfad, etwa `http://127.0.0.1:11434` |
| `{base}` | Adresse und Grundpfad, etwa `https://api.mammouth.ai/v1` |
| `{key}` | der Schlüssel der Quelle nach V7; hat die Quelle keinen, der Platzhalter `tirnanog` |

Regeln:

1. **Eingebaute bleiben eingebaut.** Die Kennungen `claude`, `codex`, `opencode`, `agy` und `generic` kann
   keine Beschreibung tragen. Ihre Adapter bleiben Code; eine Beschreibung überschreibt sie nicht.
2. **Woher Beschreibungen kommen** (V1): aus dem Katalog, der neben dem Programm liegt (`clis\<id>.json`),
   und aus dem, was der Nutzer aufnimmt (`harness.describe`). Der Dienst liest keinen Ordner auf Verdacht:
   eine eigene Beschreibung gilt erst, wenn der Nutzer sie aufgenommen hat, und liegt dann in der Ablage des
   Dienstes. Trägt eine eigene die Kennung eines Katalogeintrags, gilt die eigene.
3. **Prüfung beim Aufnehmen und beim Laden.** Ungültig ist eine Beschreibung, wenn
   - `schema` nicht `1` ist, die Datei größer als 64 KiB oder kein JSON ist,
   - `id`, `name` oder `program` nicht zur Form passen (`program`: ein Name aus Buchstaben, Ziffern, `.`, `_`
     und `-`, oder ein voller Pfad; nie mit Argumenten),
   - eine der Argumentlisten einen Headless-Schalter, einen Headless-Unterbefehl oder einen Schalter enthält,
     der die Zustimmung des Nutzers überspringt (dieselben Listen wie für Profile, Vertrag 0004, Regel 22),
   - ein unbekannter Platzhalter vorkommt oder ein Platzhalter an einer anderen Stelle steht,
   - `source.environment` einer Variable, deren Name auf `KEY`, `TOKEN`, `SECRET`, `PASSWORD` oder `PASSWD`
     endet, etwas anderes gibt als genau `{key}`. In einer Beschreibung steht nie ein Schlüssel.

   Eine ungültige Beschreibung steht in der Liste mit ihrem Grund (`problem`) und wird nicht benutzt:
   nichts daraus wird gestartet. Unbekannte Felder werden ignoriert.
4. **Was eine beschriebene CLI kann:**

   | Fähigkeit | Beschriebene CLI |
   |---|---|
   | Zustand | nur aus Ausgabe und Prozess wie `generic`: `working`, `idle`, am Ende `exited` oder `failed`; nie `blocked` oder `done` |
   | Fortsetzen | wenn `resume` gesetzt ist. Der Hub kennt die Unterhaltung nicht; welche fortgesetzt wird, bestimmt die CLI. Laufen zwei Sitzungen im selben Ordner, kann es die falsche sein; die Oberfläche sagt das. |
   | Quelle | wenn `source` gesetzt ist und die Quelle `source.api` spricht |
   | Modell ohne Quelle | wenn `model` gesetzt ist |
   | Skills | Ziel des Abgleichs, wenn einer der Ordner in `skills` das Ziel des Abgleichs ist (Vertrag 0006) |
   | MCP | `unsupported`; der Abgleich fasst sie nicht an |
   | Verbrauch | keiner; im Kopf gibt es kein Feld |
   | Gates | wie bei jeder Sitzung (Vertrag 0007): die Meldung kommt von Brokkr, nicht von der CLI |

5. **Abo-Schutz gilt unverändert.** Der Start ist interaktiv, die Schlüsselvariablen fallen aus der
   Umgebung (Vertrag 0004, Regel 21), dazu die in `keyVariables` genannten. Gesetzt wird eine davon nur beim
   Binden an eine Quelle.
6. **Abrechnung.** Ein Profil einer beschriebenen CLI ohne Quelle bekommt `billing: "unknown"`, angezeigt
   als „eigene Anmeldung". Der Hub kann nicht sehen, ob die CLI ein Abo benutzt oder einen Schlüssel, den
   sie selbst gespeichert hat. `subscription` heißen nur die vier eingebauten, deren Anmeldung belegt ist.
   Seit N92 (2026-12-12): nur drei davon – Claude Code, Codex, AGY. OpenCode gehört zu keinem Anbieter und
   bekommt ohne Quelle ebenfalls `unknown`.
7. **Fassung.** `Detect` sucht `program` und führt, wenn es da ist, `program` mit `version.arguments` aus;
   aus der Ausgabe gilt die erste Folge der Form `Zahl.Zahl[.Zahl]`. Eine geprüfte Hauptfassung gibt es
   für beschriebene CLIs nicht.

### Teil B – Verwaltung

```jsonc
// Harness (erweitert Vertrag 0002; die bisherigen Felder bleiben)
{
  "id": "beispiel", "name": "Beispiel-CLI",
  "origin": "own",                        // builtin: Adapter im Code | catalog | own
  "enabled": true,                        // false: abgeschaltet (Regel 14)
  "installed": false, "version": null, "path": null,
  "capabilities": { "signals": false, "resume": true, "usage": false, "skills": true, "mcp": false },
  "way": null,                            // Weg, auf dem sie installiert ist; null: unbekannt (Regel 10)
  "ways": [                               // Wege, die Beschreibung oder Adapter nennen
    { "way": "npm", "package": "@beispiel/cli", "available": true, "problem": null }
  ],
  "latest": null,                         // neueste Fassung laut Paketverwalter; nur nach harness.check
  "latestCheckedAt": null,
  "homepage": "https://beispiel.example/cli",
  "problem": null                         // z. B. warum die Beschreibung ungültig ist
}

// MaintenancePlan
{
  "harnessId": "beispiel",
  "action": "install",                    // install | update | remove
  "way": "npm",
  "command": ["npm", "install", "--global", "@beispiel/cli"],   // null: der Hub führt nichts aus
  "blocked": null,                        // Grund, warum nichts ausgeführt wird
  "manual": null,                         // was der Nutzer selbst tun muss, z. B. die Seite mit der Anleitung
  "sessions": [],                         // laufende Sitzungen dieser CLI
  "stays": ["Einstellungen und Anmeldung der CLI"]   // was die Aktion nicht anfasst
}
```

`Session` bekommt ein Feld `maintenance`: `null`, oder `{ "harnessId", "action", "way" }` für eine Sitzung,
in der ein Verwaltungsbefehl läuft.

**Wege.** Der Hub kennt eine feste Liste von Wegen, und je Weg ein festes Muster. Aus der Beschreibung
kommt nur der Paketname (V2):

| Weg | Installieren | Aktualisieren | Entfernen | Neueste Fassung (nur `harness.check`) |
|---|---|---|---|---|
| `npm` | `npm install --global <paket>` | `npm install --global <paket>@latest` | `npm uninstall --global <paket>` | `npm view <paket> version` |
| `winget` | `winget install --id <paket> --exact --source winget` | `winget upgrade --id <paket> --exact --source winget` | `winget uninstall --id <paket> --exact` | vor dem Bau zu belegen |
| `eigen` | – | `<programm> <update.arguments>` | `<programm> <uninstall.arguments>`, wenn genannt | – |

Ob `uv` als vierter Weg dazukommt, ist V3. Die Muster sind vor dem Bau an den Hilfetexten der
installierten Fassungen zu belegen (siehe „Nicht nachgewiesen"); verbindlich ist, **dass** es je Weg genau
ein Muster gibt und keine Beschreibung es ändert.

Form des Paketnamens: `npm` – ein Name mit oder ohne Bereich (`@bereich/name`), ohne Fassung, Adresse oder
Pfad; `winget` – eine Kennung aus Buchstaben, Ziffern, `.`, `+`, `_` und `-`. Alles andere macht den Weg
ungültig (`problem`).

Regeln:

8. **Zeigen, freigeben, ausführen.** `harness.plan` baut den Plan und führt nichts aus. `harness.run`
   bekommt die Befehlszeile, die der Plan gezeigt hat; baut der Dienst in dem Moment eine andere, lehnt er
   ab (Plan veraltet). Die Freigabe ist der Aufruf `harness.run` für genau eine CLI und eine Aktion.
9. **Der Befehl läuft als sichtbare Sitzung.** Der Dienst startet ihn im Pseudo-Terminal wie jede Sitzung,
   im Benutzerordner, mit der Umgebung des Dienstes ohne die Schlüsselvariablen. Der Nutzer sieht die
   Ausgabe und beantwortet Rückfragen selbst (Lizenz, Quellenvereinbarung, Benutzerkontensteuerung). Der Hub
   hängt keinen Schalter an, der Rückfragen überspringt, und tippt nichts in diese Sitzung. Sie hat kein
   Profil, lässt sich nicht fortsetzen und steht mit Aktion und CLI im Titel in der Liste.
10. **Der Weg einer installierten CLI.** Bekannt ist er, wenn der Hub sie selbst installiert hat oder wenn
    der Fundort ihn eindeutig zeigt (das Programm liegt im Ordner der globalen `npm`-Pakete). Sonst ist er
    unbekannt: der Hub rät nicht. Der Nutzer kann ihn einmal nennen (`harness.setWay`); bis dahin bietet der
    Hub nur den eigenen Befehl der CLI an (`eigen`), wenn es einen gibt, und sonst die Seite der CLI.
11. **Gibt es keinen Weg, führt der Hub nichts aus.** Eine CLI, die sich nur über ein Skript von ihrer
    Seite installieren lässt, bekommt im Plan `manual` mit der Adresse ihrer Seite. Der Nutzer installiert
    selbst; danach erkennt der Hub sie.
12. **Nicht bei laufenden Sitzungen.** `update` und `remove` sind gesperrt, solange eine Sitzung dieser CLI
    läuft; der Plan nennt sie in `sessions`. Der Hub beendet sie nicht.
13. **Nach dem Ende** der Verwaltungssitzung liest der Dienst die CLI neu (`Detect`) und meldet
    `harness.changed`. Nach einem gelungenen `install` merkt er sich den Weg. Scheitert der Befehl, steht
    die Sitzung als `failed` da, mit ihrer Ausgabe; der Hub versucht nichts noch einmal.
14. **Abschalten** (`harness.setEnabled`) ändert nichts auf der Platte. Eine abgeschaltete CLI wird nicht
    gesucht und nicht gefragt (kein `--version`, kein Verbrauch); ihre Profile sind nicht startbar, mit
    Grund; sie ist kein Ziel des Skill-Abgleichs und fehlt in der MCP-Übersicht; im Kopf fehlt ihr Feld.
    Laufende Sitzungen laufen weiter. Beendete bleiben in der Liste und lassen sich erst nach dem
    Anschalten fortsetzen. Das gilt auch für die vier eingebauten.
15. **Entfernen** (V5) entfernt das Programm über seinen Weg. Die Einstellungen der CLI samt Anmeldung und
    Verlauf fasst der Hub nie an; `stays` sagt das. Profile der CLI bleiben und sind „nicht installiert".
    Den eigenen MCP-Eintrag des Hubs in dieser CLI entfernt weiterhin nur `mcp.remove` (Vertrag 0006); die
    Oberfläche bietet es vor dem Entfernen an.
16. **Vergessen** (`harness.forget`) nimmt eine eigene Beschreibung aus der Ablage, wenn keine Sitzung der
    CLI läuft. Das Programm bleibt installiert. Ihre Profile bleiben und sind nicht startbar. Gibt es für
    die Kennung einen Katalogeintrag, gilt danach wieder der.
17. **Nach Updates sehen** (V4) geht nur auf Wunsch und je CLI (`harness.check`): der Dienst führt den
    Auskunftsbefehl des Wegs aus, ohne Terminal, höchstens 20 Sekunden, und merkt sich `latest`. Das ist
    eine Anfrage an die Paketquelle, keine an einen Modell-Anbieter. Für `eigen` und einen unbekannten Weg
    gibt es keine Auskunft; „Aktualisieren" sagt dann selbst, ob es etwas gab.
18. **Nach einem Update** zeigt die Oberfläche die alte und die neue Fassung. Springt bei einer eingebauten
    CLI die Hauptfassung, gilt Vertrag 0003: „Adapter nicht gegen diese Fassung geprüft".

### Teil C – Quellen im Netz

`ModelSource` (Vertrag 0004) bekommt eine vierte Art und drei Felder:

```jsonc
{
  "id": "mammouth",
  "kind": "compatible",                   // neu: ein Endpunkt, der eine der drei Sprachen spricht
  "name": "Mammouth",
  "endpoint": "https://api.mammouth.ai",  // ohne Pfad
  "basePath": "/v1",                      // neu; Vorgabe /v1 (Open WebUI: /api)
  "scope": "network",                     // neu, abgeleitet: machine | network
  "keyVariable": "MAMMOUTH_API_KEY",      // neu: Name der Variable mit dem Schlüssel; null: ohne Schlüssel
  "apis": ["openai-chat"],                // bei compatible vom Nutzer genannt
  "toolCalls": true,                      // bei compatible vom Nutzer genannt
  "program": null, "arguments": [],       // im Netz immer null
  "state": "unknown", "stateDetail": "Im Netz: der Hub fragt nicht.",
  "models": []
}
```

Regeln:

19. **Adresse** (ändert Vertrag 0004, Regel 12, nur für `compatible`): `https` an jede Adresse; `http` nur
    an diesen Rechner und an private Netze (10.0.0.0/8, 172.16.0.0/12, 192.168.0.0/16, 100.64.0.0/10,
    fc00::/7, fe80::/10). Ohne Benutzerangabe, Abfrage und Fragment. `basePath` beginnt mit `/` und besteht
    aus Buchstaben, Ziffern, `/`, `-`, `_` und `.`. Die Arten `ollama`, `llama-server` und `strata` bleiben
    auf diesem Rechner.
20. **Der Hub fragt nur Quellen auf diesem Rechner.** `scope` ist `machine` für 127.0.0.1, ::1 und
    localhost, sonst `network`. Eine Quelle im Netz bekommt keine Anfrage vom Hub: kein Zustand, keine
    Modell-Liste. Eine `compatible`-Quelle auf diesem Rechner fragt er wie `llama-server` an
    `<basePath>/models`, nur `GET`, ohne Schlüssel; jede HTTP-Antwort, auch 401 oder 403, heißt `running`.
21. **Modell.** Wo der Hub keine Liste hat, tippt der Nutzer den Namen des Modells im Profil. Regel 20 aus
    Vertrag 0004 („Quelle läuft, Modell steht in der Liste") gilt dann nicht; ein Tippfehler zeigt sich
    erst in der Sitzung.
22. **Abrechnung.** Ein Profil mit einer Quelle im Netz ist `remote`, angezeigt als „Netz". Der Hub sieht
    nicht, ob das Guthaben eines Abos reicht oder nach Verbrauch gezahlt wird; die Oberfläche sagt an der
    Quelle, am Profil und an der Sitzung, dass dort **nicht das Abo der CLI** läuft.
23. **Der Schlüssel** (V7). Die Quelle nennt den Namen einer Umgebungsvariable des Nutzers: Großbuchstaben,
    Ziffern, `_`; keine der Schlüsselvariablen des Abo-Schutzes. Der Hub speichert nur den Namen. Beim
    Start einer Sitzung prüft der Dienst, ob die Variable gesetzt ist; fehlt sie, ist das Profil nicht
    startbar, mit Grund. Wie der Schlüssel zur CLI kommt:
    - Kann die CLI einen **Namen** nehmen, gibt der Adapter ihr den Namen; die Variable bleibt in der
      Umgebung der Sitzung.
    - Braucht die CLI den Wert unter einem eigenen Namen (`{key}` in einer Beschreibung, bei Claude Code
      `ANTHROPIC_AUTH_TOKEN`), setzt der Dienst diese Variable für genau diese Sitzung auf den Wert. Der
      Wert steht nur im Speicher und in der Umgebung des gestarteten Prozesses: nie in Ablage, Protokoll,
      Mitteilung, Aufzeichnung oder Startdatei.

    Seit Vertrag 0009 (abgenommen am 2026-12-12) kann der Nutzer den Schlüssel stattdessen im Hub
    eintragen. Ein gespeicherter Schlüssel geht der Variable vor; die Variable bleibt als zweiter Weg.
24. **Starten und Stoppen** gibt es für Quellen im Netz nicht; `program` ist dort immer `null`.
25. **Welche CLI mit welcher Quelle** entscheidet wie bisher die Sprache: die CLI muss eine der `apis` der
    Quelle sprechen. Für die genannten Dienste hieße das nach dem Befund: Mammouth (`openai-chat`) geht mit
    OpenCode und mit beschriebenen CLIs dieser Sprache, nicht mit Codex (`openai-responses`) und nicht mit
    Claude Code (`anthropic`). Die Bindung je eingebauter CLI an eine Quelle mit Grundpfad und Schlüssel
    wird vor dem Bau belegt und als Nachtrag abgenommen, wie in Vertrag 0004.

### Methoden (Client an Dienst)

Zusätzlich zu den bisherigen. `protocol` bleibt `1`: es kommen nur Methoden und Felder dazu.

| Methode | Parameter | Ergebnis |
|---|---|---|
| `harness.list` | – | `Harness[]` mit den neuen Feldern; auch abgeschaltete und nicht installierte |
| `harness.describe` | `{ description: string }` (der Inhalt der Datei) | `Harness`; nimmt auf oder ersetzt die eigene Beschreibung dieser Kennung |
| `harness.forget` | `{ harnessId }` | `{}` |
| `harness.setEnabled` | `{ harnessId, enabled: bool }` | `Harness` |
| `harness.setWay` | `{ harnessId, way }` (`null` nimmt die Angabe zurück) | `Harness` |
| `harness.check` | `{ harnessId }` | `Harness` mit `latest` |
| `harness.plan` | `{ harnessId, action, way? }` | `MaintenancePlan` |
| `harness.run` | `{ harnessId, action, way, command: string[], cols, rows }` | `Session` |

`source.add` und `source.update` bekommen `basePath?`, `keyVariable?`, `apis?` und `toolCalls?`; die
letzten beiden zählen nur bei `compatible`.

Neue Fehler: `-32016` Beschreibung oder Verwaltungsangabe ungültig (mit Feld und Grund, wie `-32010`),
`-32017` Verwaltung gesperrt (laufende Sitzungen, kein Weg, CLI abgeschaltet; mit Grund), `-32018` Plan
veraltet (die Befehlszeile ist nicht mehr die gezeigte).

### Mitteilungen (Dienst an Client)

| Mitteilung | Inhalt | Wann |
|---|---|---|
| `harness.changed` | `Harness` | nach jeder der Methoden oben, die etwas ändert, und nach dem Ende einer Verwaltungssitzung |
| `harness.removed` | `{ harnessId }` | nach `harness.forget`, wenn kein Katalogeintrag bleibt |

### Befehlszeile

Jeder Befehl kennt `--json`.

| Befehl | Wirkung |
|---|---|
| `tirnanog cli ls` | `harness.list`; Spalten CLI, HERKUNFT, AN, FASSUNG, WEG, NEU |
| `tirnanog cli add <datei>` | `harness.describe` |
| `tirnanog cli forget <cli>` | `harness.forget` |
| `tirnanog cli enable <cli>` · `disable <cli>` | `harness.setEnabled` |
| `tirnanog cli way <cli> <weg>` · `way <cli> --clear` | `harness.setWay`; `--clear` nimmt die Angabe zurück (N54) |
| `tirnanog cli check <cli>` | `harness.check` |
| `tirnanog cli install <cli> [--way <weg>] [--yes]` · `update …` · `remove …` | zeigt den Plan, fragt „Ausführen? [j/N]", dann `harness.run`; nennt die Sitzung. Ohne Terminal und ohne `--yes` führt es nichts aus. |

Quellen der Art `compatible` anlegen geht wie alle Quellen nur in der Oberfläche.

### Oberfläche

Eine Ansicht „CLIs": je CLI Herkunft, Fassung, Weg, ob sie an ist, was sie kann, und die Aktionen mit dem
Plan vor der Freigabe. Die Ansicht „Quellen" bekommt die Art „kompatibel" mit Grundpfad, Sprachen und dem
Namen der Schlüsselvariable. Wie beides aussieht, wird nach der Abnahme dieses Vertrags an zwei Varianten
gewählt (V8); alle Farben stehen in `Theme.xaml`. Gewählt ist Variante A, gebaut mit Schritt 17; die
Einzelheiten stehen in den Nachträgen N73 bis N84.

### Module

| Modul | Neu |
|---|---|
| `TirNaNog.Core` | `HarnessDescription` mit der Prüfung aus Regel 3; `MaintenanceRules` (Wege, Muster, Form der Paketnamen, Plan); die Regeln 19 bis 23 für Quellen; `Billing.Unknown` – alles ohne Ein- und Ausgabe |
| `TirNaNog.Adapters` | ein Adapter, der sich aus einer Beschreibung füllt; die eingebauten nennen ihre Wege; `Bind` kennt Grundpfad und Schlüssel |
| `TirNaNog.Protocol`, `TirNaNog` | Typen, Methoden, Mitteilungen, Fehler, der Befehl `cli` |
| `TirNaNog.Dienst` | Ablage der eigenen Beschreibungen, von `enabled` und `way`; liest den Katalog; baut Pläne; startet Verwaltungssitzungen über `TirNaNog.Pty` |
| `TirNaNog.App` | Ansicht „CLIs", Art „kompatibel" in „Quellen"; reiner Client |

Tests und Architekturtests, die dazukommen:

- Die Prüfung der Beschreibungen als reine Funktion: jede Regel aus 3 mit einem gültigen und einem
  ungültigen Fall. Jede Datei des Katalogs besteht sie.
- Die Muster je Weg gegen feste Erwartungen; kein Paketname mit Fassung, Adresse, Pfad oder Leerraum kommt
  durch.
- Verwaltungsbefehle startet genau eine Klasse, und nur mit einer Befehlszeile aus `MaintenanceRules`.
- HTTP spricht der Dienst weiterhin nur an Adressen dieses Rechners (Regel 20).
- Der Wert einer Schlüsselvariable erscheint in keiner Textdarstellung, keiner Ablage und keinem
  Protokoll (Test mit einem erfundenen Wert, nach dem gesucht wird).
- Getestet wird nur gegen erfundene Programme und einen umgelegten Katalog (`TIRNANOG_CLIS`); kein Test
  und kein Probedienst installiert, aktualisiert oder entfernt etwas auf dem Rechner.

## Änderungen an bestehenden Verträgen

- **0001:** Begriff „Modell-Quelle": auch ein Endpunkt im Netz. Grenze 3: der Dienst darf nach Anzeige und
  Freigabe den Befehl eines Paketverwalters oder den eigenen Befehl einer CLI zum Installieren,
  Aktualisieren und Entfernen starten. Grenze 4: das geschieht als sichtbare Sitzung über `TirNaNog.Pty`;
  als Auskunftsbefehl kommt der des Wegs für die neueste Fassung dazu. „Kein Zugriff über das Netz in
  Meilenstein 1" meint weiter den Zugriff **auf** den Hub und bleibt.
- **0002:** `Harness` mit den neuen Feldern; `harnessId` ist keine feste Liste mehr; `Session.maintenance`;
  die Methoden, Mitteilungen, Fehler und Befehle oben. `session.attach` geht auch an eine beendete
  Verwaltungssitzung und liefert dann nur, was in ihrem Terminal stand (N57, zur Abnahme).
- **0003:** „Eine neue CLI aufzunehmen heißt, einen Adapter zu schreiben" gilt für CLIs mit Signalen; ohne
  sie reicht eine Beschreibung. Der Satz über `generic` und „jedes Programm" entfällt zugunsten von Teil A.
  `Billing` bekommt `unknown`. `HarnessCapabilities` bleibt. `SourceInfo`, `SourceBinding`, `LaunchSpec`
  und `IHarnessAdapter` bekommen, was N72 nennt (zur Abnahme).
- **0004:** „Keine Quellen auf anderen Rechnern" entfällt für die Art `compatible`. Regel 12 geändert durch
  Regel 19, Regel 13 ergänzt durch Regel 20, Regel 19 dort (Abrechnung) ergänzt durch die Regeln 6 und 22,
  Regel 20 dort eingeschränkt durch Regel 21, Regel 21 dort ergänzt durch Regel 23. „Keine Zugangsdaten in
  Profilen oder Quellen" bleibt: gespeichert wird nur ein Name. Offener Punkt 2 (Quellen mit Zugangsschutz)
  ist damit beantwortet, offener Punkt 4 (weitere CLIs) durch Teil A. Die Bindungen B2, B4 und B5 gelten
  für Quellen der Art `compatible` mit den Nachträgen N58, N60 und N61; N59 ergänzt B2 um eine
  Modell-Variable, auch für Quellen auf diesem Rechner (abgenommen am 2026-12-11). Zwei Quellen der Art
  `compatible` dürfen eine Adresse teilen, wenn ihr Grundpfad verschieden ist (N68, zur Abnahme).
- **0005:** für eine abgeschaltete CLI liest der Dienst keinen Verbrauch und zeigt kein Feld.
- **0006:** Ziele des Skill-Abgleichs sind auch beschriebene CLIs (Regel 4); abgeschaltete CLIs sind keine
  Ziele und fehlen in der MCP-Übersicht.

## Fehler und Grenzen

- **Paketverwalter fehlt:** der Weg steht in `ways` mit `available: false` und Grund; der Plan ist gesperrt.
- **Der Befehl scheitert oder wird abgebrochen:** die Sitzung endet als `failed`; der Dienst liest die CLI
  neu und zeigt, was jetzt da ist. Ein halb installiertes Paket räumt der Hub nicht auf.
- **Der Dienst endet während einer Verwaltungssitzung:** der Befehl endet mit (sein Pseudo-Terminal gehört
  dem Dienst). Beim nächsten Start steht die Sitzung als `failed` da; fortsetzen lässt sie sich nicht.
- **Rechte:** verlangt ein Paketverwalter erhöhte Rechte, fragt Windows den Nutzer. Der Dienst selbst läuft
  nie erhöht und fordert das nicht an.
- **Zwei CLIs, ein Programmname:** gewinnt, was die Shell zuerst fände; `path` zeigt es.
- **Eine Beschreibung sagt etwas Falsches** (falscher Schalter, falsches Paket): der Hub merkt es nicht vor
  dem Start. Er startet nur, was die Beschreibung nennt, und nur nach den Regeln 3 und 8.
- **Fremder Code.** Eine installierte CLI läuft unter dem Login des Nutzers und darf, was er darf. Der Hub
  ändert daran nichts und prüft kein Paket.
- **Der Abo-Schutz ist für unbekannte CLIs schwächer.** Die Listen der Headless-Schalter sind an den vier
  eingebauten CLIs gebaut. Eine beschriebene CLI startet der Hub nur interaktiv und ohne
  Schlüsselvariablen; hat sie selbst einen Schlüssel gespeichert, benutzt sie ihn, und der Hub sieht es
  nicht. Deshalb heißt ihre Abrechnung „eigene Anmeldung" und nie „Abo".
- **Eine Quelle im Netz kostet, was ihr Anbieter berechnet.** Der Hub zeigt keinen Verbrauch dafür.

### Nicht nachgewiesen

- **Die Muster je Weg** an `npm` 11.12.1 und `winget` 1.30.320: nur aus Kenntnis geschrieben, an keinem
  Hilfetext belegt. Offen ist auch der Auskunftsbefehl für die neueste Fassung bei `winget`.
- **Ob `npm` und `winget` im Pseudo-Terminal des Dienstes laufen** wie in einer Konsole (`npm` ist hier ein
  Skript, `winget` ein App-Alias) und wie ihre Rückfragen dort aussehen.
- **Die Wege und Paketnamen der vier eingebauten CLIs** und ob sie einen eigenen Befehl zum Aktualisieren
  haben. Wird vor dem Bau aus `--help` und `npm ls --global` gelesen und als Befund nachgetragen.
- **Die Bindung an eine Quelle mit Schlüssel:** ob OpenCode in der Konfiguration aus der Umgebung einen
  Variablennamen annimmt und ob Codex einen Anbieter mit dem Namen einer Schlüsselvariable nimmt. Beides
  entscheidet, wo der Dienst nach Regel 23 einen Wert umsetzen müsste.
- **Mammouth und Open WebUI:** Adressen, Sprachen und Guthaben stehen hier, wie die Dokumentation sie nennt.
  An keinem der beiden ist etwas geprüft; die erste Sitzung darüber startet der Nutzer.
- **Welche CLIs im Katalog stehen.** Das legt Plan 0003 fest; jede wird vorher an Hilfetext und
  Dokumentation ihrer Fassung belegt, ohne sie mit einem Modell zu starten.

## Offene Punkte

**Entschieden mit der Abnahme am 2026-12-11: in V1 bis V7 gilt a).** Die anderen Fassungen sind verworfen
und stehen nur noch zum Nachlesen da. Damit gilt: Beschreibungen kommen aus dem mitgelieferten Katalog und
aus eigenen Dateien; installiert wird nur über feste Wege mit festen Mustern; Python-Werkzeuge installiert
der Hub nicht; nach Updates sieht er nur auf Knopfdruck; „Entfernen" nimmt nur das Programm; Quellen im
Netz sind erlaubt und als „Netz" gekennzeichnet; von einem Schlüssel kennt der Hub nur den Namen der
Variable und setzt den Wert höchstens für eine Sitzung im Speicher um. Offen bleibt V8.

1. **V1 Woher kommen Beschreibungen?**
   a) Aus einem Katalog, der mit dem Hub ausgeliefert wird, und aus eigenen Dateien, die du aufnimmst.
   Eine neue CLI geht damit ohne neue Fassung des Hubs.
   b) Nur eigene Dateien; kein Katalog. Weniger zu pflegen, aber jede CLI musst du selbst beschreiben.
   c) Zusätzlich ein Katalog aus dem Netz. Dann holte der Hub Dateien, die bestimmen, was er installiert;
   das läuft gegen „der Hub lädt nichts herunter".
2. **V2 Wie frei sind die Installationsbefehle?**
   a) Feste Wege mit festen Mustern (`npm`, `winget`, eigener Befehl der CLI). Eine Beschreibung nennt nur
   den Paketnamen. CLIs, die nur über ein Skript von ihrer Seite kommen, installierst du selbst; der Hub
   zeigt die Seite und erkennt sie danach.
   b) Beschreibungen dürfen ganze Befehlszeilen nennen. Damit geht jede CLI, aber eine Datei kann dann
   jeden Befehl enthalten, und die Freigabe ist der einzige Schutz.
3. **V3 Python-Werkzeuge über den Hub installieren?** Einige Coding-CLIs sind Python-Programme (etwa Aider).
   a) Nicht in der ersten Fassung. Du installierst sie selbst, wenn du sie willst; der Hub führt sie
   danach wie jede beschriebene CLI.
   b) `uv` als vierter Weg (`uv tool install <paket>`). Das bringt Python-Werkzeuge auf den Rechner, nicht
   in ein Projekt; ob dein Python-Verbot das trägt, ist deine Entscheidung.
4. **V4 Wie erfährt der Hub von einem Update?**
   a) Nur auf Knopfdruck je CLI, über den Auskunftsbefehl des Paketverwalters.
   b) Gar nicht; „Aktualisieren" sagt selbst, ob es etwas gab.
   c) Einmal beim Start des Dienstes für alle. Bequemer, aber der Hub fragt dann ungefragt ins Netz.
5. **V5 Was nimmt „Entfernen" mit?**
   a) Nur das Programm. Einstellungen, Anmeldung und Verlauf der CLI bleiben; den MCP-Eintrag des Hubs
   bietet die Oberfläche vorher zum Entfernen an.
   b) Nach einer zweiten Rückfrage auch den Einstellungsordner der CLI. Dann löscht der Hub Dateien mit
   Anmeldung und Verlauf; das ist nicht umkehrbar.
6. **V6 Quellen im Netz erlauben?**
   a) Ja, als Art „kompatibel", gekennzeichnet als „Netz", und der Hub fragt sie nie selbst. Damit gehen
   Mammouth, Open WebUI auf einem anderen Rechner und jeder ähnliche Dienst. Es ist dann möglich, über den
   Hub eine Sitzung zu starten, die nach Verbrauch kostet; die Kennzeichnung ist der Schutz davor.
   b) Nein; Quellen bleiben auf diesem Rechner. Dann geht Open WebUI nur lokal und Mammouth gar nicht.
7. **V7 Wie kommt der Schlüssel einer geschützten Quelle zur CLI?**
   a) Du setzt eine Umgebungsvariable, der Hub kennt ihren Namen. Kann die CLI einen Namen nehmen, bleibt
   es dabei; braucht sie den Wert unter eigenem Namen, setzt der Dienst ihn für diese eine Sitzung um, nur
   im Speicher.
   b) Nur Namen. CLIs, die den Wert unter eigenem Namen brauchen, gehen mit geschützten Quellen nicht.
   c) Der Hub kennt gar keinen Schlüssel; du trägst ihn in der CLI selbst ein. Dann schreibt die CLI ihn in
   ihre Einstellungen, und sie kann ihn auch in einer Abo-Sitzung benutzen.
   **Ergänzt am 2026-12-12 durch Vertrag 0009:** a) bleibt; dazu kommt der Schlüsselspeicher des Hubs.
8. **V8 Anzeige:** zwei Varianten der Ansicht „CLIs" zum Ansehen (1280 Pixel und die kleinste
   Fenstergröße von 940 Pixel, Kontrast geprüft) folgen nach der Abnahme dieses Vertrags, vor dem Bau der Ansicht.
   **Entschieden am 2026-12-12: Variante A, „Liste und Seite".** Links die CLIs in den Gruppen
   „Eingebaut", „Katalog" und „Eigene", rechts die Seite der gewählten CLI: Kopf mit dem Schalter „An" und
   den Aktionen, darunter der Plan als eigene Karte, dann „Kann" und „Wege" – der Aufbau der Ansichten
   „Quellen" und „Profile". Verworfen ist Variante B, eine Tabelle mit aufklappbaren Zeilen.

## Befund zu Teil B – Nachträge N1 bis N5, abgenommen am 2026-12-11

Der Nutzer hat N1 bis N5 am 2026-12-11 abgenommen („N1 bis N5 sind abgenommen"). Sie gelten damit wie die
Regeln 8 bis 18; N2 ändert Regel 10.

Gelesen am 2026-12-11 auf diesem Rechner, nur Hilfetexte (`--help`) und `npm ls --global --depth 0`. Nichts
wurde installiert, aktualisiert oder entfernt, und keine CLI lief mit einem Modell. Der Befund beantwortet
drei der Punkte unter „Nicht nachgewiesen"; wo er mehr festlegt, als der Vertrag sagt, steht ein Nachtrag.

**Die Muster je Weg** stehen so in den Hilfetexten:

| Weg | Belegt an | Ergebnis |
|---|---|---|
| `npm` 11.12.1 | `npm install --help`, `npm uninstall --help`, `npm view --help` | `install [<package-spec> ...]` mit `--global`, `uninstall [<@scope>/]<pkg>` mit `--global`, `view [<package-spec>] [<field>]`. Die Muster der Tabelle gelten. |
| `winget` 1.30.320 | `winget install --help`, ebenso `upgrade`, `uninstall` und `list` | `--id`, `--exact` und `--source` gibt es bei allen dreien. Die Muster der Tabelle gelten. |

**Die vier eingebauten CLIs:**

| CLI | Paket | Eigener Befehl zum Aktualisieren | Eigener Befehl zum Entfernen |
|---|---|---|---|
| Claude Code 2.1.341 | keines gefunden (eigener Installer) | `claude update` („package-manager installs update through the package manager") | keiner im Hilfetext |
| Codex 0.177.1 | `npm`: `@openai/codex` | `codex update` | keiner im Hilfetext |
| OpenCode 2.2.5 | `npm`: `@opencode/cli` | `opencode upgrade` | `opencode uninstall` („keeping session data, configuration, and state"); fragt nach, `--force` überspringt die Rückfrage |
| AGY 1.5.28 | keines gefunden (eigener Ordner) | keiner im Hilfetext | keiner im Hilfetext |

- **N1 Auskunft bei `winget`.** Die neueste Fassung liest `harness.check` mit
  `winget list --id <paket> --exact --upgrade-available --disable-interactivity --output-locale en-US`. Die
  Schalter stehen im Hilfetext; wie die Ausgabe aussieht, ist nicht geprüft und wird beim Bau gegen eine
  aufgezeichnete Ausgabe gedeutet.
- **N2 Der eigene Befehl geht vor.** Hat eine CLI einen eigenen Befehl zum Aktualisieren oder Entfernen,
  ist er der Vorschlag im Plan, auch wenn ihr Weg bekannt ist: die CLI weiß selbst, wie sie installiert
  ist. Das Muster des Paketverwalters bleibt wählbar (`way` in `harness.plan`). Das ändert Regel 10, die
  den eigenen Befehl nur als Ersatz für einen unbekannten Weg nennt.
- **N3 Schalter, die eine Rückfrage überspringen, hängt der Hub nie an** – auch nicht die, die ein
  Hilfetext anbietet: `--force` bei `opencode uninstall`, `--accept-package-agreements`,
  `--accept-source-agreements` und `--silent` bei `winget`. Ein Architekturtest prüft die Muster darauf.
  (Regel 9 sagt das allgemein; hier stehen die Namen.)
- **N4 AGY und Claude Code ohne Weg.** Für AGY gibt es weder Paket noch eigenen Befehl: der Plan nennt für
  jede Aktion `manual` mit der Seite der CLI. Claude Code lässt sich über den Hub aktualisieren
  (`claude update`), aber nicht installieren oder entfernen; auch dort `manual`.
- **N5 „Entfernen" bei OpenCode** benutzt nach N2 `opencode uninstall`. Laut Hilfetext bleiben
  Sitzungsdaten, Einstellungen und Zustand; das passt zu V5 a). Ob es auch ein über `npm` installiertes
  OpenCode entfernt, ist nicht geprüft; scheitert es, bleibt `npm uninstall --global @opencode/cli` wählbar.

Weiter nicht nachgewiesen: ob `npm` und `winget` im Pseudo-Terminal des Dienstes laufen wie in einer
Konsole, die Hilfetexte von `codex update` und `claude update` über die eine Zeile hinaus, und alles zu
Teil C (Bindung mit Grundpfad und Schlüssel, Mammouth, Open WebUI).

## Nachträge aus dem Bau von Schritt 1 (Beschreibung und Prüfung) – N6 bis N13, zur Abnahme

Beim Bau der Prüfung im Kern (2026-12-11) war an diesen Stellen mehr festzulegen, als Regel 3 sagt.

- **N6 Pflicht sind vier Felder:** `schema`, `id`, `name` und `program`. Fehlt ein anderes oder ist es
  `null`, gilt seine Vorgabe: `version` ist `--version`, `launch` ohne Argumente, alles andere leer oder
  „kann die CLI nicht".
- **N7 Welche Schalter verboten sind.** Wie bei Profilen: Headless-Schalter, Headless-Unterbefehle an
  jeder Stelle einer Liste (nicht nur vorn), Schalter für einen Anfangstext (`-i`,
  `--prompt-interactive`) und alles, was die Zustimmung überspringt. Anders als ein Profil darf eine
  Beschreibung ein Modell und eine Konfiguration nennen (`--model`, `-c`, `--config`): dafür ist sie da.
  Die Prüfung gilt für jede Liste, auch `version`, `update` und `uninstall`.
- **N8 Kein Befehl ohne Argument außer `launch`.** `version`, `resume`, `model`, `update` und `uninstall`
  brauchen mindestens ein Argument; ohne eines wäre der Befehl der bloße Start der CLI, bei `version`
  sogar ohne Terminal.
- **N9 Der Platzhalter `{key}` steht nur als ganzer Wert einer Variable in `source.environment`.** Nie in
  einem Argument (eine Befehlszeile können andere Prozesse lesen) und nie neben anderem Text (sonst läge
  der Schlüssel in einem Wert, den niemand als geheim erkennt). Das ist enger als die Tabelle der
  Platzhalter oben.
- **N10 `model.arguments` kennt nur `{model}`** und muss es enthalten. `{endpoint}` und `{base}` gibt es
  nur in `source`.
- **N11 Was ein Platzhalter ist:** eine geschweifte Klammer, Kleinbuchstaben, eine geschweifte Klammer.
  Andere Klammern (`{}`, `{"a":1}`, `{A}`) sind Text. Eine solche Folge mit unbekanntem Namen macht die
  Beschreibung ungültig.
- **N12 Formen genauer.** `program` als voller Pfad: Laufwerk mit Trenner, Netzpfad oder Pfad ab der
  Wurzel, höchstens 260 Zeichen, ohne Anführungszeichen jeder Art (doppelt, einfach, rückwärts) und ohne
  `< > | * ? & ; $`; ein Name hat höchstens 64 Zeichen. `homepage`: `https` ohne Benutzerangabe. `skills`: Ordner, die mit `~/`
  oder `~\` beginnen, oder volle Pfade, höchstens 8. `keyVariables`: höchstens 16 Namen (seit N86: 64). `install`: je
  Eintrag `way` in Kleinbuchstaben und `package` ohne Leerraum, höchstens 8; ob der Weg bekannt ist und
  der Paketname taugt, prüft erst die Verwaltung (Teil B), und ein unbekannter Weg macht die Beschreibung
  nicht ungültig.
- **N13 „Eigene Anmeldung" in den Farben von „Netz".** Bis zur Wahl der Anzeige (V8) trägt
  `billing: "unknown"` in der Oberfläche die Farben von „Netz" und das Wort „eigen", im Text „eigene
  Anmeldung der CLI". Sie soll nicht aussehen wie etwas, das sicher nichts kostet.

Außerdem gebaut, ohne dass der Vertrag etwas anderes sagt: eine ungültige Beschreibung nennt trotzdem
Kennung und Name, soweit sie zur Form passen, damit sie nach Regel 3 mit ihrem Grund in der Liste stehen
kann.

### Nachweis zu Schritt 1

- `scripts/verify.ps1` am 2026-12-11: 1657 Tests, 1657 bestanden, 0 fehlgeschlagen, 0 übersprungen. Davon
  neu: `HarnessDescriptionTests` (116 Fälle: das Beispiel dieses Vertrags, die Vorgaben, je Regel gültige
  und ungültige Eingaben, das Einsetzen der Platzhalter, die Abrechnung „unknown") und je eine Zeile in
  `ProfileBoardTests` und `ProjectBoardTests` für die Texte.
- **Nicht gebaut und nicht geprüft:** alles, was eine Beschreibung benutzt. Kein Adapter füllt sich daraus,
  der Dienst liest keine, und in der Oberfläche kommt `unknown` noch nirgends vor (Schritte 2 bis 4).

## Nachträge aus dem Bau von Schritt 2 (Adapter aus einer Beschreibung) – N14 bis N18, zur Abnahme

Beim Bau des Adapters (2026-12-11) war an diesen Stellen etwas festzulegen, das die Regeln 4 bis 7 offen
lassen.

- **N14 Fortsetzen ersetzt den Start.** `resume.arguments` steht an der Stelle von `launch.arguments`, nicht
  dahinter; es ist die ganze Liste. Danach folgen wie bei jedem Start die Argumente des Profils und die der
  Quelle oder des Modells. Hat eine CLI zum Fortsetzen einen eigenen Unterbefehl, lässt sich das nur so
  beschreiben. Im Beispiel oben (`launch` leer) ändert es nichts.
- **N15 Was die Beschreibung mit `{key}` füllt, ist eine Schlüsselvariable.** Jede Variable aus
  `source.environment` mit dem Wert `{key}` fällt aus einer Sitzung ohne Quelle, auch wenn `keyVariables`
  sie nicht nennt. Sonst liefe eine Sitzung „eigene Anmeldung" still mit einem Schlüssel aus der Umgebung
  des Nutzers.
- **N16 `{base}` und `{key}` bei einer Quelle auf diesem Rechner.** `{base}` ist die Adresse, bei den beiden
  Sprachen von OpenAI mit `/v1` dahinter, bei der von Anthropic ohne Zusatz – dieselben Pfade wie bei den
  eingebauten Adaptern. `{key}` ist das Wort `tirnanog`. Einen eigenen Grundpfad und einen echten Schlüssel
  bringt erst Teil C (Stufe C); bis dahin setzt der Adapter nie einen Wert aus der Umgebung des Nutzers ein.
- **N17 Name eines Modells bei einer beschriebenen CLI.** Zusätzlich zu den Regeln für jedes Profil darf er
  nicht wie ein Headless-Unterbefehl heißen (`exec`, `run`, `serve` und die anderen der Liste). Eine
  Beschreibung kann das Modell als bloßes Argument nennen, und dann läse die CLI einen solchen Namen als
  Befehl. Mit einem solchen Namen bindet der Adapter nicht und gibt keinen Schalter aus.
- **N18 Ziel des Skill-Abgleichs.** Der Adapter nennt sich Ziel, wenn `skills` den Standardordner
  `~/.agents/skills` enthält (jede Schreibweise der Trenner). Ist das Ziel verlegt, muss der Dienst selbst
  vergleichen; das ist noch nicht gebaut (Schritt 3).

Außerdem gebaut, ohne dass der Vertrag etwas anderes sagt: der Adapter prüft Kennung, Programm und jede
Argumentliste noch einmal, bevor er entsteht, und lehnt ab, was nicht gestartet werden darf – für
Beschreibungen, die nicht aus der Prüfung von Schritt 1 kommen. `Detect` meldet für eine beschriebene CLI
keine abweichende Hauptfassung, weil es keine geprüfte gibt (Regel 7).

### Nachweis zu Schritt 2

- `scripts/verify.ps1` am 2026-12-11: 1695 Tests, 1695 bestanden, 0 fehlgeschlagen, 0 übersprungen. Davon
  neu: `DescribedAdapterTests` (38 Fälle) gegen die erfundene CLI „beispiel": finden und Fassung nur mit
  `version.arguments`, Start, Fortsetzen, Modell-Schalter, Bindung mit jedem Platzhalter, die
  Schlüsselvariablen aus Abo-Schutz, `keyVariables` und `{key}`, Skill-Ordner, und die erneute Prüfung
  einer von Hand zusammengesetzten Beschreibung.
- **Geprüft ist, was der Adapter an Startangaben liefert, nicht ein Start.** Kein Programm lief; der Rechner
  in den Tests ist nachgestellt. Der Dienst kennt den Adapter noch nicht: keine Beschreibung wird geladen,
  kein Profil einer beschriebenen CLI lässt sich anlegen, und `billing: "unknown"` vergibt noch niemand
  (Schritt 3).

## Nachträge aus dem Bau von Schritt 3 (Dienst und Befehlszeile) – N19 bis N27, zur Abnahme

Beim Bau des Verzeichnisses im Dienst (2026-12-11) war an diesen Stellen etwas festzulegen, das die Regeln 2,
3, 6 und 16 offen lassen.

- **N19 Das feste Profil einer beschriebenen CLI.** Ist ihr Programm auf dem Rechner, bekommt sie von selbst
  ein Profil wie die eingebauten: Kennung `<id>-eigen`, Name „<Name> (eigene Anmeldung)", Abrechnung
  `unknown`, nicht änderbar. Ist sie nicht installiert, gibt es das Profil nicht – sonst stünde jede CLI des
  Katalogs als nicht startbares Profil in der Liste. Trägt ein eigenes Profil schon diese Kennung, gilt das
  eigene.
- **N20 Der Katalog wird einmal gelesen, beim Start des Dienstes.** Eine Datei gilt nur als `<id>.json`: der
  Name ist die Kennung, und die `id` darin muss dieselbe sein, sonst steht die CLI mit diesem Grund in der
  Liste. Eine Datei, deren Name keine Kennung ist oder die einer eingebauten CLI, wird übergangen und im
  Protokoll des Dienstes genannt. Fehlt der Ordner, ist der Katalog leer. Gelesen werden höchstens 200
  Dateien; eigene Beschreibungen nimmt der Dienst höchstens 100 auf.
- **N21 Von den neuen Feldern von `Harness` gibt es erst vier:** `origin` (`builtin`, `catalog`, `own`),
  `enabled` (bis Schritt 4 immer `true`; seitdem siehe N28), `homepage` und `problem`. `way`, `ways`, `latest` und
  `latestCheckedAt` kommen mit der Verwaltung (Stufe B). Das weicht vom Wortlaut des Plans ab („die neuen
  Felder"): die vier fehlenden hätten heute keinen Inhalt.
- **N22 Fehler beim Vergessen.** Läuft eine Sitzung der CLI: `-32017` mit Grund; der Hub beendet sie nicht.
  Ist die Kennung eingebaut, steht sie nur im Katalog oder kennt der Hub sie nicht: `-32016` mit dem Feld
  `harnessId` und je einem eigenen Text.
- **N23 Ersetzen bei laufender Sitzung ist erlaubt.** `harness.describe` für eine Kennung, die schon eine
  eigene Beschreibung hat, ersetzt sie auch dann, wenn eine Sitzung läuft. Die laufende Sitzung behält, womit
  sie gestartet ist; der nächste Start und das Fortsetzen nehmen die neue Beschreibung.
- **N24 Eine abgelegte Beschreibung, die die Prüfung nicht mehr besteht** (etwa nach einer strengeren Fassung
  des Hubs), steht wie eine ungültige aus dem Katalog mit ihrem Grund in der Liste, wird nicht benutzt und
  lässt sich vergessen.
- **N25 Nach dem Vergessen.** Die eigenen Profile der CLI bleiben, sind nicht startbar und sagen, dass der
  Hub die CLI nicht kennt. Ihre beendeten Sitzungen bleiben in der Liste und lassen sich nicht fortsetzen.
  Das feste Profil `<id>-eigen` verschwindet mit der CLI.
- **N26 `tirnanog cli ls` zeigt heute die Spalten CLI, HERKUNFT, AN, FASSUNG, NAME.** WEG und NEU kommen mit
  der Verwaltung (Stufe B). Unter FASSUNG steht „nicht installiert" oder „ungültig"; der Grund einer
  ungültigen Beschreibung steht in Klammern hinter dem Namen. `cli add` liest die Datei selbst, lehnt mehr
  als 64 KiB ab, ohne den Dienst zu fragen, und nennt nach dem Aufnehmen das Profil zum Starten.
- **N27 Reihenfolge der Liste.** Erst die eingebauten in ihrer festen Folge, dann die beschriebenen nach
  Namen, zuletzt die mit ungültiger Beschreibung.

Aus N18 eingelöst: ist das Ziel des Skill-Abgleichs verlegt, vergleicht der Dienst die Ordner aus `skills`
selbst mit dem Ziel (`~` steht für den Ordner des Nutzers). Außerdem gebaut, ohne dass der Vertrag etwas
anderes sagt: das Protokoll des Dienstes nennt beim Aufnehmen und Vergessen nur die Kennung, nie den Inhalt
der Beschreibung; und wer für eine beschriebene CLI ein Profil mit einem Modell anlegt (`profile.create`),
bekommt die Prüfung aus N17 schon dort (`-32010`, Feld `model`).

### Nachweis zu Schritt 3

- `scripts/verify.ps1` am 2026-12-11: 1747 Tests, 1747 bestanden, 0 fehlgeschlagen, 0 übersprungen. Davon
  neu: `HarnessDirectoryTests` (33 Fälle) am ganzen Dienst mit nachgestelltem Rechner und nachgestellten
  Pseudo-Terminals – aufnehmen, ablehnen mit Feld und Grund, Neustart des Dienstes, Katalog, eigene vor
  Katalog, festes Profil, Start ohne Schlüsselvariablen, Fortsetzen, eigenes Profil mit Modell und mit
  Quelle, vergessen, Sperre bei laufender Sitzung, Verbrauch, MCP, Skill-Abgleich, Protokoll – und
  `ClisCommandTests` (19 Fälle) für `cli ls`, `add`, `forget`.
- **Am Probedienst** (eigener Datenordner, eigene Pipe, Katalog über `TIRNANOG_CLIS`, Skill-Ordner verlegt)
  mit der erfundenen „Probe-CLI", deren Programm `cmd` ist (Fassung über `cmd /c ver`, Start mit einer
  Meldung; kein Modell, keine Anmeldung, nichts installiert): `cli ls` zeigt den Katalogeintrag ohne
  Programm als „nicht installiert" und den mit `exec` im Start als „ungültig" mit Grund; `cli add` lehnt
  eine Beschreibung mit `--print` ab; nach dem Aufnehmen steht „probe" als „eigen" mit Fassung da und
  `profile ls` zeigt `probe-eigen` mit „eigene Anmeldung der CLI"; `new --profile probe-eigen` startet die
  Sitzung im Pseudo-Terminal (Zustand `working`, Abrechnung `unknown`); `cli forget` wird abgelehnt, solange
  sie läuft, und geht nach `stop --kill`; `cli forget` eines Katalogeintrags wird abgelehnt.
- **Nicht gebaut und nicht geprüft:** die Oberfläche zeigt die neuen CLIs nur dort, wo sie Profile zeigt; die
  Mitteilungen `harness.changed` und `harness.removed` liest sie noch nicht, und eine Ansicht „CLIs" gibt
  es nicht (Schritte 16 und 17). Ein mitgelieferter Katalog fehlt, `scripts/publish.ps1` legt keinen Ordner
  `clis` neben das Programm (Schritte 18 und 19). Abschalten (`enabled`) ist Schritt 4. Geprüft ist an der
  gebauten Befehlszeile aus `dotnet build`, nicht an der Native-AOT-Fassung in `dist\`; die ist seit
  `64e7e4b` nicht neu gebaut. Keine echte weitere Agent-CLI wurde beschrieben oder gestartet.

## Nachträge aus dem Bau von Schritt 4 (Abschalten) – N28 bis N33, zur Abnahme

Beim Bau von `harness.setEnabled` (2026-12-11) war an diesen Stellen etwas festzulegen, das Regel 14 offen
lässt.

- **N28 Was `Harness` über eine abgeschaltete CLI sagt.** `enabled: false`, und dazu immer
  `installed: false` ohne Fassung und Pfad: der Dienst sucht sie nicht, also weiß er es nicht. Die
  Befehlszeile zeigt unter FASSUNG einen Strich, die Oberfläche „abgeschaltet" statt „nicht installiert".
- **N29 Keine eigene Mitteilung für die Folgen.** Nach `harness.changed` und `harness.removed` liest ein
  Client Profile und Verbrauch neu; `profile.changed` und `usage.changed` kommen dafür nicht. Das gilt auch
  für das Aufnehmen und Vergessen aus Schritt 3. Die Oberfläche tut das seit diesem Schritt.
- **N30 Profile einer abgeschalteten CLI.** Das feste Profil einer eingebauten bleibt in der Liste und ist
  nicht startbar, mit dem Grund „… ist im Hub abgeschaltet. Anschalten mit: tirnanog cli enable <id>". Das
  feste Profil einer beschriebenen CLI steht abgeschaltet nicht in der Liste – wie bei „nicht installiert"
  (N19), denn ob ihr Programm da ist, weiß der Dienst dann nicht. Eigene Profile bleiben, mit demselben
  Grund. Ein Start und ein Fortsetzen mit einem dieser Profile ist der Fehler `-32003` mit diesem Grund.
  „Abgeschaltet" geht jedem anderen Grund vor.
- **N31 Was sich schalten lässt.** Jede Kennung, die der Hub kennt: die vier eingebauten, auch `generic`
  (die Shell), jede beschriebene, auch eine mit ungültiger Beschreibung. Eine unbekannte Kennung ist der
  Fehler `-32016` mit dem Feld `harnessId`. Auf den Stand zu schalten, der schon gilt, ist kein Fehler,
  ändert nichts und meldet nichts.
- **N32 Der Schalter und das Vergessen.** Der Schalter liegt je Kennung in der Ablage des Dienstes und
  überlebt dessen Neustart. Wird eine eigene Beschreibung vergessen und bleibt kein Katalogeintrag, geht
  der Schalter mit; eine später aufgenommene CLI derselben Kennung ist an. Bleibt ein Katalogeintrag, bleibt
  er abgeschaltet.
- **N33 Verbrauch einer laufenden Sitzung.** Läuft eine Sitzung einer abgeschalteten CLI weiter und meldet
  über ihre Statuszeile, übernimmt der Dienst das nicht. Was vor dem Abschalten gelesen war, bleibt in der
  Ablage und steht nach dem Anschalten mit seinem alten Zeitpunkt wieder da. `mcp.apply` und `mcp.remove`
  für eine abgeschaltete CLI lehnt der Dienst mit dem Grund aus N30 ab.

Außerdem gebaut, ohne dass der Vertrag etwas anderes sagt: im Dialog für ein Profil steht eine CLI mit
ungültiger Beschreibung nicht mehr zur Wahl (seit Schritt 3 stand sie in `harness.list` und damit dort).

### Nachweis zu Schritt 4

- `scripts/verify.ps1` am 2026-12-11: 1771 Tests, 1771 bestanden, 0 fehlgeschlagen, 0 übersprungen. Davon
  neu 24: `HarnessEnabledTests` (13 Fälle) am ganzen Dienst – abgeschaltet gelistet und gemeldet, nicht
  gesucht und nicht gefragt (auch nach Ablauf der Minute, nach der der Dienst die CLIs neu liest), Neustart
  des Dienstes, Profile mit Grund, beschriebene CLI ohne festes Profil, laufende Sitzung läuft weiter und
  Fortsetzen erst nach dem Anschalten, kein Verbrauch, kein Leser im Skill-Abgleich, nicht in der
  MCP-Übersicht, Schalten auf denselben Stand, unbekannte Kennung, die Shell, ungültige Beschreibung,
  Vergessen, Protokoll –, dazu acht Fälle in `ClisCommandTests`, zwei in `ProfileBoardTests` und einer in
  `UsageServiceTests` (Statuszeile einer abgeschalteten CLI).
- **Am Probedienst** (eigener Datenordner, eigene Pipe; der Schalter steht nur in dessen Ablage): die
  erfundene „Probe-CLI" und Claude Code abgeschaltet – `cli ls` zeigt beide mit „nein" und Strich, die
  laufende Sitzung der Probe-CLI steht weiter in `ls`, `new` mit `probe-eigen` und mit `claude-abo` wird
  mit dem Grund abgelehnt, `usage` und `mcp` nennen Claude Code nicht mehr; nach einem Neustart des Dienstes
  sind beide weiter abgeschaltet; nach `cli enable` stehen Fassung und Profile wieder da.
- **Am Fenster** (die Oberfläche am selben Probedienst, gelesen über UI Automation): das Feld von Codex im
  Kopf verschwindet nach `cli disable codex` und kommt nach `cli enable codex` wieder.
- **Nicht gebaut und nicht geprüft:** einen Schalter in der Oberfläche gibt es nicht, nur die Befehlszeile
  (Ansicht „CLIs", Schritte 16 und 17). Am Fenster geprüft ist nur der Kopf, nicht die Ansicht „Profile".
  Geprüft ist an den Fassungen aus `dotnet build`, nicht an `dist\`.

## Nachträge aus dem Bau von Schritt 7 (Regeln der Verwaltung im Kern) – N34 bis N41, zur Abnahme

Beim Bau von `MaintenanceRules` (2026-12-11) war an diesen Stellen etwas festzulegen, das die Regeln 8 bis
12 und 15 offen lassen.

- **N34 Ein Plan sagt genau eines:** die Befehlszeile (`command`), warum jetzt nichts läuft (`blocked`) oder
  was der Nutzer selbst tut (`manual`). Ist er gesperrt, ist `command` `null`, auch wenn nur eine laufende
  Sitzung im Weg steht. `sessions` nennt die Kennungen der laufenden Sitzungen der CLI.
- **N35 Welchen Weg „Installieren" nimmt.** Ohne Vorgabe den ersten Weg der CLI, in der Reihenfolge ihrer
  Beschreibung, den der Hub ausführen kann: der Paketverwalter ist auf dem Rechner, und der Paketname passt
  zur Form. Nennt die CLI Wege, aber keinen ausführbaren, ist der Plan gesperrt mit dem Grund des ersten;
  nennt sie keinen, steht `manual` da. Für eine CLI, die schon da ist, ist „Installieren" gesperrt.
- **N36 Ein Paketverwalter beim Aktualisieren und Entfernen nur, wenn er der bekannte Weg ist** (Regel 10
  beim Wort genommen): ist ein Paket für `npm` genannt, der Weg der installierten CLI aber unbekannt, führt
  der Hub `npm` nicht aus und nennt `tirnanog cli way <cli> npm`. Ohne eigenen Befehl und ohne bekannten
  Weg steht `manual` da.
- **N37 Was `stays` zusagt.** Installieren und Aktualisieren: „Einstellungen und Anmeldung der CLI".
  Entfernen über einen Paketverwalter: dazu „Verlauf der CLI" und „Profile im Hub für diese CLI". Entfernen
  über den eigenen Befehl der CLI: nur „Profile im Hub für diese CLI" – was dieser Befehl mitnimmt,
  entscheidet die CLI, und der Hub sagt nichts zu, was er nicht hält. Das schränkt Regel 15 für den Weg
  `eigen` ein; N5 nennt, was der Hilfetext von OpenCode verspricht, der Plan wiederholt es nicht.
- **N38 Die Schalter, die eine Rückfrage überspringen** (N3 nennt vier): `--force`, `-f`, `--yes`, `-y`,
  `--assume-yes`, `--no-confirm`, `--noconfirm`, `--non-interactive`, `--silent`,
  `--accept-package-agreements`, `--accept-source-agreements`, `--disable-interactivity`; auch mit `=wert`
  und in jeder Schreibweise. Kein Muster enthält einen. Trägt der eigene Befehl einer CLI einen, führt der
  Hub ihn nicht aus: der Plan ist gesperrt, und der Weg `eigen` gilt als nicht verfügbar. Ausgenommen ist
  nur der Auskunftsbefehl bei `winget` aus N1, der ohne Terminal läuft.
- **N39 Form der Paketnamen, genauer.** `npm`: höchstens 214 Zeichen; Bereich und Name aus Kleinbuchstaben,
  Ziffern, `-`, `.`, `_`, `~`, keiner beginnt mit `.`, `_` oder `-`. `winget`: höchstens 255 Zeichen, vorn
  ein Buchstabe oder eine Ziffer. Damit kann kein Paketname wie ein Schalter aussehen.
- **N40 Der Weg aus dem Fundort.** `npm` gilt als erkannt, wenn das Programm unmittelbar im Ordner der
  globalen npm-Pakete liegt, nicht in einem Unterordner. Woher der Dienst diesen Ordner kennt, legt
  Schritt 8 fest.
- **N41 Sonst.** Für eine abgeschaltete CLI ist jeder Plan gesperrt. „Installieren" über den eigenen Befehl
  gibt es nicht. Die Verwaltungssitzung heißt „Installieren: <Name>", „Aktualisieren: <Name>" oder
  „Entfernen: <Name>". Ein Weg, den der Hub nicht kennt (etwa `uv`), steht in `ways` mit diesem Grund.

### Nachweis zu Schritt 7

- `scripts/verify.ps1` am 2026-12-11: 1872 Tests, 1872 bestanden, 0 fehlgeschlagen, 0 übersprungen. Davon
  neu 101: `MaintenanceRulesTests` (100 Fälle) – die sechs Muster und die beiden Auskunftsbefehle wörtlich,
  gültige und ungültige Paketnamen je Weg, der Weg aus dem Fundort, die Wege einer CLI, und der Plan für
  jede Aktion mit `blocked`, `manual`, `sessions` und `stays`; ein Fall geht alle Verbindungen aus acht
  CLIs, drei Aktionen, fünf Wegen und mit und ohne laufende Sitzung durch und hält N34 fest. Dazu der
  Architekturtest `No_maintenance_pattern_carries_a_switch_that_skips_a_prompt` (N3).
- **Geprüft ist, welche Befehlszeile der Hub zeigen würde, nicht ein Lauf.** Kein Paketverwalter wurde
  gestartet, nichts installiert, aktualisiert oder entfernt. Die Muster sind an den Hilfetexten belegt
  (Befund oben), nicht daran, was sie tun.
- **Nicht gebaut:** niemand benutzt die Regeln. Dienst, Protokoll und Befehlszeile kennen weder Plan noch
  Wege (`harness.plan`, `harness.run`, `harness.setWay`, `harness.check`, `Session.maintenance`,
  `Harness.way` und `ways`: Schritte 8 und 9); die eingebauten Adapter nennen ihre Wege noch nicht; die
  Ausgabe der Auskunftsbefehle deutet noch niemand.

## Nachträge aus dem Bau von Schritt 8 (Verwaltung im Dienst) – N42 bis N50, zur Abnahme

Beim Bau von `harness.plan`, `harness.run`, `harness.setWay` und `harness.check` (2026-12-11) war an diesen
Stellen etwas festzulegen, das die Regeln 8 bis 13, 15 und 17 offen lassen.

- **N42 Die Verwaltungssitzung, genauer** (Regel 9). `profileId` ist leer, `harnessId` ist die CLI,
  `billing` fehlt, `maintenance` nennt CLI, Aktion und Weg. Sie läuft im Benutzerordner. Ihre Umgebung ist
  die des Dienstes ohne die Schlüsselvariablen des Abo-Schutzes und ohne die der CLI; der Hub setzt nichts
  dazu, auch nicht die Variablen, über die eine CLI in einer Sitzung den Hub findet. Beim Weg `eigen`
  startet das Programm der CLI, das der Dienst gefunden hat, sonst der Paketverwalter, wie der Dienst ihn
  findet. Ihr Zustand kommt nur aus Ausgabe und Ruhe; Signale gibt es in ihr nicht.
- **N43 In eine Verwaltungssitzung tippt der Hub nichts.** `session.sendText` ist für sie `-32005`, mit dem
  Hinweis, im Terminal der Sitzung zu antworten. `session.resume` ist `-32005`. Beendet der Nutzer sie mit
  `session.stop`, endet sie `failed` mit „vom Nutzer abgebrochen". Anhängen, Größe ändern und Entfernen
  gehen wie bei jeder Sitzung.
- **N44 Je CLI läuft höchstens eine Verwaltungssitzung.** Sie zählt zu den laufenden Sitzungen der CLI
  (Regeln 12 und 16): solange sie läuft, ist jeder weitere Plan für diese CLI gesperrt, auch
  „Installieren", und die CLI lässt sich nicht vergessen. Freigaben arbeitet der Dienst nacheinander ab.
- **N45 Plan und Freigabe lesen den Rechner neu**, nicht den bis zu eine Minute alten Stand. Die Freigabe
  vergleicht die gezeigte Befehlszeile Wort für Wort mit der, die sie in dem Moment baut; weicht ein Wort
  ab, ist das `-32018`, und die Meldung nennt, was der Hub jetzt ausführen würde. Führt der Hub nichts aus
  (`blocked` oder `manual`), ist die Freigabe `-32017` mit eben diesem Grund. Den eigenen Befehl einer CLI
  prüft die Freigabe ein zweites Mal auf einen Headless-Start (ADR 0001).
- **N46 Woher der Dienst den Ordner der globalen npm-Pakete kennt** (zu N40): `%APPDATA%\npm`. Er fragt
  `npm` nicht danach. Wer den Ordner verstellt hat, bekommt „Weg unbekannt" und nennt ihn selbst. Bekannt
  ist der Weg einer CLI, wenn der Dienst ihn sich gemerkt hat, sonst wenn der Fundort ihn zeigt – und nur,
  solange die CLI auf dem Rechner ist.
- **N47 `harness.setWay`.** Es gehen nur `npm` und `winget`, und nur ein Weg, für den die CLI ein Paket
  mit gültigem Namen nennt; alles andere ist `-32016` mit `field: "way"`. `null` nimmt die Angabe zurück,
  dann gilt wieder der Fundort. Derselbe Wert noch einmal ändert nichts und meldet nichts.
- **N48 Nach dem Ende einer Verwaltungssitzung** (Regel 13) liest der Dienst die CLIs neu und meldet
  `harness.changed`, ob der Befehl gelang oder nicht. Den Weg merkt er sich nur nach einem gelungenen
  Installieren über einen Paketverwalter (beendet mit Code 0). Ist die CLI danach nicht auf dem Rechner,
  vergisst er einen gemerkten Weg. Wird eine CLI aus dem Verzeichnis genommen, geht mit, was zu ihr gemerkt
  war. Endet der Dienst während der Sitzung, geschieht nichts davon.
- **N49 `harness.check`, genauer** (Regel 17). Auskunft gibt es für eine angeschaltete, installierte CLI
  mit bekanntem Weg `npm` oder `winget`, deren Paketverwalter auf dem Rechner ist; sonst `-32017` mit dem
  Grund. Die Anfrage geht an die Paketquelle und nennt nur den Paketnamen. Bei `npm` ist die neueste
  Fassung die erste Zeile der Ausgabe, die eine Fassung ist. Bei `winget` ist es in der Zeile mit der
  Paketkennung die Spalte hinter der installierten Fassung; zeigt `winget` „No installed package found",
  gilt die installierte Fassung als die neueste. Keine Antwort oder eine Ausgabe, die der Hub nicht deuten
  kann, ist `-32017`. `latest`, der Zeitpunkt und der gemerkte Weg stehen in der Ablage des Dienstes und
  überstehen seinen Neustart; nach der Auskunft meldet der Dienst `harness.changed`.
- **N50 Die eingebauten CLIs** nennen jetzt ihre Seite (`homepage`) und ihre Wege, wie der Befund zu Teil B
  sie belegt: Claude Code nur `claude update`; Codex `npm` mit `@openai/codex` und `codex update`; OpenCode
  `npm` mit `@opencode/cli`, `opencode upgrade` und `opencode uninstall`; AGY nichts.

### Nachweis zu Schritt 8

- `scripts/verify.ps1` am 2026-12-11: 1925 Tests, 1925 bestanden, 0 fehlgeschlagen, 0 übersprungen. Davon
  neu 53: `HarnessMaintenanceTests` (31 Fälle am ganzen Dienst) – Liste mit Weg und Wegen, Plan ohne Lauf,
  Freigabe als Sitzung mit Programm, Argumenten, Ordner und gestrichenen Schlüsselvariablen, `-32018` für
  fünf abweichende Befehlszeilen ohne einen Start, die Sperren, Neu-Lesen und gemerkter Weg nach dem Ende
  auch über einen Neustart des Dienstes, Abbruch, die liegengebliebene Sitzung, `harness.setWay` und
  `harness.check` für beide Paketverwalter; 21 Fälle in `MaintenanceRulesTests` zur zweiten
  Verwaltungssitzung und zum Deuten der Auskunft; der Architekturtest
  `Only_one_class_starts_a_maintenance_command`.
- **Erfundene Programme.** In den Tests sind `npm`, `winget` und die CLI „beispiel" Einträge auf einem
  erfundenen Rechner, und das Pseudo-Terminal ist eine Attrappe. Kein Test startet ein Programm.
- **Probe am eigenen Probedienst** (2026-12-11, eigener Datenordner und eigene Pipe, Entwicklungsstand aus
  `bin\Release`, nicht die ausgelieferte Fassung): eine erfundene Beschreibung „Probe-CLI" mit dem Programm
  `cmd` und dem eigenen Aktualisierungsbefehl `/c ver`. Der Plan zeigte `cmd /c ver`; die Freigabe mit einem
  angehängten `--force` gab `-32018`; die Freigabe des gezeigten Plans gab die Sitzung „Aktualisieren:
  Probe-CLI" im Benutzerordner, die mit Code 0 endete, danach kam `harness.changed`, und `session.resume`
  gab `-32005`. Für Claude Code, Codex, OpenCode und AGY wurden Pläne nur gezeigt, keiner freigegeben.
  `harness.check codex` fragte `npm` nach der neuesten Fassung von `@openai/codex` und bekam eine Antwort.
  Nichts wurde installiert, aktualisiert oder entfernt.
- **Nicht nachgewiesen:** ob `npm` und `winget` im Terminal des Dienstes laufen und ihre Rückfragen dort
  bedienbar sind (Schritt 10); ein echtes Installieren, Aktualisieren oder Entfernen (Schritt 11, beim
  Nutzer). Die Tabelle von `winget` mit der Spalte „Available" ist aus dem Aufbau der Tabelle ohne diese
  Spalte abgeleitet, nicht an einem echten Lauf gesehen: auf dem Rechner hatte kein geprüftes Paket ein
  Update offen.
- **Bekannte Grenzen.** `winget` sagt „No installed package found" auch dann, wenn die CLI gar nicht über
  `winget` installiert ist; nennt der Nutzer den falschen Weg, hält der Hub die installierte Fassung für
  die neueste. Nach einem Installieren über `winget` findet der laufende Dienst das Programm womöglich erst
  nach seinem Neustart, weil er den Suchpfad von seinem Start hat.
- **Nicht gebaut:** die Befehle `tirnanog cli install`, `update`, `remove`, `check` und `way` und die
  Spalten WEG und NEU (Schritt 9); alte und neue Fassung nach dem Aktualisieren zeigen (Regel 18, mit der
  Ansicht „CLIs"). Die Oberfläche kennt Verwaltungssitzungen nicht eigens: sie zeigt sie als Sitzung ohne
  Profilnamen.

## Nachträge aus dem Bau von Schritt 9 (Befehlszeile zur Verwaltung) – N51 bis N56, zur Abnahme

Beim Bau der Befehle `tirnanog cli install`, `update`, `remove`, `check` und `way` (2026-12-11) war an
diesen Stellen etwas festzulegen, das der Abschnitt „Befehlszeile" offen lässt.

- **N51 Was `install`, `update` und `remove` zeigen.** Vor der Rückfrage stehen der Weg, die Befehlszeile
  zum Kopieren, was bleibt (`stays`) und der Satz, dass der Befehl als Sitzung im Hub läuft und Rückfragen
  dort im Terminal zu beantworten sind. Nach der Freigabe nennt der Befehl die Kennung und den Titel der
  Sitzung und endet; er wartet nicht auf ihr Ende. Ob sie durch ist, zeigt `tirnanog ls --all`.
- **N52 Rückfrage und Endcodes.** „Ausführen? [j/N]": nur `j`, `ja`, `y` oder `yes` gibt frei. Abgelehnt
  an der Tastatur ist Endcode 0 mit „Nichts ausgeführt."; ohne Terminal und ohne `--yes` Endcode 1. Führt
  der Hub nichts aus (`blocked` oder `manual`), steht der Grund auf der Fehlerausgabe, dazu die Kennungen
  der laufenden Sitzungen, Endcode 1, und es wird nicht gefragt.
- **N53 `--json`.** Mit `--json` wird nicht gefragt; ohne `--yes` ist das ein falscher Aufruf (Endcode 2),
  wie bei `mcp apply`. Mit `--yes` ist die Ausgabe die Sitzung, oder – führt der Hub nichts aus – der Plan,
  wie der Dienst ihn gebaut hat, mit Endcode 1.
- **N54 `cli way <cli> --clear`** nimmt die Angabe zurück (`harness.setWay` mit `null`) und nennt den Weg,
  der danach gilt. `--way` und `--yes` gehören nur zu `install`, `update` und `remove`, `--clear` nur zu
  `way`; sonst ist der Aufruf falsch.
- **N55 `cli check` und die Spalte NEU.** `cli check` nennt die installierte und die neueste Fassung und,
  wenn sie sich unterscheiden, den Befehl zum Aktualisieren. In `cli ls` steht unter WEG der bekannte Weg
  oder `-`, unter NEU die neueste Fassung der letzten Auskunft, `aktuell`, wenn sie die installierte ist,
  oder `-` ohne Auskunft. Der Hub vergleicht nur auf Gleichheit, er ordnet Fassungen nicht. `tirnanog ls`
  zeigt bei einer Verwaltungssitzung `-` als Profil.
- **N56 Hinweis auf `cli way`, wo er hilft** (ergänzt N36 und N49). Ist der Weg unbekannt und nennt die CLI
  ein Paket mit gültigem Namen, nennt der Plan hinter dem „selbst" den Befehl `tirnanog cli way <cli> …`
  mit genau den Wegen, die sich nennen lassen. Nennt die CLI kein Paket (Claude Code), rät weder der Plan
  noch `harness.check` zu einem Weg; die Auskunft sagt dann, dass das Aktualisieren selbst zeigt, ob es
  etwas Neues gibt.

### Nachweis zu Schritt 9

- `scripts/verify.ps1` am 2026-12-11: 1969 Tests, 1969 bestanden, 0 fehlgeschlagen, 0 übersprungen. Davon
  neu 44: `ClisMaintenanceCommandTests` (43 Fälle am ganzen Dienst) – falsche Aufrufe ohne Dienst, Plan,
  Rückfrage und Start genau der gezeigten Befehlszeile, jede andere Antwort als Ja, ohne Terminal, `--yes`,
  `--json`, gesperrte und „selbst"-Pläne ohne Rückfrage, die laufende Sitzung, `way`, `check` und die
  Spalten von `cli ls` und `ls`; ein Fall in `MaintenanceRulesTests` zu N56. Geändert: eine Erwartung in
  `ClisCommandTests` (zwei Spalten mehr) und eine in `MaintenanceRulesTests` (der Text mit dem Hinweis).
- **Probe am eigenen Probedienst** (2026-12-11, eigener Datenordner und eigene Pipe, Entwicklungsstand aus
  `bin\Release`, nicht die ausgelieferte Fassung), mit der erfundenen „Probe-CLI" (`cmd`, eigener
  Aktualisierungsbefehl `/c ver`): `cli update probe` ohne Terminal zeigte den Plan, führte nichts aus
  (Endcode 1), und `ls --all` nannte keine Sitzung; erst danach `cli update probe --yes`, das die Sitzung
  „Aktualisieren: Probe-CLI" nannte, die `ls --all` als `exited` mit Profil `-` zeigte. Für Codex,
  OpenCode, Claude Code und AGY liefen die Befehle ohne `--yes`: Plan oder Grund gezeigt, nichts
  ausgeführt. `cli way codex npm` und `--clear` schrieben nur in die Ablage des Probedienstes. `cli check
  codex` fragte `npm` und meldete „aktuell"; `cli ls` zeigte danach `npm` und `aktuell`. Nichts wurde
  installiert, aktualisiert oder entfernt.
- **Nicht nachgewiesen:** die Rückfrage an einer echten Tastatur (in Tests über eine Eingabe-Attrappe, in
  der Probe gab es kein Terminal); die ausgelieferte Native-AOT-Fassung der Befehlszeile; ein Befehl, der
  auf einem echten Rechner wirklich etwas ändert (Schritt 11, beim Nutzer).
- **Nicht gebaut:** von der Befehlszeile aus lässt sich die Ausgabe einer Verwaltungssitzung nicht ansehen
  und eine Rückfrage nicht beantworten; das geht in der Oberfläche. Die Ansicht „CLIs" fehlt (V8).

## Nachtrag und Befund aus Schritt 10 (Paketverwalter im Pseudo-Terminal) – N57, zur Abnahme

- **N57 Die Ausgabe einer beendeten Verwaltungssitzung** (zu Regel 13, ändert `session.attach` aus Vertrag
  0002). Regel 13 sagt, eine gescheiterte Verwaltungssitzung stehe „mit ihrer Ausgabe" da. Der Bau von
  Schritt 8 hielt das nicht: der Dienst warf den Puffer am Ende der Sitzung weg, und wer nicht gerade
  zusah, bekam die Ausgabe nicht mehr. Jetzt behält der Dienst, was im Terminal einer Verwaltungssitzung
  stand, gleich wie sie endete. `session.attach` an eine beendete Verwaltungssitzung liefert diese Ausgabe
  (`replayBytes` nennt ihre Länge) und schließt den Datenkanal; Eingaben nimmt er nicht an. Die Ausgabe
  liegt nur im Speicher des Dienstes, höchstens so groß wie der Puffer einer Sitzung: sie geht mit
  `session.remove` und mit dem Ende des Dienstes. Für Sitzungen mit einer CLI ändert sich nichts;
  `session.attach` an eine solche beendete Sitzung bleibt `-32005`. Die Oberfläche zeigt für eine beendete
  Verwaltungssitzung diese Ausgabe statt des Hinweises, der Dienst halte sie nur, solange die Sitzung läuft.

### Befund zu Schritt 10

Probe am eigenen Probedienst (2026-12-11, eigener Datenordner und eigene Pipe, Entwicklungsstand aus
`bin\Release`, nicht die ausgelieferte Fassung), `npm` 11.12.1 und `winget` 1.30.320. Zwei erfundene
Beschreibungen mit dem Programm `npm` und `winget`, deren eigener Aktualisierungsbefehl `--version` ist;
freigegeben wurden nur `npm --version` und `winget --version`.

| Befehl | Was der Dienst startet | Ende | Im Terminal der Sitzung | In der Konsole |
|---|---|---|---|---|
| `npm --version` | ein Skript (`npm.cmd`; der Fenstertitel `npm` stammt daraus) | `exited`, Code 0, unter 1 s | `11.12.1` | `11.12.1` |
| `winget --version` | ein App-Alias (`winget.exe`, das auf das Paket des App-Installers zeigt) | `exited`, Code 0, unter 1 s | `v1.30.320` | `v1.30.320` |

Beide laufen im Pseudo-Terminal des Dienstes wie in einer Konsole: sie starten, schreiben ihre Ausgabe ins
Terminal und enden mit Code 0. Regel 9 braucht dafür keine Änderung. Die Ausgabe wurde nach dem Ende über
`session.attach` gelesen (N57). Nichts wurde installiert, aktualisiert oder entfernt.

### Nachweis zu Schritt 10

- `scripts/verify.ps1` am 2026-12-11: 1971 Tests, 1971 bestanden, 0 fehlgeschlagen, 0 übersprungen. Davon
  neu 2 in `HarnessMaintenanceTests`: die beendete Verwaltungssitzung liefert ihre Ausgabe und verliert sie
  mit `session.remove`; eine beendete Sitzung einer CLI behält keine.
- **Oberfläche am eigenen Probedienst** (2026-12-11, Entwicklungsstand): eine erfundene „Probe-CLI", deren
  Aktualisierungsbefehl `cmd /c dir` auf einen Ordner ist, den es nicht gibt. Die Sitzung endete `failed`
  mit Code 1, bevor die Oberfläche gestartet war. Danach gewählt, zeigte ihr Terminal „Datei nicht
  gefunden" und „[Die Sitzung ist beendet.]", der Kopf „fehlgeschlagen: Exit-Code 1" (Bild des Fensters,
  nicht im Repository). „Starten" wurde nicht gedrückt.
- **Nicht nachgewiesen:** ob eine **Rückfrage** eines Paketverwalters im Terminal der Sitzung bedienbar ist
  (Lizenz, Quellenvereinbarung, Benutzerkontensteuerung) – `--version` fragt nichts; das zeigt erst ein
  echter Lauf (Schritt 11, beim Nutzer). Ebenso ein langer Lauf mit Fortschrittsanzeige.
- **Bekannt:** die Oberfläche zeigt bei einer Verwaltungssitzung noch einen leeren Profilnamen (in der
  Liste und im Feld „Profil"); das gehört zur Ansicht „CLIs".

## Befund zu Teil C (Schritt 12: Bindung mit Grundpfad und Schlüssel) – N58 bis N63, abgenommen am 2026-12-11

Der Nutzer hat N58 bis N63 am 2026-12-11 abgenommen („N58 bis N63 sind abgenommen"). Sie gelten damit wie
die Regeln 19 bis 25.

Erhoben am 2026-12-11 an Claude Code 2.1.345, Codex 0.177.1 und OpenCode 2.2.5. Vier Arten von Belegen:

- **Hilfetexte** (`--help`) der drei CLIs.
- **Dokumentation der Anbieter**, gelesen am selben Tag: zu Claude Code die Seiten zum Gateway (Übersicht,
  Einrichtung, Protokoll) und zu den Umgebungsvariablen; zu Codex die Seiten zur Konfiguration (Referenz,
  Fortgeschrittenes) und zu den Befehlen; zu OpenCode die Seiten zu Konfiguration, Anbietern und
  Befehlszeile sowie das Schema der Konfiguration. Lange Seiten wurden zum Teil nur als Zusammenfassung
  gelesen; wo ein Punkt daran hängt, steht er unten unter „Nicht nachgewiesen".
- **Die Programmdateien**, nach Namen durchsucht (kommt ein Name darin vor, welche Meldung steht daneben).
- **Zwei Proben mit Auskunftsbefehlen** in verlegten Ordnern (`XDG_*` und `CODEX_HOME` im Arbeitsordner der
  Probe, gestartet aus einem leeren Ordner): `opencode debug config --standalone`,
  `opencode models --standalone` und `codex debug models`, je mit einer erfundenen Quelle, die es nicht
  gibt (`http://127.0.0.1:9/v1`, bei Codex auch `https://quelle.example/api/v1`), und einer Probe-Variable
  mit einem Probewert.

Keine CLI lief mit einem Modell, keine wirkliche Quelle wurde angesprochen, kein Schlüssel wurde gesetzt
oder gelesen, nichts wurde installiert. Die Einstellungen und die Anmeldung des Nutzers wurden nicht gelesen;
nach den Proben lief kein Prozess mehr, den sie gestartet hatten.

**Die Antwort auf die Frage aus Regel 23:**

| CLI | Spricht | Adresse mit Grundpfad | Schlüssel | Belegt an |
|---|---|---|---|---|
| Claude Code | nur `anthropic` | `ANTHROPIC_BASE_URL`; `/v1/messages` hängt Claude Code selbst an | **Wert unter eigenem Namen:** `ANTHROPIC_AUTH_TOKEN` (geht als `Authorization: Bearer`). Eine Variable, die einen Namen nimmt, nennt die Dokumentation nicht | Dokumentation; alle Namen stehen in der Programmdatei |
| Codex | nur `openai-responses` | `base_url` des eigenen Anbieters, der Grundpfad gehört hinein | **Name:** `env_key` nennt die Variable | Dokumentation, Hilfetext, Probe |
| OpenCode | heute `openai-chat` | `options.baseURL` des eigenen Anbieters, der Grundpfad gehört hinein | **Name:** `{env:NAME}` als Wert von `options.apiKey` | Dokumentation, Probe |

Im Einzelnen:

- **Claude Code.** Ein Gateway muss laut Dokumentation das Format „Anthropic Messages" anbieten (oder die
  Formate von Bedrock und Vertex); ein OpenAI-Format nennt sie nicht. `ANTHROPIC_API_KEY` ginge als
  `x-api-key`, fragt im Terminal aber einmal nach und ist eine Schlüsselvariable des Abo-Schutzes: sie
  bleibt gesperrt. Es gäbe einen Weg ohne Wert im Dienst – die Einstellung `apiKeyHelper`, ein Befehl, der
  den Schlüssel ausgibt und alle fünf Minuten neu läuft; er ist nicht vorgeschlagen (N58). Die
  Dokumentation sagt außerdem: solange eine solche Variable gesetzt ist, gelten die Grenzen des Abos
  nicht, und abgerechnet wird beim Inhaber des Schlüssels – das ist Regel 22.
- **Codex.** `wire_api='chat'` lehnt 0.177.1 ab („`wire_api = "chat"` is no longer supported", Exit-Code 1);
  damit ist bestätigt, was Regel 25 sagt. Mit `env_key` und einem Grundpfad in `base_url` lief der
  Auskunftsbefehl durch (Exit-Code 0), auch wenn die genannte Variable nicht gesetzt war; für diesen Fall
  kennt die Programmdatei die Meldung „Missing environment variable". Ein unbekanntes Feld hinter `-c`
  lehnt Codex immer ab (Exit-Code 1), ebenso einen Anbieter namens `openai` („reserved built-in provider
  IDs"); `tirnanog` ist frei.
- **OpenCode.** In der Konfiguration aus `OPENCODE_CONFIG_CONTENT` wird `{env:NAME}` ersetzt: an einem
  Feld, das OpenCode offen anzeigt, stand der Probewert, bei nicht gesetzter Variable nichts. Den
  Schlüssel selbst zeigt `debug config` als `***`. Die Form, die der Hub heute schreibt (`provider`, `npm`,
  `options`, `enabled_providers`), nimmt 2.2.5 an und übersetzt sie in seine neue (`providers`, `package`,
  `settings`, `policies`); `models` nannte danach nur `tirnanog/<modell>`. Ohne die Beschränkung standen
  zwölf weitere Modelle eines anderen Anbieters in der Liste – sie bleibt nötig.

**Nachträge:**

- **N58 Claude Code an einer Quelle der Art `compatible`** (nur `anthropic`): wie B2 aus Vertrag 0004,
  mit zwei Unterschieden. Die Adresse ist Endpunkt und Grundpfad **ohne** das `/v1` am Ende; der Grundpfad
  muss deshalb auf `/v1` enden, sonst bindet Claude Code nicht, mit Grund. Und hat die Quelle eine
  Schlüsselvariable, bekommt `ANTHROPIC_AUTH_TOKEN` für diese Sitzung deren Wert (Regel 23, zweiter Fall);
  ohne Schlüsselvariable bleibt der Platzhalter aus B2. `apiKeyHelper` benutzt der Hub nicht: der Befehl
  liefe über die Shell des Nutzers, und wie er sich neben einer Abo-Anmeldung verhält, ist nicht belegt.
- **N59 Eine Modell-Variable mehr** (ändert B2 aus Vertrag 0004, gilt auch für Quellen auf diesem
  Rechner): zu den Variablen, die der Adapter auf das gewählte Modell setzt, kommt
  `CLAUDE_CODE_AUTO_MODE_MODEL` (laut Dokumentation ab 2.1.302). Ohne sie ginge für die Prüfung im
  Auto-Modus eine Claude-Kennung an die Quelle.
- **N60 Codex an einer Quelle der Art `compatible`** (nur `openai-responses`): wie B4, der eigene Anbieter
  über `-c model_providers.tirnanog.…` mit `base_url` aus Endpunkt und Grundpfad, `wire_api='responses'`
  und, wenn die Quelle eine Schlüsselvariable hat, `env_key='<Name>'`. Der Dienst liest den Wert nicht;
  die Variable bleibt in der Umgebung der Sitzung.
- **N61 OpenCode an einer Quelle der Art `compatible`** (nur `openai-chat`): wie B5, in derselben Form wie
  heute, mit `options.baseURL` aus Endpunkt und Grundpfad und, wenn die Quelle eine Schlüsselvariable hat,
  `options.apiKey` mit dem Wert `{env:<Name>}`. Der Dienst liest den Wert nicht; in der Konfiguration, die
  er der Sitzung mitgibt, steht nur der Name.
- **N62 Der Wert geht nie durch einen Adapter.** Ein Adapter nennt in seiner Bindung höchstens „diese
  Variable bekommt den Wert der Schlüsselvariable der Quelle" (Claude Code: `ANTHROPIC_AUTH_TOKEN`;
  beschriebene CLIs: wo `{key}` steht). Den Wert liest erst der Dienst, unmittelbar beim Start, und setzt
  ihn nur in die Umgebung des gestarteten Prozesses. Bei Codex und OpenCode liest er ihn gar nicht und
  prüft nur, dass die Variable gesetzt ist (Regel 23).
- **N63 Nicht jetzt: OpenCode in den anderen Sprachen.** Die Dokumentation von OpenCode nennt auch Pakete
  für `openai-responses` und für das Anthropic-Format. Der Adapter bleibt bei `openai-chat`; mehr wäre ein
  eigener Nachtrag mit eigenem Beleg.

**Bekannt:**

- **`-c` trägt bei Codex den Vermerk „Deprecated"** („Override a legacy configuration key"). 0.177.1 liest
  es noch (Probe); die Dokumentation nennt den Vermerk nicht. B4 und N60 hängen daran. Der Ersatz wäre eine
  Datei `<name>.config.toml` im Ordner von Codex (`--profile`), also eine Datei des Hubs in den
  Einstellungen des Nutzers; das ist nicht vorgeschlagen.
- **Die Form der OpenCode-Konfiguration ist im Schema als veraltet markiert** (`provider`,
  `enabled_providers`). 2.2.5 übersetzt sie (Probe). Fällt sie weg, braucht B5 die neue Form.
- **Anthropic unterstützt laut Dokumentation nicht, Claude Code über ein Gateway an fremde Modelle zu
  leiten.** Das ist eine Aussage zur Unterstützung, keine Sperre; sie gilt auch für B2.

**Nicht nachgewiesen:**

- Eine Sitzung an einer Quelle im Netz, mit oder ohne Schlüssel: das zeigt Schritt 15, beim Nutzer.
- Ob Claude Code eine Adresse mit Pfad davor annimmt (Grundpfad `/api/v1` statt `/v1`); die Dokumentation
  sagt dazu nichts.
- Was Codex mit `env_key` wirklich schickt (die Dokumentation nennt den Kopf nicht) und dass es an einem
  eigenen Anbieter die Anmeldung des Abos nicht mitschickt (laut Zusammenfassung der Referenz ist
  `requires_openai_auth` in der Vorgabe aus).
- Ob Mammouth oder Open WebUI eine Sprache anbieten, die Claude Code oder Codex brauchen; nach Regel 25
  geht dort heute nur OpenCode.
- `OPENCODE_CONFIG_CONTENT` steht in keiner der gelesenen Seiten; belegt ist es an der Programmdatei und
  an der Probe.

## Nachträge aus dem Bau von Schritt 14 (die Art `compatible`) – N64 bis N72, zur Abnahme

Gebaut sind die Regeln 19 bis 25 mit N58 bis N63. Was der Bau darüber hinaus festlegen musste:

- **N64 Die Adresse im Einzelnen** (zu Regel 19). Abgelegt wird `schema://rechner[:port]`: der Name in
  Kleinbuchstaben, der Port nur, wenn er nicht der übliche ist, ohne Schrägstrich am Ende. Ein Pfad in der
  Adresse wird abgelehnt – er gehört in den Grundpfad. Der Rechner ist eine Adresse in Ziffern (IPv4, IPv6
  ohne Zone) oder ein Name aus Buchstaben, Ziffern, Punkt und Bindestrich. **`http` an einen Namen geht
  nur für `localhost`:** der Hub löst keine Namen auf und kann deshalb nicht prüfen, ob hinter
  `heimserver` ein privates Netz liegt. Im Heimnetz heißt das: die Adresse in Ziffern oder `https`.
- **N65 Der Grundpfad im Einzelnen** (zu Regel 19). Fehlt er, gilt `/v1`. Ein Schrägstrich am Ende fällt
  weg; `/` allein heißt „kein Pfad". Leere Teile (`//`), `.` und `..` werden abgelehnt, ebenso mehr als
  100 Zeichen.
- **N66 Der Name der Schlüsselvariable im Einzelnen** (zu Regel 23). Er beginnt nicht mit einer Ziffer,
  hat höchstens 64 Zeichen und beginnt nicht mit `TIRNANOG_` (die gehören dem Hub). In `source.update`
  nimmt ein leerer Name den Schlüssel weg; ein fehlender lässt ihn stehen.
- **N67 Die neuen Felder gibt es nur bei `compatible`.** `basePath`, `keyVariable`, `apis` und `toolCalls`
  an einer Quelle anderer Art werden mit dem Feld abgelehnt (`-32011`), nicht überlesen: sonst stünde eine
  Angabe da, die nichts bewirkt. Bei `compatible` ist `apis` beim Anlegen Pflicht (mindestens eine der
  drei Sprachen, jede einmal), und `toolCalls` ist ohne Angabe `true`.
- **N68 Eine Adresse, mehrere Grundpfade** (ändert Vertrag 0004: eine Adresse trägt eine Quelle). Zwei
  Quellen der Art `compatible` dürfen dieselbe Adresse haben, wenn ihr Grundpfad verschieden ist – ein
  Dienst, der unter einem Pfad OpenAI und unter einem anderen Anthropic spricht, sind zwei Quellen. Gleiche
  Adresse und gleicher Grundpfad werden abgelehnt wie bisher.
- **N69 Ändern und Laden.** `scope` steht nie für sich in der Ablage: der Dienst leitet es beim Anlegen,
  beim Ändern und bei jedem Start aus der Adresse ab. Eine Quelle mit Programm kann nicht ins Netz ziehen
  (Regel 24); erst das Programm leeren. Ändert sich Adresse oder Grundpfad, vergisst der Dienst den alten
  Stand. Eine abgelegte Quelle, die die Prüfung nicht mehr besteht, führt der Dienst nicht – wie bisher
  eine Quelle unbekannter Art.
- **N70 `compatible` auf diesem Rechner** (zu den Regeln 20 und 21). Jede Antwort heißt `running`; Modelle
  liest der Dienst nur aus einer Liste im OpenAI-Format. Gibt die Quelle keine Liste heraus (etwa weil sie
  ohne Schlüssel 401 antwortet), gilt der getippte Name wie im Netz. Gibt sie eine heraus, muss das Modell
  darin stehen, wie bei jeder Quelle auf diesem Rechner. Die eine Klasse, die HTTP spricht, fragt an einer
  Adresse, die nur als `compatible` gilt (`https` oder ohne Port), ausschließlich `<basePath>/models`.
- **N71 Gründe am Profil und beim Start** (zu den Regeln 23 und 25). Geprüft wird in dieser Reihenfolge:
  spricht die CLI die Quelle (bei Claude Code mit dem Grund aus N58, der den Grundpfad nennt) – ist die CLI
  da – ist die Schlüsselvariable gesetzt – und nur auf diesem Rechner: läuft die Quelle, führt sie das
  Modell. Fehlt die Variable, heißt der Grund: „Die Variable … mit dem Schlüssel der Quelle … ist nicht
  gesetzt. Setze sie und starte den Dienst neu: er kennt nur, was bei seinem Start gesetzt war." Der
  Dienst liest seine eigene Umgebung; eine Variable, die nach seinem Start gesetzt wird, sieht er nicht.
  Beim Start der Sitzung prüft er noch einmal: fehlt die Variable jetzt, startet kein Prozess (`-32003`).
  `source.start` und `source.stop` an einer Quelle im Netz antworten mit `-32012`: „Eine Quelle im Netz
  startet und stoppt der Hub nicht."
- **N72 Die Schnittstelle der Adapter** (ändert Vertrag 0003, folgt aus N62). `SourceInfo` bekommt
  `BasePath` und `KeyVariable`. `SourceBinding` und `LaunchSpec` bekommen `Secrets`: je Variable der CLI
  der **Name** der Schlüsselvariable, deren Wert der Dienst beim Start einsetzt. `IHarnessAdapter` bekommt
  `BindProblem(source)`: der Grund, wenn die CLI die Sprache spräche, die Quelle aber so nicht nutzen kann.
  Ein Adapter sieht den Wert nie.

**Bekannt:**

- Eine Sitzung erbt die Umgebung des Dienstes. Bei Claude Code steht der Wert deshalb zweimal in der
  Umgebung des Prozesses: unter dem Namen des Nutzers und unter `ANTHROPIC_AUTH_TOKEN`.
- `ANTHROPIC_AUTH_TOKEN` steht nicht in der Liste der Schlüsselvariablen des Abo-Schutzes (Vertrag 0003),
  obwohl Claude Code es laut Dokumentation der Anmeldung des Abos vorzieht. Ein Abo-Profil, in dessen
  Umgebung diese Variable steht, liefe also nicht über das Abo. Das ist nicht geändert; es wäre eine
  Änderung an einer abgenommenen Liste.

### Nachweis zu Schritt 14

- `scripts/verify.ps1` am 2026-12-12: 2097 Tests, 2097 bestanden, 0 fehlgeschlagen, 0 übersprungen. Davon
  neu 126 Fälle in `NetworkSourceTests`: die Regeln im Kern (Adresse, Grundpfad, `scope`, Name der
  Schlüsselvariable, Sprachen), die Bindung je CLI nach N58 bis N62, der Dienst über die Pipe (anlegen,
  ablehnen mit Feld, ändern, Neustart, nie eine Anfrage ins Netz, weder Start noch Stopp), Profile
  (`remote`, getippter Name, Gründe) und der Start einer Sitzung. Geändert sind drei Erwartungen: die
  vierte Art im Katalog (`SourceRulesTests`), die sechste Modell-Variable nach N59 (`ProfileBindingTests`)
  und die Arten der Oberfläche, die `compatible` erst mit Schritt 17 anbietet (`SourceBoardTests`).
- **Der Wert der Schlüsselvariable** (ein erfundener Wert in einer erfundenen Variable): steht bei Claude
  Code genau in der Umgebung des gestarteten Prozesses unter `ANTHROPIC_AUTH_TOKEN` und sonst in keinem
  Argument, keiner anderen Variable, keiner Textdarstellung, keiner Antwort und keiner Mitteilung des
  Dienstes und in keiner Datei unter dem Datenordner (Ablage, Protokoll, Aufzeichnung der Signale,
  Startdateien; gesucht in UTF-8 und UTF-16) – der Name dagegen steht in der Ablage. Bei Codex und
  OpenCode gibt der Dienst nur den Namen weiter. Kein Adapter gibt den Wert zurück, auch wenn er die
  Variable lesen könnte.
- **HTTP nur an diesen Rechner:** die Klasse `HttpSourceProbe` lehnt jede Adresse außerhalb ab (`https` im
  Netz, private Netze, IPv6), bevor sie eine Verbindung öffnet, und fragt unter einem anderen Grundpfad
  nichts als `<basePath>/models`, mit `GET` und ohne Schlüssel-Kopfzeile (gegen einen Server im Test).
- **Probe am eigenen Probedienst** (2026-12-12, eigener Datenordner und eigene Pipe, Entwicklungsstand aus
  `bin\Release`): drei erfundene Quellen – eine im Netz (`https://api.mammut.example`) und zwei an einem
  Horcher auf diesem Rechner unter `/api` (gibt eine Liste) und `/geschuetzt` (antwortet 401). Die Quelle
  im Netz blieb `unknown` mit „Im Netz: der Hub fragt nicht."; die beiden anderen wurden `running`, mit
  zwei Modellen und mit keinem. Sieben falsche Angaben wurden mit ihrem Feld abgelehnt. Ohne die
  Schlüsselvariable waren die Profile über die Quellen mit Schlüssel nicht startbar und nannten die
  Variable; nach einem Neustart des Probedienstes mit gesetzter Variable waren sie startbar, mit
  Abrechnung `remote` im Netz und `local` auf diesem Rechner. Im Datenordner stand der Wert in keiner
  Datei, der Name in einer. Beim Horcher kamen nur `GET /api/models` und `GET /geschuetzt/models` an, je
  viermal, ohne Schlüssel-Kopfzeile. Es lief keine Sitzung und keine CLI mit einem Modell.
- **Nicht nachgewiesen:** eine Sitzung über eine Quelle im Netz (Schritt 15, beim Nutzer); dass der Dienst
  wirklich keine Verbindung ins Netz öffnet, ist an der Probe-Klasse und an der Attrappe im Test gezeigt,
  nicht an einem Mitschnitt des Netzes; die ausgelieferte Native-AOT-Fassung.
- **Nicht gebaut:** Die Art `compatible` lässt sich bisher nur über `source.add` an der Pipe anlegen. Die
  Oberfläche bietet sie erst mit Schritt 17 an, und einen Befehl `tirnanog source add` sieht der Vertrag
  nicht vor. Für Schritt 15 braucht es eines von beiden.

## Nachträge aus dem Bau von Schritt 17 (Ansicht „CLIs", Art „kompatibel" in der Oberfläche) – N73 bis N84, zur Abnahme

Gebaut ist Variante A aus V8. Was der Vertrag dazu nicht sagt oder was der Bau anders macht:

- **N73 Was die Liste zeigt.** Die Gruppen „Eingebaut" (in der Reihenfolge des Dienstes), „Katalog" und
  „Eigene" (nach Namen). Das Terminal ohne CLI (`generic`) steht nicht darin: an ihm gibt es nichts zu
  verwalten. Unter dem Namen steht ein Wort – „an", „aus", „Update <Fassung>", „nicht installiert",
  „ungültig" – und im Kopf der Liste die Zahl, mit den bekannten Updates („7 · 1 Update").
- **N74 Der Schalter** (zu Regel 14) wirkt sofort und ohne Plan. Eine abgeschaltete CLI zeigt außer dem
  Schalter keinen Handgriff: „Installieren", „Aktualisieren", „Entfernen" und „Nach Updates sehen" fehlen
  oder sind gesperrt, weil der Dienst sie nicht sucht (N28) und jeden Plan ablehnt. Ohne das stünde an
  einem abgeschalteten Codex groß „Installieren …".
- **N75 Der Plan** (zu den Regeln 8 und 9) ist eine eigene Karte unter dem Kopf. „Ausführen" schickt genau
  den gezeigten Befehl (`harness.run`); lehnt der Dienst ab, steht der Grund in der Karte. Ist der Plan
  gesperrt oder von Hand zu erledigen, steht der Grund da und kein „Ausführen". Der Plan gilt der CLI, für
  die er gebaut wurde: ein Wechsel der Auswahl und jeder andere Handgriff schließt ihn. Nach der Freigabe
  zeigt die Oberfläche die Sitzung.
- **N76 Alte und neue Fassung** (Regel 18) zeigt die Ansicht nur für ein Aktualisieren, das aus ihr
  freigegeben wurde, und nur solange das Fenster offen ist: „Aktualisiert von a auf b." oder „Nach dem
  Aktualisieren ist die Fassung dieselbe: a." Ein Aktualisieren über die Befehlszeile zeigt sie nicht.
- **N77 Der MCP-Eintrag vor dem Entfernen** (Regel 15: „die Oberfläche bietet es an") ist ein Satz im Plan,
  der auf die Ansicht „Abgleich" zeigt, kein eigener Knopf. Er steht nur bei CLIs, bei denen der Hub einen
  MCP-Eintrag pflegen kann.
- **N78 Wege.** An einer Zeile unter „Wege" steht „Darüber installieren …" (fehlende CLI, der Weg ist auf
  dem Rechner da) oder „Diesen Weg nennen" (`harness.setWay`, installierte CLI ohne diesen Weg). Einen
  genannten Weg zurücknehmen geht nur mit `tirnanog cli way <cli> --clear`; einen Knopf dafür gibt es nicht.
- **N79 „+ CLI" und „Vergessen …".** „+ CLI" nimmt eine JSON-Datei bis 64 KiB und schickt ihren Inhalt an
  `harness.describe`; was der Dienst daran ablehnt, steht in der Meldezeile des Fensters. „Vergessen …"
  fragt nach und sagt, was bleibt. Die Seite einer CLI steht als Text zum Markieren da, nicht als Link:
  die Oberfläche öffnet keinen Browser.
- **N80 Verwaltungssitzungen** heißen in der Liste der Sitzungen und im Feld „Profil" „Verwaltung · <Weg>"
  (etwa „Verwaltung · npm"). Bisher stand dort ein leerer Profilname.
- **N81 „Quellen": die Art „Kompatibel".** Der Dialog zeigt bei ihr Grundpfad, die drei Sprachen als
  Haken, „reicht Werkzeugaufrufe durch" und den Namen der Schlüsselvariable; den Wert nimmt er nicht an.
  Liegt die Adresse im Netz, fehlen Programm und Argumente, und ein Satz sagt, dass der Hub sie nie fragt
  und nicht startet. Die Seite der Quelle bekommt den Abschnitt „Verbindung" (liegt wo, Aufrufe an,
  Sprachen, Schlüssel). Eine Quelle im Netz trägt statt eines Zustands die Marke „im Netz" in der
  Warnfarbe und hat weder „Starten" noch „Stoppen" noch „Neu fragen". Die Oberfläche prüft die Eingabe mit
  den Regeln des Kerns (N64 bis N66); der Dienst prüft dasselbe noch einmal. Der Dialog ist nie höher als
  der Bildschirm: darüber rollen die Felder, Grund und Knöpfe bleiben stehen.
- **N82 Profile.** Für eine Quelle, die der Hub nicht fragt, trägt man das Modell von Hand ein; der Dialog
  sagt das. Eine beschriebene CLI darf im Dialog jede Quelle und ein Modell wählen, mit dem Zusatz „ob
  <Name> damit reden kann, prüft der Dienst": die Oberfläche kennt die Beschreibung nicht (Vertrag 0001).
  Für Claude Code sperrt sie eine Quelle, deren Grundpfad nicht auf `/v1` endet, mit dem Grund aus N61.
  Die Marke in der Liste der Profile ist kurz („Netz", „eigene Anmeldung", „dein Abo", „lokal"), damit der
  Name daneben lesbar bleibt; die Seite des Profils nennt die Quelle („über <Quelle> ins Netz"). Hat die
  Quelle eine Schlüsselvariable, sagt die Seite, dass nur die Sitzung den Schlüssel bekommt und der Hub
  alle anderen Schlüsselvariablen entfernt.
- **N83 Kennzeichnung an der Sitzung.** Im Kontext steht hinter dem Profil, worüber die Sitzung läuft, in
  der Farbe ihrer Marke: Abo blau, lokal grün, „über die Quelle ins Netz" und „eigene Anmeldung der CLI"
  in der Warnfarbe. N13 bleibt damit stehen: mit V8 ist für „eigene Anmeldung" keine eigene Farbe gewählt.
- **N84 Bedienhilfen.** Der Schalter „An" und die Haken im Dialog „Quelle" hängen am Zustand, nicht am
  Klick: ein Vorleseprogramm legt sie um, ohne zu klicken. Der Schalter ist neu in `Theme.xaml` (Stil
  `Switch`), samt Rahmen für die Tastatur.

Damit erledigt sind die Vermerke „eine Ansicht „CLIs" gibt es nicht" (Schritt 3), „einen Schalter in der
Oberfläche gibt es nicht" (Schritt 4), „alte und neue Fassung zeigen" und „Sitzung ohne Profilnamen"
(Schritte 8 und 10) und „die Oberfläche bietet `compatible` erst mit Schritt 17 an" (Schritt 14).

### Nachweis zu Schritt 17

- `scripts/verify.ps1` am 2026-12-12: 2162 Tests, 2162 bestanden, 0 fehlgeschlagen, 0 übersprungen. Davon
  neu 65: `CliBoardTests` (51 Fälle: Stand, Zeilen, Marken, Handgriffe, Wege, Plan, Fassung vor und nach
  einem Lauf, Name der Verwaltungssitzung), 8 in `SourceBoardTests` (Quelle im Netz, „Verbindung", Eingabe
  der Art „kompatibel", Anlegen und Ändern, Grundpfad für Claude Code gegen `ClaudeAdapter.BindProblem`)
  und 6 in `ProfileBoardTests` (Quelle im Netz, Schlüsselvariable, getipptes Modell, beschriebene CLI,
  kurze Marke). Geändert ist eine Erwartung: die Oberfläche kennt jetzt alle vier Arten des Katalogs.
- **Kontrast** (gerechnet, 23 Paare aus `Theme.xaml`): alle Schrift mindestens 6,3:1; der Schalter 3,6:1
  (Rand der Spur, aus), 6,3:1 (Knopf, aus), 7,8:1 (Spur, an) und 8,4:1 (Knopf, an). Unter 3:1 liegen nur
  zwei Ränder, die nichts tragen: der Rand der Plan-Karte (2,4:1) und der um den Befehl (1,3:1).
- **Am Fenster** (2026-12-12, Entwicklungsstand aus `bin\Release` an einem eigenen Probedienst mit eigenem
  Datenordner, eigener Pipe und eigenem Katalog; Bild über `PrintWindow`, Handgriffe über UI Automation,
  1320 × 860 und 940 × 560). Zwei erfundene CLIs: „npm-Probe" (eigene Beschreibung, ihr
  Aktualisierungsbefehl ist `npm --version`) und „Katalog-Probe" (ein Programm, das es nicht gibt, mit
  den Wegen npm und winget).
  - Liste in drei Gruppen, Seite mit Marken („Abo" an den eingebauten, „eigene Anmeldung" an den
    beschriebenen), „Kann" und „Wege".
  - Plan „Aktualisieren" der npm-Probe zeigte `npm --version`; nach „Ausführen" lief genau das als
    Sitzung (Ausgabe `11.12.1`, beendet), sie hieß „Verwaltung · eigener Befehl", und die Seite sagte
    „Nach dem Aktualisieren ist die Fassung dieselbe: 11.12.1."
  - Plan „Installieren" der Katalog-Probe zeigte `npm install --global tnn-probe-gibt-es-nicht` und
    wurde **nicht** freigegeben.
  - Schalter über die Bedienhilfen umgelegt: `cli ls` am Probedienst zeigte AN „nein", die Seite
    „abgeschaltet" ohne „Installieren …"; zurückgelegt wieder „ja".
  - „Nach Updates sehen" an Codex (Weg npm): „aktuell", „Nach Updates gesehen gerade eben." Es ist eine
    Auskunft der Paketquelle; aktualisiert wurde nichts.
  - „Vergessen …" an der npm-Probe: danach führte der Probedienst weder die CLI noch ihr festes Profil.
  - „Quellen": „Mammut Probe" (`https://api.mammut.example`, Schlüsselvariable nur als Name) eingetragen:
    Marke „im Netz", keine Knöpfe zum Starten, Stoppen oder Fragen, „Verbindung" mit `…/v1`. Ein
    kleingeschriebener Name der Variable sperrte „Eintragen" mit dem Grund. „Lokal Probe"
    (`http://127.0.0.1:39999`, Grundpfad `/api`, dort lauscht nichts) eingetragen: mit „Neu fragen" wie
    die anderen Arten. Dialog 857 Pixel hoch im Netz, 716 beim Bearbeiten auf diesem Rechner.
  - „Profile": Claude Code über „Mammut Probe" mit getipptem Modell angelegt. Die lokale Quelle war mit
    Grund gesperrt (spricht kein Anthropic Messages); das Profil trägt „Netz" und ist nicht startbar, weil
    die Variable nicht gesetzt ist – mit genau diesem Grund. Gestartet wurde es nicht.
  - Sitzung des Profils der npm-Probe (über `tirnanog new`, `npm` ohne Argumente, endet mit Code 1): im
    Kontext „npm-Probe (eigene Anmeldung) · eigene Anmeldung der CLI", der zweite Teil in der Warnfarbe.
  - Auf dem Rechner wurde nichts installiert, aktualisiert oder entfernt; es lief keine CLI mit einem
    Modell. Aus der Probe behoben: der Schalter und die Haken reagierten nur auf einen Klick (N84), eine
    abgeschaltete CLI bot „Installieren …" an (N74), „im Netz" und „Netz" standen doppelt (N81), die
    lange Marke drückte den Namen des Profils zusammen (N82).
- **Befund ohne Änderung:** Zeilen, die eine Ansicht neu aufbaut (unter „Kann" und „Wege", ebenso die
  Angaben in „Profile"), meldet UI Automation einem Programm, das nicht auf Änderungen horcht, zeitweise
  als nicht sichtbar; nach einem Wechsel der Auswahl stimmen sie. Im Bild fehlt nichts. Ob ein
  Vorleseprogramm sie liest, ist nicht geprüft. Die Zeilen der Ansicht „CLIs" entstehen nur neu, wenn
  sich ihr Inhalt ändert.
- **Nicht geprüft:** „+ CLI" am Fenster (der Dateidialog des Systems; `harness.describe` selbst ist in
  Schritt 3 geprüft), „Diesen Weg nennen" am Fenster (keine der Probe-CLIs hatte einen zweiten Weg;
  `harness.setWay` ist in Schritt 8 geprüft), ein echtes Vorleseprogramm, die Fassung aus `dist\`, eine
  Sitzung über eine Quelle im Netz (Schritt 15) und jede echte Verwaltung (Schritt 11).

## Nachträge aus dem Bau von Schritt 19 (der mitgelieferte Katalog) – N85 bis N91, zur Abnahme

Der Nutzer hat am 2026-12-12 sechs CLIs gewählt (Schritt 18): GitHub Copilot CLI, Kimi Code, Qwen Code,
Grok Build, Crush und goose. Nicht im Katalog: Gemini CLI (von Google zugunsten der Antigravity CLI
abgekündigt; die ist als AGY eingebaut), GLM (keine eigene CLI gefunden; käme als Quelle der Art
`compatible`), Python-Werkzeuge (V3).

### Was je CLI belegt ist

Gelesen am 2026-12-12 aus der Dokumentation des Herstellers und seinem Repository am Stand der genannten
Fassung. **Keine der sechs war installiert, kein Hilfetext wurde gelesen und keine wurde gestartet.** Wo
nur der Quelltext der Fassung etwas zeigt und nicht die Dokumentation, steht „Quelltext" dabei.

| CLI (`id`) | Fassung | Start | Fortsetzen | Modell | Bindung an eine Quelle | Wege |
|---|---|---|---|---|---|---|
| GitHub Copilot CLI (`copilot`) | 1.0.125 | `copilot` | `--continue` | `--model=<modell>` | OpenAI Chat Completions über `COPILOT_PROVIDER_TYPE=openai`, `COPILOT_PROVIDER_BASE_URL`, `COPILOT_MODEL`, `COPILOT_PROVIDER_API_KEY` | `npm` `@github/copilot`, `winget` `GitHub.Copilot` |
| Kimi Code (`kimi`) | 2.10.0 | `kimi` | `--continue` | `--model <alias>` | OpenAI Chat Completions über `KIMI_MODEL_PROVIDER_TYPE=openai`, `KIMI_MODEL_BASE_URL`, `KIMI_MODEL_NAME`, `KIMI_MODEL_API_KEY` | `npm` `@moonshot-ai/kimi-code`, `winget` `MoonshotAI.KimiCodeCLI` |
| Qwen Code (`qwen`) | 0.29.10 | `qwen` | `--continue` | `--model <modell>` | OpenAI Chat Completions über `--auth-type openai --model <modell> --openai-base-url <adresse>` und `OPENAI_API_KEY` | `npm` `@qwen-code/qwen-code` |
| Grok Build (`grok`) | 1.0.106 | `grok` | `--continue` | `--model <modell>` | leer, siehe N89 | `npm` `@xai-official/grok`, `winget` `xAI.GrokBuild` |
| Crush (`crush`) | 1.0.0 | `crush` | `--continue` | leer: für die interaktive Sitzung gibt es keinen Schalter | leer, siehe N89 | `npm` `@charmland/crush`, `winget` `charmbracelet.crush` |
| goose (`goose`) | 1.63.0 | `goose session` | `goose session --resume` | `--model <modell>` (Quelltext) | leer, siehe N89 | `winget` `AgenticAIFoundation.gooseCLI` |

Bei allen sechs: Fassung über `--version` (bei Crush nur im Quelltext belegt), Skills aus `~/.agents/skills`
(das Ziel des Abgleichs, Vertrag 0006), `update` und `uninstall` leer (N88). Dass die Pakete unter diesen
Namen bestehen, ist an `npm view` und `winget search` gelesen; die Kennungen `MoonshotAI.KimiCodeCLI` und
`AgenticAIFoundation.gooseCLI` nennt die Dokumentation der Hersteller nicht, sie stehen nur in der
winget-Quelle (mit derselben Fassung und dem Befehl `kimi` bzw. `goose`).

Fundstellen: Copilot – `docs.github.com/en/copilot/reference/copilot-cli-reference/cli-command-reference`
und `…/concepts/copilot-surfaces/copilot-cli`; Kimi – `moonshotai.github.io/kimi-code/en/reference/kimi-command.html`
und `…/configuration/env-vars.html`; Qwen – `github.com/QwenLM/qwen-code` am Tag `v0.29.10`, `docs/users/`;
Grok – `docs.grok.com/build/cli/reference` und `github.com/xai-org/grok-build`; Crush –
`crush.charm.land/reference/cli-reference` und `github.com/charmbracelet/crush` am Tag `v1.0.0`; goose –
`goose-docs.ai/docs/guides/goose-cli-commands` und `github.com/aaif-goose/goose` am Tag `v1.63.0`.

### Nachträge

- **N85 Wo der Katalog liegt.** Die Beschreibungen liegen im Projekt der Befehlszeile unter
  `src/TirNaNog/clis/<id>.json` und kommen beim Bauen und beim Veröffentlichen neben das Programm, in den
  Ordner `clis`, den der Dienst nach Regel 2 liest. `scripts/publish.ps1` ändert sich nicht.
- **N86 `keyVariables`: höchstens 64 Namen** statt 16 (N12). CLIs, die viele Anbieter kennen, lesen je
  Anbieter eine Variable: die Beschreibung von Crush nennt 37, die von goose 43, jeweils über die vier
  des Abo-Schutzes hinaus. Fehlte eine in der Liste, bliebe sie in der Umgebung
  der Sitzung, und die CLI rechnete darüber ab.
- **N87 Was in `keyVariables` steht und was nicht.** Darin stehen die Variablen, aus denen die CLI laut
  ihrer Dokumentation den Schlüssel eines Modell-Anbieters liest, dazu Variablen, die Zugangsdaten als
  Kopfzeilen tragen können. Nicht darin: Anmelde-Token, mit denen die CLI über das Abo läuft und die eine
  Sitzung auch sonst braucht (bei Copilot `GH_TOKEN`, `GITHUB_TOKEN`, `COPILOT_GITHUB_TOKEN`), und
  Schlüssel für Websuche oder Telemetrie. **Grenze des Schutzes:** was eine CLI selbst abgelegt hat, liest
  sie weiter. Qwen Code lädt Schlüssel zusätzlich aus `.env`-Dateien (im Projektordner, `~/.qwen/.env`,
  `~/.env`) und aus seiner `settings.json`; goose und Copilot lesen gespeicherte Schlüssel aus ihrem
  Schlüsselbund. Das entfernt der Hub nicht.
- **N88 Kein eigener Befehl zum Aktualisieren im Katalog.** Nach N2 hätte der eigene Befehl Vorrang vor dem
  Weg. Belegt ist aber: `grok update` ändert bei einer Installation über `winget` nichts, `qwen update`
  aktualisiert nur eine Installation ohne Paketverwalter. Bei `copilot update`, `kimi upgrade` und
  `goose update` ist nicht belegt, dass sie zu einer Installation über `npm` oder `winget` passen. Der Hub
  aktualisiert darum über den Weg, auf dem installiert ist. Einen eigenen Befehl zum Entfernen hat keine.
- **N89 Bindung nur, wo sie ganz belegt ist.** Copilot, Kimi und Qwen sprechen über die genannten
  Variablen und Schalter OpenAI Chat Completions. Ohne `source` bleiben:
  - *Crush:* ein eigener Anbieter geht nur über seine Konfigurationsdatei (`crushrc`).
  - *Grok Build:* `GROK_MODELS_BASE_URL` ist nur als „OpenAI-kompatibel" beschrieben; welche Sprache dann
    gesprochen wird und ob ein gespeichertes Anmelde-Token Vorrang vor dem Schlüssel hat, ist nicht belegt.
  - *goose:* der dokumentierte Weg trennt Adresse und Pfad (`OPENAI_HOST`, `OPENAI_BASE_PATH`); einen
    Platzhalter für den Pfad allein gibt es nicht. `OPENAI_BASE_URL` nähme `{base}` und führte laut
    Quelltext bei jedem Grundpfad an die richtige Adresse, steht aber in keiner Dokumentation; bei einem
    Grundpfad `/v1` gingen Modelle der Familien `o…`, `gpt-5…` und `gpt-6…` an die Responses-API.
  Wer eine dieser drei an eine Quelle binden will, richtet das in der CLI selbst ein. Eine Bindung über
  Anthropic Messages hat keine Beschreibung: eine Beschreibung nennt eine Sprache.
- **N90 Erste Prüfung an der wirklichen CLI ist Schritt 11.** Die Beschreibungen sind an Dokumentation und
  Quelltext belegt, nicht an einem laufenden Programm. Ob `--version` eine Zeile mit der Fassung ausgibt
  (Crush schreibt im Terminal ein Bild davor) und ob Start und Fortsetzen im Pseudo-Terminal des Dienstes
  so laufen, zeigt sich beim ersten Installieren durch den Nutzer.
- **N91 Was die CLIs von sich aus tun und der Hub nicht ändert.**
  - *goose* fragt in seiner Vorgabe nicht, bevor es Werkzeuge ausführt (`GOOSE_MODE` ist ohne Einstellung
    `auto`); Rückfragen gibt es erst mit `approve` oder `smart_approve`, gesetzt in goose selbst. Einen
    Schalter dafür hat `goose session` nicht, und eine Beschreibung setzt keine Umgebung außerhalb der
    Bindung. *Qwen Code* steht in Ordnern, denen es vertraut, laut Dokumentation ebenfalls auf `auto`.
  - *Fortsetzen:* `copilot --continue` fällt, wenn es zu Repository und Ordner keine Sitzung gibt, auf die
    insgesamt jüngste zurück; `goose session --resume` nimmt die zuletzt benutzte Sitzung überhaupt, nicht
    die des Ordners (Regel 4: welche fortgesetzt wird, bestimmt die CLI).
  - *Kimi Code:* `--model` erwartet einen Namen aus seiner eigenen Konfiguration, keinen rohen Modellnamen;
    es braucht Git for Windows und laut Paket Node ab 24.15. *Qwen Code* braucht Node ab 22.
  - *Copilot:* eine vorhandene `~/.copilot/providers.json` kann die Bindung über Variablen überstimmen;
    die Dokumentation widerspricht sich an dieser Stelle.

### Nachweis zu Schritt 19

- **Tests:** `CliCatalogTests` (27 Fälle): der Katalog enthält genau die sechs gewählten; jede Datei
  besteht die Prüfung aus Regel 3 und heißt wie ihre Kennung; jeder Weg ist einer, den der Hub ausführen
  kann, mit gültigem Paketnamen; kein Schalter, der Rückfragen abschaltet; ein Schlüssel nur als `{key}`
  und nur in einer Variable, die ohne Quelle aus der Umgebung fällt; der Katalog liegt neben dem gebauten
  Programm; ein Dienst mit diesem Katalog führt alle sechs mit Herkunft „Katalog", ohne Grund, nicht
  installiert und ohne Profil. `HarnessDescriptionTests`: ein Fall mehr (64 Namen gültig, 65 nicht).
  `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify.ps1`: **2190 Tests, 2190 bestanden,
  0 fehlgeschlagen, 0 übersprungen, „verify: gruen".**
- **Am Probedienst** (eigener Datenordner, eigene Pipe, der Katalog neben dem gebauten Programm):
  `tirnanog cli ls` führt die sechs mit „Katalog", „nicht installiert". `tirnanog cli install <cli>` zeigte
  je CLI den Plan – `npm install --global <paket>` für Copilot, Crush, Grok, Kimi und Qwen,
  `winget install --id AgenticAIFoundation.gooseCLI --exact --source winget` für goose, mit `--way winget`
  für Crush `winget install --id charmbracelet.crush --exact --source winget` – und endete jedes Mal mit
  „Nichts ausgeführt." `tirnanog profile ls` führt kein Profil der sechs. **Installiert wurde nichts.**
- **Veröffentlichen:** die Liste der Dateien, die `dotnet publish` für die Befehlszeile mitnimmt, enthält
  `clis\copilot.json` bis `clis\qwen.json` (berechnet, nicht gebaut).
- **Ausgelieferte Fassung**, nachgetragen am 2026-12-12 nach dem Commit des Katalogs: `scripts\publish.ps1`
  hat `dist\` neu gebaut und signiert. `tirnanog.exe` (Native AOT, Fassung `0.1.0+df7eec8…`) und
  `TirNaNog.App.exe` tragen eine gültige Signatur von `CN=Lupus Malus Deviant` mit Zeitstempel; in
  `dist\clis` liegen die sechs Dateien. An einem Probedienst aus `dist\` (eigener Datenordner, eigene Pipe)
  führt `tirnanog cli ls` die sechs mit „Katalog", „nicht installiert".
- **Nicht geprüft:** fünf der sechs CLIs selbst (N90); zu Crush siehe den Nachweis zu Schritt 11.

### Nachweis zu Schritt 11 (Verwaltung wirklich ausgeführt, mit Crush über `npm`)

Am 2026-12-12 mit ausdrücklicher Freigabe des Nutzers von Claude ausgeführt, über die Befehlszeile aus
`dist\` (Fassung `0.1.0+df7eec8…`) an einem Probedienst mit eigenem Datenordner und eigener Pipe. Die
Installation selbst war echt und galt für den ganzen Rechner.

| Schritt | Befehl | Was der Hub zeigte und ausführte | Ergebnis |
|---|---|---|---|
| Installieren | `tirnanog cli install crush --yes` | Weg `npm`, `npm install --global @charmland/crush`, Sitzung „Installieren: Crush" | Exitcode 0; `cli ls`: Fassung 1.0.0, Weg `npm`; `npm ls --global` führt `@charmland/crush@1.0.0`; `profile ls` führt `crush-eigen` mit „eigene Anmeldung der CLI", „bereit" |
| Nach Updates sehen | `tirnanog cli check crush` | Auskunft der Paketquelle | „aktuell: 1.0.0 ist laut npm die neueste Fassung" |
| Aktualisieren | `tirnanog cli update crush --yes` | `npm install --global @charmland/crush@latest`, Sitzung „Aktualisieren: Crush" | Exitcode 0; Fassung weiter 1.0.0 |
| Entfernen | `tirnanog cli remove crush --yes` | `npm uninstall --global @charmland/crush`, Sitzung „Entfernen: Crush" | Exitcode 0; `cli ls`: „nicht installiert"; `profile ls` ohne `crush-eigen` |

- Vor jeder Freigabe stand der Plan ohne `--yes` da; freigegeben wurde nur der gezeigte Befehl.
- **Fassung (N90):** `crush --version` gibt ohne Terminal eine Zeile aus, `crush version v1.0.0`; der Hub
  liest daraus 1.0.0. Der Schalter, in der Dokumentation nicht belegt, stimmt.
- **Endstand wie Ausgangsstand:** `npm ls --global` führt dieselben sechs Pakete wie vorher, `crush` ist
  nicht im Pfad, im Ordner der globalen `npm`-Pakete liegt keine Datei `crush*`. Einstellungsordner hat
  Crush nicht angelegt, weil es nie gestartet wurde; „Einstellungen bleiben" ist daran also nicht geprüft.
- **Nicht geprüft:** die Ausgabe der drei Sitzungen im Terminal (die Oberfläche war nicht offen; belegt
  sind Zustand `exited` und Exitcode 0), dasselbe über die Ansicht „CLIs" am Fenster, der Weg `winget`,
  ein Aktualisieren mit wirklich neuerer Fassung, und Start und Fortsetzen von Crush im Terminal des Hubs –
  dort kommen Anmeldung und Wahl des Modells, das bleibt beim Nutzer. Die anderen fünf CLIs.

## Nachtrag vom 2026-12-12 – OpenCode läuft über die eigene Anmeldung (N92, zur Abnahme)

- **N92 `subscription` nur, wo die CLI fest zu einem Anbieter mit Abo gehört** (ändert Regel 6; Anlass und
  Einzelheiten in Vertrag 0004, N44). Claude Code, Codex und AGY bleiben ohne Quelle `subscription`.
  OpenCode bekommt ohne Quelle `unknown` wie eine beschriebene CLI, und in der Ansicht „CLIs" trägt es die
  Marke „eigene Anmeldung" statt „Abo". Was eine beschriebene CLI sonst von einer eingebauten
  unterscheidet (Herkunft, Verwaltung, Prüfung des Modellnamens), bleibt, wie es ist.

## Nachtrag vom 2026-12-12 – aus dem Review vor dem ersten Push (N93 bis N95, zur Abnahme)

- **N93 Die Frage nach der Fassung ist nichts als diese Frage** (ergänzt N7 und N8; Befund 3 des Reviews).
  Sie läuft ohne Rückfrage, sobald der Hub eine Beschreibung aufnimmt. Bisher galt für `version` nur die
  Verbotsliste der anderen Listen; eine Beschreibung konnte so als „Fassung" einen beliebigen Befehl
  nennen, etwa `install -g <paket>` mit einem Paketverwalter als Programm. Jetzt ist `version` genau ein
  Argument, eines von `--version`, `-version`, `-v`, `-V`, `version`. Ein weiterer Schalter geht nicht:
  mit einem Paketverwalter als Programm änderte schon `version --patch` etwas (zweite Runde des Reviews).
  Alles, was etwas ausführt, bleibt bei `update`, `uninstall` und den Wegen der Verwaltung: mit Plan und
  Rückfrage. Das ist eine Liste von Wörtern, kein Beweis: was ein fremdes Programm bei `--version` tut,
  prüft der Hub nicht. Eine eigene Beschreibung des Nutzers, die mehr als ein Argument nennt, ist damit
  ungültig, bis sie geändert ist.
- **N94 Kein Schalter für Zugangsdaten in den Argumenten einer Beschreibung** (Befund 4). Für jede Liste
  gilt dieselbe Prüfung wie für die Argumente einer Quelle: `--api-key`, `--apikey` und Schalter, deren
  letztes Wort `token`, `secret`, `password`, `passwd` oder `key` ist, sind ungültig. `--max-tokens` ist
  keiner. Die Meldung nennt den Schalter, nie seinen Wert. Der Name eines Schalters endet am
  Gleichheitszeichen oder am ersten Leerraum: `--password wert` als ein Argument gilt wie `--password`.
- **N95 `ANTHROPIC_AUTH_TOKEN`** steht jetzt in der Liste des Abo-Schutzes (Vertrag 0003, Nachtrag vom
  2026-12-12; Befund 2). Der Punkt „Bekannt" im Nachweis zu Schritt 14 ist damit erledigt.

Nachweis: `HarnessDescriptionTests` (fünf gültige und zehn ungültige Fragen nach der Fassung, acht
Schalter für Zugangsdaten quer über die Listen) und `DescribedAdapterTests` (ein Adapter aus einer
solchen Beschreibung entsteht nicht und fragt nichts). Der mitgelieferte Katalog fragt überall mit
`--version` und bleibt gültig.
