# Vertrag 0005 – Verbrauch

Status: **Abgenommen** · 2026-12-10 · V1 bis V6 entschieden: V1 a), V2 a), V3 b), V4 a), V5 a), V6 a) ·
Anzeige: Variante A gewählt · Nachträge N1 bis N18 aus dem Bau von Schritt 22 abgenommen am 2026-12-10 ·
ergänzt durch Vertrag 0008 (abgenommen am 2026-12-11): für eine abgeschaltete CLI liest der Dienst keinen
Verbrauch und zeigt kein Feld

Deckt Stufe D des Plans 0002 (Schritte 21 bis 23). Grundlage: ADR 0001 (echte CLI im Terminal, nur
Auskunftsbefehle daneben) und Vertrag 0001, Grenze 4. Der Nutzer hat den Vertrag am 2026-12-10 abgenommen,
mit den Änderungen an den Verträgen 0001 bis 0003 und den Entscheidungen V1 bis V6 (unten).

## Zweck

Der Hub zeigt je Abo, wie viel vom Kontingent verbraucht ist und wann es sich zurücksetzt – damit man vor
dem Start einer Sitzung sieht, welche CLI noch Luft hat. Er fragt dafür **keinen Anbieter selbst** und liest
**keine Zugangsdaten**: er nimmt nur, was die CLI von sich aus hergibt. Aufrufer sind Oberfläche und
Befehlszeile über das Protokoll.

Nicht Teil dieses Vertrags: Kosten in Geld, ein Verlauf über die Zeit, Verbrauch von Modell-Quellen
(Ollama, Strata) und alles, was eine Sitzung einzeln betrifft (V6).

## Befund: was jede CLI hergibt

Geprüft am 2026-12-10 auf diesem Rechner, nur mit Auskunftsbefehlen, der Dokumentation und lokalen Dateien.
Keine CLI lief dafür mit einem Modell.

| CLI | Fassung | Quelle | Was sie nennt | Wie geprüft |
|---|---|---|---|---|
| Claude Code | 2.1.340 | Statuszeile: Claude Code reicht dem Befehl unter `statusLine` bei jedem Zug JSON auf die Standardeingabe | `rate_limits.five_hour` und `rate_limits.seven_day`, je `used_percentage` (0 bis 100) und `resets_at` (Unix-Sekunden) | Dokumentation (code.claude.com, „statusline"). **Nicht an einer laufenden Sitzung geprüft.** |
| Codex | 0.175.0 | Sitzungsdateien `~/.codex/sessions/JJJJ/MM/TT/rollout-*.jsonl` | Zeilen vom Typ `event_msg` mit `payload.type = "token_count"`; darin `rate_limits.primary` und `.secondary`, je `used_percent`, `window_minutes` (300 und 10080) und `resets_at` (Unix-Sekunden), dazu `plan_type` | an der neuesten Datei dieses Rechners gelesen |
| AGY | 1.5.27 | Auskunftsbefehl `agy usage --json` | `command.data.groups[]` mit `name` und `buckets[]`; je Bucket `window` (`5h`, `weekly`), `remaining_fraction` (0 bis 1) und `reset_time` (ISO, fehlt bei unbenutztem Fenster) | einmal ausgeführt: zwei Gruppen, kein Zug (`num_turns: 0`) |
| OpenCode | 2.2.5 | keine | kein Limit; `opencode stats --json` nennt nur Sitzungen, Schritte, Tokens und Kosten je Modell | `--help` und ein Lauf |
| PowerShell | – | keine | – | – |

Dazu, was **nicht** taugt:

- Claude Code hat keinen Auskunftsbefehl für das Kontingent. `claude auth status` nennt nur die Art der
  Anmeldung. `/usage` in der Sitzung fragt selbst den Anbieter. `~/.claude/stats-cache.json` enthält keine
  Limits (und stand hier auf Februar).
- Die Statuszeile nennt `rate_limits` laut Dokumentation nur bei einem Abo, erst nach der ersten Antwort
  einer Sitzung, und lässt ein Fenster weg, sobald seine Zeit abgelaufen ist.
- Das Format der Codex-Dateien ist nirgends zugesagt und kann sich mit jedem Update ändern.
- `agy usage` fragt den Anbieter – die CLI selbst, mit ihrer eigenen Anmeldung, ohne Modell.
- `opencode stats` startet ohne `--standalone` den Hintergrunddienst von OpenCode und lässt ihn laufen
  (hier beobachtet: vorher „stopped", danach eine Adresse). Mit `--standalone` bleibt nichts zurück.

## Schnittstelle

### Datentypen

```jsonc
// UsageReport – der Stand eines Abos; je CLI höchstens einer
{
  "harnessId": "codex",
  "plan": "plus",                    // was die CLI zum Tarif sagt; null, wenn sie nichts sagt
  "windows": [ /* UsageWindow */ ],
  "asOf": "2026-12-10T09:12:44Z",    // von wann der Stand ist; null bei "unknown" und "unsupported"
  "origin": "file",                  // "statusline" | "file" | "command"
  "state": "fresh",                  // "fresh" | "stale" | "unknown" | "unsupported"
  "problem": null                    // ein Satz, warum es keinen oder nur einen alten Stand gibt
}

// UsageWindow – ein Zeitfenster des Kontingents
{
  "id": "5h",                        // "5h", "week", sonst "<minuten>m"
  "group": null,                     // AGY: Name der Modellgruppe, sonst null
  "usedPercent": 10.0,               // 0 bis 100, eine Nachkommastelle
  "resetsAt": "2026-12-10T13:48:05Z" // null, wenn die CLI keine Zeit nennt
}
```

`state` heißt:

| Wert | Bedeutung |
|---|---|
| `fresh` | Der Stand ist jünger als 15 Minuten. |
| `stale` | Älter. Die Zahlen bleiben stehen, mit ihrem Alter. |
| `unknown` | Die CLI könnte einen Stand nennen, es liegt aber keiner vor; `problem` sagt warum. |
| `unsupported` | Die CLI nennt kein Kontingent (OpenCode). |

### Regeln

1. **Der Hub fragt keinen Anbieter und liest keine Zugangsdaten.** Er öffnet keine Anmeldedatei
   (`auth.json`, `.credentials.json`), ruft keinen Verbrauchs-Endpunkt und keinen Browser. Erlaubt sind
   genau drei Wege: was eine laufende Hub-Sitzung von sich aus übergibt (Statuszeile), lokale Dateien, die
   die CLI ohnehin schreibt (nur lesend), und fest benannte Auskunftsbefehle ohne Modell.
2. **Je CLI gilt genau eine Quelle**, die aus der Tabelle oben. Quellen werden nicht gemischt, Zahlen nicht
   hochgerechnet: steht ein Stand von vor zwei Stunden da, steht er mit „vor zwei Stunden" da.
3. **Claude Code.** Die Einstellungsdatei, die der Hub jeder Sitzung mitgibt (Vertrag 0003), bekommt neben
   `hooks` den Schlüssel `statusLine` mit dem Befehl `tirnanog statusline`. Der liest das JSON, meldet es
   mit `signal.report` (Ereignis `statusline`) an den Dienst, schreibt eine Zeile (V2) und endet immer mit
   Code 0 – auch wenn der Dienst nicht antwortet; dann schreibt er nichts. Er wartet höchstens eine
   Sekunde. Der Dienst übernimmt `rate_limits` nur aus Sitzungen, die über das Abo laufen (`billing =
   subscription`). Was mit einer eigenen Statuszeile des Nutzers geschieht, regelt V1.
4. **Codex.** Der Dienst liest unter `%CODEX_HOME%` (sonst `~/.codex`) die Datei `sessions/**/rollout-*.jsonl`
   mit der jüngsten Änderungszeit: nur lesend, nur die letzten 512 KiB, und nimmt die letzte Zeile mit
   `token_count`, deren `rate_limits` nicht leer ist. `asOf` ist der `timestamp` dieser Zeile. Gelesen wird
   beim Start des Dienstes, nach jedem Zug einer Codex-Sitzung des Hubs, bei `usage.refresh` und alle
   60 Sekunden, solange eine Codex-Sitzung des Hubs läuft. Sitzungen außerhalb des Hubs zählen mit: das
   Kontingent gehört dem Konto, nicht der Sitzung.
5. **AGY.** Der Dienst startet `agy usage --json` ohne Fenster, mit derselben bereinigten Umgebung wie eine
   Sitzung (keine Schlüsselvariablen) und bricht nach 15 Sekunden ab. `usedPercent` ist
   `(1 − remaining_fraction) × 100`. Wie oft, regelt V3; nie öfter als einmal in 60 Sekunden – ein
   früherer `usage.refresh` liefert den letzten Stand.
6. **Abgelaufene Fenster fallen weg.** Liegt `resetsAt` in der Vergangenheit, steht das Fenster nicht mehr
   im Bericht; der Hub setzt es nicht selbst auf null. Sind alle weg, ist der Stand `unknown` mit dem Grund
   „Zeitfenster abgelaufen; der neue Stand kommt mit der nächsten Antwort der CLI."
7. **Ein Stand je CLI, kein Verlauf.** Der letzte Bericht liegt in der Datenbank des Hubs (eine Zeile je
   CLI) und steht nach einem Neustart des Dienstes mit seinem Alter wieder da. Ältere werden überschrieben.
8. **Nichts Persönliches.** Aus den Quellen bleiben Zahlen, Zeiten, der Name des Tarifs und die Namen der
   Modellgruppen. Keine Adresse, keine Kontokennung, keine Organisation – weder in der Datenbank noch im
   Protokoll noch in einer Logdatei.
9. **Fremde Formate brechen nichts.** Unbekannte Felder werden überlesen; fehlt ein Feld oder ist es kein
   brauchbarer Wert, fehlt das Fenster; Prozente außerhalb 0 bis 100 werden auf die Grenze gesetzt. Ist gar
   nichts lesbar, ist der Stand `unknown` mit einem Satz, der die Quelle nennt.
10. **Fähigkeit.** `Harness.capabilities.usage` ist `true` bei Claude Code, Codex und AGY, sonst `false`.
    OpenCode steht mit `unsupported` in der Liste, die Shell gar nicht.

### Methoden (Client an Dienst)

| Methode | Parameter | Ergebnis |
|---|---|---|
| `usage.list` | – | `UsageReport[]`, in der Reihenfolge der CLIs; nur installierte |
| `usage.refresh` | `{ harnessId?: string }` | `UsageReport[]` nach neuem Lesen (Codex: Datei, AGY: Befehl). Claude Code lässt sich nicht anstoßen: es bleibt der letzte Stand. |

`signal.report` (Vertrag 0002) bekommt das Ereignis `statusline`; es ändert keinen Zustand der Sitzung.

### Mitteilungen (Dienst an Client)

| Mitteilung | Inhalt | Wann |
|---|---|---|
| `usage.changed` | `UsageReport` | wenn sich Zahlen, Fenster oder `state` einer CLI ändern – nicht bei jedem gleichen Lesen |

### Befehlszeile

| Befehl | Wirkung |
|---|---|
| `tirnanog usage [--refresh] [--json]` | `usage.list` oder `usage.refresh`; Spalten CLI, TARIF, FENSTER, VERBRAUCHT, ZURÜCK AB, STAND |
| `tirnanog statusline` | nur für Claude Code: liest das JSON der Statuszeile, meldet es, schreibt eine Zeile |

### Module

| Modul | Neu |
|---|---|
| `TirNaNog.Core` | `UsageReport`, `UsageWindow`, `UsageRules` (Alter, Grenzen, abgelaufene Fenster, Kennung aus Minuten) |
| `TirNaNog.Adapters` | je Adapter die Deutung seiner Quelle: Text hinein, Fenster heraus – ohne Ein- und Ausgabe. Der Adapter nennt außerdem, wo seine Dateien liegen und wie sein Auskunftsbefehl heißt. |
| `TirNaNog.Dienst` | `UsageManager` (liest Dateien, startet den Auskunftsbefehl, nimmt die Statuszeile an), `UsageStore` |
| `TirNaNog.Protocol`, `TirNaNog` | Methoden, Mitteilung, die beiden Befehle |
| `TirNaNog.App` | Anzeige; reiner Client |

Getestet wird gegen aufgezeichnete Beispiele der drei Formate im Testprojekt (mit geänderten Zahlen), dazu
je Format die kaputten Fälle: Feld fehlt, Fenster abgelaufen, kein JSON, leere Datei, Befehl endet mit
Fehler oder gar nicht.

### Oberfläche

Fest steht: je Abo jedes Fenster mit Prozent und Zeit des Zurücksetzens, das Alter des Stands, und woher
er kommt. Von zwei gezeigten Varianten hat der Nutzer am 2026-12-10 **Variante A** gewählt: eine Leiste im
Kopf des Fensters, in jeder Ansicht sichtbar, mit einem Feld je CLI; ein Klick auf ein Feld klappt die
Einzelheiten auf (Fenster mit Balken, Zeit des Zurücksetzens, Stand und Herkunft, „Neu lesen"). Die
Oberfläche rechnet nichts: sie zeigt die Zahlen des Dienstes und hebt ein Fenster ab 80 % und ab 95 %
hervor (V5 a). Was der Bau dazu festgelegt hat, steht in den Nachträgen N14 bis N18.

## Änderungen an bestehenden Verträgen

Mit diesem Vertrag am 2026-12-10 abgenommen:

- **0001, Grenze 2:** Der Dienst darf die unter Regel 4 genannten Sitzungsdateien von Codex lesen. Schreiben
  bleibt ausgeschlossen.
- **0001, Grenze 4:** Auskunftsbefehl für den Verbrauch ist `agy usage --json`, sonst keiner (V4 könnte
  `opencode stats --standalone` dazunehmen).
- **0002:** `usage.list`, `usage.refresh`, `usage.changed`, die Befehle `usage` und `statusline`, das
  Ereignis `statusline` in `signal.report`.
- **0003:** Die Einstellungsdatei für Claude Code enthält `hooks` und `statusLine` statt nur `hooks`; die
  Adapter bekommen die Deutung ihrer Verbrauchsquelle.

## Fehler und Grenzen

- **Claude Code hat erst nach einem Zug einen Stand** – und nur aus Sitzungen des Hubs. Wer Claude Code
  außerhalb des Hubs benutzt, sieht hier den Stand der letzten Hub-Sitzung, mit seinem Alter.
- **Codex:** Fehlt der Ordner, gibt es keine Datei oder keine Zeile mit Limits, ist der Stand `unknown`.
  Ändert Codex das Format, auch.
- **AGY:** Ohne Netz oder ohne Anmeldung endet der Befehl mit Fehler; der Stand wird `unknown`, `problem`
  nennt die erste Zeile der Fehlerausgabe, auf 200 Zeichen gekürzt. Der letzte gute Stand bleibt nicht
  stehen, wenn er älter als sein Fenster ist (Regel 6), sonst als `stale`.
- **OpenCode** nennt kein Limit. Wer dort über einen Anbieter mit Kontingent arbeitet, sieht es hier nicht.
- **Modelle, die Ollama ins Netz weiterreicht** (`:cloud`), rechnen beim Konto von ollama.com. Der Hub
  sieht davon nichts und zeigt nichts.
- **Die Zahlen sind die der CLI.** Ob sie zu den Anzeigen der Anbieter passen, prüft Planschritt 23.
- **Ein Konto je CLI.** Mehrere Anmeldungen derselben CLI (etwa über ein eigenes `CODEX_HOME` je Profil)
  unterscheidet der Hub nicht.
- **`usage.refresh` für eine CLI ohne Fähigkeit** liefert den Bericht unverändert, keinen Fehler.

## Offene Punkte

**Entschieden mit der Abnahme am 2026-12-10: V1 a), V2 a), V3 b), V4 a), V5 a), V6 a)** – jeweils der
Vorschlag. Die anderen Fassungen sind verworfen und stehen nur noch zum Nachlesen da.

- **V1 – Eigene Statuszeile in Claude Code.** Eine Statuszeile aus `--settings` ersetzt für die Sitzung die
  des Nutzers (so folgt es aus der dokumentierten Rangfolge; geprüft ist es nicht). Heute ist in
  `~/.claude/settings.json` keine gesetzt.
  a) Der Hub setzt seine nur, wenn der Nutzer keine eigene hat (er liest dafür `settings.json`, nur
     lesend). Hat der Nutzer eine, bleibt sie, und der Stand von Claude Code ist `unknown` mit dem Grund.
  b) Der Hub setzt seine immer und reicht das JSON an den Befehl des Nutzers weiter, dessen Zeile er
     ausgibt. Beides geht, aber der Befehl des Nutzers läuft dann durch den Hub.
  c) Der Hub ersetzt die Statuszeile in seinen Sitzungen immer.
  Vorschlag: a).
- **V2 – Was die Statuszeile des Hubs in Claude Code zeigt.**
  a) Den Verbrauch in einer Zeile, etwa „5 h 10 % · Woche 32 %".
  b) Nichts.
  Vorschlag: a).
- **V3 – Wie oft `agy usage` läuft.** Jeder Lauf ist eine Anfrage der CLI beim Anbieter.
  a) Nur auf Wunsch (`usage.refresh`) und einmal beim Start einer AGY-Sitzung.
  b) Zusätzlich alle 10 Minuten, solange eine AGY-Sitzung des Hubs läuft.
  c) Alle 10 Minuten, solange der Dienst läuft.
  Vorschlag: b).
- **V4 – OpenCode.**
  a) Nur der Hinweis „nennt kein Kontingent".
  b) Dazu auf Wunsch die Tätigkeit der letzten sieben Tage aus `opencode stats --standalone --days 7 --json`
     (Sitzungen, Schritte, Tokens je Modell).
  Vorschlag: a).
- **V5 – Warnen.**
  a) Die Oberfläche hebt ein Fenster ab 80 % und ab 95 % hervor; keine Meldung.
  b) Zusätzlich eine Windows-Meldung, einmal je Fenster, wenn 95 % überschritten sind.
  c) Keine Hervorhebung.
  Vorschlag: a).
- **V6 – Füllstand des Kontexts je Sitzung.** Dasselbe JSON der Statuszeile nennt
  `context_window.used_percentage`.
  a) Nicht in dieser Stufe.
  b) An der Sitzung anzeigen (ändert `Session` und damit Vertrag 0002).
  Vorschlag: a).

## Nachträge aus dem Bau von Schritt 22 – abgenommen am 2026-12-10

Beim Bau von Dienst, Befehlszeile und Oberfläche am 2026-12-10 aufgefallen. Der Nutzer hat alle achtzehn
Punkte und die nach Variante A gebaute Anzeige (Abschnitt „Oberfläche") am 2026-12-10 abgenommen. Wo ein
Nachtrag dem Text oben widerspricht, gilt der Nachtrag.

- **N1 – Eigene Statuszeile (V1 a).** Der Dienst sieht vor dem Start einer Sitzung in drei Dateien nach,
  nur lesend: `settings.json` im Ordner von Claude Code (`%CLAUDE_CONFIG_DIR%`, sonst `~/.claude`) und
  `.claude/settings.json` sowie `.claude/settings.local.json` im Ordner der Sitzung. Setzt eine davon
  `statusLine`, gibt der Hub seine nicht mit. Vom Betrieb verwaltete Einstellungen sieht er nicht an. Der
  Bericht nennt dann den Dateinamen (ohne Pfad) als Grund; gelesen wird dafür höchstens alle 30 Sekunden.
- **N2 – Was `tirnanog statusline` schreibt.** Die Zeile kommt aus dem Stand des Dienstes, nicht aus der
  Eingabe: der Befehl meldet (`signal.report`), fragt die Sitzung (`session.get`) und den Stand
  (`usage.list`) und schreibt die Fenster der CLI dieser Sitzung. So zeigt Claude Code dasselbe wie der Hub;
  nennt ein Zug kein Kontingent, steht der letzte Stand da. Zusätzliche Argumente überliest der Befehl.
- **N3 – Codex: die fünf jüngsten Dateien.** Eine eben begonnene Sitzung hat noch keine Zeile mit Limits.
  Der Dienst sieht deshalb die fünf zuletzt geänderten Dateien an und nimmt die erste, die einen Stand nennt.
- **N4 – `usage.changed` ohne `asOf`.** Derselbe Stand, nur später gelesen, wird nicht gemeldet. Ein Client
  kennt `asOf` deshalb nur von der letzten Änderung oder aus `usage.list`; `state` stimmt immer, denn der
  Wechsel zu `stale` oder `unknown` wird gemeldet (der Dienst prüft das im Sekundentakt).
- **N5 – Nach einem gescheiterten Lesen** bleibt der letzte gute Stand mit `problem` stehen, und `state`
  richtet sich wie sonst nach dem Alter: bis 15 Minuten `fresh`, danach `stale`. (Oben stand: „sonst als
  `stale`".) Der nächste gute Stand löscht `problem`.
- **N6 – Lesen beim Start.** `usage.list` wartet auf das erste Lesen der Dateien nach dem Start des
  Dienstes; auch der erste Aufruf der Befehlszeile sieht so den Stand von Codex.
- **N7 – „Nach jedem Zug" bei Codex** erkennt der Dienst im Sekundentakt am Wechsel von `working` nach
  `done` oder `idle`. Ein Zug unter einer Sekunde kann dabei entgehen; ihn fängt das Lesen alle 60 Sekunden.
- **N8 – AGY beim Start einer Sitzung.** Liegt die letzte Anfrage keine 60 Sekunden zurück, entfällt die zum
  Start; die nächste kommt mit dem Zehn-Minuten-Takt.
- **N9 – Umgebung der Auskunftsbefehle.** Jeder Auskunftsbefehl des Dienstes läuft ohne die vier
  Schlüsselvariablen, auch die Abfrage der Fassung (`--version`), nicht nur `agy usage`.
- **N10 – Fremde Namen und Gründe.** Tarif, Gruppe und ein unbekanntes Fenster verlieren Steuerzeichen und
  werden auf 60 Zeichen gekürzt. Im Grund aus einer Fehlerausgabe steht statt einer Adresse `<Adresse>`.
  Ein Fenster von AGY, das weder „5h" noch „weekly" heißt, behält den Namen, den AGY nennt.
- **N11 – `usage.refresh` mit unbekannter CLI** ist kein Fehler: es kommt die Liste, wie sie ist.
- **N12 – Aufzeichnen.** Mit `TIRNANOG_RECORD_SIGNALS=1` wird auch das Ereignis `statusline` mit seiner
  Nutzlast in den Ordner der Sitzung geschrieben, wie jedes andere Signal.
- **N13 – Tabelle von `tirnanog usage`.** Je Fenster eine Zeile; Prozent mit einer Nachkommastelle und
  Komma, Zeiten in der Zeit des Rechners (`TT.MM. HH:MM`). STAND zeigt die Zeit des Stands, „alt, von …"
  oder „unbekannt: Grund". Bei AGY steht die Gruppe vor dem Fenster.
- **N14 – Felder der Leiste.** Ein Feld je CLI, die ein Kontingent nennen kann, in der Reihenfolge des
  Dienstes. Zwei Fenster stehen beide da („5 h 10 % · Woche 32 %"); bei mehr Fenstern oder Modellgruppen
  (AGY) nur das vollste. Die Farbe des Felds richtet sich immer nach dem vollsten Fenster. Ein alter Stand
  trägt sein Alter („17 min alt") und einen gestrichelten Rand; ohne Stand steht ein Strich da, und der
  Grund steht im Aufklappfeld. Eine CLI ohne Kontingent (OpenCode) bekommt kein Feld; jedes Aufklappfeld
  nennt sie in einem Satz.
- **N15 – Wenn es eng ist.** Die Leiste bekommt, was im Kopf neben Name, Dienst und Knöpfen übrig ist.
  Reicht das nicht für alle Fenster, zeigt sie je CLI nur das vollste und lässt das Alter weg; der
  gestrichelte Rand bleibt. Bei der kleinsten Fensterbreite (940) passen so drei Felder.
- **N16 – Was die Zeit ändert.** `usage.changed` kommt nur, wenn der Dienst neu gelesen hat. Dass ein
  Stand alt wird oder ein Fenster abläuft, geschieht mit der Zeit; die Oberfläche holt deshalb einmal in
  der Minute `usage.list`. Gelesen oder gefragt wird dabei nichts.
- **N17 – Aufklappfeld.** „Neu lesen" gibt es nur, wo der Dienst neu lesen kann (Dateien, Auskunftsbefehl);
  es ruft `usage.refresh` für genau diese CLI. Bei der Statuszeile steht stattdessen, dass der Stand mit
  jeder Antwort einer Abo-Sitzung kommt – außer der Dienst nennt schon einen Grund. Zeiten stehen so kurz
  wie eindeutig: heute nur die Uhrzeit, in den nächsten sechs Tagen mit Wochentag, sonst mit Datum. Ein
  Fenster ohne Zeit und ohne Verbrauch heißt „unbenutzt".
- **N18 – Kopf des Fensters.** Damit die Leiste Platz hat, nennt der Kopf die Fassung des Dienstes ohne
  den Stand des Quelltexts hinter dem „+"; die volle Fassung steht im Hinweis beim Überfahren.

### Nachweis und was fehlt

- `scripts/verify.ps1`: 1112 Tests, 1112 bestanden (2026-12-10, mit der Oberfläche; ohne sie waren es
  1087 von 1087).
- An einem Probedienst auf diesem Rechner (eigener Datenordner, eigene Pipe): `tirnanog usage --refresh` las
  den Stand von Codex aus dessen Sitzungsdateien und den von AGY aus `agy usage --json`. Gestartet wurde
  keine CLI mit Modell.
- **Nicht geprüft:** die Statuszeile von Claude Code an einer laufenden Sitzung – weiter nur aus der
  Dokumentation. Ob `--settings` die Statuszeile setzt und was `rate_limits` wirklich enthält, zeigt erst
  eine Abo-Sitzung, die der Nutzer startet.
- **Nicht geprüft:** wie `agy usage --json` einen Fehler meldet. Gebaut ist: kein JSON heißt, die erste
  Zeile ist der Grund; ein `status` ungleich `SUCCESS` nennt `response` als Grund, wenn es das Feld gibt.
- Die Oberfläche am selben Probedienst, über Bild des Fensters und UI Automation: drei Felder bei 1320
  und bei 940 Pixel Breite (schmal nur das vollste Fenster), die Aufklappfelder von Claude Code (kein
  Stand, mit Grund), Codex (alter Stand, zwei Balken) und AGY (zwei Gruppen, 99 % rot); „Neu lesen" bei
  AGY brachte einen frischen Stand, den `tirnanog usage` danach genauso nannte.
- **Nicht geprüft:** die Tastatur im Aufklappfeld (Esc schließt und gibt den Fokus zurück) – gebaut, aber
  nicht von Hand gedrückt. Die Stufe ab 80 % (gelb) und ein frischer Stand von Claude Code waren am
  Probedienst nicht zu sehen; beides ist nur durch die Tests des Modells belegt.
