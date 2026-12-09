# Runbook: Signieren

Windows-Dateien tragen die Signatur von `CN=Lupus Malus Deviant` (Fingerabdruck `6FD35F81A08EFF9409E67355906FD1B793939A2D`), mit Zeitstempel.
Das Zertifikat ist selbstsigniert: Windows zeigt den Herausgeber nur auf Rechnern, die ihm vertrauen.
SmartScreen beruhigt es nicht (dafür bräuchte es ein gekauftes Zertifikat).

## Lokal

```powershell
scripts/publish.ps1 -Rid win-x64
scripts/sign.ps1 -Files artifacts/win-x64/<programm>.exe
```

Das Zertifikat liegt im Benutzer-Speicher `Cert:\CurrentUser\My`. Fehlt es, das PFX-Backup importieren
(Doppelklick, „Aktueller Benutzer"). **Kein neues Zertifikat erzeugen.**

## In der CI

Signiert wird nur auf Tags `v*`. Das Skript bricht ab, wenn die Secrets fehlen oder kein Zeitstempeldienst
antwortet: unsigniert wird nichts ausgeliefert.

| Secret | Inhalt |
|---|---|
| `SIGN_PFX_BASE64` | das PFX als Base64 in einer Zeile |
| `SIGN_PFX_PASSWORD` | sein Passwort |

Base64 erzeugen (am eigenen Rechner, Ergebnis direkt in die Zwischenablage, nie in eine Datei im Repo):

```powershell
[Convert]::ToBase64String([IO.File]::ReadAllBytes('<pfad>\<zertifikat>.pfx')) | Set-Clipboard
```

- **GitHub:** Settings → Secrets and variables → Actions → *New repository secret*. Am besten in einer
  Environment `release` mit Schutzregel, damit nur Tags sie sehen.
- **GitLab:** Settings → CI/CD → Variables, beide **Protected** und **Masked**; unter Repository →
  Protected tags `v*` schützen, sonst sieht der Tag-Lauf die Variablen nicht. Der Windows-Job braucht
  einen Runner mit Tag `windows` und Windows SDK.

Das PFX nie ins Repo, nie in Chats, nie in Logs. Im Skript geht es nur in den Arbeitsspeicher und für die
Dauer des Laufs in den Benutzer-Speicher des Runners, danach wird es entfernt.
