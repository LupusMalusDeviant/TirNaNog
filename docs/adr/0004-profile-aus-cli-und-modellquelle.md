# ADR 0004 – Profile aus CLI mal Modell-Quelle

## Status

Angenommen · 2026-12-09

## Kontext

Neben den Abo-CLIs sollen lokale und fremde Modelle nutzbar sein: Ollama, llama.cpp (`llama-server`), das
eigene Gateway Strata (`tiersrv`, mit OpenAI- und Anthropic-API), dazu Kimi, Qwen und GLM. Das sind
Modell-Quellen, keine Agent-CLIs: sie brauchen eine CLI als Harness davor.

## Anforderungen

- Eine CLI kann mit verschiedenen Quellen laufen, eine Quelle unter verschiedenen CLIs.
- Der Nutzer sieht jederzeit, ob eine Sitzung über ein Abo oder über ein lokales Modell läuft.
- Der Hub bleibt Oberfläche; er führt kein Modell selbst aus.

## Optionen

1. **Profile aus CLI mal Modell-Quelle** – Hub kennt beide getrennt und bildet daraus startbare Profile.
2. **Zusätzlich eine eigene Agent-Schleife im Hub** – macht den Hub selbst zum Harness.
3. **Nur fertige CLIs** – Quellen stellt der Nutzer in jeder CLI selbst ein.

## Entscheidung

Gewählt wird Option 1. Ein **Profil** besteht aus Harness, optionaler Modell-Quelle, optionalem Modellnamen
sowie Zusatzargumenten und Umgebungsvariablen. Beispiele: „Claude Code (Abo)", „OpenCode mit Ollama",
„Claude Code mit Strata". Der Hub zeigt für jede Quelle, ob sie läuft und was geladen ist, und kann lokale
Quellen starten und stoppen. Kimi, Qwen und GLM kommen entweder als Quelle unter einer vorhandenen CLI oder
mit eigener CLI als weiterer Harness-Adapter, sobald sie installiert sind.

## Konsequenzen

- Positiv: Neue Quellen und neue CLIs sind unabhängig voneinander ergänzbar.
- Positiv: Der Abo-Schutz (ADR 0001) hängt am Profil: Abo-Profile bekommen keine API-Schlüssel in die Umgebung.
- Negativ: Wie eine CLI auf eine Quelle zeigt, ist je CLI verschieden (Umgebungsvariable, Schalter,
  Konfigurationseintrag); das gehört in den jeweiligen Adapter (Vertrag 0003).
- Negativ: Eine eigene Agent-Schleife für lokale Modelle gibt es nicht; wer sie will, entscheidet das neu.
