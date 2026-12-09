# ADR 0006 – Zustand aus CLI-Signalen, mit Rückfall auf die Terminal-Ausgabe

## Status

Angenommen · 2026-12-09

## Kontext

Der Nutzen des Hubs gegenüber einem Stapel Terminal-Fenster ist die Übersicht: welche Sitzung arbeitet, welche
wartet auf den Nutzer, welche ist fertig. Die CLI läuft unverändert im Pseudo-Terminal (ADR 0001); ihren
Zustand muss der Hub von außen erfahren.

## Anforderungen

- „Wartet auf Freigabe" und „fertig" werden zuverlässig erkannt, nicht geraten.
- Unbekannte CLIs funktionieren trotzdem, mit gröberer Erkennung.
- Keine stillen Änderungen an den Konfigurationen des Nutzers.

## Optionen

1. **CLI-Signale plus Rückfall** – je CLI ein Adapter, der deren Hooks, Notify-Einträge oder Ereignisströme
   nutzt und zusätzlich Sitzungsprotokolle liest; wo es nichts gibt, die Deutung der Terminal-Ausgabe.
2. **Nur mitlesen** – ausschließlich Protokolle und Ausgabe; überall sofort, aber ungenauer.

## Entscheidung

Gewählt wird Option 1. Die Signale werden **pro Sitzung beim Start** mitgegeben, nicht dauerhaft eingetragen.
Die heute installierten Fassungen bieten dafür Schalter (am 2026-12-09 aus `--help` gelesen):

| CLI | Fassung | Weg |
|---|---|---|
| Claude Code | 2.1.340 | `--settings <Datei-oder-JSON>` mit Hooks nur für diese Sitzung, `--session-id` |
| Codex | 0.174.0 | `-c <schlüssel=wert>` überschreibt Konfiguration nur für diesen Aufruf |
| AGY | 1.5.27 | `--settings` („for this session only, never saved") |
| OpenCode | 2.2.5 | eigener lokaler Server (`serve`, `api`) mit Ereignissen |

Die Hooks rufen `tirnanog signal` auf, das den Zustandswechsel an den Dienst meldet. Reihenfolge der Quellen
nach Vertrauen: Signal der CLI, dann Sitzungsprotokoll, dann Terminal-Ausgabe, dann Prozesszustand. Die
Oberfläche zeigt, aus welcher Quelle ein Zustand stammt.

## Konsequenzen

- Positiv: Kein Eintrag in `settings.json`, `config.toml` und Co.; ohne Hub gestartete CLIs sind unberührt.
- Positiv: Fällt ein Signal weg (CLI-Update), sinkt die Genauigkeit, die Sitzung bleibt benutzbar.
- Negativ: Je CLI ein Adapter, der bei CLI-Updates nachgeprüft werden muss; dafür gibt es je Adapter einen
  Test gegen aufgezeichnete Signale und einen Abgleich der Fassung beim Start.
- Negativ: Welche Hook-Ereignisse jede CLI genau liefert, ist vor dem Bau des Adapters an der Dokumentation
  der installierten Fassung zu prüfen; der Vertrag 0003 legt nur die Abbildung auf Zustände fest.
