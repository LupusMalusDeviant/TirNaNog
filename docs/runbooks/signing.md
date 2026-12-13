# Runbook: Signieren

Windows-Dateien tragen die Signatur von `CN=Lupus Malus Deviant` (Fingerabdruck `6FD35F81A08EFF9409E67355906FD1B793939A2D`), mit Zeitstempel.
Das Zertifikat ist selbstsigniert: Windows zeigt den Herausgeber nur auf Rechnern, die ihm vertrauen.
SmartScreen beruhigt es nicht (dafür bräuchte es ein gekauftes Zertifikat).

## Lokal

```powershell
scripts\publish.ps1
```

baut nach `dist\` und signiert `tirnanog.exe` und `TirNaNog.App.exe`. Einzelne Dateien signiert und prüft

```powershell
scripts\sign.ps1 -Files dist\tirnanog.exe, dist\TirNaNog.App.exe
```

Das Zertifikat liegt im Benutzer-Speicher `Cert:\CurrentUser\My`. Fehlt es, das PFX-Backup importieren
(Doppelklick, „Aktueller Benutzer"). **Kein neues Zertifikat erzeugen.**

## In der CI

Signiert wird nur auf Tags `v*`. Das Skript bricht ab, wenn die Secrets fehlen oder kein Zeitstempeldienst
antwortet: unsigniert wird nichts ausgeliefert. Der Workflow baut erst, signiert dann beide Programme und
packt danach; die Secrets sieht nur der Signierschritt, und `publish.ps1` packt nur Programme, die diese
Signatur tragen.

**Offen (Plan 0006, Punkt 10):** ob die Secrets hinterlegt werden. Die Hausregel sagt, dass das PFX den
Rechner nicht verlässt. Ohne die Secrets scheitert der Windows-Job, und der Release-Entwurf bleibt ohne
Windows-Archiv. Der Weg ohne Secrets: das Archiv am eigenen Rechner bauen (signiert mit dem Zertifikat im
Benutzer-Speicher) und von Hand an den Entwurf hängen:

```powershell
scripts\publish.ps1 -Out artifacts\win-x64 -Archive artifacts\tirnanog-<Version>-win-x64.zip
gh release upload v<Version> artifacts\tirnanog-<Version>-win-x64.zip
```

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
