# ADR 0001 – Echte CLI im Terminal statt eigener Chat-Schicht

## Status

Angenommen · 2026-12-09

## Kontext

Tír na nÓg soll alle Agent-CLIs (Claude Code, Codex, OpenCode, AGY, später Kimi, Qwen, GLM) in einer Anwendung
zusammenführen. Bezahlt wird über die Abos der Anbieter, nicht über API-Preise. Die Abos gelten für die
offiziellen CLIs; ob eine CLI im Headless-Modus von einem fremden Programm ferngesteuert werden darf, ist nicht
bei jedem Anbieter geklärt (bei AGY wird genau das im Forum des Anbieters gefragt und ist offen).

## Anforderungen

- Kein API-Schlüssel, kein direkter Aufruf einer Anbieter-API durch den Hub.
- Volle Funktionsgleichheit mit der jeweiligen CLI ab dem ersten Tag, auch für Login und CLI-eigene Befehle.
- Der Hub weiß trotzdem, in welchem Zustand jede Sitzung ist.

## Optionen

1. **Eigene Chat-Oberfläche über die strukturierten Modi der CLIs** (Stream-JSON, App-Server, ACP) –
   einheitliche Darstellung von Nachrichten und Freigaben; aber jede CLI muss vollständig nachgebaut werden,
   jede neue CLI-Funktion fehlt zuerst, und die Fremdsteuerung im Headless-Modus ist die Betriebsart, deren
   Zulässigkeit unter Abo offen ist.
2. **Die echte CLI in einem Pseudo-Terminal, der Hub legt Zustand und Übersicht darüber** (Vorbild Herdr) –
   die CLI läuft unverändert und interaktiv unter dem Login des Nutzers; der Hub versteht den Inhalt nur über
   Signale, nicht über jede einzelne Nachricht.

## Entscheidung

Gewählt wird Option 2, weil sie die Abo-Nutzung in genau der Betriebsart lässt, für die die CLIs gebaut sind,
und weil keine CLI-Funktion nachgebaut werden muss. Grundsatz: **Tír na nÓg tippt, es ruft nicht auf.**

Daraus folgt der **Abo-Schutz** als harte Regel:

- Der Hub startet Modell-Arbeit nur als interaktive Sitzung im Pseudo-Terminal. Headless-Aufrufe (`-p`,
  `exec`, `run`) sind für Modell-Arbeit verboten; erlaubt sind nur Auskunftsbefehle ohne Modell-Aufruf
  (`--version`, `agy usage`, `opencode stats`, `ollama ps`).
- Für Profile, die über ein Abo laufen, entfernt der Hub API-Schlüssel-Variablen aus der Umgebung der Sitzung
  (`ANTHROPIC_API_KEY`, `OPENAI_API_KEY`, `GEMINI_API_KEY`, `GOOGLE_API_KEY`) und meldet das sichtbar – ein
  gesetzter Schlüssel würde die CLI still auf API-Abrechnung umstellen.
- Auch der spätere Dirigent (Meilenstein 2) gibt Aufträge als getippte Eingabe in eine interaktive Sitzung.

## Konsequenzen

- Positiv: Jede terminalbasierte CLI läuft sofort, auch unbekannte; neue CLI-Funktionen sind ohne Hub-Update da.
- Positiv: Die Frage „darf ein Fremdprogramm den Headless-Modus unter Abo nutzen" stellt sich nicht.
- Negativ: Keine einheitliche Darstellung von Nachrichten, Diffs und Freigaben; jede CLI sieht aus wie sie selbst.
- Negativ: Zustand und Verbrauch müssen über Signale und Protokolle gewonnen werden (ADR 0006).
