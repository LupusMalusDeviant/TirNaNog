# Bauen, starten, beenden

Stand 2026-12-09 (Stufe A von Plan 0002). Für den eigenen Rechner; ein Installationspaket gibt es noch nicht.

## Bauen

```powershell
scripts\publish.ps1
```

Legt Befehlszeile (`tirnanog.exe`, Native AOT, daneben `e_sqlite3.dll` und `tnn.cmd`) und Oberfläche
(`TirNaNog.App.exe` mit dem Ordner `web\`) in `dist\` und signiert beide Programme mit dem Zertifikat des
Hauses (siehe `signing.md`). Am Ende steht je Programm der Stand der Signatur; erwartet ist `Valid`.

Voraussetzungen: .NET-10-SDK, die C++-Werkzeuge von Visual Studio (der Linker für Native AOT) und für die
Oberfläche die .NET-10-Desktop-Laufzeit sowie die WebView2-Laufzeit von Edge.

## Starten

`dist\TirNaNog.App.exe` starten. Läuft kein Dienst, startet die Oberfläche `tirnanog.exe serve` aus demselben
Ordner unsichtbar im Hintergrund. Die Befehlszeile tut dasselbe: `dist\tirnanog.exe ls`.

Der Dienst läuft weiter, wenn die Oberfläche geschlossen wird, und mit ihm die Sitzungen.

## Den Dienst beenden

Einen Befehl dafür gibt es noch nicht (offene Frage in Vertrag 0002). Bis dahin:

```powershell
Get-Process tirnanog | Stop-Process
```

Laufende Sitzungen enden damit und stehen beim nächsten Start als „fehlgeschlagen: Dienst beendet" in der Liste.

## Wo was liegt

| Was | Ort |
|---|---|
| Datenbank der Sitzungen | `%LOCALAPPDATA%\TirNaNog\tirnanog.db` |
| Protokoll des Dienstes (nur Ereignisse, nie Umgebungen) | `%LOCALAPPDATA%\TirNaNog\logs\dienst.log` |
| Profilordner von WebView2 | `%LOCALAPPDATA%\TirNaNog\webview\` |

## Ein zweiter Dienst zum Ausprobieren

Mit zwei Umgebungsvariablen laufen Dienst, Befehlszeile und Oberfläche getrennt vom eigentlichen Bestand:

```powershell
$env:TIRNANOG_DATA = "$env:TEMP\tirnanog-probe"; $env:TIRNANOG_PIPE = 'tirnanog-probe'
```

Alles, was danach aus dieser Konsole gestartet wird, benutzt den Probe-Dienst.

## Fallstricke

- **`dist\` lässt sich nicht überschreiben, solange der Dienst daraus läuft.** `publish.ps1` bricht dann mit
  der Prozessnummer ab; erst den Dienst beenden. Die Oberfläche muss ebenfalls zu sein.
- **„vswhere.exe nicht gefunden" beim Veröffentlichen der Befehlszeile:** der Ordner
  `C:\Program Files (x86)\Microsoft Visual Studio\Installer` fehlt im `PATH`. `publish.ps1` ergänzt ihn selbst;
  wer `dotnet publish` von Hand aufruft, muss das auch tun.
- **Im Dialog „Neue Sitzung" ist das erste startbare Profil vorgewählt,** in der Regel Claude Code. Wer nur
  etwas ausprobieren will, wählt „PowerShell".
