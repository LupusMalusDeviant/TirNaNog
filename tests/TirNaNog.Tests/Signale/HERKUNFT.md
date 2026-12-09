# Herkunft der Testdaten

Stand 2026-12-09. Jede Datei hier ist eine Folge von Signalen im Format der Aufzeichnung des Dienstes
(`signale.jsonl`, Vertrag 0003, B5): je Zeile `at`, `way` (`hook`, `stream`, `feed`), `event`, `payload`.

**Diese Daten sind aus der Dokumentation gebaut, nicht aufgezeichnet.** Keine CLI wurde dafür mit einem Modell
gestartet. Feldnamen und Ereignisnamen stammen aus der Dokumentation und dem Hilfetext der installierten
Fassungen (Claude Code 2.1.340, Codex 0.175.0, AGY 1.5.27, OpenCode 2.2.5); Inhalte wie Befehle, Pfade und
Kennungen sind erfunden.

Echte Aufzeichnungen entstehen in der Abnahme (Plan 0002, Schritt 15): den Dienst mit
`TIRNANOG_RECORD_SIGNALS=1` starten, je CLI einen Zug mit Freigabe fahren, danach liegt die Datei unter
`%LOCALAPPDATA%\TirNaNog\sessions\<Sitzung>\signale.jsonl`. Vor dem Einchecken durchsehen: die Nutzlast kann
Eingaben, Antworten und Pfade enthalten. Eine echte Aufzeichnung ersetzt die gebaute Datei gleichen Namens;
weicht sie ab, ist das ein Befund für den Adapter, nicht für die Datei.
