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

## Für ein Release

Signiert wird **nur am eigenen Rechner** (Plan 0006, Punkte 10 und 49; entschieden am 2026-12-15). Das PFX
verlässt den Rechner nicht: in keiner CI liegt es als Secret, und `scripts\sign.ps1` nimmt das Zertifikat
aus keiner Datei und aus keiner Variablen, nur aus dem Benutzer-Speicher.

Auf einem Tag `v<Version>` prüft `.github/workflows/release.yml` die Version und legt einen Release-Entwurf
an – ohne Archiv. Das Windows-Archiv kommt von Hand dazu:

```powershell
scripts\publish.ps1 -Out artifacts\win-x64 -Archive artifacts\tirnanog-<Version>-win-x64.zip
gh release upload v<Version> artifacts\tirnanog-<Version>-win-x64.zip
```

Der erste Befehl baut, signiert beide Programme und packt. Ein Archiv gibt es nur, wenn beide die Signatur
des Hauses **mit Zeitstempel** tragen: antwortet kein Zeitstempeldienst, bricht das Packen ab, und der
Befehl wird später wiederholt. Danach den Entwurf auf GitHub ansehen und von Hand veröffentlichen.

Archive für Linux gibt es nicht, solange der Dienst dort nicht läuft (Plan 0006, Punkt 11).

Das PFX nie ins Repo, nie in Chats, nie in Logs, nie in die Einstellungen einer CI.
