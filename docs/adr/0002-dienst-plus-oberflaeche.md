# ADR 0002 – Hintergrunddienst plus Oberfläche

## Status

Angenommen · 2026-12-09

## Kontext

Agent-Sitzungen laufen oft lange. Schließt der Nutzer das Fenster oder stürzt die Oberfläche ab, sollen die
CLIs weiterarbeiten (wie bei tmux und Herdr). Meilenstein 2 braucht außerdem eine Schnittstelle, über die
Agenten andere Sitzungen anstoßen können.

## Anforderungen

- Sitzungen überleben das Schließen und den Absturz der Oberfläche.
- Eine einzige Schnittstelle für Oberfläche, Befehlszeile und später den Dirigenten.
- Kein offener Netzwerk-Port.

## Optionen

1. **Ein Programm** – schneller gebaut; Fenster zu heißt CLIs beendet, der Dirigent bräuchte später einen Umbau.
2. **Dienst plus Oberfläche** – ein Hintergrundprozess besitzt Pseudo-Terminals, Zustand und Datenhaltung; die
   WPF-Anwendung und die Befehlszeile sind Clients. Mehr Aufwand im ersten Meilenstein.

## Entscheidung

Gewählt wird Option 2. Der Dienst ist das Programm `tirnanog serve` (Native AOT, aus der Brokkr-Vorlage
`dotnet-cli`), die Oberfläche ein eigenes WPF-Programm. Beide sprechen über eine Named Pipe, die nur dem
angemeldeten Nutzer offensteht (Vertrag 0002). Der Dienst läuft im Nutzerkontext, nicht als Windows-Dienst:
die CLIs brauchen das Profil, die Anmeldungen und die Umgebung des Nutzers.

## Konsequenzen

- Positiv: Sitzungen überleben die Oberfläche; die Oberfläche kann jederzeit neu gestartet werden.
- Positiv: Dieselbe Schnittstelle trägt später Dirigent und eigene Mods.
- Positiv: Das Protokoll ist ohne Fenster testbar.
- Negativ: Zwei Programme, ein Protokoll dazwischen, Versionsabgleich beim Verbinden.
- Negativ: Ein Neustart des Rechners beendet die Sitzungen trotzdem; danach bleibt nur das Fortsetzen über die
  jeweilige CLI. Der Dienst merkt sich dafür die Sitzungskennung der CLI.
