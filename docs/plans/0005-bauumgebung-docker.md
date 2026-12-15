# Plan 0005 – Bauumgebung in Docker

Stand: 2026-12-12 · **Vormerkung für später**, noch ohne Vertrag · Wunsch des Nutzers vom 2026-12-12:
„TNN eine eigene Docker-CLI geben, in der die Agents bauen können und dürfen."

Heute gibt es dazu im Hub nichts: die CLIs bauen, wo sie laufen, also auf dem Rechner selbst, mit allem,
was die Anmeldung des Nutzers darf. Der Hub kennt Projekte, Worktrees und eine Shell ohne Modell
(`generic`), aber keinen Container.

## Ziel

Der Hub stellt je Projekt eine Bauumgebung in einem Container bereit. Die Agenten bauen und testen dort
statt auf dem Rechner, und der Hub legt fest, was sie dort dürfen.

Abnahmekriterium (vorläufig, der Vertrag legt es fest): eine CLI-Sitzung im Hub baut ein Projekt in seinem
Container; auf dem Rechner außerhalb des Projektordners ändert sich dabei nichts; der Nutzer sieht im Hub,
dass der Container läuft, was in ihm lief, und kann ihn anhalten und verwerfen.

## Schritte

Erledigt: `[erledigt]` vor die Triage-Marke setzen, am besten mit `brokkr plan done <plan> <schritt>`.

1. [erledigt] [braucht Nutzer/Unreal/Hardware] Die offenen Fragen unten entscheiden; daraus entsteht der Vertrag.
2. [Claude-prüfbar] Befund vor dem Vertrag: was Docker auf diesem Rechner und auf einem Linux-Server
   anbietet (Fassung, Linux- oder Windows-Container, wie ein Projektordner hineinkommt, was ohne
   Verwaltungsrechte geht) – nur Auskunftsbefehle, nichts starten, nichts herunterladen.
3. [Claude-prüfbar] Vertrag „Bauumgebung" entwerfen und zur Abnahme vorlegen. Erst danach wird dieser Plan
   in Bauschritte geschnitten.

## Offene Fragen für den Vertrag

1. **Was läuft im Container?**
   a) Nur das Bauen: die CLI bleibt auf dem Rechner und schickt Bau- und Testbefehle in den Container
   (etwa `tirnanog box run -- dotnet test`). Die Anmeldung der CLI bleibt, wo sie ist.
   b) Die ganze Sitzung: die CLI selbst läuft im Container. Dann muss ihre Anmeldung dort hinein, und bei
   den CLIs mit Abo ist offen, ob und wie das geht.
2. **Was darf der Container?** Nur der Projektordner oder sein Worktree, kein Zugriff auf den Docker-Dienst
   selbst, Netz an oder aus (Pakete laden braucht es), welche Geheimnisse hinein dürfen (Vertrag 0009 gibt
   Schlüssel bisher nur an Sitzungen, die an eine Quelle gebunden sind).
3. **Woher kommt das Abbild?** Aus einer Datei im Projekt, aus einer kleinen Auswahl des Hubs je Stack,
   oder beides. Der Hub lädt bisher nichts selbst herunter (Vertrag 0008); ein Abbild zu holen wäre eine
   benannte Aktion, die der Nutzer freigibt.
4. **Wie halten die CLIs sich daran?** Eine gemeinsame Skill sagt ihnen, wo gebaut wird. Ob der Hub das
   Bauen auf dem Rechner zusätzlich sperren soll oder kann, hängt an den Hooks der jeweiligen CLI
   (ADR 0007).
5. **Windows-Programme.** Dieses Projekt baut WPF und signiert unter Windows; das geht in einem
   Linux-Container nicht. Der Vertrag muss sagen, was im Container geht und was auf dem Rechner bleibt.
6. **Verhältnis zu entfernten Rechnern.** Ein Container ist aus Sicht des Hubs fast ein weiterer Rechner.
   Ob beides auf derselben Grundlage steht, klärt sich mit dem Vertrag für entfernte Rechner.

### Entscheidungen des Nutzers vom 2026-12-15

| Frage | Entscheidung |
|---|---|
| 1 | **Nur das Bauen** läuft im Container (a). Die CLI bleibt auf dem Rechner, ihre Anmeldung auch. |
| 2 | Der Container sieht nur den Projektordner oder seinen Worktree und erreicht den Docker-Dienst nicht. **Das Netz ist an, Geheimnisse aus dem Schlüsselspeicher kommen nicht hinein.** |
| 3 | Das Abbild nennt **eine Datei im Projekt**; der Hub führt keine eigene Auswahl. Ein Abbild zu holen bleibt eine benannte Aktion, die der Nutzer freigibt. |
| 4 | Eine gemeinsame **Skill** sagt den CLIs, wo gebaut wird; **wo eine CLI Hooks hat, sperrt der Hub** das Bauen auf dem Rechner zusätzlich (ADR 0007). |

Die Fragen 5 und 6 sind keine Wahl des Nutzers: der Vertrag beantwortet sie (Schritt 3).

## Risiken

- **Ein Container ist keine harte Grenze**, wenn der Projektordner beschreibbar eingehängt ist oder der
  Docker-Dienst erreichbar bleibt. Der Vertrag muss sagen, wovor die Bauumgebung schützt und wovor nicht.
- **Abo-Anmeldungen im Container** (Frage 1 b) können gegen die Bedingungen der Anbieter gehen oder schlicht
  nicht funktionieren; das wird vor dem Bau belegt, nicht angenommen.
- **Docker fehlt oder läuft nicht.** Die Bauumgebung darf den Hub nicht voraussetzen lassen, dass Docker da
  ist; ohne Docker bleibt alles wie heute.
- **Reihenfolge.** Vor diesem Plan stehen der Schlüsselspeicher (Plan 0004) und die Verträge für Aufträge
  zwischen CLIs und für entfernte Rechner.

## Prüfliste für den Nutzer

1. Die sechs offenen Fragen beantworten, wenn der Plan an der Reihe ist.
