# Vertrag 0007 – Gates

Status: **Abgenommen** · 2026-12-11 · G1 bis G5 entschieden, jeweils a) · Anzeige: Variante A gewählt (G6) ·
Nachträge N1 bis N13 aus dem Bau abgenommen am 2026-12-11 · Brokkr: Vertrag 0011 dort angenommen und
gebaut · Nachtrag N14 zu B3 abgenommen am 2026-12-11

Deckt aus Stufe F des Plans 0002 den Schritt 30 (der Hub zeigt, welches Gate in welcher Sitzung sperrt) und
legt fest, was der Hub dafür von Brokkr erwartet. Grundlage: ADR 0007 (Hausregeln gestaffelt) und Vertrag
0001 („Keine Durchsetzung von Hausregeln; der Hub zeigt Gates an, Brokkr setzt sie durch").

Die Git-Hooks selbst – welche Prüfung bei `pre-commit` läuft, welche bei `pre-push`, wie Brokkr sie im
Repository einrichtet – sind **nicht** Teil dieses Vertrags. Sie sind eine Änderung an Brokkr und bekommen
dort ihren eigenen Vertrag (Schritte 28 und 29). Dieser Vertrag beschreibt nur die eine Stelle, an der
beide sich berühren: die Meldung einer Sperre an den Hub.

## Zweck

Wenn eine Hausregel einen Agenten aufhält – ein Push ohne Codex-Review, ein „fertig" ohne Prüflauf, eine
Python-Datei –, sieht man das heute nur im Terminal der Sitzung, und nur, wenn man gerade hinsieht. Der Hub
zeigt es an der Sitzung: welches Gate, warum, seit wann. Mehr tut er nicht. Er entscheidet nichts, hebt
nichts auf und wird von keinem Gate gefragt.

Aufrufer: Brokkr meldet (über `tirnanog signal`), Oberfläche und Befehlszeile lesen.

## Befund: was es heute gibt

Gelesen am 2026-12-11, nichts ausgeführt außer `brokkr hook` ohne Eingabe (nennt nur seine Namen).

| Gate | Wo es heute läuft | Was es prüft | Antwort |
|---|---|---|---|
| `codex-gate` | Claude Code, `PreToolUse` | `git push` und `gh pr merge` brauchen die Markierung `~/.claude/codex-reviews/<sha>.json` für genau diesen Commit | abweisen |
| `verify-gate` | Claude Code, `Stop` | nach einer Codeänderung muss der Prüfbefehl aus `.claude/verify.json` gelaufen sein | abweisen (die Antwort darf nicht enden) |
| `policy-guard` | Claude Code, `PreToolUse` | Regeldateien, Python-Verbot, Paketinstallationen | nachfragen |

Alle drei sind `brokkr hook <name>` und gelten nur in Claude Code. In Codex, OpenCode und AGY gilt heute
keine davon; das ändern die Git-Hooks aus Brokkr (Schritt 29).

Was dem Hub dafür schon gehört: jede Sitzung bekommt `TIRNANOG_SESSION` und `TIRNANOG_TOKEN` in die
Umgebung, der Ordner von `tirnanog.exe` steht vorn in ihrem `PATH`, und `tirnanog signal --event <name>`
meldet dem Dienst ein Ereignis mit dem JSON von der Standardeingabe (Vertrag 0002). Ein Git-Hook ist ein
Kindprozess der CLI und erbt diese Umgebung – soweit die CLI sie durchreicht (siehe „Nicht nachgewiesen").

## Schnittstelle

### Datentypen

```jsonc
// Session bekommt ein Feld
"gates": [ /* GateBlock */ ]     // offene Sperren, höchstens eine je Gate, die neueste zuerst; sonst leer

// GateBlock
{
  "gate": "codex-gate",          // Name des Gates: Kleinbuchstaben, Ziffern, Bindestrich, 1 bis 40 Zeichen
  "decision": "deny",            // deny: abgewiesen | ask: fragt den Nutzer
  "reason": "Für origin/main (abc123def) liegt kein Codex-Review vor.",   // eine Zeile, höchstens 300 Zeichen
  "way": "git-hook",             // cli-hook: Hook der CLI | git-hook: pre-commit oder pre-push
  "subject": "git push origin main",   // was aufgehalten wurde, höchstens 120 Zeichen; oder null
  "at": "2026-12-11T10:00:00Z"
}
```

```jsonc
// Meldung: tirnanog signal --event gate, JSON auf der Standardeingabe
{ "gate": "codex-gate", "decision": "deny", "reason": "…", "way": "git-hook", "subject": "…" }
// decision: deny | ask | allow. Bei allow sind reason und subject ohne Bedeutung.
```

Der Hub kennt keine Liste von Gates. Jeder Name, der zur Form passt, wird angezeigt; welche Gates es gibt,
bestimmt Brokkr.

### Regeln

1. **Der Hub setzt nichts durch.** Kein Gate fragt den Hub, und keine Meldung ändert eine Entscheidung. Läuft
   kein Dienst, gilt die Regel trotzdem; es fehlt nur die Anzeige.
2. **Die Meldung geht am Adapter vorbei.** Das Ereignis `gate` verarbeitet der Dienst selbst. Es ändert den
   Zustand der Sitzung nicht und zählt nicht als Signal der CLI (Vertrag 0003: die Rangfolge der Quellen
   bleibt unberührt).
3. **Eine Sperre je Gate.** `deny` oder `ask` setzt den Eintrag dieses Gates und ersetzt einen älteren.
   `allow` nimmt ihn weg. Höchstens acht Einträge je Sitzung; kommt ein neunter Name, fällt der älteste.
4. **Der Nutzer kann eine Sperre wegnehmen** (`session.clearGate`). Das ändert nichts am Gate, nur an der
   Anzeige: wer den Push noch einmal versucht, wird wieder abgewiesen.
5. **Am Ende der Sitzung bleiben die Einträge stehen.** Eine beendete Sitzung zeigt, woran sie zuletzt hing.
   Die Einträge liegen mit der Sitzung in der Ablage.
6. **Der Hinweis.** `deny` setzt `attention` auf `true`, `ask` nicht – bei einer Nachfrage steht die Sitzung
   ohnehin in `blocked` und verlangt den Nutzer schon (Entscheidung G3).
7. **Text ist Text.** `reason` und `subject` werden auf eine Zeile gebracht, von Steuerzeichen befreit und
   gekürzt. Der Dienst schreibt sie nicht in sein Protokoll: `subject` kann Teile einer Befehlszeile
   enthalten.
8. **Nur die Sitzung selbst meldet.** Es gilt der Token der Sitzung wie bei jedem Signal (Vertrag 0002); ohne
   passenden Wert wird die Meldung verworfen.
9. Jede Änderung an `gates` löst `session.changed` aus.

### Methoden (Client an Dienst)

| Methode | Parameter | Ergebnis |
|---|---|---|
| `session.clearGate` | `{ sessionId, gate }` | `Session` |

`session.clearGate` für ein Gate, das nicht sperrt, liefert die Sitzung unverändert.

### Befehlszeile

| Befehl | Aufruf |
|---|---|
| `tirnanog gates [<sitzung>]` | `session.list` oder `session.get`; je offener Sperre eine Zeile mit Sitzung, Gate, Antwort, Alter und Grund |
| `tirnanog gates <sitzung> --clear <gate>` | `session.clearGate` |

`tirnanog ls` bekommt eine Spalte `GATE` mit den Namen der offenen Sperren, `-` wenn keine.

### Oberfläche

Die Sperre steht an der Sitzung: in der Liste so, dass man sie ohne Öffnen sieht, und im Kontext rechts mit
Gate, Grund, Weg, Alter und „Erledigt". Wie genau, wird nach der Abnahme dieses Vertrags an zwei Varianten
gewählt (Entscheidung G6); alle Farben stehen in `Theme.xaml`.

### Module

- `Core`: `GateBlock` und die Regeln 3 und 7 als reine Funktionen, mit Tests.
- `Protocol`: Feld `gates` und `session.clearGate`.
- `Dienst`: nimmt das Ereignis `gate` an, führt die Einträge, legt sie mit der Sitzung ab.
- `Adapters`: nichts. Kein Adapter kennt Gates.
- Befehlszeile und `App` wie oben.

## Was der Hub von Brokkr erwartet

Das gehört in den Vertrag in Brokkr und steht hier nur, damit beide Seiten dasselbe meinen.

- **B1 Wann.** Sind `TIRNANOG_SESSION` und `TIRNANOG_TOKEN` gesetzt, meldet jedes Gate seine Entscheidung
  mit `tirnanog signal --event gate` – der Hook der CLI ebenso wie der Git-Hook.
- **B2 Nie im Weg.** Die Meldung kommt nach der Entscheidung und ändert sie nicht. Sie hat höchstens zwei
  Sekunden; fehlt `tirnanog`, läuft kein Dienst oder dauert es länger, geht das Gate ohne Meldung weiter.
  `tirnanog signal` endet immer mit 0 und schreibt nichts.
- **B3 `allow` nur, wo es etwas aufhebt.** Ein Gate meldet `allow`, wenn es das geprüft hat, wofür es da
  ist, und durchlässt: `codex-gate` und `pre-push` bei einem Push oder Merge, `pre-commit` bei einem
  Commit, `verify-gate` am Ende einer Antwort mit Codeänderung. `policy-guard` läuft bei jedem
  Werkzeugaufruf und meldet nie `allow`. (Gemeint ist der Hook der CLI; für `pre-commit` siehe N14.)
- **B4 Der Grund** ist ein deutscher Satz in einer Zeile, ohne Zugangsdaten, höchstens 300 Zeichen. Die
  lange Anleitung („zuerst die Skill `codex-review` ausführen …") bleibt in der Antwort an die CLI.
- **B5 Namen.** Git-Hooks melden unter dem Namen des Gates, das sie fahren (`codex-gate`, `verify-gate`,
  `policy-guard`), nicht unter `pre-push`; so hebt ein späterer Durchgang über den anderen Weg die Sperre
  auf. Der Weg steht in `way`.

## Änderungen an bestehenden Verträgen

- **0001:** die Zeile „Git-Hooks für Hausregeln | Vertrag in Brokkr, vor Stufe F" bleibt; dazu kommt dieser
  Vertrag für die Anzeige.
- **0002:** `Session.gates`, `session.clearGate`, die Befehle `gates` und die Spalte
  in `ls`. `signal.report` mit `event: "gate"` verarbeitet der Dienst selbst.
- **0003:** der Ereignisname `gate` ist vergeben; kein Adapter deutet ihn, und er zählt nicht in die
  Rangfolge der Zustandsquellen.

## Fehler und Grenzen

- **Ungültige Meldung** (kein JSON, `gate` passt nicht zur Form, unbekannte `decision`): verworfen, eine
  Zeile im Protokoll des Dienstes ohne ihren Inhalt. `tirnanog signal` endet trotzdem mit 0.
- **Unbekannte Sitzung oder falscher Token:** verworfen wie jedes Signal.
- **`session.clearGate` für eine unbekannte Sitzung:** `-32002` wie überall.
- **Kein Dienst:** `tirnanog signal` startet keinen. Die Sperre gilt, die Anzeige fehlt.
- **Der Hub sieht nur, was gemeldet wird.** Ein Push mit `--no-verify`, ein Gate, das vor der Meldung
  abstürzt, eine CLI, die die Umgebung nicht durchreicht: davon erfährt er nichts (Entscheidung G4).
- **Eine Sperre kann veraltet sein.** Löst jemand das Problem außerhalb der Sitzung (das Review läuft in
  einem anderen Fenster), bleibt der Eintrag, bis dasselbe Gate in dieser Sitzung wieder durchlässt oder
  der Nutzer ihn wegnimmt. Deshalb zeigt die Anzeige immer das Alter.

### Nicht nachgewiesen

- **Reicht Codex die Umgebung an Git-Hooks durch?** Codex kann Variablen aus der Umgebung der Befehle
  nehmen, die es startet (`shell_environment_policy`); nach meiner Kenntnis betrifft die Voreinstellung
  Namen mit `KEY`, `SECRET` oder `TOKEN` – das träfe `TIRNANOG_TOKEN`. Nicht an dieser Fassung geprüft.
  Trifft es zu, erfährt der Hub von einer Sperre im Git-Hook unter Codex nichts; die Sperre selbst gilt.
  Wird beim Bau geprüft; die Abhilfe (ein zweiter Name für den Token) wäre eine Änderung an Vertrag 0002.
- **Erreicht ein Befehl in der Sandbox von Codex die Pipe des Dienstes?** Die Hooks von Codex laufen
  außerhalb der Sandbox, ein `git push` des Agenten samt `pre-push` läuft darin. Nicht geprüft.
- **OpenCode und AGY:** ob ihre Befehle die Umgebung der Sitzung erben, ist nicht geprüft.

## Offene Punkte

Der Nutzer hat am 2026-12-11 entschieden: **G1 a), G2 a), G3 a), G4 a), G5 a)**. Offen bleiben G6 (die
Anzeige, an zwei Varianten) und Punkt 7 (der Vertrag in Brokkr). Die Fragen stehen hier, wie sie gestellt
waren; der Vorschlag war jeweils a).

1. **G1 Wie erfährt der Hub von einer Sperre?**
   a) Brokkr meldet sie über `tirnanog signal --event gate` (dieser Entwurf). Genau, mit Grund, und es
   kostet nur dort etwas, wo ein Gate ohnehin gerade entschieden hat.
   b) Brokkr schreibt eine Datei ins Repository, der Hub liest sie. Geht ohne Umgebung der Sitzung, aber
   der Hub müsste raten, welche Sitzung im selben Ordner gemeint ist.
   c) Der Hub deutet die Ausgabe im Terminal. Braucht nichts von Brokkr, bricht aber bei jeder Änderung
   eines Wortlauts.
2. **G2 Wann verschwindet eine Sperre?**
   a) Wenn dasselbe Gate in der Sitzung wieder durchlässt, oder der Nutzer „Erledigt" wählt. Am Ende der
   Sitzung bleibt sie als letzter Stand stehen.
   b) Zusätzlich von selbst nach einer Frist (etwa einer Stunde).
3. **G3 Soll eine Sperre den Nutzer rufen** (Zähler im Fenstertitel, Blinken in der Taskleiste)?
   a) Bei `deny` ja, bei `ask` nein. b) Bei beiden. c) Nie; die Sperre steht nur an der Sitzung.
4. **G4 Push ohne Markierung nachträglich anzeigen** (offener Punkt aus ADR 0007)?
   a) Nicht in Meilenstein 1. Der Hub müsste dafür selbst die Zweige der Repositories mit den Markierungen
   vergleichen; das ist eine eigene Aufgabe und liefe an Regel 1 entlang.
   b) Ja, als eigener Schritt nach Stufe F.
5. **G5 Eigene Hooks für Codex, OpenCode und AGY** (die „feinere Schicht" aus ADR 0007)?
   a) Nicht in Stufe F. Die Git-Hooks reichen für die Abnahme in Schritt 31; die feinere Schicht käme
   später je CLI, wo sie Hooks anbietet.
   b) Für Codex gleich mit, weil der Hub dort ohnehin Hooks mitgibt.
6. **G6 Anzeige in der Oberfläche:** zwei Varianten zum Ansehen (1280 und 320 Pixel, Kontrast geprüft)
   folgen nach der Abnahme dieses Vertrags, vor dem Bau der Ansicht.
7. **Brokkr:** die Schritte 28 und 29 laufen im Repository von Brokkr, mit dessen eigenen Regeln. Der
   Vertrag dort übernimmt B1 bis B5.

## Nachträge aus dem Bau von Schritt 30 – abgenommen am 2026-12-11

Beim Bau von Kern, Dienst und Befehlszeile (2026-12-11) war an diesen Stellen mehr festzulegen, als der
Vertrag sagt. Der Nutzer hat N1 bis N13 am 2026-12-11 abgenommen, wie sie hier stehen.

- **N1 Auch der Weg muss stimmen.** Eine Meldung ohne `way` oder mit einem anderen Wert als `cli-hook` und
  `git-hook` wird verworfen wie eine mit unbekannter `decision`. Der Hub rät keinen Weg.
- **N2 Eine Sperre ohne Grund zählt.** Fehlt `reason` bei `deny` oder `ask`, steht die Sperre mit leerem
  Grund an der Sitzung; der Name des Gates sagt schon etwas.
- **N3 Bereinigen genauer (Regel 7).** Zeilenwechsel, Tabulatoren und Steuerzeichen werden zu einem
  Abstand. Unsichtbare Zeichen, die eine Zeile umstellen (Unicode-Kategorie „Format"), fallen weg. Was zu
  lang ist, endet innerhalb der Grenze auf „…".
- **N4 `allow` nimmt den Hinweis nicht zurück.** `attention` bleibt, bis der Nutzer die Sitzung ansieht
  (`session.markSeen`); das Ansehen lässt die Sperre stehen.
- **N5 `session.clearGate` gilt auch für beendete Sitzungen**, sonst bliebe ihr letzter Stand (Regel 5)
  für immer stehen. Eine fortgesetzte Sitzung ist eine neue Sitzung und beginnt ohne Sperren.
- **N6 `tirnanog gates` ohne Sitzung nennt nur laufende Sitzungen**, wie `ls` ohne `--all`. Die Sperren
  einer beendeten zeigt `tirnanog gates <sitzung>`. Beide kennen `--json` wie jeder Befehl.
- **N7 Wortlaut der Befehlszeile.** Spalten `SITZUNG GATE ANTWORT ALTER GRUND`; die Antwort heißt
  „abgewiesen" oder „fragt nach"; das Alter steht in einer Einheit („gerade eben", „5 min", „2 h", „3 d");
  hinter dem Grund steht in Klammern, was aufgehalten wurde. In `ls` steht `GATE` vor `TITEL`, mehrere
  Namen durch Komma getrennt.
- **N8 Eine verworfene Meldung steht einmal je Sitzung im Protokoll**, nicht bei jeder Wiederholung.
- **N9 Keine Aufzeichnung.** Auch mit `TIRNANOG_RECORD_SIGNALS` schreibt der Dienst die Meldung eines
  Gates nicht in die Aufzeichnung der Sitzung: sie ist kein Signal der CLI, und `subject` kann Teile
  einer Befehlszeile enthalten.

### Nachweis und was fehlt

- `scripts/verify.ps1` am 2026-12-11: 1522 Tests, 1522 bestanden, 0 fehlgeschlagen, 0 übersprungen. Davon
  neu: `GatesTests` (Regeln als reine Funktionen und der Dienst über die Pipe) und `GatesCommandTests`
  (`gates`, `--clear`, die Spalte in `ls`; die Meldung läuft dort über `tirnanog signal --event gate`).
- Nachgezogen am selben Tag: `GateBoard` im Modell der Oberfläche bereitet die Sperren für Liste und
  Kontext auf (Text der Zeile, Text für Vorleseprogramme, Überschrift, Weg und Alter) – der Teil, den beide
  Varianten der Anzeige brauchen. `scripts/verify.ps1` danach: 1538 Tests, 1538 bestanden, 0 fehlgeschlagen,
  0 übersprungen.
- **G6 entschieden am 2026-12-11: Variante A** (Zeile in der Liste, Abschnitt „Gate" im Kontext). Gebaut
  am selben Tag; siehe „Die Anzeige" unten.
- **Nicht geprüft:** eine Meldung aus einem wirklichen Hook von Brokkr (siehe „Stand in Brokkr" unten) und
  die drei Punkte unter „Nicht nachgewiesen".

### Die Anzeige (Variante A) – Nachträge abgenommen am 2026-12-11

Der Nutzer hat am 2026-12-11 aus zwei Entwürfen Variante A gewählt. Gebaut ist sie so:

- **Liste:** unter Titel und Profil steht eine dritte Zeile mit Schloss, Name des Gates und Antwort
  („codex-gate · abgewiesen"), rot bei einer Abweisung, gelb bei einer Nachfrage. Wird sie zu lang, endet sie
  auf Auslassungspunkte; der ganze Text steht im Tooltip.
- **Kontext:** unter „Zustand" der Abschnitt „Gate": je Sperre der Name, darunter Antwort, Weg und Alter,
  der Grund, in Festbreitenschrift was aufgehalten wurde, und der Knopf „Erledigt".
- **Farben:** `Gate.Deny.Text` und `Gate.Ask.Text` in `Theme.xaml`; Kontrast auf der Fläche 8,5:1 und
  10,9:1, auf der gewählten Zeile 6,4:1 und 8,2:1.
- **N10 Mehrere Sperren in einer Zeile.** In der Liste steht eine Sperre: eine Abweisung vor einer
  Nachfrage, unter gleichen die neueste. Dahinter steht, wie viele noch sperren („+1"). Der Kontext zeigt
  alle, die neueste zuerst.
- **N11 Der Kontext rollt.** Mit zwei Sperren ist er länger als ein niedriges Fenster (kleinste Größe
  940 × 540); statt die Knöpfe unten abzuschneiden, bekommt die Spalte einen Rollbalken.
- **N12 Das Alter im Fenster** heißt wie jede Dauer dort („gerade eben", „vor 12 min", „vor 3 h 05 min",
  „vor 2 Tagen") und nicht wie in der Befehlszeile (N7).
- **N13 Vorleseprogramme** hören an der Zeile „gesperrt von codex-gate, abgewiesen", am Eintrag im Kontext
  Gate, Antwort, Weg, Alter und Grund, und am Knopf „codex-gate erledigt".

Nachweis am 2026-12-11, am Fenster gegen einen Probedienst (eigene Daten, eigene Pipe, nur das Profil
`generic-shell`, keine CLI mit Modell):

- Aus der Sitzung heraus gemeldet, wie ein Hook es täte: JSON auf die Standardeingabe von
  `tirnanog signal --event gate`. Drei Meldungen (`deny` über `git-hook`, `deny` und `ask` über `cli-hook`)
  standen danach in `tirnanog ls`, `tirnanog gates` und im Fenster, mit Umlauten.
- „Erledigt" über UI Automation gedrückt: die Sperre war am Dienst weg (`tirnanog gates <sitzung>`). Ein
  `allow` nahm die andere weg; ein neues `deny` stand wieder da.
- Nach einem Neustart des Dienstes standen die beendeten Sitzungen mit ihren Sperren in der Liste (Regel 5).
- Bilder bei 1280 × 800 und bei der kleinsten Fenstergröße 940 × 540 angesehen.
- `scripts/verify.ps1` danach: 1538 Tests, 1538 bestanden, 0 fehlgeschlagen, 0 übersprungen.
- **Nicht geprüft:** das Blinken in der Taskleiste nach einem `deny` und ein wirkliches Vorleseprogramm –
  geprüft sind die Namen, die UI Automation nennt.
- **Nachgeholt am 2026-12-11, mit einem Fehler:** der Hinweis nach einem `deny` (Regel 6) hielt nicht. Der
  nächste Zustandswechsel der Sitzung nahm `attention` wieder weg, und nach einer Abweisung schreibt die
  CLI immer etwas – der Hinweis war nach Sekunden fort, auch ohne Oberfläche. Behoben in `SessionTracker`:
  ein Hinweis von außerhalb des Zustands bleibt, bis der Nutzer die Sitzung ansieht (so steht es in N4).
  Drei Tests dazu, zwei davon ohne die Korrektur rot. Am Fenster danach: die nicht gezeigte Sitzung steht
  unter „Braucht dich", der Fenstertitel beginnt mit „(1)"; nach dem Ansehen ist beides weg, die Sperre
  bleibt, und spätere Ausgabe bringt den Hinweis nicht zurück. `scripts/verify.ps1`: 1541 Tests, 1541
  bestanden, 0 fehlgeschlagen.

## Stand in Brokkr (2026-12-11)

Die Schritte 28 und 29 sind in Brokkr gebaut: Vertrag 0011 „Git-Hooks" dort angenommen, auf `main` mit dem
Merge-Commit `c24ac95`. Nachgesehen am 2026-12-11 im Repository von Brokkr: der Merge steht auf `main`, die
Läufe `ci`, `security` und `sbom` zu diesem Commit sind grün (`gh run list --branch main`), und Abschnitt 7
des Vertrags dort („Meldung an den Hub") deckt B1 bis B5:

- gemeldet wird nur mit beiden Variablen, über `tirnanog signal --event gate`, JSON in einer Zeile mit
  `gate`, `decision`, `reason`, `way`, `subject` – die Form, die `GateRules.Parse` annimmt;
- erst die Entscheidung, dann die Meldung; höchstens zwei Sekunden für alle Meldungen eines Laufs;
- Namen immer `codex-gate`, `verify-gate`, `policy-guard`, der Weg in `way`;
- `reason` ein deutscher Satz bis 300 Zeichen, `subject` bis 120, beide ohne Befehlszeile und ohne Adresse
  eines Ziels. Bei einem Push stehen der Name des Refs und ein kurzer SHA darin („Für <ref> (<sha9>) liegt
  kein Codex-Review vor.", `git push <ziel> <ref>`). B4 verlangt „ohne Zugangsdaten"; ein Ref-Name ist
  keine. Der Hub zeigt ihn nur in der eigenen Oberfläche und Befehlszeile und schreibt ihn in kein
  Protokoll (Regel 7, N9).

**Trockenlauf am 2026-12-11**, ohne Release und ohne Modell: Brokkr von `main` (`c24ac95`) als gewöhnliche
Build-Ausgabe im Scratchpad, sein Benutzerverzeichnis über den Testschalter `BROKKR_TEST_HOME` auf einen
Probeordner gelenkt, ein Wegwerf-Repository mit `brokkr githooks install`, darin eine PowerShell-Sitzung
eines Probedienstes aus `dist\`.

- `git commit` mit einer Python-Datei: der Hook weist ab, an der Sitzung steht `policy-guard`, „abgewiesen",
  Weg „Git-Hook", Grund „Python-Verbot: zwei.py im Commit.", Gegenstand „git commit (1 Datei)".
- Derselbe Commit ohne die Datei geht durch, und die Sperre ist weg (N14).
- `pre-push` ohne Markierung: `codex-gate`, „Für refs/heads/main (99115b124) liegt kein Codex-Review vor.",
  Gegenstand „git push origin refs/heads/main". Mit einer Markierung im Probeordner: Exit 0, Sperre weg.
  Das echte `~/.claude/codex-reviews` blieb unberührt (758 Dateien vorher und nachher).
- **Grenzen dieses Laufs:** `pre-push` lief nicht über `git push`, sondern direkt mit der Zeile, die Git ihm
  gäbe – der `codex-gate` der CLI hält in dieser Sitzung jeden Befehl mit einem Push an, auch in ein
  lokales Wegwerf-Remote, und daran wurde nicht vorbeigearbeitet. Geprüft ist eine Build-Ausgabe, nicht
  das veröffentlichte Binary. Brokkr nimmt Repositories unter dem Temp-Ordner vom Python-Verbot aus; für
  die Probe zeigte `TEMP` deshalb auf einen anderen Ordner.

**Noch nicht wirksam:** auf diesem Rechner ist `brokkr 0.2.0` installiert, und das kennt `githook` nicht
(`brokkr help` nennt es nicht). Die Meldungen gibt es erst nach einem Release von Brokkr und
`brokkr self-update`; die Git-Hooks je Repository erst nach `brokkr githooks install` dort.

### Nachtrag N14 zu B3 – abgenommen am 2026-12-11

B3 sagt in einem Satz, `pre-commit` melde `allow` bei einem Commit, und im nächsten, `policy-guard` melde
nie `allow`. Brokkr hat das für den eigenen Vertrag entschieden (dort E7) und so gebaut:

- **N14** Der Satz „meldet nie `allow`" gilt für den Hook der CLI. `pre-commit` meldet für `policy-guard`
  ein `allow`, wenn der Commit durchgeht und das Python-Verbot in diesem Repository gilt. Sonst bliebe
  eine Abweisung wegen einer Python-Datei an der Sitzung stehen, auch nachdem die Datei entfernt ist.

Folge im Hub, ohne Änderung am Code: es gibt je Gate einen Eintrag (Regel 3). Ein durchgegangener Commit
nimmt deshalb auch eine Nachfrage weg, die `policy-guard` als Hook der CLI aus einem anderen Grund gemeldet
hat (etwa eine Regeldatei). Die Nachfrage ist zu dem Zeitpunkt in der CLI längst beantwortet; die Anzeige
ist dann eher zu leer als zu voll.

### Was aus Brokkr zu „Nicht nachgewiesen" dazukommt

Brokkr nennt für die Abnahme in Schritt 31 zwei weitere offene Punkte, beide unter Codex:

- ob ein Befehl in der Sandbox `~/.claude/codex-reviews/` lesen kann und `brokkr` findet – sonst weist
  `pre-push` auch einen geprüften Commit ab;
- ob die Skill `codex-review` aus einer Codex-Sitzung die Markierung schreiben kann.

Und eine Grenze: `gh pr merge` aus Codex, OpenCode oder AGY hält kein Git-Hook auf, weil der Merge bei
GitHub läuft. Gesperrt ist er nur in Claude Code.
