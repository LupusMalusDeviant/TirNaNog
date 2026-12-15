# Vertrag 0006 – Abgleich

Status: **Abgenommen** · 2026-12-10 · A1 bis A6 entschieden, jeweils a) · Nachträge N1 bis N14 aus dem Bau
von Schritt 25 abgenommen am 2026-12-10 · Ansicht „Abgleich": Variante A gewählt und gebaut · Nachträge N15
bis N18 aus dem Bau der Ansicht abgenommen am 2026-12-10 · Nachträge N19 bis N27 aus dem Bau von Schritt 26
(MCP) abgenommen am 2026-12-10 · MCP-Teil der Ansicht: Variante A gewählt (unter den Skills) und gebaut ·
Nachträge N28 und N29 aus dem Bau des MCP-Teils der Ansicht abgenommen am 2026-12-10 · ergänzt durch
Vertrag 0008 (abgenommen am 2026-12-11): Ziele des Skill-Abgleichs sind auch beschriebene CLIs;
abgeschaltete CLIs sind keine Ziele und fehlen in der MCP-Übersicht · Nachträge N30 bis N33 vom 2026-12-12
(unten, **zur Abnahme**): die Freigabe eines MCP-Eintrags gilt nur dem Gezeigten · Nachtrag N34 vom
2026-12-13 (unten, **zur Abnahme**): ein gescheiterter `mcp`-Befehl gilt nicht als gelungen · Nachtrag N35
vom 2026-12-13 (unten, **zur Abnahme**): die Frist eines Befehls ohne Terminal gilt auch für seine Ausgabe ·
Nachtrag N36 vom 2026-12-14 (unten, **zur Abnahme**): auch nach einem `mcp`-Befehl ohne Ergebnis liest der
Dienst den Stand neu · Nachtrag N37 vom 2026-12-14 (unten, **zur Abnahme**; der Nutzer hat am selben Tag
„weiterlesen, begrenzt" gewählt): was ein zurückgelassenes Kind in die Ausgabe eines Befehls schreibt, liest
der Dienst abseits weiter – mit N37 g vom 2026-12-15 (Plan 0006, Schritt 40, **zur Abnahme**): das Verdrängen
hat eine Frist für beide Leser, und wer in ihr nicht endet, behält seinen Platz – und mit N37 h vom selben
Tag (Punkt 48, **zur Abnahme**): verdrängt wird der Reihe nach · Nachtrag N38 vom 2026-12-15 (unten,
**abgenommen** am selben Tag und gebaut): der Rechnerzugang gibt den Exitcode auch dann, wenn die Ausgabe
eines Befehls nicht zu Ende war, und mit 0 gilt ein `mcp`-Befehl als gelungen

Deckt Stufe E des Plans 0002 (Schritte 24 bis 27). Grundlage: ADR 0005 (ein MCP-Eintrag für Bifröst, Skills
als abgeglichene Dateien, führend ist `~/.claude/skills`) und Vertrag 0001, Grenze 3 (dauerhafte Änderungen
außerhalb des eigenen Datenordners macht nur das Abgleich-Modul, und nur nach Anzeige und Freigabe). Der
Nutzer hat den Vertrag am 2026-12-10 abgenommen, mit den Änderungen an den Verträgen 0001 bis 0003 und den
Entscheidungen A1 bis A6 (unten).

## Zweck

Jede CLI soll dieselben Skills und dieselben MCP-Werkzeuge sehen, ohne dass man sie an vier Stellen pflegt.
Der Hub zeigt dafür, was zwischen der führenden Quelle und den anderen CLIs abweicht, und schreibt **erst
nach Freigabe**: Skills als Kopien in einen Zielordner, den MCP-Eintrag über den eigenen `mcp`-Befehl der
jeweiligen CLI. Aufrufer sind Oberfläche und Befehlszeile über das Protokoll.

Nicht Teil dieses Vertrags: Skills umschreiben oder übersetzen, ein Abgleich zurück nach `~/.claude/skills`,
Skills oder MCP-Einträge je Projekt, Plugins und Marktplätze der CLIs, die MCP-Server hinter Bifröst (die
pflegt Bifröst) und Regeldateien wie `AGENTS.md` oder `CLAUDE.md` (Stufe F).

## Befund: was jede CLI liest und annimmt

Geprüft am 2026-12-10 auf diesem Rechner, nur mit `--help`, der Dokumentation, dem Änderungsprotokoll von
AGY und lokalen Dateien. Keine CLI lief dafür mit einem Modell, und kein Eintrag wurde geändert.

### Skills

| CLI | Fassung | Liest Skills des Nutzers aus | Wie belegt |
|---|---|---|---|
| Claude Code | 2.1.340 | `~/.claude/skills/<name>/SKILL.md` | hier liegen die Skills; führende Quelle (ADR 0005) |
| Codex | 0.175.0 | `$CODEX_HOME/skills` (sonst `~/.codex/skills`) und `~/.agents/skills` | Dokumentation („Agent Skills": `$HOME/.agents/skills`); beide Orte stehen im Programm. Welcher bei gleichem Namen gewinnt, ist nicht geprüft. |
| AGY | 1.5.28 | `~/.agents/skills`; dazu `~/.gemini/config` (gewinnt bei gleichem Namen) | Änderungsprotokoll (`agy changelog`) |
| OpenCode | 2.2.5 | `~/.config/opencode/skills`, `~/.claude/skills` **und** `~/.agents/skills` | Dokumentation (opencode.ai, „Agent Skills"); nicht an der laufenden CLI geprüft |
| PowerShell | – | – | – |

- Alle vier benutzen dasselbe Format: ein Ordner je Skill mit `SKILL.md`, im Kopf `name` und `description`.
- Unter `~/.claude/skills` liegen 27 Skills, zusammen 136 Dateien und rund 1 MiB; der größte hat 17
  Dateien und 440 KiB. Dazu ein Ordner ohne `SKILL.md`, den die Desktop-App von Claude anlegt – kein Skill.
- Bei allen 27 heißt `name` wie der Ordner. Keiner enthält einen Verweis (Symlink, Junction).
- 21 der 27 nennen etwas, das es nur in Claude Code gibt: 13 das Werkzeug `AskUserQuestion`, 6 Skill- oder
  Agent-Werkzeuge, 14 einen Pfad unter `~/.claude` (der bleibt gültig, solange die Quelle dort liegt), 13
  Einstellungen oder Hooks von Claude Code, 5 einen Schrägstrich-Befehl, 2 Werkzeugnamen der Form
  `mcp__server__werkzeug`. 2 haben Kopf-Schlüssel, die nur Claude Code kennt (`allowed-tools`,
  `argument-hint`).
- `~/.agents/skills` gibt es hier noch nicht. In `~/.codex/skills` liegt ein Skill, der nicht aus der
  Quelle stammt; er bleibt, wie er ist.
- **OpenCode liest die Quelle schon selbst.** Liegt derselbe Skill zusätzlich in `~/.agents/skills`, sieht
  OpenCode ihn zweimal. Was es dann tut, ist nicht geprüft (siehe A1).

### MCP

| CLI | Eintragen | Stand lesen | Entfernen | Token |
|---|---|---|---|---|
| Claude Code | `claude mcp add --transport http --scope user <name> <url> [-H "K: V"]` | `claude mcp get <name>` (verbindet sich dabei mit genau diesem Server) | `claude mcp remove` | nur wörtlich in `--header`; ob `${VAR}` dort ersetzt wird, ist nicht geprüft |
| Codex | `codex mcp add <name> --url <url> [--bearer-token-env-var <VAR>]` | `codex mcp get <name> --json` | `codex mcp remove` | über den **Namen** einer Umgebungsvariable; im Eintrag steht kein Token |
| OpenCode | `opencode mcp add --global <name> --url <url> [--header k=v]` | `opencode mcp list` (zeigt den Status, verbindet sich also; ob dabei der Hintergrunddienst startet, ist nicht geprüft) | **kein Befehl** | wörtlich in `--header`; ob `{env:VAR}` dort ersetzt wird, ist nicht geprüft |
| AGY | `agy mcp add [--header "K: V"] <name> <url>` (legt an oder ändert) | `agy mcp list` (Format nicht geprüft) | `agy mcp remove` | nur wörtlich in `--header` |

- Heute eingetragen: in Claude Code ein http-Eintrag für Bifröst (Name `mcpmcp`, Pfad `/mcp`, eine
  Kopfzeile `Authorization` mit wörtlichem Wert) und vier weitere Server; in Codex fünf Server, keiner davon
  Bifröst; in AGY einer (abgeschaltet); in OpenCode keiner.
- Die Ausgabe der Lesebefehle kann Kopfzeilen und Umgebungen enthalten, also Zugangsdaten.
- Stand nach dem Bau von Schritt 26 (was die Tabelle offen ließ, ist an umgelegten Konfigurationen geprüft):
  Nachtrag N19.

## Schnittstelle

### Datentypen

Alle Namen im JSON in camelCase, Aufzählungen als Text.

```text
SkillState   = "missing"    in der Quelle, nicht im Ziel
             | "same"       im Ziel, vom Hub gelegt, gleich der Quelle
             | "changed"    im Ziel, vom Hub gelegt, die Quelle ist seither anders
             | "touched"    im Ziel, vom Hub gelegt, aber dort von Hand geändert
             | "foreign"    im Ziel liegt ein Ordner dieses Namens, den der Hub nicht gelegt hat
             | "orphan"     vom Hub gelegt, in der Quelle nicht mehr da
             | "excluded"   vom Nutzer ausgenommen
             | "invalid"    taugt nicht (Grund in problem)
SkillAction  = "copy" | "update" | "remove" | "none" | "conflict"

SkillEntry   { name, state, action, files: int, bytes: long, hints: string[], problem?: string,
               excluded: bool }                                  (excluded: Nachtrag N16)
SkillReader  { harnessId, reads: "source" | "target" | "both" | "none" }
SkillReport  { source: string, target: string, planId: string, entries: SkillEntry[],
               readers: SkillReader[], problem?: string }

McpTarget    { name: string, url: string, tokenVariable?: string }
McpState     = "present" | "differs" | "absent" | "unknown" | "unsupported"
McpEntry     { harnessId, state, command?: string[], manual?: string, others: string[], problem?: string }
McpReport    { target?: McpTarget, entries: McpEntry[] }
```

- `hints` nennt, woran ein Skill hängt, das es nur in Claude Code gibt: `claude-tools`, `claude-frontmatter`,
  `claude-paths`, `claude-settings`, `slash-commands`, `mcp-tool-names`. Gefunden durch Textsuche in
  `SKILL.md` nach einer festen Liste; ein Modell fragt der Hub dafür nicht.
- `planId` ist eine Prüfsumme über alles, was ein `skills.apply` jetzt schreiben würde.
- `McpEntry.command` ist die Befehlszeile, die der Hub für diese CLI ausführen würde; `manual` steht da,
  wenn der Nutzer sie selbst ausführen muss (Regel 16). `others` nennt die Namen weiterer MCP-Einträge
  dieser CLI – nur Namen.

### Regeln für Skills

1. **Quelle** ist `~/.claude/skills` (mit `CLAUDE_CONFIG_DIR` der Ordner `skills` darin). Ein Skill ist ein
   Ordner direkt darunter mit einer Datei `SKILL.md`. Alles andere – Dateien, Ordner ohne `SKILL.md` – ist
   kein Skill und wird nicht genannt. Der Hub schreibt nie in die Quelle.
2. **Ziel** ist `~/.agents/skills` (A1 a). Der Hub legt ihn an, wenn es ihn nicht gibt, aber erst mit dem ersten
   freigegebenen Schreiben.
3. **Verzeichnis der gelegten Skills:** `<Ziel>/.tirnanog-skills.json` mit je Skill Name, Prüfsumme des
   gelegten Inhalts, Zahl der Dateien und Zeitpunkt. Der Hub fasst im Ziel nur an, was darin steht. Ist die
   Datei nicht lesbar, gilt alles im Ziel als `foreign`, und der Bericht nennt das in `problem`.
4. **Prüfsumme** eines Skills: SHA-256 über die sortierten Pfade seiner Dateien und deren Inhalt.
   Zeitstempel und Rechte zählen nicht.
5. **Zustand und Aktion:** `missing` → `copy`; `changed` → `update`; `orphan` → `remove`; `same` und
   `excluded` → `none`; `touched`, `foreign` und `invalid` → `conflict`. Ein ausgenommener Skill, den der Hub
   früher gelegt hat, ist `orphan`.
6. **Nichts geschieht von selbst.** Der Dienst liest Quelle und Ziel nur auf `skills.status` und
   `skills.apply` – kein Zeitgeber, kein Beobachten von Ordnern, kein Abgleich beim Start einer Sitzung.
7. **Freigabe** ist der Aufruf `skills.apply` mit der `planId` aus dem Bericht, den der Nutzer gesehen hat.
   Passt sie nicht mehr zu Quelle und Ziel, schreibt der Dienst nichts und meldet `-32013`.
8. **Konflikte schreibt der Dienst nie mit.** Ein `touched`-Skill wird nur überschrieben, wenn sein Name in
   `force` steht (A3). Einen `foreign`-Ordner überschreibt oder löscht der Hub nie; ein `invalid`-Skill wird
   nie gelegt.
9. **Schreiben in einem Stück:** der Skill wird in einen Ordner `.tirnanog-neu-<name>` im Ziel kopiert und
   dann an seinen Platz geschoben; der alte Stand weicht erst danach. Bricht es ab, bleibt der alte Stand,
   und der Rest des Plans läuft weiter; der Bericht nennt den Skill mit `problem`. Das Verzeichnis wird nach
   jedem Skill geschrieben.
10. **Kopiert werden Bytes**, unverändert. Der Hub liest von einem Skill nur `SKILL.md` als Text (Kopf und
    Hinweise) und schreibt keinen Inhalt in sein Protokoll.
11. **`invalid`** ist ein Skill, dessen Ordnername nicht aus Kleinbuchstaben, Ziffern, `-`, `_` und `.`
    besteht (höchstens 64 Zeichen, nicht mit `.` beginnend), dessen `SKILL.md` keinen Kopf mit `name` und
    `description` hat oder größer als 1 MiB ist, der mehr als 2000 Dateien oder 50 MiB hat, oder der einen
    Verweis (Symlink, Junction) enthält – Verweisen folgt der Hub nicht.
12. **Hinweise sperren nicht** (A2). Sie stehen im Bericht; kopiert wird der Skill trotzdem.
13. **Ausnehmen:** der Nutzer kann einzelne Skills ausnehmen (`skills.exclude`). Die Liste liegt in der
    Datenbank des Hubs.

### Regeln für MCP

14. **Ein Eintrag.** `McpTarget` nennt Name und Adresse des Gateways (A4) und, wenn es einen Token braucht,
    den **Namen** der Umgebungsvariable, in der er steht (A5). Den Token selbst kennt, speichert und
    protokolliert der Hub nie.
15. **Adresse:** `http` oder `https`, ohne Benutzerangabe, ohne Abfrage (`?…`) und ohne Fragment – dort
    könnte ein Token stecken. **Name:** Kleinbuchstaben, Ziffern, `-`, `_`; höchstens 32 Zeichen.
    **Variable:** Großbuchstaben, Ziffern, `_`; keine der Schlüsselvariablen des Abo-Schutzes.
16. **Der Hub führt einen Eintragsbefehl nur aus, wenn darin kein Geheimnis steht.** Kann eine CLI den Token
    über den Namen einer Variable nehmen (Codex: `--bearer-token-env-var`), führt der Hub den Befehl nach
    Freigabe aus. Nimmt sie ihn nur wörtlich, steht in `manual` der fertige Befehl mit dem Platzhalter
    `<TOKEN>`; ausführen muss ihn der Nutzer. Braucht das Gateway keinen Token, führt der Hub ihn bei jeder
    CLI aus.
17. **Zustand:** `present` – es gibt einen Eintrag dieses Namens mit dieser Adresse; `differs` – der Name
    ist vergeben, die Adresse eine andere; `absent`; `unknown` – der Lesebefehl ist gescheitert oder seine
    Ausgabe nicht zu deuten (Grund in `problem`); `unsupported` – die CLI kennt kein MCP (die Shell).
18. **Lesen nur auf Wunsch:** `mcp.get` zeigt den gespeicherten Stand, `mcp.check` fragt die CLIs neu. Kein
    Zeitgeber. Lässt sich der Stand einer CLI nur mit Nebenwirkung lesen (zu prüfen bei OpenCode: startet
    `mcp list` dessen Hintergrunddienst?), liest der Hub ihn dort nicht und sagt das in `problem`.
19. **Freigabe** ist der Aufruf `mcp.apply` für genau eine CLI. Der Dienst führt genau die Befehlszeile aus,
    die der Bericht als `command` gezeigt hat, mit einer Frist von 15 Sekunden, ohne Terminal und ohne die
    Schlüsselvariablen des Abo-Schutzes. Bei `differs` ändert er nichts, außer `replace` ist gesetzt.
20. **Fremde Einträge bleiben.** Der Hub entfernt oder ändert keinen MCP-Eintrag außer dem eigenen (A6).
    `mcp.remove` entfernt den eigenen über den Befehl der CLI; wo es keinen gibt (OpenCode), nennt `manual`
    die Datei.
21. **Von der Ausgabe eines Lesebefehls** behält der Dienst nur Namen, Adresse (ohne Abfrage) und ob der
    Eintrag an ist. Die Ausgabe selbst steht in keinem Protokoll und keiner Antwort.

### Methoden (Client an Dienst)

| Methode | Parameter | Ergebnis |
|---|---|---|
| `skills.status` | – | `SkillReport`: liest Quelle und Ziel und vergleicht |
| `skills.apply` | `{ planId: string, only?: string[], force?: string[] }` | `SkillReport` nach dem Schreiben. `only` beschränkt auf diese Skills; `force` nennt `touched`-Skills, die überschrieben werden dürfen. |
| `skills.exclude` | `{ name: string, excluded: bool }` | `SkillReport` |
| `mcp.get` | – | `McpReport`, der zuletzt gelesene Stand |
| `mcp.check` | `{ harnessId?: string }` | `McpReport` nach neuem Lesen |
| `mcp.set` | `McpTarget` | `McpReport`; speichert nur, fasst keine CLI an |
| `mcp.apply` | `{ harnessId: string, replace?: bool, command: string[] }` (`command` seit N30) | `McpReport` nach dem Eintragsbefehl und neuem Lesen |
| `mcp.remove` | `{ harnessId: string, name?: string, url?: string }` (`name`, `url` seit N31) | `McpReport` |

Neue Fehler: `-32013` Plan veraltet (Quelle oder Ziel haben sich seit dem Bericht geändert), `-32014`
Abgleich-Angabe ungültig (mit Feld und Grund, wie `-32010`), `-32015` Abgleich gescheitert (Schreiben oder
Befehl; der Grund ohne Ausgabe der CLI, wenn darin Zugangsdaten stehen könnten).

### Mitteilungen (Dienst an Client)

| Mitteilung | Inhalt | Wann |
|---|---|---|
| `skills.changed` | `SkillReport` | nach `skills.apply` und `skills.exclude` |
| `mcp.changed` | `McpReport` | nach `mcp.set`, `mcp.apply`, `mcp.remove` und wenn `mcp.check` etwas anderes liest |

### Befehlszeile

| Befehl | Wirkung |
|---|---|
| `tirnanog skills [--json]` | `skills.status`; Spalten SKILL, STAND, AKTION, DATEIEN, HINWEISE, darunter welche CLI woraus liest |
| `tirnanog skills sync [--only <name>]… [--force <name>]… [--yes]` | zeigt den Plan, fragt „Schreiben? [j/N]", dann `skills.apply`. Ohne Terminal und ohne `--yes` schreibt es nicht. |
| `tirnanog skills exclude <name>` · `include <name>` | `skills.exclude` |
| `tirnanog mcp [--check] [--json]` | `mcp.get` oder `mcp.check`; je CLI Stand, Befehl und was von Hand zu tun ist |
| `tirnanog mcp set <url> [--name <name>] [--token-var <VAR>]` | `mcp.set` |
| `tirnanog mcp apply <cli> [--replace] [--yes]` · `remove <cli> [--yes]` | zeigt die Befehlszeile, fragt, dann `mcp.apply` oder `mcp.remove` |

### Module

| Modul | Neu |
|---|---|
| `TirNaNog.Core` | die Datentypen; `SkillRules` (Name, Kopf, Hinweise, Zustand und Aktion aus drei Prüfsummen) und `McpRules` (Adresse, Name, Variable) – ohne Ein- und Ausgabe |
| `TirNaNog.Adapters` | je Adapter, woraus die CLI Skills liest, und ihre MCP-Bindung: Befehlszeilen zum Eintragen, Lesen und Entfernen und die Deutung der Leseausgabe – Text hinein, Zustand heraus |
| `TirNaNog.Dienst` | `SkillSync` (liest Quelle und Ziel, schreibt das Ziel und das Verzeichnis), `McpSync` (führt die `mcp`-Befehle über `IHost` aus), `SyncStore` (Ausnahmen, `McpTarget`, letzter MCP-Stand) |
| `TirNaNog.Protocol`, `TirNaNog` | Methoden, Mitteilungen, Fehler, die Befehle |
| `TirNaNog.App` | Ansicht „Abgleich"; reiner Client |

Quelle und Ziel lassen sich für Tests und einen Probedienst umlegen (`TIRNANOG_SKILLS_SOURCE`,
`TIRNANOG_SKILLS_TARGET`); getestet wird nur gegen Wegwerf-Ordner. Die MCP-Bindungen werden gegen
aufgezeichnete Ausgaben der Lesebefehle getestet (ohne Zugangsdaten) und beim Bau einmal je CLI gegen eine
umgelegte Konfiguration geprüft, wo die CLI das zulässt (`CODEX_HOME`, `CLAUDE_CONFIG_DIR`).

Architekturtests: außerhalb des Datenordners schreibt nur `SkillSync`, und nur unter das Ziel; die einzigen
Befehle, die eine CLI ändern, sind die hier genannten `mcp add` und `mcp remove`.

### Oberfläche

Eine eigene Ansicht „Abgleich" in der Leiste links, mit den Skills (Zustand, Hinweise, Plan, Freigabe) und
dem MCP-Eintrag je CLI. Fest steht: vor jedem Schreiben sieht man, was geschrieben wird, und ein Befehl, den
der Nutzer selbst ausführen muss, lässt sich kopieren.

Gewählt und für die Skills gebaut ist **Variante A** (2026-12-10): eine Tabelle, Filter darüber, Plan-Leiste
darunter.

- **Kopf:** Quelle und Ziel mit vollem Pfad, darunter, welche CLI woraus liest; ein Problem des Berichts
  (Quelle fehlt, Verzeichnis der gelegten Skills unlesbar) steht dort in der Fehlerfarbe. Knopf „Neu lesen".
- **Filter:** „Alle", „Zu schreiben", „Konflikte", „Ausgenommen", jeder mit seiner Zahl.
- **Tabelle:** je Skill Name, Stand als farbige Marke, Aktion, Hinweise in Worten (bei „taugt nicht" der
  Grund). Die gewählte Zeile zeigt ihre Knöpfe: „Überschreiben …" bei „im Ziel geändert", „Ausnehmen" oder
  „Wieder aufnehmen". Mit Tab erreicht man die gewählte Zeile und danach ihre Knöpfe, mit den Pfeiltasten
  die anderen Zeilen.
- **Plan-Leiste:** was ein Schreiben täte („Plan: 1 kopieren, 1 erneuern · 2 Konflikte bleiben liegen") und
  der Knopf „Schreiben …", der erst nach einer Rückfrage schreibt.

Der MCP-Teil steht nach der gewählten **Variante A** (2026-12-10) unter den Skills auf derselben Seite:

- **Kopf:** „MCP-Eintrag", darunter der festgelegte Eintrag in einer Zeile (Name, Adresse, Name der
  Variable mit dem Token – nie ihr Wert) und die Zählung der Stände. Knopf „Neu lesen": fragt die CLIs.
- **Zeilen:** je CLI Name, Stand als farbige Marke, die Namen ihrer anderen Einträge, Hinweis.
- **Gewählte Zeile:** die Befehlszeile in fester Schrift und was sich damit tun lässt – „Eintragen …"
  oder „Ersetzen …" (der Hub führt sie nach Rückfrage aus), „Kopieren" (Befehl zum Selbstausführen mit
  `<TOKEN>`), bei einem stehenden Eintrag „Entfernen …".

Einzelheiten in den Nachträgen N28 und N29. Alle Farben stehen im Thema; die Ansicht hat keine eigenen.

## Änderungen an bestehenden Verträgen

Mit diesem Vertrag am 2026-12-10 abgenommen und dort eingetragen:

- **0001:** In der Tabelle der Schnittstellen steht für den Abgleich dieser Vertrag. Grenze 4 bekommt den
  Zusatz: das Abgleich-Modul führt nach Freigabe die `mcp`-Befehle der CLIs aus (eintragen, entfernen) und
  auf Wunsch deren Lesebefehle.
- **0002:** die Methoden, Mitteilungen und Fehler von oben. `HarnessCapabilities` bekommt `skills` und
  `mcp`.
- **0003:** der Adapter nennt, woraus seine CLI Skills liest, und seine MCP-Bindung. Er schreibt weiter
  nichts und startet nichts.

## Fehler und Grenzen

- **Der Hub prüft nicht, ob ein Skill in einer anderen CLI auslöst.** Er legt Dateien dorthin, wo die CLI
  laut Befund liest. Ob derselbe Skill in zwei CLIs auslöst, zeigt Planschritt 27.
- **Hinweise sind Textsuche**, kein Urteil: ein Skill ohne Hinweis kann trotzdem nur in Claude Code taugen
  und umgekehrt.
- **Skripte in Skills** laufen in der anderen CLI mit deren Werkzeugen und Rechten. Der Hub prüft sie nicht.
- **Zugangsdaten in einem Skill** werden mitkopiert wie jede andere Datei; der Hub sucht nicht danach.
- **Die Variable für den Token** muss in der Umgebung stehen, aus der der Dienst gestartet wurde; setzt der
  Nutzer sie später, braucht der Dienst einen Neustart, damit seine Sitzungen sie erben.
- **Fällt Bifröst aus,** fehlen allen CLIs die MCP-Werkzeuge gleichzeitig (ADR 0005). Der Hub prüft das
  Gateway nicht selbst.
- **Ändert eine CLI ihren Skill-Ordner oder ihren `mcp`-Befehl,** stimmt der Befund nicht mehr; der Zustand
  wird dann `unknown` statt falsch.

## Offene Punkte

**Entschieden mit der Abnahme am 2026-12-10: A1 bis A6 jeweils a)** – der Vorschlag. Die anderen Fassungen
sind verworfen und stehen nur noch zum Nachlesen da. Zu A4 hat der Nutzer bestätigt: die Adresse des
Gateways ist die des heutigen Eintrags `mcpmcp` in Claude Code. Sie steht nicht in diesem Vertrag; gesetzt
wird sie mit `tirnanog mcp set`.

- **A1 – Zielordner der Skills.** Codex, AGY und OpenCode lesen alle `~/.agents/skills`.
  a) Ein gemeinsames Ziel `~/.agents/skills`: eine Kopie für drei CLIs. OpenCode sieht die Skills dann
     doppelt (es liest auch die Quelle); was es damit macht, prüft der Bau an OpenCode selbst, bevor zum
     ersten Mal geschrieben wird – stört es, kommt das als Nachtrag zurück.
  b) Je CLI ein eigener Ordner (`~/.codex/skills`, für AGY ein Ordner unter `~/.gemini/config`; OpenCode
     braucht keinen): keine Doppelten in OpenCode, dafür zwei Kopien und zwei Verzeichnisse.
  Vorschlag: a).
- **A2 – Skills mit Hinweis.** 21 von 27 nennen etwas aus Claude Code.
  a) Alle kopieren, Hinweise zeigen. Wer einen Skill nicht will, nimmt ihn aus.
  b) Skills mit Hinweis sind ausgenommen, bis der Nutzer sie einzeln zulässt.
  Vorschlag: a) – bei b) käme anfangs kaum ein Skill an, und die meisten Hinweise (Pfad unter `~/.claude`)
  stören nicht.
- **A3 – Im Ziel von Hand geändert (`touched`).**
  a) Konflikt: wird nur überschrieben, wenn der Nutzer genau diesen Skill freigibt (`force`).
  b) Die Quelle gewinnt immer.
  Vorschlag: a).
- **A4 – Name und Adresse des Eintrags.** Die Adresse nennt der Nutzer (Planschritt 24). Zum Namen:
  a) `mcpmcp`, wie der Eintrag in Claude Code heute heißt: dort ist nichts zu tun, und die Werkzeuge heißen
     in allen CLIs gleich.
  b) Ein neuer Name (`bifrost`); Claude Code bekäme dann einen zweiten Eintrag, bis der alte von Hand
     entfernt ist.
  Vorschlag: a).
- **A5 – Der Token.** Der Eintrag in Claude Code trägt ihn wörtlich. Der Hub liest ihn dort nicht aus.
  a) Eine Umgebungsvariable, die der Nutzer einmal in Windows setzt (Name frei, etwa `BIFROST_TOKEN`). Der
     Hub nennt den CLIs nur den Namen, wo sie das können (sicher: Codex; für Claude Code und OpenCode prüft
     es der Bau), und zeigt sonst den Befehl mit Platzhalter zum Selbstausführen (AGY).
  b) Immer nur den Befehl zeigen; der Nutzer führt ihn für jede CLI selbst aus.
  c) Der Nutzer gibt den Token im Hub ein, der reicht ihn auf der Befehlszeile weiter, ohne ihn zu
     speichern – er stünde dann in der Befehlszeile eines Prozesses und in der Konfiguration der CLI.
  Vorschlag: a). c) widerspricht dem Grundsatz, dass der Hub keine Zugangsdaten anfasst.
- **A6 – Andere MCP-Einträge der CLIs** (Codex fünf, AGY einer, Claude Code vier).
  a) Bleiben; der Hub nennt nur ihre Namen neben dem eigenen Eintrag.
  b) Der Hub bietet an, sie einzeln zu entfernen, weil sie laut ADR 0005 hinter Bifröst gehören.
  Vorschlag: a).

Beim Bau zu prüfen, bevor zum ersten Mal echt geschrieben wird (kommt als Nachtrag zurück): was OpenCode
mit einem doppelten Skill macht; ob `opencode mcp list` den Hintergrunddienst startet; das Format von
`agy mcp list`, `codex mcp get --json` und `claude mcp get`; ob Claude Code und OpenCode eine Variable in
einer Kopfzeile ersetzen.

## Nachträge aus dem Bau von Schritt 25 – abgenommen am 2026-12-10

Beim Bau des Skill-Abgleichs in Dienst und Befehlszeile am 2026-12-10 aufgefallen. Der Nutzer hat alle
vierzehn Punkte am 2026-12-10 abgenommen. Wo ein Nachtrag dem Text oben widerspricht, gilt der Nachtrag.

- **N1 – Schrägstrich-Befehle nur nach Namen.** Der Hinweis `slash-commands` kommt nur, wenn hinter dem
  Schrägstrich der Name eines Skills der Quelle oder eines Befehls von Claude Code steht (feste Liste, etwa
  `/compact`, `/hooks`, `/permissions`). Die reine Textsuche traf an den echten Skills Pfade von
  Webseiten (`/login`, `/mcp`) und Schalter fremder Programme (`signtool … /sha1`). An den 27 Skills
  bleiben sechs mit diesem Hinweis.
- **N2 – „settings.json" nur für sich.** Der Hinweis `claude-settings` kommt bei `settings.json` und
  `settings.local.json` nur, wenn der Name für sich steht, und bei `.claude/settings`, `.claude/hooks`,
  `.claude/commands`, `.claude/agents`. `appsettings.json` und `.vscode/settings.json` zählen nicht.
- **N3 – Fehlt die Quelle, geschieht nichts.** Gibt es den Quellordner nicht, hat der Bericht keine Einträge
  und nennt das in `problem`; `skills.apply` lehnt mit `-32015` ab. Sonst gälte alles Gelegte als „nicht
  mehr gewollt", und ein nicht eingehängtes Laufwerk räumte das Ziel leer.
- **N4 – Unlesbares Verzeichnis sperrt das Schreiben.** Zu Regel 3: solange `.tirnanog-skills.json` nicht
  lesbar ist, lehnt `skills.apply` mit `-32015` ab, statt die fehlenden Skills zu legen und das
  Verzeichnis dabei neu zu schreiben. Die Datei richtet oder löscht der Nutzer.
- **N5 – Was die Prüfsumme des Plans deckt.** `planId` sind 16 Hex-Zeichen über jeden Eintrag des
  Berichts: Name, Aktion, Prüfsumme in der Quelle, Prüfsumme im Ziel. Sie verfällt also bei jeder Änderung
  auf einer der beiden Seiten, auch an einem Skill, den `only` gar nicht nennt. Das Ausnehmen eines Skills
  ändert sie ebenfalls.
- **N6 – `force` und `only` genau.** Ein Name, den der Bericht nicht kennt, und ein `force` auf etwas,
  das nicht `touched` ist, lehnt der Dienst mit `-32014` ab (`data.field`: `only` oder `force`) und
  schreibt nichts. Ein freigegebener `touched`-Skill wird aus der Quelle überschrieben; ist er dort nicht
  mehr gewollt, wird er entfernt.
- **N7 – Ordner im Ziel ohne Namensvetter.** Was im Ziel liegt, ohne dass die Quelle einen Skill dieses
  Namens hat und ohne dass der Hub es gelegt hat, steht nicht im Bericht und wird nie angefasst. `foreign`
  heißt: gleicher Name wie ein Skill der Quelle, aber nicht vom Hub gelegt – auch bei gleichem Inhalt.
- **N8 – Ein gelegter Skill, der nicht mehr taugt.** Wird ein Skill in der Quelle `invalid`, bleibt seine
  Kopie im Ziel liegen, wie sie ist: nicht erneuert, nicht entfernt.
- **N9 – Unlesbares im Ziel gilt als geändert.** Lässt sich ein gelegter Ordner im Ziel nicht ganz lesen
  oder enthält er einen Verweis, gilt er als `touched`.
- **N10 – Schreiben in einem Stück, genauer.** Die Kopie unter `.tirnanog-neu-<name>` wird vor dem Tausch
  mit der Prüfsumme der Quelle verglichen; weicht sie ab (die Quelle änderte sich beim Kopieren), wird nicht
  getauscht. Der alte Stand weicht nach `.tirnanog-alt-<name>`, bis der neue an seinem Platz liegt, und
  kommt zurück, wenn das scheitert. Liegengebliebene Arbeitsordner eines abgebrochenen Laufs räumt der
  nächste Lauf für diesen Skill weg. Ein begonnenes `skills.apply` läuft zu Ende, auch wenn der Client geht.
- **N11 – Form des Verzeichnisses.** `{ "version": 1, "skills": { "<name>": { "hash", "files", "laidAt" } } }`.
  Eine andere Fassung gilt als unlesbar.
- **N12 – `readers` nennt nur installierte CLIs.** Die Shell steht nicht darin. `capabilities.skills` ist
  bei den vier CLIs wahr; `capabilities.mcp` kommt mit Schritt 26.
- **N13 – Befehlszeile.** `skills sync --json` verlangt `--yes` (gefragt wird dann nicht) und gibt nur den
  Bericht nach dem Schreiben aus. Ohne Terminal und ohne `--yes` endet `skills sync` mit Exit-Code 1,
  nachdem es den Plan gezeigt hat. Als Ja gelten `j`, `ja`, `y`, `yes`. Die Fehler aus N6 meldet die
  Befehlszeile schon vor der Rückfrage. `skills exclude` und `include` nennen, was aus dem Skill wird.
- **N14 – Vor dem ersten echten Schreiben weiter offen.** Was OpenCode mit einem Skill macht, den es in der
  Quelle und im Ziel findet, ließ sich ohne Modell nicht klären: `opencode debug` kennt keinen Befehl, der
  die Skills nennt. Das gehört zu Schritt 27. Bis dahin ist nur in Wegwerf-Ordner geschrieben worden;
  `~/.agents/skills` gibt es auf diesem Rechner weiterhin nicht.

### Nachweis zu Schritt 25

- Am Probedienst (`TIRNANOG_SKILLS_TARGET` auf einen Wegwerf-Ordner, Quelle die echten Skills, nur lesend):
  27 Skills erkannt, 136 Dateien; `skills sync` ohne Terminal und ohne `--yes` schrieb nichts (Exit 1);
  mit `--yes` 27 kopiert, Datei für Datei gleich der Quelle; Namen, Größen und Zeiten der Quelle davor und
  danach gleich. Danach: von Hand geänderter Skill blieb liegen und wurde erst mit `--force` überschrieben,
  ein fremder Ordner blieb, ein ausgenommener Skill wurde entfernt.
- Nicht geprüft: N14; ein Abgleich in das echte `~/.agents/skills` (das ist die Freigabe des Nutzers).

## Nachträge aus dem Bau der Ansicht „Abgleich" – abgenommen am 2026-12-10

- **N15 – wann die Ansicht liest:** `skills.status` ruft sie, wenn sie sichtbar wird und auf „Neu lesen".
  Dazwischen übernimmt sie nur die Mitteilung `skills.changed`. Sie hat keinen Takt und keinen Wächter
  (Regel 6); wer Quelle oder Ziel von Hand ändert, während sie offen ist, sieht das erst nach „Neu lesen" –
  oder beim Schreiben, das dann mit `-32013` nichts tut. Die Ansicht liest dann neu und sagt, dass nichts
  geschrieben wurde.
- **N16 – `SkillEntry.excluded`:** neu im Eintrag, wahr, wenn der Name auf der Ausnahmeliste steht – auch
  solange der Skill noch im Ziel liegt und deshalb als `orphan` oder `touched` dasteht. Ohne das Feld
  konnte die Ansicht einen eben ausgenommenen, schon gelegten Skill nicht zurückholen, weil „nicht mehr
  gewollt" auch heißen kann, dass es ihn in der Quelle nicht mehr gibt. Die Ansicht schreibt bei so einem
  Skill „ausgenommen, liegt noch im Ziel" vor die Hinweise und zählt ihn im Filter „Ausgenommen" mit. Die
  Tabelle der Befehlszeile bleibt, wie sie ist; in `--json` steht das Feld.
- **N17 – Freigabe in der Ansicht:** „Schreiben …" fragt mit dem Ziel und jedem Skill, nach Aktion sortiert
  („Kopieren: …", „Erneuern: …", „Entfernen: …"); Konflikte stehen nicht darin, weil sie liegen bleiben.
  Die Vorgabe der Rückfrage ist „Abbrechen". Erst auf „OK" geht `skills.apply` mit der `planId` genau
  des gezeigten Berichts hinaus, ohne `only` und ohne `force`. „Überschreiben …" an einer Zeile „im Ziel
  geändert" fragt eigens, sagt, dass die Änderung von Hand verloren geht, und sendet `only` und `force`
  mit genau diesem einen Namen. Hat der Bericht ein Problem, ist „Schreiben …" gesperrt.
- **N18 – was sich je Zeile tun lässt:** „Ausnehmen" bei `missing`, `same` und `changed`, „Wieder
  aufnehmen" bei allem, was ausgenommen ist (N16). Nichts bei `foreign` und `invalid` (die fasst der Hub
  ohnehin nie an) und bei einem `orphan`, den es in der Quelle nicht mehr gibt. „Ausnehmen" fragt nicht
  nach: es ändert nur die Liste im Datenordner; aus dem Ziel entfernt erst das nächste freigegebene
  Schreiben.

### Nachweis zur Ansicht

- Am Probedienst (Quelle: eine Kopie der 27 echten Skills in einem Wegwerf-Ordner, Ziel: ein zweiter
  Wegwerf-Ordner, darin jeder Stand einmal): Fensterbilder bei 1320 × 820 und 940 × 700, Namen und Auswahl
  über UI Automation gelesen. „Schreiben …" nannte in der Rückfrage die drei Skills des Plans; nach „OK"
  stand im Protokoll „1 kopiert, 1 erneuert, 1 entfernt", der fremde Ordner blieb unberührt. „Überschreiben …"
  mit sofortigem „Abbrechen": 17 Sekunden beobachtet, die Datei blieb von Hand geändert, keine Zeile
  `skills.apply`. „Ausnehmen" und „Wieder aufnehmen" wechselten Stand und Zahl der Filter.
- Vorbehalt: auf dem Entwicklungsrechner wurden offene Rückfragen – auch eine fremde Probe-Rückfrage mit
  Vorgabe „Abbrechen" – nach 2,6 bis 7,6 Sekunden ohne mein Zutun mit „OK" beantwortet. Wer oder was dort
  antwortet, ist nicht geklärt. „Eine offene Rückfrage bleibt stehen, bis der Nutzer antwortet" ist deshalb
  hier nicht nachgewiesen.
- Nicht geprüft: die Tab-Reihenfolge mit der Tastatur von Hand, eine Bildschirmlese-Software, ein Abgleich
  in das echte `~/.agents/skills`.

## Nachträge aus dem Bau von Schritt 26 (MCP) – abgenommen am 2026-12-10

Gebaut am 2026-12-10 in Kern, Adaptern, Dienst und Befehlszeile. Wo der Bau vom Text oben abweicht oder ihn
genauer fasst, steht es hier.

- **N19 – Befund, geprüft an umgelegten Konfigurationen** (`CLAUDE_CONFIG_DIR`, `CODEX_HOME`, XDG-Ordner
  für OpenCode; die echten Konfigurationen blieben unberührt, Prüfsummen vorher und nachher gleich):
  - **Claude Code:** `mcp get <name>` nennt `Type:` und `URL:` und, im Klartext, die Kopfzeilen. Fehlt
    der Name, lautet die Meldung `No MCP server named "<name>". Configured servers: a, b` – ohne sich zu
    verbinden. Der Hub fragt deshalb zweimal: nach dem Eintrag und nach einem Namen, den es nicht gibt
    (`tirnanog-kein-eintrag`); aus der zweiten Meldung kommen die Namen der anderen Einträge. `mcp add` auf
    einen vergebenen Namen lehnt ab. **`${VAR}` in einer Kopfzeile ersetzt Claude Code beim Verbinden**
    (an einem lokalen Horcher geprüft); in seiner Konfiguration steht dann der Name der Variable, nicht der
    Token. Der Hub führt den Befehl für Claude Code deshalb selbst aus:
    `claude mcp add --transport http --scope user <name> <url> --header "Authorization: Bearer ${VAR}"`.
    Entfernen: `claude mcp remove <name> --scope user`.
  - **Codex:** gelesen wird mit `codex mcp list --json` statt `mcp get <name> --json` – ein Aufruf
    liefert den Eintrag und die Namen der anderen (`name`, `enabled`, `transport.url`), ohne Verbindung.
    `mcp add` ersetzt einen Eintrag gleichen Namens ohne Rückfrage.
  - **AGY:** `agy mcp list` gibt eine Tabelle `NAME  TYPE  STATUS  COMMAND/URL` aus, ohne Kopfzeilen.
    `mcp add` und `mcp remove` hat der Bau **nicht** ausgeführt: AGY hat keine umlegbare Konfiguration, es
    träfe die echte. Der Text einer leeren Liste ist nicht bekannt; was sich nicht deuten lässt, wird
    `unknown`.
  - **OpenCode 2.2.5:** `mcp add --global` schreibt den Eintrag, aber `mcp list --standalone` zeigt ihn
    danach nicht an; ohne `--standalone` liefe der Befehl über den Hintergrunddienst von OpenCode. Der Hub
    liest OpenCode deshalb nicht (Regel 18): der Stand ist dort immer `unknown`, mit diesem Grund. Ob
    OpenCode `{env:VAR}` in einer Kopfzeile ersetzt, ließ sich so nicht prüfen; mit Token bleibt es beim
    Befehl zum Selbstausführen.
- **N20 – wer was ausführt.** Ohne Token führt der Hub den Eintragsbefehl bei allen vier CLIs aus. Mit Token:
  bei Claude Code und Codex der Hub (die CLI bekommt nur den Namen der Variable), bei AGY und OpenCode der
  Nutzer (`manual` mit `<TOKEN>`). `mcp.apply` für eine CLI mit `manual` scheitert mit `-32014` (Feld
  `harnessId`) und führt nichts aus.
- **N21 – `mcp.apply` liest zuerst neu.** Steht der Eintrag (`present`), läuft kein Befehl. Bei `differs`
  **und bei `unknown`** ändert der Dienst nichts ohne `replace` (`-32014`, Feld `replace`) – bei `unknown`
  könnte ein Eintrag gleichen Namens da sein, den der Befehl ersetzt. Ersetzen heißt in Claude Code: erst
  `mcp remove`, dann `mcp add`; in den anderen ersetzt `mcp add` selbst. Nach dem Befehl liest der Dienst
  noch einmal: steht der Eintrag nicht da, ist das `-32015`. Wo er nicht lesen kann (OpenCode), bleibt der
  Stand `unknown`, und die Befehlszeile sagt „Ausgeführt. Der Stand ist nicht lesbar".
- **N22 – `mcp.remove`** liest zuerst neu und entfernt nur bei `present`. `absent`: nichts zu tun.
  `differs` (der Name gehört einem anderen Eintrag) und `unknown` lehnt es ab (`-32014`). Für OpenCode
  nennt nicht `manual`, sondern die Fehlermeldung von `mcp.remove` die Datei (`mcp.servers.<name>` in
  `~/.config/opencode/opencode.json`); `manual` bleibt die Zeile zum Eintragen.
- **N23 – `problem` auch bei lesbarem Stand:** „Der Eintrag ist in <CLI> abgeschaltet" (Stand bleibt
  `present`) und, solange der Eintrag fehlt oder abweicht, „Die Variable <VAR> steht nicht in der Umgebung
  des Dienstes" – geprüft wird nur, ob sie gesetzt ist; ihr Wert wird weder behalten noch gezeigt. Vor dem
  ersten Lesen: `unknown` mit „Noch nicht gelesen"; ohne festgelegten Eintrag: `unknown` mit dem Hinweis
  auf `tirnanog mcp set`, und `mcp.check`, `mcp.apply`, `mcp.remove` scheitern mit `-32014` (Feld
  `target`).
- **N24 – Ablage.** `SyncStore` hält den Eintrag (Name, Adresse, Name der Variable) und je CLI, was zuletzt
  gelesen wurde: Namen, Adressen ohne Abfrage, an oder aus. Ändert `mcp.set` Name oder Adresse, ist das
  Gelesene vergessen; eine andere Variable lässt es stehen. Im Protokoll des Dienstes steht je Aufruf nur
  die Kennung der CLI und der Stand.
- **N25 – Vertrag 0003.** `IHarnessAdapter.Mcp` ist die Bindung (Programm, Lesebefehle, Deutung,
  Eintrags- und Entfernbefehl); die Shell hat keine. `capabilities.mcp` ist bei den vier CLIs wahr.
  `IHost.Query` führt jetzt außer Auskunftsbefehlen nach Freigabe auch `mcp add` und `mcp remove` aus –
  weiter ohne Terminal, ohne Schlüsselvariablen, mit Frist. Ein Architekturtest hält fest, dass jede
  Bindung zum Ändern nur `mcp add` und `mcp remove` und zum Lesen nur `mcp get` und `mcp list` nennt.
- **N26 – Befehlszeile.** `mcp set <url>` ohne `--name` nimmt `mcpmcp` und ersetzt den ganzen Eintrag
  (ohne `--token-var` also: kein Token). `mcp apply` und `mcp remove` lesen die CLI zuerst neu, zeigen
  Stand und Befehlszeile und fragen „Ausführen? [j/N]" / „Entfernen? [j/N]"; ohne Terminal und ohne
  `--yes` geschieht nichts (Exit 1), mit `--json` ist `--yes` Pflicht. Ein Befehl zum Selbstausführen wird
  gezeigt und nicht ausgeführt (Exit 1). `--replace` gilt für `differs` und `unknown`.
- **N27 – Oberfläche.** Gebaut ist das Modell des MCP-Teils (`McpBoard`: je CLI Stand, andere Einträge,
  Hinweis, Befehlszeile, „Eintragen …" / „Ersetzen …" / „Entfernen …", Befehl zum Kopieren, Rückfragen
  mit der genauen Befehlszeile). Vor „Eintragen …" liest die Ansicht die CLI neu, wie die Befehlszeile.
  **Offen ist die Anordnung** in der Ansicht „Abgleich" – zwei Varianten liegen dem Nutzer vor; gebaut wird
  die gewählte. Festgelegt wird der Eintrag vorerst nur in der Befehlszeile (`tirnanog mcp set`).

### Nachweis zu Schritt 26

- Tests: `McpRulesTests`, `McpBindingTests` (gegen Ausgaben der CLIs vom 2026-12-10, ohne Zugangsdaten),
  `McpSyncTests` und `McpCommandTests` (über die echte Pipe, die CLIs nachgestellt), `McpBoardTests`,
  zwei Architekturtests.
- Am Probedienst mit den echten CLIs und umgelegten Konfigurationen, über `tirnanog mcp …`: festlegen,
  lesen (Claude Code und Codex `fehlt`, daneben die Namen der anderen Einträge), eintragen in Codex und
  Claude Code (`eingetragen`), andere Adresse (`anders eingetragen`; ohne `--replace` abgelehnt, mit ihm
  ersetzt), entfernen (fremde Adresse abgelehnt, eigener Eintrag entfernt, andere Einträge geblieben),
  OpenCode ohne Token mit `--replace` eingetragen (die Wegwerf-Konfiguration nennt den Eintrag). AGY: nur
  gelesen. Der Probewert der Variable steht weder im Protokoll noch in der Datenbank des Dienstes.
- Nicht geprüft: `agy mcp add` und `agy mcp remove`; der Text von `agy mcp list` ohne Einträge; die Meldung
  von Claude Code, wenn gar kein Server eingetragen ist (angenommen: ohne „Configured servers"); ob OpenCode
  `{env:VAR}` ersetzt; ein Eintrag in eine **echte** Konfiguration – der erste `mcp apply` ist die Freigabe
  des Nutzers; ob die Werkzeuge von Bifröst danach in jeder CLI ankommen.

## Nachträge aus dem Bau des MCP-Teils der Ansicht – abgenommen am 2026-12-10

Gebaut am 2026-12-10 nach der gewählten Variante A.

- **N28 – Ablauf im MCP-Teil.** Geht die Ansicht auf, holt sie mit `mcp.get` den zuletzt gelesenen Stand;
  das fragt keine CLI (Regel 18). Die CLIs fragen nur „Neu lesen" im MCP-Teil (`mcp.check` für alle) und
  der Schritt vor einer Rückfrage: „Eintragen …" und „Ersetzen …" lesen zuerst die eine CLI neu
  (`mcp.check` mit `harnessId`), die Rückfrage zeigt Stand und Befehlszeile von eben. Steht der Eintrag
  inzwischen, gibt es keine Rückfrage, nur den Hinweis. „Entfernen …" fragt mit dem gezeigten Stand; der
  Dienst liest vor dem Entfernen ohnehin neu (N23). Scheitert ein Aufruf, zeigt das Fenster die Meldung
  und die Ansicht holt den Stand des Dienstes noch einmal. Solange ein Aufruf läuft, ruhen die Knöpfe.
  Ohne festgelegten Eintrag ist „Neu lesen" gesperrt und sagt, womit man ihn festlegt. Die Mitteilung
  `mcp.changed` bringt die Ansicht auf den Stand, auch wenn die Befehlszeile etwas geändert hat.
  „Kopieren" legt die Befehlszeile mit `<TOKEN>` in die Zwischenablage. Die Namen der CLIs kommen aus
  `harness.list`.
- **N29 – Mindesthöhe.** Die Ansicht „Abgleich" ist mindestens 640 Punkte hoch; ist das Fenster niedriger
  (es geht bis 540), rollt die ganze Ansicht, statt dass der MCP-Teil die Tabelle der Skills verdrängt.
  Das betrifft auch den Teil für die Skills.

### Nachweis zum MCP-Teil der Ansicht

- Am Probedienst mit umgelegten Konfigurationen, bedient über UI Automation, Fenster 1320×900, 1320×820,
  940×700 und 940×540: Stand beim Öffnen (`unbekannt`, „Noch nicht gelesen"), „Neu lesen" (Claude Code,
  Codex und AGY `fehlt` mit den Namen der anderen Einträge, OpenCode `unbekannt`), „Eintragen …" für
  Codex mit „Abbrechen" (nur gelesen, nichts ausgeführt) und mit „OK" (`eingetragen`), „Entfernen …" für
  Codex (`fehlt`, die Wegwerf-Konfiguration nennt den Eintrag nicht mehr), AGY und OpenCode mit Token als
  Befehl zum Selbstausführen mit „Kopieren". Die echten Konfigurationen von Codex und OpenCode sind
  unverändert (Änderungszeit), die von Claude Code enthält die Probe-Adresse nicht.
- Nicht geprüft: „Kopieren" (hätte die Zwischenablage des Nutzers überschrieben); „Ersetzen …" und ein
  gescheiterter Befehl über die Ansicht (beides über die Befehlszeile und in den Tests des Dienstes
  geprüft); die Reihenfolge mit Tab von Hand und ein Bildschirmleser; dass eine Rückfrage offen bleibt, bis
  der Nutzer antwortet (die Rückfrage zu „Entfernen …" war zu, bevor mein Werkzeug sie fand – ausgeführt
  wurde am Probedienst).

## Nachträge vom 2026-12-12 – die Freigabe gilt nur dem Gezeigten (zur Abnahme)

Aus Plan 0006, Schritt 3 (Befund 10 des ersten Reviews). Regel 19 sagt, der Dienst führe „genau die
Befehlszeile aus, die der Bericht als `command` gezeigt hat". Gehalten hat er das nur, solange niemand
dazwischen etwas änderte.

Was galt, und was daran falsch war:

- `mcp.apply` nannte nur die CLI und `replace`. Die Befehlszeile baute der Dienst beim Aufruf aus dem
  Eintrag, der **dann** festgelegt war. Legte ein anderer Client (ein zweites Fenster, die Befehlszeile)
  zwischen Anzeige und Ja mit `mcp.set` eine andere Adresse fest, lief eine Zeile, die niemand gesehen
  hatte. Nachgestellt: gezeigt `… --url https://gateway.example/mcp`, ausgeführt
  `… --url https://woanders.example/mcp`.
- `tirnanog mcp remove` rief `mcp.remove` ohne Rückfrage, wenn der gezeigte Stand nicht `eingetragen` war
  – gedacht, damit der Dienst sagt, warum nichts zu entfernen ist. Las der Dienst den Stand einen
  Augenblick später als `present` (die CLI antwortete wieder, oder der Eintrag kam dazwischen dazu),
  entfernte er ihn, ohne dass jemand gefragt worden war. Nachgestellt mit einer Ausgabe, die erst beim
  zweiten Lesen zu deuten ist.

Was jetzt gilt:

- **N30 – `mcp.apply` nennt die gezeigte Befehlszeile.** Parameter: `{ harnessId, replace?, command }`;
  `command` ist `McpEntry.command` aus dem Bericht, den die Rückfrage gezeigt hat (Programm und Argumente).
  Der Dienst liest wie bisher zuerst neu (N21); steht der Eintrag, läuft nichts. Sonst baut er die Zeile aus
  dem jetzt festgelegten Eintrag und führt sie nur aus, wenn sie Glied für Glied dieselbe ist. Ist sie es
  nicht: `-32013`, nichts läuft, und die Meldung nennt die Zeile, die jetzt liefe. Fehlt `command` oder ist
  es leer: `-32014` (Feld `command`). Erst danach gilt die Prüfung von `replace`.
- **N31 – `mcp.remove` nennt den gezeigten Eintrag.** Parameter: `{ harnessId, name?, url? }`, Name und
  Adresse aus `target` des gezeigten Berichts. Mit beiden: sie müssen der festgelegte Eintrag sein (der
  Name genau, die Adresse nach dem Vergleich aus Regel 17: Groß und klein im Rechnernamen und ein
  Schrägstrich am Ende zählen nicht), sonst `-32013`, bevor eine CLI gefragt wird. Die genannte Adresse
  muss selbst eine sein, die sich festlegen ließe (Regel 15): mit Benutzerangabe, Abfrage oder Fragment
  ist sie nicht die gezeigte, auch wenn der Rest stimmt (Befund aus dem Review dieses Schrittes – der
  Vergleich aus Regel 17 streicht diese Teile). Nur eins von beiden:
  `-32013`. **Ohne beide entfernt der Dienst nichts:** er sagt wie bisher, warum nichts zu entfernen ist
  (N22: `absent` – nichts zu tun, `differs` und `unknown` – `-32014`, kein Befehl der CLI – die Datei), und
  steht der Eintrag doch da, antwortet er mit `-32013` („Entfernt wird er erst nach der Rückfrage").
- **N32 – die Clients.** `tirnanog mcp apply` schickt die Zeile, die es als „Befehl:" gezeigt hat.
  `tirnanog mcp remove` schickt den Eintrag nur, nachdem es `eingetragen` gezeigt und ein Ja bekommen hat
  (oder `--yes`); in jedem anderen Fall ruft es ohne Eintrag. Die Ansicht „Abgleich" trägt Zeile und
  Eintrag in ihrer Rückfrage mit und schickt genau diese. Bei `-32013` endet die Befehlszeile mit Exitcode
  1 und der Meldung des Dienstes; die Ansicht zeigt die Meldung und danach den Stand des Dienstes.
- **N33 – `protocol` ist `2`.** Beide Methoden verlangen jetzt, was ein Client der Fassung 1 nicht schickt,
  und ein Dienst der Fassung 1 nähme die Freigabe eines neuen Clients ohne die Bindung an. Deshalb steigt
  die Fassung (Vertrag 0002, „Fassung"): alt und neu finden nicht zueinander, sondern melden `-32001` mit
  beiden Fassungen. Ein noch laufender Dienst des alten Baus muss beendet werden, **bevor** die Dateien
  getauscht werden, mit der bisherigen Befehlszeile (`tirnanog serve --stop`): auch das Beenden braucht
  die Anmeldung, und die neue Befehlszeile bekommt sie vom alten Dienst nicht (Befund aus dem Review
  dieses Schrittes). Läuft er nach dem Tausch noch, bleibt das Beenden seines Prozesses. Das ist die erste
  Änderung an einer bestehenden Methode; Vertrag 0002 hatte bisher nur Ergänzungen.
- `-32013` heißt damit auch beim MCP-Abgleich: was die Freigabe nennt, ist nicht mehr das, was der Dienst
  jetzt täte; nichts wurde ausgeführt.

Was nicht gebunden ist:

- **Das Entfernen vor dem Ersetzen in Claude Code** (N21: erst `mcp remove`, dann `mcp add`) steht nicht in
  der gezeigten Zeile; die Rückfrage sagt „Er wird ersetzt", und `replace` bleibt Pflicht.
- **Die Konfiguration der CLI selbst.** Der Dienst liest unmittelbar vor dem Befehl; ändert jemand die
  Datei der CLI in genau diesem Augenblick von Hand, sieht er es nicht.
- **`--yes`** überspringt die Frage, nicht die Bindung: gebunden wird an das, was der Befehl gelesen und
  als Zeile ausgegeben hat.
- **Der Wert der Token-Variable**: der Hub kennt ihn nicht (Regel 16), also auch nicht die Freigabe.

Nachweis:

- Nachstellung am unveränderten Code, je ein Test: die Freigabe führte die Zeile mit der fremden Adresse
  aus; `mcp remove` mit der Antwort „n" entfernte den Eintrag trotzdem (es war nie gefragt worden).
- `McpSyncTests` über die echte Pipe: ein zweiter Client legt nach `mcp.check` eine andere Adresse fest –
  die Freigabe mit der gezeigten Zeile ist `-32013`, kein Befehl läuft; eine Freigabe ohne oder mit leerer
  Zeile ist `-32014` (Feld `command`); eine fremde Zeile ist auch mit `replace` `-32013`; `mcp.remove` mit
  einem anderen Eintrag als dem gezeigten, nur mit Name, nur mit Adresse oder mit fremder Adresse ist
  `-32013`; ohne Eintrag bleibt ein vorhandener stehen; eine anders geschriebene Adresse desselben
  Eintrags gilt.
- `McpCommandTests`: während `mcp apply` und `mcp remove` auf die Antwort warten, legt ein zweiter Client
  einen anderen Eintrag fest – Exitcode 1, „nicht mehr der gezeigte", kein Befehl; ein Stand, der erst beim
  zweiten Lesen `eingetragen` ist, wird nicht entfernt. `McpBoardTests`: die Rückfrage der Ansicht trägt
  Zeile und Eintrag.
- Gegenprobe: jede der drei Prüfungen im Dienst einzeln abgeschaltet – 3, 2 und 5 dieser Tests scheitern.
- Native AOT: die Befehlszeile aus dem Arbeitsstand, mit `scripts\publish.ps1 -Out` in einen Scratch-Ordner
  gebaut (signiert, „Valid"), als Dienst mit eigenem Datenordner, eigener Pipe und einer
  Wegwerf-Konfiguration für Codex (`CODEX_HOME`); gefragt wurde nur Codex 0.177.3, nur mit `mcp`-Befehlen.
  Ein roher Client mit Fassung 1: `-32001` („Client 1, Dienst 2"). `mcp.apply` ohne Zeile: `-32014`; mit
  fremder Zeile und, nachdem ein zweiter Client eine andere Adresse festgelegt hatte, mit der vorher
  gezeigten: `-32013`, die Wegwerf-Konfiguration blieb leer. `tirnanog mcp apply codex --yes`:
  „Eingetragen.", eine Zeile mit der Probe-Adresse. `mcp.remove` ohne Eintrag, mit fremder Adresse und nur
  mit Namen: `-32013`, der Eintrag blieb. `tirnanog mcp remove codex --yes`: „Entfernt.", keine Zeile mehr.
  Die echte Konfiguration von Codex hat vorher und nachher dieselbe Prüfsumme. `dist\` ist dabei nicht neu
  gebaut worden.
- Nicht geprüft: die Rückfrage der Ansicht am laufenden Fenster (geprüft ist das Modell dahinter und der
  Aufruf im Dienst); Claude Code, OpenCode und AGY an der echten CLI (ihre Zeilen entstehen an derselben
  Stelle, belegt nur in den Tests mit nachgestellten CLIs); eine Oberfläche des alten Baus gegen einen
  Dienst des neuen und umgekehrt (belegt ist die Abweisung eines rohen Clients mit Fassung 1).
- Aus dem Review dieses Schrittes: `mcp.remove` mit der Adresse des Eintrags und angehängter Abfrage,
  angehängtem Fragment oder Benutzerangabe entfernte den Eintrag (drei Testzeilen, am Stand vor der
  Korrektur rot); jetzt `-32013`, kein Befehl. Umstieg, am Probedienst des alten Baus (`dist\`, Fassung 1)
  mit der neuen Befehlszeile: `ls`, `serve --stop` und `serve` melden „Protokollfassung passt nicht",
  Exitcode 1, der Dienst läuft weiter; die alte Befehlszeile beendet ihn.

## Nachtrag vom 2026-12-13 – ein gescheiterter Befehl gilt nicht als gelungen (N34, zur Abnahme)

Aus Plan 0006, Schritt 8 (Befund 11 des ersten Reviews). Der Dienst führte `mcp add` und `mcp remove` über
`IHost.Query` aus, und das gab nur die Ausgabe zurück: ob der Befehl mit einem Fehler endete, erfuhr
niemand. Aufgefangen hat das nur das Lesen danach – und nur dort, wo es etwas entschied.

Was galt, und was daran falsch war (nachgestellt an der ausgelieferten Fassung, mit zwei nachgebauten CLIs,
deren ändernde Befehle mit 1 enden):

- **OpenCode**, dessen Stand der Hub nie liest (Regel 18): `tirnanog mcp apply opencode --replace --yes`
  meldete „Ausgeführt. Der Stand ist nicht lesbar", Exitcode 0 – obwohl der Befehl gescheitert war.
- **`mcp.remove`** prüfte danach nur, ob der Eintrag noch `present` ist. War der Stand nach dem Befehl nicht
  lesbar (`unknown`), galt das als Erfolg: `tirnanog mcp remove codex --yes` meldete „Entfernt.", Exitcode 0.
- **Ersetzen in Claude Code** (N21: erst `mcp remove`, dann `mcp add`): scheiterte das Entfernen, lief das
  Eintragen trotzdem.

Was jetzt gilt:

| Nr. | Betrifft | Was gilt |
|---|---|---|
| N34 a | Regel 19, N21, N22 | **Ein Befehl, der eine CLI ändert, ist nur mit dem Exitcode 0 gelungen.** Endet `mcp add` oder `mcp remove` anders, antwortet der Dienst mit `-32015`: „Der Befehl von <CLI> ist gescheitert (Exitcode n); seine Ausgabe zeigt der Hub nicht." und dahinter, was der Befehl hinterlassen hat. Das gilt auch, wenn der Eintrag danach dasteht: gemeldet wird, was die CLI gemeldet hat, und der Bericht zeigt den Stand. |
| N34 b | N21, N24 | **Nach einem gescheiterten Befehl liest der Dienst den Stand neu** und merkt ihn sich. Die Meldung nennt ihn („steht danach da", „steht danach nicht da", „ein Eintrag mit einer anderen Adresse", „nicht lesbar"), und `mcp.get` zeigt ihn. Nach einem Befehl, der nicht startete oder in der Frist nicht endete, liest er nicht noch einmal (die CLI antwortet dann vermutlich auch darauf nicht). |
| N34 c | N21 | **Scheitert das Entfernen vor dem Ersetzen, läuft das Eintragen nicht.** |
| N34 d | N22 | **`mcp.remove` ist nur gelungen, wenn der Stand danach lesbar ist** und der Eintrag nicht mehr dasteht. Ist er nach einem Befehl mit Exitcode 0 `unknown`: `-32015`, „… lief, aber der Stand danach ist nicht lesbar; ob der Eintrag entfernt ist, weiß der Hub nicht." |
| N34 e | N21 | **`mcp.apply`** meldet nach einem Befehl mit Exitcode 0 und einem Stand `unknown` dasselbe („ob der Eintrag steht, weiß der Hub nicht") statt „steht danach nicht da". Wo der Hub nie liest (OpenCode), bleibt es bei „Ausgeführt. Der Stand ist nicht lesbar" – der Exitcode ist dort das einzige Zeichen, und er wird jetzt gelesen. |
| N34 f | Regel 21, `-32015` | **Die Ausgabe eines gescheiterten Befehls verlässt den Dienst nicht:** sie steht in keiner Meldung, keinem Bericht und keinem Protokoll. Im Protokoll steht eine Zeile `mcp.run: <cli> exit <n>, danach <stand>`. |
| N34 g | Regel 17 | **Der Exitcode eines Lesebefehls entscheidet nichts.** Claude Code beantwortet `mcp get <name>` für einen Namen, den es nicht gibt, mit dem Exitcode 1 und der Liste der vorhandenen; gedeutet wird weiter die Ausgabe (Regel 17: `unknown`, wenn sie nicht zu deuten ist). |
| N34 h | Vertrag 0003, `IHost` | `IHost.Run` führt einen Befehl aus wie `IHost.Query` (ohne Terminal, ohne Schlüsselvariablen, mit Frist) und liefert Ausgabe und Exitcode; `Query` ist dasselbe ohne den Exitcode. `McpSync` nimmt für ändernde Befehle `Run`, für Lesebefehle `Query`. Auskunftsbefehle (Fassung, Verbrauch, neueste Fassung eines Pakets) bleiben bei `Query`. |

Abgelesen an den echten CLIs am 2026-12-13, jede gegen eine Wegwerf-Konfiguration (`CLAUDE_CONFIG_DIR`,
`CODEX_HOME`, `XDG_*`):

| Befehl | Exitcode |
|---|---|
| `claude mcp get <fehlt>` | 1 |
| `claude mcp add …` (neu) / (Name vergeben) | 0 / 1 |
| `claude mcp remove …` (da) / (fehlt) | 0 / 1 |
| `codex mcp list --json` | 0 |
| `codex mcp add …` (neu oder vorhanden) / (ohne Wert hinter `--url`) | 0 / 2 |
| `codex mcp remove …` (da) / (fehlt) | 0 / 0 |
| `opencode mcp add --global …` / (ohne Wert hinter `--url`) | 0 / 1 |

Was bleibt:

- **Der Exitcode ist das Wort der CLI.** Eine CLI, die scheitert und trotzdem mit 0 endet, erkennt der Hub
  nur am Lesen danach – bei OpenCode also gar nicht. Codex endet auf `mcp remove` für einen Namen, den es
  nicht gibt, mit 0; der Hub ruft das nicht (N22: er entfernt nur bei `present`).
- **AGY ist nicht abgelesen** (seine Konfiguration lässt sich nicht umlegen). Endet sein `mcp add` oder
  `mcp remove` im Erfolg anders als mit 0, meldete der Hub einen Fehler, obwohl der Eintrag steht; die
  Meldung sagte dann „steht danach da".
- **Clients hören von einem gescheiterten Befehl nicht über `mcp.changed`.** Der Stand ist neu gelesen und
  steht in `mcp.get`; die Ansicht holt ihn nach jeder Fehlermeldung. Ein zweites Fenster sieht ihn erst
  beim nächsten Lesen. Das war vorher bei `-32015` schon so.
- **Nach einem Ersetzen in Claude Code, bei dem das Entfernen gelingt und das Eintragen scheitert,** ist der
  alte Eintrag weg und der neue nicht da. Die Meldung sagt das („steht danach nicht da"); zurückgeholt
  wird der alte nicht.

Nachweis:

- Nachstellung am unveränderten Stand: `McpSyncTests`, ein Entfernen, nach dem der Stand nicht lesbar ist,
  kam als Erfolg zurück (rot). An der ausgelieferten Fassung (Scratch-Bau mit dem Stand von `779e5a1`) mit den zwei
  nachgebauten CLIs: die beiden Meldungen oben, jeweils Exitcode 0.
- `McpSyncTests` über die echte Pipe, zehn neue Tests: ein Eintragsbefehl mit Exitcode 1 scheitert bei
  OpenCode (Stand nie lesbar), bei Codex (Eintrag steht nicht da) und auch dann, wenn der Eintrag dasteht;
  die Ausgabe des Befehls steht weder in Meldung noch Bericht noch Protokoll; scheitert das Entfernen vor
  dem Ersetzen, läuft kein Eintragen; ein Lesebefehl mit Exitcode 1 wird gedeutet; ein unlesbarer Stand
  nach Eintragen und nach Entfernen ist ein Fehler mit eigener Meldung; ein Entfernbefehl mit Exitcode 1
  scheitert, mit lesbarem und mit unlesbarem Stand danach. Die nachgebaute Claude-CLI der Tests endet jetzt
  wie die echte mit 1, wenn der Name vergeben ist oder der gefragte fehlt.
- `HostCommandTests` an wirklichen Skripten, unter Windows und Linux: `Run` nennt den Exitcode (0, 1, 3) und
  die Ausgabe, auch wenn sie nur auf der Fehlerausgabe steht; `Query` gibt die Ausgabe unabhängig vom
  Exitcode; ein Programm, das es nicht gibt, und ein Befehl über der Frist geben nichts zurück.
- Gegenprobe: acht Stellen einzeln zurückgenommen (der Exitcode zählt nicht; unlesbar nach dem Entfernen
  gilt als Erfolg; der Rechnerzugang meldet immer 0; unlesbar nach dem Eintragen heißt „steht nicht da";
  kein neues Lesen nach dem Scheitern; auch Lesebefehle nur mit 0; die Meldung wiederholt die Ausgabe; das
  Eintragen läuft nach gescheitertem Entfernen) – jedes Mal scheitern 1 bis 7 der 72 Tests.
- Native AOT, Fehlerfall: die Befehlszeile aus dem Arbeitsstand (`scripts\publish.ps1 -Out`, signiert,
  „Valid") als Dienst mit eigenem Datenordner und einem Suchpfad, der nur die zwei nachgebauten CLIs und
  Windows nennt. `mcp apply opencode --replace --yes`: „… gescheitert (Exitcode 1) … Der Stand danach ist
  nicht lesbar.", Exitcode 1. `mcp apply codex --yes`: „… gescheitert (Exitcode 1) … steht danach nicht da.",
  Exitcode 1. `mcp remove codex --yes` bei einem Stand, der danach nicht lesbar ist: „… gescheitert
  (Exitcode 1) … nicht lesbar.", Exitcode 1. Der erfundene Wert aus der Ausgabe der Skripte stand in keiner
  Zeile und in keiner der zwei Dateien des Datenordners.
- Native AOT, Gutfall an den echten CLIs mit Wegwerf-Konfigurationen: Codex eintragen („Eingetragen."),
  noch einmal („Nichts zu tun"), entfernen („Entfernt."); Claude Code eintragen, mit anderer Adresse
  ersetzen (entfernen, dann eintragen), entfernen; OpenCode eintragen („Ausgeführt. Der Stand ist nicht
  lesbar") – jedes Mal Exitcode 0. Die echten Konfigurationen von Codex und OpenCode haben vorher und
  nachher dieselbe Prüfsumme, die Probe-Adresse steht nicht in der von Claude Code. AGY wurde nicht
  eingetragen und nicht entfernt. `dist\` ist nicht neu gebaut worden.
- Nicht geprüft: die Meldung in der Ansicht am laufenden Fenster (sie zeigt die Meldung des Dienstes wie
  jede andere); AGY an der echten CLI; eine echte CLI im Fehlerfall über den Hub (die Exitcodes sind an den
  CLIs selbst abgelesen, der Weg durch den Hub an den nachgebauten).

## Nachtrag vom 2026-12-13 – die Frist eines Befehls ohne Terminal gilt auch für seine Ausgabe (N35, zur Abnahme)

Aus Plan 0006, Schritt 17. Ein Befehl ohne Terminal (`IHost.Query`, `IHost.Run`) hat eine Frist. Sie galt
dem Prozess: endete er in der Frist, wartete der Dienst noch einmal so lange auf das Ende der Ausgabe – und
las sie danach trotzdem zu Ende, ohne Frist. Ein Kindprozess, den der Befehl zurücklässt, erbt die Ausgabe
und hält sie offen; der Dienst wartete dann, bis das Kind endete, bei einem `mcp`-Befehl unter der Sperre
des Abgleichs.

| Nr. | Betrifft | Was gilt |
|---|---|---|
| N35 a | Vertrag 0003, `IHost`; N34 h | **Ist die Ausgabe eines Befehls nach dem Ende seines Prozesses nicht noch einmal innerhalb der Frist zu Ende, gibt es kein Ergebnis** (`Run` und `Query` liefern nichts, wie bei einem Befehl, der in der Frist nicht endet). Ein Befehl kostet damit höchstens die doppelte Frist. Eine Ausgabe, die nicht zu Ende gelesen ist, gibt der Dienst nicht heraus – auch nicht den Teil, der schon da ist. |
| N35 b | Regel 19 | **Den Kindprozess beendet der Dienst nicht.** Was eine CLI im Hintergrund startet, gehört ihr. Beendet wird wie bisher nur ein Befehl, dessen eigener Prozess die Frist überschreitet, samt seinen Kindern. |
| N35 c | N34 a | **Für einen Befehl, der eine CLI ändert, heißt das:** er gilt als nicht beantwortet (`-32015`, „ließ sich nicht starten oder hat nach 15 Sekunden nicht geantwortet"), auch wenn sein Prozess mit 0 endete. **Ersetzt durch N38 c** (2026-12-15): `Run` gibt in diesem Fall den Exitcode, und mit 0 ist der Befehl gelungen. |

Was bleibt:

- **Der Exitcode geht in diesem Fall verloren, und der Stand wird nicht neu gelesen.** Hat `mcp add` seinen
  Eintrag geschrieben und ein Kind zurückgelassen, meldet der Hub einen Fehler, obwohl der Eintrag steht;
  zu sehen ist er beim nächsten Lesen. Dasselbe galt schon für einen Befehl, den der Dienst nach der Frist
  beendet (Plan 0006, Punkt 23).
- **Das Lesen selbst bleibt anhängig, bis das Kind die Ausgabe schließt.** Der Aufruf kehrt zurück; was die
  Laufzeit dafür im Hintergrund festhält, ist nicht gemessen (Plan 0006, Punkt 24).
- **Unter Windows erbt ein Kind immer beide Leitungen**, auch wenn das Skript eine davon umleitet (gesehen
  an `cmd` mit `start /b … >nul`). Dass ein Kind nur die Standardausgabe oder nur die Fehlerausgabe hält,
  kommt dort mit solchen Skripten nicht vor; unter Linux schon.
- Welche der vier CLIs bei einem Auskunfts- oder `mcp`-Befehl ein Kind zurücklässt, das die Ausgabe hält,
  ist nicht bekannt; an den echten CLIs ist das nicht nachgestellt.

Nachweis:

- `HostCommandTests` an wirklichen Skripten, deren Kind von selbst nach etwa acht Sekunden endet. Am Stand
  davor rot: `Run` kam erst zurück, als das Kind endete, und gab dann ein Ergebnis. Jetzt, in drei Formen
  (das Kind hält beide Ausgaben, nur die Standardausgabe, nur die Fehlerausgabe bei leerer
  Standardausgabe): `Run` und `Query` geben nichts zurück, beide zusammen in unter sechs Sekunden bei einer
  Frist von einer Sekunde. Dazu: schließt das Kind die Ausgabe in der Frist, kommt die ganze Ausgabe mit
  dem Exitcode.
- Gegenprobe, sechs Veränderungen: nach der zweiten Frist trotzdem zu Ende lesen; ohne Frist warten; gar
  nicht warten; ein leeres Ergebnis statt keinem – unter Windows jeweils 1 bis 3 der 11 Tests rot. Nur auf
  die Standardausgabe warten und nur auf die Fehlerausgabe warten bleiben unter Windows grün (siehe oben)
  und sind im Linux-Container je in genau der Form rot, die sie trifft (1 von 11).
- Nicht an der Native-AOT-Datei und nicht über den Dienst geprüft: der Nachweis ruft den Rechnerzugang
  direkt.

## Nachtrag vom 2026-12-14 – auch nach einem Befehl ohne Ergebnis liest der Dienst den Stand neu (N36, zur Abnahme)

Anlass ist Plan 0006, Schritt 23. N34 b ließ den Stand nach einem Befehl, der nicht startete oder in der
Frist nicht endete, ungelesen („die CLI antwortet dann vermutlich auch darauf nicht"). Seit N35 gibt es
aber auch dann kein Ergebnis, wenn der Prozess längst mit 0 geendet hat und nur ein Kind seine Ausgabe
offen hält – und ein Befehl, den der Dienst nach der Frist beendet, kann seinen Eintrag vorher geschrieben
haben. In beiden Fällen meldete der Hub einen Fehler und zeigte weiter den Stand von vorher: „fehlt",
obwohl der Eintrag stand, oder „vorhanden", obwohl er entfernt war.

| Nr. | Betrifft | Was gilt |
|---|---|---|
| N36 a | N34 b, N35 c | **Auch nach einem Befehl ohne Ergebnis liest der Dienst den Stand neu** und merkt ihn sich. Das ersetzt den letzten Satz von N34 b. `mcp.get` zeigt danach, was dasteht. |
| N36 b | N34 a, N35 c | **Die Antwort bleibt ein Fehler** (`-32015`) und nennt den Stand: „Der Befehl von <CLI> ließ sich nicht starten oder hat nach 15 Sekunden nicht geantwortet." und dahinter derselbe Satz wie in N34 b („steht danach da", „steht danach nicht da", „ein Eintrag mit einer anderen Adresse", „Der Stand danach ist nicht lesbar"). Das gilt auch, wenn der Eintrag danach dasteht: ob der Befehl gelungen ist, weiß der Hub ohne Exitcode nicht. |
| N36 c | N34 c | **Gibt das Entfernen vor dem Ersetzen kein Ergebnis, läuft das Eintragen nicht** – wie bisher; die Meldung sagt jetzt, ob der alte Eintrag noch steht. |
| N36 d | N21 | **Ist der Stand danach nicht lesbar**, zeigt der Bericht `unknown`. Was vor dem Befehl gelesen war, gilt nicht mehr: der Befehl kann geändert haben. |
| N36 e | N34 e | **Wo der Hub nie liest (OpenCode), läuft auch hier kein Lesebefehl**; die Meldung endet mit „Der Stand danach ist nicht lesbar." |
| N36 f | N34 f | **Im Protokoll** steht `mcp.run: <cli> ohne Ergebnis, danach <stand>`. |

Was bleibt:

- **Der Exitcode geht weiter verloren.** Ein `mcp add`, das seinen Eintrag schrieb, mit 0 endete und ein
  Kind zurückließ, meldet der Hub als Fehler – jetzt mit „steht danach da". Den Exitcode eines Befehls
  herauszugeben, dessen Ausgabe nicht zu Ende war, wäre eine Änderung an `IHost` (Vertrag 0003) und ist
  nicht entschieden. **Entschieden am 2026-12-15 und geändert mit N38:** der Exitcode kommt mit, und dieser
  Fall ist kein Fehler mehr.
- **Der Aufruf dauert länger.** Ein Befehl ohne Ergebnis kostet bis zur doppelten Frist (N35 a), der
  Lesebefehl danach noch einmal: im ungünstigsten Fall etwa eine Minute statt einer halben, in der der
  Abgleich dieser und der anderen CLIs wartet.
- **Lief gar nichts** – der Dienst hat keinen Rechnerzugang oder kennt den Pfad der CLI nicht –, liest er
  nicht und lässt den gemerkten Stand, wie er war. Ob ein Befehl nicht startete oder nicht antwortete,
  unterscheidet der Rechnerzugang nicht; gelesen wird in beiden Fällen.
- `mcp.changed` geht nach einem solchen Fehler nicht hinaus, wie schon nach N34 b; den neuen Stand zeigt
  das nächste `mcp.get`.

Nachweis:

- `McpSyncTests`, sieben neue Tests über den Dienst mit einem nachgestellten Rechner: `mcp add` ohne
  Ergebnis mit und ohne geschriebenen Eintrag, `mcp remove` ohne Ergebnis mit und ohne entfernten Eintrag,
  ein Lesebefehl, der danach nichts Deutbares gibt, das Entfernen vor dem Ersetzen, OpenCode. Am Stand
  davor alle sieben rot.
- Gegenprobe, sieben Veränderungen (nicht neu lesen; als gelungen werten; die Meldung ohne den Stand; die
  Meldung ohne den Grund; den Stand ungelesen `unknown` nennen; das Protokoll ohne den Stand; nichts im
  Protokoll): jede macht 1 bis 8 der 112 Tests von `McpSyncTests` und `McpCommandTests` rot.
- Nicht an der Native-AOT-Datei und nicht an den echten CLIs geprüft: ein `mcp`-Befehl, der wirklich die
  Frist überschreitet oder ein Kind zurücklässt, ist nicht nachgestellt.

## Nachtrag vom 2026-12-14 – was ein zurückgelassenes Kind schreibt, liest der Dienst abseits weiter (N37, zur Abnahme)

Anlass ist Plan 0006, Schritt 24. N35 ließ offen, was das Lesen im Dienst festhält, solange ein Kind die
Ausgabe eines Befehls offen hält („nicht gemessen"). Gemessen, an 20 Befehlen, deren Kind 40 Sekunden lebt:

- **Unter Windows hielt jedes offene Lesen einen Faden fest, den der Dienst für alles andere braucht** –
  die Leitungen eines Kindprozesses lassen sich dort nur blockierend lesen. Nach den 20 Befehlen standen 17
  statt 4 dieser Fäden, 23 Aufträge warteten, und ein gewöhnlicher Befehl dazwischen bekam in seiner Frist
  von 20 Sekunden kein Ergebnis. Der Befund war damit schwerer als „niedrig".
- Unter Linux hielt es keinen Faden, aber je Befehl zwei Deskriptoren, bis das Kind endete.
- Auf beiden Systemen schloss niemand die Leser eines Befehls; je Befehl blieben zwei Handles oder
  Deskriptoren bis zum nächsten Aufräumen des Speichers (20 gewöhnliche Befehle: 262 → 302 Handles unter
  Windows, 77 → 117 Deskriptoren unter Linux).

Zur Wahl standen zwei Wege: das Lesen abbrechen und die Leitungen schließen, oder abseits weiterlesen. Im
Versuch übersteht ein `cmd`-Kind unter Windows es nicht, wenn es später in eine geschlossene Leitung
schreibt (Node unter Windows und eine Shell unter Linux schon). Der Nutzer hat am 2026-12-14 „weiterlesen,
begrenzt" gewählt.

| Nr. | Betrifft | Was gilt |
|---|---|---|
| N37 a | N35, „Was bleibt" | **Nach einem Befehl ohne Terminal hängt kein Lesen mehr an den Fäden, die der Dienst für alles andere braucht.** Das Lesen des Aufrufs wird abgebrochen; der Aufruf wartet bis zu zwei Sekunden darauf, dass es aufgehört hat. Das ersetzt den zweiten Punkt unter „Was bleibt" in N35. |
| N37 b | N35 b | **Eine Ausgabe, die danach noch jemand offen hält, liest der Dienst abseits weiter und wirft sie weg**, bis sie geschlossen wird – unter Windows auf einem eigenen Faden je Leitung, sonst ohne Faden. Ein zurückgelassenes Kind schreibt so nicht in eine Leitung ohne Leser und bleibt nicht an einer vollen stehen: der Dienst beendet es auch auf diesem Weg nicht. |
| N37 c | – | **Das gilt für höchstens 16 Befehle zugleich.** Kommt ein weiterer dazu, schließt der Dienst die Leitungen des ältesten, auch wenn dessen Kind noch lebt. Was das für das Kind heißt, hängt von ihm ab (siehe oben). |
| N37 d | N35 a | **Am Ergebnis ändert sich nichts:** ist die Ausgabe nach der zweiten Frist nicht zu Ende, gibt es kein Ergebnis. Ein Befehl kostet höchstens die doppelte Frist und dazu die zwei Sekunden aus a. |
| N37 e | – | **Eine zu Ende gelesene Ausgabe schließt der Aufruf selbst**, nicht erst das Aufräumen des Speichers. |
| N37 f | Vertrag 0003, `IHost` | **`IHost` bleibt, wie es ist.** `SystemHost` nimmt die Grenze aus c im Konstruktor entgegen (ohne Angabe 16) und zeigt zwei Zahlen, die Tests und Messung ablesen: wie viele Leseaufträge noch an den Fäden des Dienstes hängen (`OpenReads`) und wie viele Leitungen abseits gelesen werden (`LeftoverReads`). |
| N37 g | c | **Das Verdrängen hat eine Frist, und wer in ihr nicht endet, behält seinen Platz** (ergänzt am 2026-12-15, Plan 0006, Schritt 40, zur Abnahme; Befund aus dem Review vor dem zweiten Push). Der Aufruf, der einen Befehl verdrängt, wartet höchstens zwei Sekunden darauf, dass dessen Leser enden – auf beide zusammen; bisher waren es zwei Sekunden je Leser. Endet ein Leser in der Frist nicht, liest er noch: der Befehl bleibt gezählt und belegt weiter einen der Plätze aus c, bis sein letzter Leser zu Ende ist. Bisher fiel er aus der Zählung, und der Dienst konnte mehr Leitungen lesen, als die Grenze erlaubt. Solange er zählt, weicht der nächstälteste Befehl – zuletzt der neue selbst, dessen Leitungen dann niemand liest. Der Abbruch wird mit jedem weiteren Befehl wiederholt. |
| N37 h | g | **Verdrängt wird der Reihe nach** (ergänzt am 2026-12-15, Plan 0006, Punkt 48, zur Abnahme; der Nutzer hat am selben Tag entschieden, dass der neue Befehl weicht). Enden zwei Befehle zugleich, verdrängt erst der eine Aufruf, dann der andere: ein Befehl, auf dessen Leser ein Aufruf noch wartet, fehlt so in keiner Zählung. Das Warten auf die Reihe gehört zur Frist aus g. Ist sie um, bevor der Aufruf an der Reihe war, weicht sein eigener Befehl, ohne dass er einen anderen verdrängt. |

Was bleibt:

- **Solange solche Kinder leben, kosten sie** – unter Windows zwei Fäden je Befehl, unter Linux zwei
  Deskriptoren, durch die Grenze höchstens 32. Unter Windows erbt ein Kind immer beide Leitungen (N35).
- **Unter Windows hält die Laufzeit zu jedem beendeten Lesefaden noch einige Handles bis zum nächsten
  Aufräumen des Speichers.** Gemessen: 120 Befehle mit Kind hintereinander, 254 → 1016 Handles, nach dem
  Aufräumen 256. Das wächst nicht über das Aufräumen hinaus, bis dahin aber mit jedem solchen Befehl um
  etwa sechs.
- **Über der Grenze trifft es das älteste Kind** (c). Wer 17 Befehle hat, deren Kinder zugleich leben und
  später noch schreiben, verliert unter Umständen das erste.
- Ließe sich ein Lesen in den zwei Sekunden nicht abbrechen, bliebe es anhängig wie vor diesem Nachtrag;
  seine Leitung schließt, sobald es zurückkommt. Gesehen wurde das nicht.
- **Zu N37 g:** ein Leser, der sich nicht anhalten lässt, ist an wirklichen Kindprozessen nicht gesehen
  worden – Windows bricht das Lesen einer solchen Leitung ab. Die Regel sagt, was gilt, falls doch: die
  Grenze hält, auf Kosten des jüngsten Befehls. Ein Verdrängen kostet den Aufruf, der es auslöst, im
  gewöhnlichen Fall Millisekunden und höchstens die zwei Sekunden; die kommen zu dem hinzu, was d nennt.
  Unter Linux liest der Dienst ohne Faden und wartet beim Verdrängen auf nichts; dort ändert sich nichts.
  Nachweis: drei Tests in `OutputDrainTests` an Lesern, die erst enden, wenn der Test sie freigibt (nur
  unter Windows; `TirNaNog.Dienst` zeigt den Tests dafür sein Inneres). Am Stand davor las der Abfluss
  nach dem Verdrängen 4 statt 2 Leitungen und 3 statt 1, und das Verdrängen dauerte bis zu 6,2 Sekunden.
  Gegenprobe mit sieben Veränderungen (doppelte Frist, keine Frist, nicht behalten, nicht gezählt, Platz
  nie frei, Schließen meldet immer Erfolg, je Aufruf weicht nur einer), jede rot.
  Nicht geprüft: dass ein wiederholter Abbruch einen verfehlten Leser trifft – dazu fehlt ein Leser, der
  sich abbrechen lässt und trotzdem stehen bleibt.
  Aus dem Review vor dem Push (2026-12-15, Plan 0006, Punkte 46 und 47): Nach der Frist wird nur noch
  abgebrochen, nicht mehr gewartet; ein vierter Test mit hundert solchen Befehlen prüft es (am Stand davor
  dauerte das Verdrängen 5,1 Sekunden). Endeten zwei Befehle zugleich, zählte ein Befehl nicht mit, solange
  ein Aufruf auf das Ende seiner Leser wartete; ließ sich danach auch der Befehl des zweiten Aufrufs nicht
  anhalten, las der Abfluss mehr Befehle, als die Grenze erlaubt (Punkt 47).
- **Zu N37 h:** das schließt Punkt 47. Nachweis: ein fünfter Test in `OutputDrainTests` mit zwei Aufrufen
  zugleich an Lesern, die sich nicht anhalten lassen; am Stand davor las der Abfluss danach 4 statt 2
  Leitungen (drei Läufe). Die Tests der Klasse warten jetzt, bis die Leser wirklich im Lesen stehen – davor
  konnte ein Leser auf die Aufforderung hin enden, und der Test prüfte dann nichts. Nicht geprüft: der
  Fall, dass die Frist abläuft, bevor ein Aufruf an der Reihe war. Dazu müsste ein später gekommener
  Aufruf die Reihe vor einem früheren bekommen, und das lässt sich im Test nicht herbeiführen.
- `Git` liest die Ausgabe von `git` noch nach dem alten Muster (Plan 0006, Punkt 27). *Seit Vertrag 0004,
  N48 nicht mehr: `Git` und der Rechnerzugang gehen denselben Weg.*
- Welche der CLIs bei einem Auskunfts- oder `mcp`-Befehl ein Kind zurücklässt, das die Ausgabe hält, ist
  weiter nicht bekannt.

Nachweis:

- **Messung** mit einem Programm außerhalb des Repos, das `SystemHost` aufruft: 20 Befehle, deren Kind
  40 Sekunden lebt, Frist 500 ms, dazwischen ein gewöhnlicher Befehl mit einer Frist von 20 Sekunden.

  | | Fäden des Dienstes (Pool) | wartende Aufträge | gewöhnlicher Befehl dazwischen | Fäden insgesamt | Handles / Deskriptoren, solange die Kinder leben |
  |---|---|---|---|---|---|
  | Windows, davor | 4 → 17 | 23 | kein Ergebnis nach 20 s | 13 → 26 | 302 → 381 |
  | Windows, jetzt | 4 → 5 | 0 | Ergebnis nach 30 ms | 13 → 46 | 250 → 415 |
  | Windows, jetzt, als Native-AOT-Datei | 3 → 5 | 0 | Ergebnis nach 27 ms | 8 → 42 | 159 → 270 |
  | Linux, davor | 3 → 3 | 0 | Ergebnis nach 1 ms | 13 → 13 | 117 → 157 |
  | Linux, jetzt | 4 → 4 | 0 | Ergebnis nach 1 ms | 14 → 14 | 67 → 111 |

  Mit 120 solchen Befehlen (Kind lebt 20 Sekunden) jetzt: unter Windows 5 Fäden des Dienstes, 45 Fäden
  insgesamt, der gewöhnliche Befehl nach 27 ms; unter Linux 115 Deskriptoren. Nach dem Ende der Kinder und
  dem Aufräumen des Speichers stehen 256 Handles (vorher 250) und 85 Deskriptoren (vorher 67).
- **Versuch** zum späten Schreiben, je System einmal: liest der Leser weiter, übersteht das Kind sein
  Schreiben überall; bricht er ab und schließt, übersteht es ein `cmd`-Kind unter Windows nicht.
- `HostCommandTests` an wirklichen Skripten (diese Tests stehen seit Plan 0006, Schritt 34, in
  `HostLeftoverTests`, im Inhalt unverändert), acht neue Tests: nach einem Befehl, dessen Kind die Ausgabe
  hält (drei Formen), hängt kein Lesen an den Fäden des Dienstes, die offenen Leitungen werden abseits
  gelesen, und das endet mit dem Kind; ein Kind, das drei Sekunden nach dem Aufruf gut hundert Kilobyte in
  die Ausgabe schreibt, kommt damit zu Ende; mit der Grenze 1 werden nach einem zweiten Befehl nur noch
  dessen Leitungen gelesen; mit der Grenze 0 keine; nach einem Befehl, der für seine Dauer beendet wurde,
  und nach einem, der geantwortet hat, bleibt nichts.
  Zusammen 19 Tests, unter Windows und im Linux-Container 0 rot.
- Gegenprobe unter Windows, dreizehn Veränderungen. Elf machen 1 bis 9 der 19 Tests rot: das Lesen des
  Aufrufs nicht abbrechen; das Abbruchzeichen nicht weitergeben; nicht warten, bis das Lesen aufgehört
  hat; schon abbrechen, sobald der Prozess endet; eine offene Ausgabe schließen statt weiterlesen; ein
  halb gelesenes Ergebnis herausgeben; keine Grenze; über der Grenze den neuesten statt des ältesten
  schließen; beim Schließen das laufende Lesen nicht abbrechen; die Leitung offen halten, ohne zu lesen;
  eine beendete Leitung nicht abzählen. **Zwei bleiben grün:** eine zu Ende gelesene Ausgabe nicht
  schließen (e), und abseits auf den Fäden des Dienstes lesen statt auf eigenen (b). Für beides steht nur
  die Messung oben.
- **Nicht geprüft:** an den echten CLIs und über den Dienst – Tests und Messung rufen den Rechnerzugang
  direkt. Als Native-AOT-Datei lief das Messprogramm mit dem Code des Dienstes, nicht `tirnanog.exe`
  selbst. Dass die Fäden des Dienstes frei bleiben und dass eine zu Ende gelesene Ausgabe sofort schließt,
  zeigt nur die Messung, kein Test.

## Nachtrag vom 2026-12-15 – der Exitcode eines Befehls, dessen Ausgabe nicht zu Ende war (N38, abgenommen am 2026-12-15)

Anlass ist Plan 0006, Punkt 52. N35 und N36 ließen einen Fall falsch stehen: ein `mcp add` schreibt seinen
Eintrag, endet mit 0 und lässt ein Kind zurück, das die Ausgabe offen hält. Der Rechnerzugang gab dann
nichts zurück, auch den Exitcode nicht, und der Hub meldete einen Fehler mit „steht danach da". Der Nutzer
hat am 2026-12-15 entschieden: der Rechnerzugang gibt den Exitcode mit, und mit 0 gilt der Befehl als
gelungen. Den Nachtrag hat er am selben Tag abgenommen, bevor gebaut wurde.

Ein Befehl ohne Terminal endet danach auf eine von vier Arten:

| Was geschah | `IHost.Run` | `IHost.Query` |
|---|---|---|
| Der Befehl startete nicht | nichts | nichts |
| Sein Prozess endete nicht in der Frist; der Dienst hat ihn beendet | nichts | nichts |
| Sein Prozess endete, die Ausgabe war danach nicht noch einmal in der Frist zu Ende | **der Exitcode, keine Ausgabe** (bisher: nichts) | nichts |
| Prozess und Ausgabe zu Ende | Exitcode und Ausgabe | die Ausgabe |

| Nr. | Betrifft | Was gilt |
|---|---|---|
| N38 a | N34 h, N35 a; Vertrag 0003, `IHost` | **`IHost.Run` gibt den Exitcode auch dann, wenn die Ausgabe nicht zu Ende war.** `CommandResult.Output` ist dann leer im Sinne von „nicht da" (`null`), nicht eine leere Zeichenfolge: eine Ausgabe, die nicht zu Ende gelesen ist, gibt der Dienst weiter nicht heraus, auch nicht den Teil, der schon da ist. Nichts gibt `Run` nur noch, wenn der Befehl nicht startete oder der Dienst ihn nach der Frist beendet hat – der Exitcode eines beendeten Prozesses sagt nichts über den Befehl. |
| N38 b | N35 a | **`IHost.Query` ändert sich nicht:** ohne vollständige Ausgabe gibt es nichts. Ein Lesebefehl, dessen Kind die Ausgabe offen hält, lässt den Stand `unknown` wie bisher. |
| N38 c | N34 a, N35 c | **Ein Befehl, der eine CLI ändert, ist mit dem Exitcode 0 gelungen, auch wenn seine Ausgabe nicht zu Ende war.** Das ersetzt N35 c. Danach gilt, was nach jedem gelungenen Befehl gilt: der Dienst liest den Stand, und `mcp.apply` meldet nur Erfolg, wenn der Eintrag dasteht (N21, N34 e), `mcp.remove` nur, wenn der Stand lesbar ist und der Eintrag fehlt (N34 d). |
| N38 d | N34 a, N36 b | **Mit einem anderen Exitcode ist er gescheitert wie in N34 a:** „Der Befehl von <CLI> ist gescheitert (Exitcode n); seine Ausgabe zeigt der Hub nicht." und dahinter der Stand danach. Das ersetzt N36 b für den Fall, dass ein Exitcode da ist. |
| N38 e | N36 | **N36 gilt weiter für die zwei Fälle ohne Exitcode** (nicht gestartet; nach der Frist beendet), mit demselben Wortlaut. Auch N34 c bleibt: gibt das Entfernen vor dem Ersetzen den Exitcode 0, läuft das Eintragen; sonst nicht. |
| N38 f | N34 f, N36 f | **Im Protokoll** steht nach einem Befehl mit Exitcode 0, dessen Ausgabe nicht zu Ende war, eine Zeile `mcp.run: <cli> exit 0, Ausgabe nicht zu Ende` – sonst hinterließe ein zurückgelassenes Kind keine Spur. Die Zeilen aus N34 f und N36 f bleiben. |

Was bleibt:

- **Der Aufruf wartet weiter bis zur doppelten Frist.** Der Exitcode kommt erst zurück, wenn die zweite Frist
  für die Ausgabe um ist (N35 a), bei einem `mcp`-Befehl also nach bis zu 15 Sekunden mehr, unter der Sperre
  des Abgleichs. Gewartet wird auf eine Ausgabe, die der Abgleich bei einem ändernden Befehl ohnehin
  verwirft; diese Wartezeit zu streichen, wäre eine eigene Änderung und ist nicht entschieden.
- **Der Exitcode 0 ist das Wort der CLI** (wie in N34). Schreibt erst das zurückgelassene Kind den Eintrag,
  liest der Dienst zu früh: `mcp.apply` meldet dann „lief, aber der Eintrag steht danach nicht da", und der
  Eintrag erscheint beim nächsten Lesen.
- **Was das Kind noch schreibt, liest der Dienst abseits weiter und verwirft es** (N37); daran ändert sich
  nichts.
- Welche der vier CLIs bei einem `mcp`-Befehl ein Kind zurücklässt, ist weiter nicht bekannt (N35).

Nachweis:

- `HostCommandTests` und `HostLeftoverTests` an wirklichen Skripten, unter Windows und Linux: hält das Kind
  die Ausgabe offen (beide Leitungen, nur die Standardausgabe, nur die Fehlerausgabe), nennt `Run` den
  Exitcode – 0 und 3 – und keine Ausgabe, auch nicht die Zeile, die schon geschrieben war; `Query` gibt
  nichts; beide Aufrufe zusammen bleiben unter zwölf Sekunden. Ein Befehl über der Frist und ein Programm,
  das es nicht gibt, geben weiter nichts. Am Stand davor waren neun dieser Tests rot.
- `McpSyncTests` über den Dienst mit einem nachgestellten Rechner, sieben neue Tests: `mcp add` und
  `mcp remove` mit Exitcode 0 ohne Ausgabe gelingen; schrieb der Befehl nichts, kommt „lief, aber der
  Eintrag steht danach nicht da" und nicht „nicht geantwortet"; mit Exitcode 1 ohne Ausgabe kommt
  „gescheitert (Exitcode 1)" mit dem Stand danach; nach dem Entfernen vor dem Ersetzen in Claude Code läuft
  das Eintragen; OpenCode gilt als ausgeführt, ohne Lesebefehl; die Zeile im Protokoll steht nach einem
  Befehl mit offener Ausgabe und nach keinem anderen. Am Stand davor rot war davon nur der Test mit der
  Zeile im Protokoll: dass Exitcode 0 genügt, stand in `McpSync` schon, es kam nur nie ein Exitcode an.
- Gegenprobe unter Windows, elf Veränderungen, jede macht 1 bis 9 der 138 Tests rot: wie vorher nichts
  zurückgeben; eine leere Ausgabe statt keiner; den schon gelesenen Teil herausgeben; den Exitcode immer
  0 nennen; auch nach einem beendeten Befehl einen Exitcode geben; `Query` ohne Ausgabe leer antworten
  lassen; Exitcode 0 ohne Ausgabe nicht als gelungen werten; keine Zeile im Protokoll; die Zeile nach
  jedem gelungenen Befehl; ein anderer Exitcode ohne Ausgabe als „nicht geantwortet" in der Meldung und
  als „ohne Ergebnis" im Protokoll.
- **Nicht geprüft:** an den echten CLIs und an der Native-AOT-Datei. Die Tests am Rechnerzugang rufen ihn
  direkt, die Tests am Abgleich gehen über den Dienst mit einem nachgestellten Rechner; ein `mcp`-Befehl
  einer echten CLI, der ein Kind zurücklässt, ist nicht nachgestellt.
