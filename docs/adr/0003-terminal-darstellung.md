# ADR 0003 – Terminal-Darstellung mit WebView2 und xterm.js

## Status

Angenommen · 2026-12-09

## Kontext

WPF hat kein Terminal-Steuerelement. Die Agent-CLIs sind Vollbild-Terminal-Anwendungen und brauchen eine
vollständige Emulation: Farben, Cursor-Steuerung, Maus, alternativer Bildschirm, Unicode, Einfügen in Klammern.

## Anforderungen

- Alle vier CLIs der ersten Fassung laufen fehlerfrei.
- Kein eigener Terminal-Emulator als Teil des Projekts.
- Mehrere Terminals gleichzeitig sichtbar.

## Optionen

1. **WebView2 mit xterm.js** – die Emulation aus VS Code, ausgereift; kostet Web-Technik im Fenster und die
   WebView2-Laufzeit (auf diesem Rechner vorhanden: 158.0.4370.61).
2. **Microsoft.Terminal.Wpf** – nativ und schnell, aber keine von Microsoft zugesagte stabile Schnittstelle.
3. **Eigener WPF-Zeichner** – volle Kontrolle, mit Abstand größtes Risiko.

## Entscheidung

Gewählt wird Option 1. xterm.js und seine Erweiterungen liegen als feste Dateien im Repo (kein Nachladen aus
dem Netz zur Laufzeit) und werden über einen lokalen virtuellen Host in WebView2 eingebunden. Das Terminal
ist reine Anzeige und Eingabe: die Bytes kommen vom Dienst und gehen an ihn zurück, im Web-Teil liegt keine
Logik des Hubs.

## Konsequenzen

- Positiv: Korrekte Darstellung ohne eigenen Emulator; bekannte Erweiterungen (Suche, Links, WebGL) nutzbar.
- Negativ: Eine WebView2-Instanz je sichtbarem Terminal kostet Arbeitsspeicher; nicht sichtbare Sitzungen
  bekommen deshalb kein eigenes Terminal, sondern werden beim Öffnen aus dem Puffer des Dienstes befüllt.
- Negativ: WPF-Elemente können nicht über einem WebView2 liegen (Airspace); Überlagerungen wie Statusplaketten
  sitzen neben oder über dem Terminal, nicht darauf.
- Negativ: xterm.js ist ein JavaScript-Bestandteil im Repo; er wird als fertige Datei eingecheckt und über
  die Abhängigkeitsprüfung aktuell gehalten, es gibt keinen Node-Build im Projekt.
