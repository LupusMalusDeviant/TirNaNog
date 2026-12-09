<!-- >>> brokkr:agentic -->
# TirNaNog – Projektanweisungen

Die globalen Regeln (Nachweis statt Status, Verträge zuerst, Python-Verbot, Codex-Review, CI beobachten)
gelten hier wie überall und werden **nicht** wiederholt. Hier steht nur, was dieses Projekt besonders macht.

## Erste Schritte für Agenten

1. `docs/plans/0001-aufbau.md` lesen; dort steht, was nach dem Anlegen noch offen ist.
2. Erst den Vertrag (`docs/contracts/`), dann den Code. Neue Klassen, Module und Tests mit
   `brokkr add <art> <Name>` anlegen, nicht von Hand; welche Arten es gibt, sagt `brokkr list teile`.
3. Code zwischen `// >>> brokkr:<marke>` und `// <<< brokkr:<marke>` pflegt brokkr; die Marken nicht löschen.
4. Nach jeder Codeänderung `brokkr verify` ausführen.
   Der Stop-Hook (`brokkr hook verify-gate`) prüft den Nachweis.

## Projektkontext

- **Zweck:** Eine Windows-Oberfläche für alle Agent-CLIs (Claude Code, Codex, OpenCode, AGY): echte CLI im
  Terminal, darüber Zustand, Verbrauch, Projekte, gemeinsame Skills und MCP. Nur Oberfläche, nie API-Aufrufe.
- **Stack:** .NET 10; Dienst und Befehlszeile als Native AOT, Oberfläche in WPF mit WebView2 und xterm.js,
  ConPTY, SQLite, Named Pipes mit JSON-RPC.
- **Einstiegspunkte:** `docs/contracts/0001-grundriss.md` (Module und Grenzen), `docs/plans/0002-schaltpult.md`
  (Stufen), `src/TirNaNog/Program.cs`.
- **Prüfen:** `brokkr verify` – startet das Skript, das auch die CI aufruft.
- **Deploy:** <!-- siehe docs/runbooks/deploy.md -->

## Wo was steht

| Thema | Ort |
|---|---|
| Verträge | `docs/contracts/` |
| Entscheidungen | `docs/adr/` |
| Pläne mit Triage | `docs/plans/` |
| Feature-Karte | `docs/blueprints/INDEX.md` (Skill codebase-mapper; neu erzeugen, wenn sie veraltet) |
| Betrieb | `docs/runbooks/` |

## Off-Limits ohne ausdrückliche Erlaubnis

- Produktivdaten, Migrationen gegen Produktion, Deploys.
- <!-- projektspezifisch ergänzen -->

## Fallstricke, die schon Zeit gekostet haben

<!-- Jede Lektion mit Datum und einem Satz, warum. -->

## Stand

<!-- Meilenstein, was gerade läuft, was als Nächstes kommt. -->
<!-- <<< brokkr:agentic -->
