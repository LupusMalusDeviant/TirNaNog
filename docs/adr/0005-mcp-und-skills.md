# ADR 0005 – Ein MCP-Eintrag (Bifröst) und Skills als abgeglichene Dateien

## Status

Angenommen · 2026-12-09

## Kontext

Jede CLI hat ihr eigenes Format für MCP-Server und ihren eigenen Skill-Ordner. Heute liegen rund 30 Skills in
`~/.claude/skills`; MCP-Server bündelt bereits das Gateway Bifröst (Projekt MCPMCP).

## Anforderungen

- Alle CLIs sehen dieselben MCP-Werkzeuge und dieselben Skills.
- MCP-Server werden an genau einer Stelle gepflegt.
- Für Claude Code ändert sich nichts an der gewohnten Arbeitsweise.

## Optionen

1. **Bifröst als einziger MCP-Eintrag, Skills als Dateien abgeglichen** – ein Eintrag je CLI; Skills liegen in
   den Ordnern der CLIs, weil diese eigene Skills zuverlässiger auslösen als solche hinter einem Gateway.
2. **Alles über Bifröst** – keine Dateien, aber Skills lösen nur aus, wenn der Agent im Gateway nachsieht.
3. **Hub schreibt alle Konfigurationen selbst** – unabhängig von Bifröst, aber doppelte Pflege der Server.

## Entscheidung

Gewählt wird Option 1 mit `~/.claude/skills` als führender Quelle.

- **MCP:** Jede CLI bekommt genau einen Eintrag für Bifröst. Der Hub trägt ihn über den eigenen Befehl der CLI
  ein (`claude mcp`, `codex mcp`, `opencode mcp`, `agy mcp`), nicht durch Schreiben in deren Dateien.
- **Skills:** Der Hub spiegelt in eine Richtung, von `~/.claude/skills` in die Skill-Ordner der anderen CLIs.
  Er führt in jedem Zielordner ein Verzeichnis der von ihm gelegten Skills und fasst nur diese an; fremde
  Skills im Ziel bleiben unberührt. Abweichungen zeigt er an, bevor er etwas schreibt.
- Jede Änderung außerhalb des eigenen Datenordners wird vorher angezeigt und vom Nutzer freigegeben.

## Konsequenzen

- Positiv: Ein neuer MCP-Server in Bifröst ist sofort in allen CLIs da, ohne Abgleich.
- Positiv: Kein Umzug der bestehenden Skills.
- Negativ: Skills, die Werkzeuge oder Eigenheiten von Claude Code voraussetzen, laufen in anderen CLIs nicht
  ohne Weiteres; der Abgleich kennzeichnet solche Skills, statt sie stillschweigend zu kopieren.
- Negativ: Fällt Bifröst aus, fehlen allen CLIs die MCP-Werkzeuge gleichzeitig.
