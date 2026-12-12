# Plan 0003 – CLI-Verzeichnis

Stand: 2026-12-11 · Vertrag: `docs/contracts/0008-cli-verzeichnis.md` (abgenommen am 2026-12-11, V1 bis V7
jeweils a) · berührt die Verträge 0001 bis 0006

## Ziel

Der Nutzer führt jede Coding-CLI über den Hub, nicht nur die vier eingebauten, und verbindet sie mit
Quellen auf diesem Rechner und im Netz.

Abnahmekriterium: eine CLI, die der Hub bisher nicht kennt, wird über den Hub installiert, läuft als
Sitzung mit einer Quelle im Netz, wird abgeschaltet und wieder angeschaltet, aktualisiert und entfernt –
ohne neue Fassung des Hubs und ohne dass der Hub selbst etwas herunterlädt, ein Modell aufruft oder einen
Schlüssel speichert.

Der Plan ist in vier Stufen geschnitten. Jede endet benutzbar und mit grünem `brokkr verify`. Die offene
Abnahme von Plan 0002 (Schritte 9, 15, 18, 20, 23, 31) läuft daneben weiter und wird hier nicht
vorausgesetzt. Der Dirigent, den Plan 0002 als Meilenstein 2 nennt, ist nicht Teil dieses Plans.

Kein Test und kein Probedienst installiert, aktualisiert oder entfernt etwas auf dem Rechner (Vertrag
0008, „Module"). Was eine wirkliche Installation braucht, steht in der Prüfliste für den Nutzer.

## Schritte

Erledigt: `[erledigt]` vor die Triage-Marke setzen, am besten mit `brokkr plan done <plan> <schritt>`.

### Stufe A – Beschriebene CLIs

1. [erledigt] [Claude-prüfbar] `Core`: `HarnessDescription` mit der Prüfung aus Regel 3 (Form, verbotene Schalter,
   Platzhalter, kein Schlüssel in der Datei) und `Billing.Unknown`. Tests: jede Regel mit einem gültigen
   und einem ungültigen Fall.
2. [erledigt] [Claude-prüfbar] `Adapters`: ein Adapter, der sich aus einer Beschreibung füllt – finden, Fassung lesen,
   interaktiv starten, fortsetzen, Modell-Schalter, Bindung an eine Quelle mit Platzhaltern, Skill-Ordner.
   Abo-Schutz wie bei jedem Adapter, dazu `keyVariables`. Tests gegen erfundene Programme.
3. [erledigt] [Claude-prüfbar] `Protocol`, `Dienst`, Befehlszeile: Katalog neben dem Programm lesen (umlegbar mit
   `TIRNANOG_CLIS`), eigene Beschreibungen in der Ablage, `harness.describe`, `harness.forget`,
   `harness.changed`, `harness.removed`, die neuen Felder von `Harness`; `tirnanog cli ls`, `add`, `forget`.
   Am Probedienst mit einer erfundenen CLI prüfen: aufnehmen, Profil anlegen, Sitzung starten, vergessen.
4. [erledigt] [Claude-prüfbar] Abschalten: `harness.setEnabled` mit allen Folgen aus Regel 14 (nicht suchen, nicht
   fragen, Profile nicht startbar, kein Ziel des Abgleichs, kein Feld im Kopf, Fortsetzen erst nach dem
   Anschalten); `tirnanog cli enable`, `disable`. Gilt auch für die vier eingebauten.

### Stufe B – Verwaltung

5. [erledigt] [Claude-prüfbar] Befund vor dem Bau: die Muster von `npm` und `winget` und die eigenen
   Befehle der vier eingebauten CLIs an den Hilfetexten belegen. Ergebnis: Vertrag 0008, „Befund zu Teil B",
   mit den Nachträgen N1 bis N5 (Abnahme in Schritt 6).
6. [erledigt] [braucht Nutzer/Unreal/Hardware] Die Nachträge N1 bis N5 aus dem Befund abnehmen.
7. [erledigt] [Claude-prüfbar] `Core`: `MaintenanceRules` – Wege, je Weg ein Muster, Form der Paketnamen, der Plan mit
   `blocked`, `manual`, `sessions` und `stays`. Tests gegen feste Erwartungen; ein Architekturtest hält
   fest, dass kein Muster einen Schalter enthält, der eine Rückfrage überspringt (N3).
8. [erledigt] [Claude-prüfbar] `Dienst`: `harness.plan`, `harness.run` als sichtbare Sitzung über `TirNaNog.Pty`,
   `Session.maintenance`, die Sperre bei laufenden Sitzungen, Neu-Lesen nach dem Ende, `harness.setWay`,
   `harness.check`. Die eingebauten Adapter nennen ihre Wege. Tests mit erfundenen Programmen anstelle der
   Paketverwalter; am Probedienst nur mit einem harmlosen Ersatzbefehl.
9. [erledigt] [Claude-prüfbar] Befehlszeile: `tirnanog cli install`, `update`, `remove`, `check`, `way`, jeweils mit
   Plan, Rückfrage und `--yes`.
10. [erledigt] [Claude-prüfbar] Am Probedienst ohne Installation prüfen, ob `npm` und `winget` im Pseudo-Terminal
    laufen wie in einer Konsole: nur `npm --version` und `winget --version` als Verwaltungssitzung.
11. [braucht Nutzer/Unreal/Hardware] Abnahme Verwaltung: eine CLI wirklich installieren, aktualisieren und
    entfernen (Prüfliste unten).
    Am 2026-12-12 mit Freigabe des Nutzers von Claude durchlaufen, mit Crush über `npm` an einem Probedienst
    aus `dist\`: installiert, nach Updates gesehen, aktualisiert, entfernt, jede Sitzung mit Exitcode 0, der
    Rechner danach wie vorher (Vertrag 0008, Nachweis zu Schritt 11). Offen für die Abnahme: am Fenster
    ansehen, der Weg `winget`, der erste Start einer CLI.

### Stufe C – Quellen im Netz

12. [erledigt] [Claude-prüfbar] Befund vor dem Bau: wie Claude Code, Codex und OpenCode auf eine Quelle mit Grundpfad
    und Schlüssel zeigen – nimmt die CLI den Namen einer Variable, oder braucht sie den Wert unter eigenem
    Namen (Regel 23)? An Hilfetexten und Dokumentation, ohne Modell. Ergebnis als Nachtrag zur Abnahme.
13. [erledigt] [braucht Nutzer/Unreal/Hardware] Den Nachtrag zur Bindung abnehmen.
14. [erledigt] [Claude-prüfbar] `Core`, `Adapters`, `Dienst`: die Art `compatible` mit den Regeln 19 bis 25 –
    Adresse und Grundpfad, `scope`, keine Anfrage ins Netz, Modell von Hand, Abrechnung `remote`,
    `keyVariable`, `Bind` mit Grundpfad und Schlüssel. Tests: der Wert einer Schlüsselvariable erscheint in
    keiner Textdarstellung, Ablage, Mitteilung, Aufzeichnung oder Startdatei; HTTP geht nur an diesen
    Rechner.
15. [braucht Nutzer/Unreal/Hardware] Abnahme Quellen im Netz: je eine Sitzung über Mammouth und über
    Open WebUI (Prüfliste unten). Den Schlüssel setzt der Nutzer.

### Stufe D – Oberfläche und Katalog

16. [erledigt] [braucht Nutzer/Unreal/Hardware] Zwei Varianten der Ansicht „CLIs" ansehen und wählen (V8): 1280 Pixel
    und die kleinste Fenstergröße, Kontrast geprüft.
17. [erledigt] [Claude-prüfbar] Die Ansicht „CLIs" bauen und in „Quellen" die Art „kompatibel"; die Kennzeichnungen
    „eigene Anmeldung" und „Netz" an Profil und Sitzung. Am Fenster gegen einen Probedienst prüfen
    (Bild und UI Automation), Farben nur in `Theme.xaml`.
18. [erledigt] [braucht Nutzer/Unreal/Hardware] Entscheiden, welche CLIs in den mitgelieferten Katalog kommen.
    Vorschlag für den Anfang, jede noch zu belegen: Gemini CLI, Qwen Code, Crush, GitHub Copilot CLI, Goose
    und die in ADR 0004 genannten Kimi und GLM.
    Entschieden am 2026-12-12: GitHub Copilot CLI, Kimi Code, Qwen Code, Grok Build, Crush und goose.
    Gemini CLI ist abgekündigt (Nachfolger ist AGY), für GLM gibt es keine eigene CLI.
19. [erledigt] [Claude-prüfbar] Den Katalog füllen: je gewählter CLI eine Beschreibung, belegt an Hilfetext oder
    Dokumentation ihrer Fassung (Start, Fortsetzen, Modell, Bindung, Skills, Paket), ohne sie mit einem
    Modell zu starten. Was nicht zu belegen ist, bleibt in der Beschreibung leer. Jede Datei besteht die
    Prüfung aus Schritt 1.
    Erledigt am 2026-12-12: sechs Dateien unter `src/TirNaNog/clis`, belegt an Dokumentation und Quelltext
    der Fassungen (keine war installiert, kein Hilfetext gelesen). Bindung an Quellen haben Copilot, Kimi
    und Qwen; bei Grok, Crush und goose bleibt sie leer. Vertrag 0008, N85 bis N91.
20. [braucht Nutzer/Unreal/Hardware] Abnahme des Plans nach dem Kriterium oben.

## Risiken

- **Eine Beschreibung ist nur so gut wie ihr Beleg.** Ein falscher Schalter zeigt sich erst beim Start,
  eine falsche Bindung im schlimmsten Fall als Sitzung, die still über einen anderen Anbieter läuft.
  Gegenmittel: die Schlüsselvariablen fallen immer weg, die Abrechnung heißt nie „Abo", und Schritt 19
  lässt leer, was nicht belegt ist.
- **Paketverwalter im Pseudo-Terminal.** `npm` ist hier ein Skript, `winget` ein App-Alias. Schritt 10 hat
  gezeigt (2026-12-11), dass beide im Terminal des Dienstes laufen wie in einer Konsole (`--version`,
  Befund in Vertrag 0008). Offen bleibt, ob ihre Rückfragen dort bedienbar sind: das zeigt erst der echte
  Lauf in Schritt 11. Scheitert es, braucht Regel 9 eine Änderung, und die geht zuerst in den Vertrag.
- **Die Muster hängen an Fassungen.** Belegt sind `npm` 11.12.1 und `winget` 1.30.320. Ändert ein
  Paketverwalter einen Schalter, scheitert der Befehl sichtbar im Terminal; der Hub tut nichts von selbst.
- **Die Bindung hängt an Fassungen.** Der Befund zu Schritt 12 (2026-12-11, Vertrag 0008) gilt für Claude
  Code 2.1.345, Codex 0.177.1 und OpenCode 2.2.5. Codex nennt `-c` im Hilfetext „Deprecated", und OpenCode
  führt die Form der Konfiguration, die der Hub schreibt, im Schema als veraltet; beide lesen sie noch.
  Fällt eines weg, scheitert der Start sichtbar, und die Bindung braucht einen neuen Nachtrag.
- **Der Schlüssel.** Regel 23 erlaubt, einen Wert für eine Sitzung im Speicher umzusetzen. Jede Stelle, an
  der er in einen Text geraten könnte (Protokoll, Fehlermeldung, Aufzeichnung, Startdatei), braucht ihren
  Test, bevor Stufe C als gebaut gilt.
- **Kosten.** Mit Stufe C kann eine Sitzung über den Hub erstmals nach Verbrauch kosten. Der Schutz ist die
  Kennzeichnung; sie muss an Quelle, Profil und Sitzung stehen, bevor die erste solche Sitzung startet.
- **Umfang des Katalogs.** Jede CLI im Katalog will bei jeder neuen Hauptfassung nachgesehen werden. Der
  Katalog fängt klein an (Schritt 18).
- **Der wacklige Test.** Am 2026-12-11 schlug in einem von vier Prüfläufen einer von 1541 Tests fehl; sein
  Name ist nicht festgehalten. Er gehört gefunden, bevor Stufe A neue Tests mit Prozessen und Zeiten
  dazulegt.

## Prüfliste für den Nutzer

1. **Nachträge N1 bis N5** in Vertrag 0008 abnehmen (Schritt 6). Erledigt am 2026-12-11, ebenso N58 bis
   N63 aus dem Befund zur Bindung (Schritt 13). Zur Abnahme stehen dort jetzt N6 bis N57 aus dem Bau der
   Schritte 1 bis 4 und 7 bis 10, N64 bis N72 aus dem Bau von Schritt 14, N73 bis N84 aus dem Bau von
   Schritt 17 und N85 bis N91 aus dem Bau von Schritt 19.
2. **Katalog:** sagen, welche CLIs hinein sollen (Schritt 18). Erledigt am 2026-12-12: sechs gewählt, der
   Katalog ist gefüllt (Schritt 19). Zu entscheiden bleibt aus N89, ob goose über `OPENAI_BASE_URL` an
   Quellen gebunden werden soll, obwohl das nur im Quelltext steht. Zu wissen aus N87 und N91: Qwen Code
   liest Schlüssel auch aus `.env`-Dateien im Projektordner, und goose fragt in seiner Vorgabe nicht, bevor
   es Werkzeuge ausführt – beides stellt man in der CLI selbst ein. Beim ersten Installieren (Punkt 4) je
   CLI ansehen: zeigt der Hub die Fassung, und laufen Start und Fortsetzen im Terminal des Hubs (N90)?
3. **Ansicht „CLIs":** aus zwei Varianten wählen (Schritt 16). Erledigt am 2026-12-12: Variante A, gebaut
   mit Schritt 17. Am eigenen Fenster ansehen, was Claude nicht prüfen konnte: „+ CLI" mit einer eigenen
   Beschreibung (der Dateidialog), „Diesen Weg nennen" an einer CLI mit zwei Wegen, und einmal mit dem
   Vorleseprogramm (Sprachausgabe von Windows) durch die Seite einer CLI gehen – liest es die Zeilen unter
   „Kann" und „Wege" und den Schalter „An"?
4. **Verwaltung wirklich ausführen** (Schritt 11), mit einer CLI aus dem Katalog, die du haben willst:
   „Installieren" – der Plan zeigt den Befehl; nach der Freigabe läuft er sichtbar als Sitzung, Rückfragen
   beantwortest du. Danach steht die CLI mit Fassung da. „Nach Updates sehen", „Aktualisieren", und zuletzt
   „Entfernen": Einstellungen und Anmeldung der CLI sind danach noch da.
   Über die Befehlszeile ist das am 2026-12-12 mit Crush über `npm` durchlaufen (Nachweis im Vertrag). Für
   dich bleibt: einmal in der Ansicht „CLIs" am Fenster, wo du die Ausgabe der Sitzung siehst; einmal über
   `winget` (goose geht nur so); und der erste Start einer installierten CLI mit Anmeldung – erst danach
   lässt sich sehen, ob „Entfernen" die Einstellungen wirklich lässt.
5. **Abschalten** an einer der vier eingebauten CLIs: Profil nicht startbar, kein Feld im Kopf, eine
   laufende Sitzung läuft weiter; nach dem Anschalten ist alles wie vorher.
6. **Quellen im Netz** (Schritt 15): den Schlüssel als Umgebungsvariable setzen (der Hub fragt nur nach
   ihrem Namen) und danach den Dienst neu starten – er kennt nur, was bei seinem Start gesetzt war. Die
   Quelle eintragen (in „Quellen" mit „+ Quelle", Art „Kompatibel"; das geht seit Schritt 17), ein Profil
   anlegen und das Modell von Hand eintragen, eine Sitzung starten. Erwartet: die Sitzung
   trägt „Netz", das Feld der CLI im Kopf bewegt sich nicht, und beim Anbieter steht die Anfrage.
7. **Abnahme des Plans** nach dem Kriterium oben (Schritt 20).
