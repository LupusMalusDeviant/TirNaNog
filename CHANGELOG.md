# Changelog

Alle nennenswerten Änderungen an TirNaNog stehen hier. Format nach
[Keep a Changelog 1.1.0](https://keepachangelog.com/de/1.1.0/), Versionen nach [SemVer](https://semver.org/lang/de/).
Brechende Änderungen tragen **Breaking** und einen Hinweis zum Upgrade.

## [Unveröffentlicht]

### Hinzugefügt

- Projekt angelegt mit Brokkr 0.2.0.
- Verträge 0001 (Grundriss), 0002 (Dienst-Protokoll) und 0003 (Harness-Adapter), ADR 0001 bis 0007 und
  Plan 0002 (Schaltpult, Meilenstein 1).
- Dienst `tirnanog serve`: Sitzungen in Pseudo-Terminals (ConPTY) unter dem angemeldeten Nutzer, Steuerkanal
  über Named Pipe mit JSON-RPC, Datenkanal je angehängtem Terminal, Ablage in SQLite, Zustände aus Signalen
  der CLI mit Rückfall auf die Ausgabe.
- Abo-Schutz: keine Headless-Starts, Schlüsselvariablen werden für Abo-Profile aus der Umgebung der Sitzung
  entfernt und das wird gemeldet.
- Befehlszeile `tirnanog` (kurz `tnn`): `serve`, `ls`, `new`, `send`, `stop`, `signal`, jeweils mit `--json`.
- Oberfläche `TirNaNog.App` (WPF, WebView2, xterm.js) im Layout „Leitstand": Posteingang nach Dringlichkeit,
  ein Terminal in der Mitte, teilbar in zwei, Kontext der Sitzung, Dialog für neue Sitzungen.
- `scripts/publish.ps1`: baut Befehlszeile (Native AOT) und Oberfläche nach `dist/` und signiert beide.
