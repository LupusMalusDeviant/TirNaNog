# ADR 0007 – Hausregeln gestaffelt: Git-Hooks für alle, CLI-Hooks wo vorhanden

## Status

Angenommen · 2026-12-09

## Kontext

Die Hausregeln (Codex-Review vor Push und Merge, Prüflauf vor Abschluss, Python-Verbot, keine Umgehung von
Sperren) hängen heute an Hooks, die nur Claude Code kennt (`brokkr hook …`). Arbeitet Codex, OpenCode oder AGY
im selben Repo, gilt keine davon.

## Anforderungen

- Keine CLI kann eine Hausregel umgehen, nur weil sie keine Hooks kennt.
- Das heutige Verhalten in Claude Code bleibt erhalten.
- Die Regeln gelten auch ohne laufenden Hub.

## Optionen

1. **Git-Hooks im Projekt** – gelten für jede CLI und für Hand-Commits; greifen erst bei Commit und Push.
2. **Eigene Hooks je CLI** – nah am heutigen Verhalten; jede Regel je CLI einzeln, bei jedem Update zu prüfen.
3. **Beides gestaffelt** – Git-Hooks als harte Grenze, CLI-Hooks als feinere Schicht, wo es sie gibt.

## Entscheidung

Gewählt wird Option 3.

- **Harte Grenze:** `pre-commit` und `pre-push` im Repo, eingerichtet von Brokkr, fahren dieselben Prüfungen
  wie die heutigen Hooks: Python-Verbot und Prüflauf-Nachweis beim Commit, Codex-Review-Markierung beim Push.
- **Feinere Schicht:** Claude Code behält seine Hooks unverändert. Für andere CLIs werden CLI-eigene Hooks nur
  ergänzt, wo die CLI sie anbietet, und dann als Aufruf derselben `brokkr hook`-Befehle.
- **Der Hub setzt nichts durch.** Er zeigt an, welches Gate in welcher Sitzung gerade sperrt und warum.

Die Git-Hooks sind eine Änderung an Brokkr, nicht an Tír na nÓg; sie bekommt dort ihren eigenen Vertrag.

## Konsequenzen

- Positiv: Eine Regel, ein Ort; die Durchsetzung hängt nicht am Hub und nicht an der CLI.
- Positiv: An manchen Stellen doppelte Prüfung, dafür keine Lücke.
- Negativ: „Die Antwort darf ohne Prüflauf nicht enden" wird außerhalb von Claude Code zu „Commit und Push
  gehen ohne Prüflauf nicht durch" – die Regel greift später.
- Negativ: Git-Hooks lassen sich mit `--no-verify` überspringen, und die Review-Markierung liegt nur lokal
  (`~/.claude/codex-reviews/`), die CI kann sie also nicht nachprüfen. Für CLIs ohne eigene Hooks bleibt diese
  Lücke offen. Ob der Hub einen Push ohne Markierung nachträglich anzeigt, ist ein offener Punkt für den
  Vertrag in Brokkr.
