# Sicherheit

## Eine Lücke melden

Bitte **kein** öffentliches Issue. Schreib eine private Nachricht an Lupus Malus Deviant (GitHub-Security-Advisory
oder vertrauliches GitLab-Issue) mit:

- betroffener Version oder Commit,
- Schritten zum Nachstellen,
- was ein Angreifer damit erreicht.

Du bekommst innerhalb von sieben Tagen eine Antwort.

## Grundsätze dieses Repos

- Keine Zugangsdaten im Repo und in CI-Dateien. Geheimnisse stehen in `.env` (gitignored) oder in
  geschützten CI-Variablen; `.env.example` zeigt, welche es gibt.
- Abhängigkeiten werden in der CI auf bekannte Schwachstellen geprüft.
