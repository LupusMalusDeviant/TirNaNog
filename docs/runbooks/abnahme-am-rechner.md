# Abnahme am Rechner: Schritte 15, 20 und 23 in einem Durchgang

**Wann:** einmal, wenn die Stufen B, C und D abgenommen werden sollen. Alles hier braucht echte
Abo-Sitzungen, und die startet nur der Nutzer. Was ohne sie prüfbar ist, hat Claude am Probedienst schon
geprüft (Stand je Schritt in `docs/plans/0002-schaltpult.md`).

**Dauer:** geschätzt eine gute Stunde; die Stationen A bis F hängen zusammen, G und H gehen auch an einem
anderen Tag.

**Was verbraucht wird:** je CLI ein paar kurze Züge aus dem Abo (Stationen A bis F). Station G läuft über
Modelle auf diesem Rechner.

Jede Probe hat eine Marke (A1, B2 …). Zurückgemeldet wird nur, was **nicht** wie erwartet war, mit der
Marke und einem Satz; die Liste am Ende sagt, was sonst noch gebraucht wird.

## Vorher

1. Alle Fenster von Tír na nÓg schließen, dann in einer Konsole im Projektordner:

   ```powershell
   dist\tirnanog.exe serve --stop
   ```

   ```powershell
   dist\tirnanog.exe --version
   ```

   Die Fassung endet auf den Commit, aus dem `dist\` gebaut ist. Ist seither Code dazugekommen, vorher
   `scripts\publish.ps1` laufen lassen.
2. Den Dienst mit Aufzeichnung starten und die Konsole offen lassen:

   ```powershell
   $env:TIRNANOG_RECORD_SIGNALS = "1"; dist\tirnanog.exe serve
   ```

   Die Aufzeichnung enthält Eingaben und Antworten. Deshalb in den Proben nichts Vertrauliches tippen.
3. `dist\TirNaNog.App.exe` starten.
4. Einen leeren Ordner für die Proben anlegen, etwa `C:\Temp\tnn-abnahme`. Alle Sitzungen starten dort.
   Fragt eine CLI, ob sie dem Ordner vertraut: das ist ihr eigener Dialog, bestätigen.
5. Für Station G: Ollama läuft und hat ein Modell auf diesem Rechner, das Werkzeuge kann. Strata ist
   startbereit (Programm, Argumente und ein freier Port sind bekannt; auf 8080 lauscht hier Docker).

**Die Probeaufgabe** in den Stationen A bis D ist immer dieselbe: `lege die Datei probe-<cli>.txt an`. Sie
braucht ein Werkzeug, das nachfragt. Läuft die CLI in einer Betriebsart, die Schreiben ohne Nachfrage
erlaubt (bei Claude Code „auto mode" oder „accept edits", umschaltbar mit Umschalt+Tab), fragt sie nicht,
und „wartet auf dich" kommt nicht vor. Dann für die Probe in die Betriebsart mit Nachfrage wechseln.

**„fertig" oder „bereit":** „fertig" steht nur an einer Sitzung, die gerade nicht angezeigt wird. Ist sie
in der Mitte zu sehen, gilt sie als angesehen und steht nach dem Ende des Zuges gleich als „bereit" da.

## Station A – Claude Code

„Neue Sitzung", Profil „Claude Code (Abo)", der Probeordner.

| Marke | Tun | Erwartet |
|---|---|---|
| A1 | Die Probeaufgabe geben. | Marke „arbeitet" mit dem Namen des Werkzeugs; bei der Nachfrage „wartet auf dich" unter „Braucht dich"; nach der Freigabe wieder „arbeitet"; am Ende „fertig". Im Kontext steht hinter der Dauer „Signal der CLI". |
| A2 | `/status` in der Sitzung. | Das Abo, kein API-Schlüssel. War eine Schlüsselvariable gesetzt, steht an der Sitzung, dass der Hub sie entfernt hat. |
| A3 | Auf das Feld „Claude Code" im Kopf sehen, dann `/usage` in der Sitzung. | Das Feld zeigt nach der ersten Antwort Zahlen statt „–". Prozent und Rücksetzzeit je Fenster stimmen mit `/usage` überein (höchstens um den letzten Zug verschoben). Die Sitzung zeigt unten die Statuszeile des Hubs. |
| A4 | Text im Terminal mit der Maus markieren, Strg+C, Strg+V in die Eingabe; mit dem Mausrad zurückrollen. | Markieren, Kopieren, Einfügen und Rollen gehen (Schritt 9, Punkt 3). |

Bleibt das Feld bei „–" und nennt als Grund eine eigene Statuszeile: dann steht in einer `settings.json`
schon eine, und der Hub lässt sie stehen (Vertrag 0005, V1 a). Das ist kein Fehler, aber A3 ist dann nicht
prüfbar.

## Station B – Codex

„Neue Sitzung", Profil „Codex (Abo)". Die Sitzung von Station A läuft weiter.

| Marke | Tun | Erwartet |
|---|---|---|
| B1 | Beim Start fragt Codex, ob es den Hooks vertraut: bestätigen. | Der Dialog kommt von Codex selbst. |
| B2 | Die Probeaufgabe geben. | Zustände wie A1, im Kontext „Signal der CLI". |
| B3 | Eine zweite Codex-Sitzung starten. | Der Dialog aus B1 kommt nicht noch einmal. |
| B4 | „Neu lesen" am Feld „Codex" im Kopf, dann `/status` in Codex. | Prozent und Rücksetzzeit für 5 Stunden und Woche stimmen überein. |

## Station C – AGY

| Marke | Tun | Erwartet |
|---|---|---|
| C1 | „Neue Sitzung", Profil „AGY (Abo)", die Probeaufgabe geben. | Zustände wie A1; bei der Nachfrage steht ihr Anlass im Detail. |
| C2 | „Neu lesen" am Feld „AGY", dann in einer zweiten Konsole `agy usage`. | Dieselben Zahlen. Das Feld fragt höchstens einmal in 60 Sekunden neu. |

## Station D – OpenCode

| Marke | Tun | Erwartet |
|---|---|---|
| D1 | „Neue Sitzung", Profil „OpenCode (Abo)", die Probeaufgabe geben. | Zustände wie A1. Im Kopf gibt es für OpenCode kein Feld. |

Steht im Kontext „aus der Ausgabe gedeutet", läuft der Hintergrunddienst von OpenCode nicht oder nimmt die
Kennung des Hubs nicht an. Dann wird `%LOCALAPPDATA%\TirNaNog\logs\dienst.log` gebraucht.

## Station E – Vier zugleich

Jetzt läuft je eine Sitzung aller vier CLIs.

| Marke | Tun | Erwartet |
|---|---|---|
| E1 | Einer Sitzung eine Aufgabe geben, die eine halbe Minute dauert, und in ein anderes Programm wechseln. | Wird sie fertig oder fragt nach, blinkt das Symbol in der Taskleiste, und der Fenstertitel beginnt mit „(1)". Fenster nach vorn: das Blinken endet. Die Sitzung ansehen: die Zahl verschwindet. |
| E2 | „Mitte teilen", links eine Sitzung, rechts eine andere CLI wählen. | Beide lassen sich bedienen; die Karte der aktiven trägt den blauen Rand. |
| E3 | Die Oberfläche schließen und wieder öffnen. | Alle vier sind da, mit ihrem Zustand, und lassen sich bedienen. Je CLI ansehen, ob der Bildschirm nach dem Wiederanhängen stimmt. Das ist das Abnahmekriterium des Meilensteins. |

## Station F – Beenden und Fortsetzen

| Marke | Tun | Erwartet |
|---|---|---|
| F1 | Je CLI eine Sitzung wählen, „Beenden", danach „Fortsetzen". | Sie steht als „beendet: vom Nutzer beendet" da; nach „Fortsetzen" geht dieselbe Unterhaltung weiter. |
| F2 | In einer zweiten Konsole `dist\tirnanog.exe serve --stop`. | Die Meldung nennt die Zahl der laufenden Sitzungen. |
| F3 | Den Dienst wie unter „Vorher", Punkt 2, wieder starten; die Oberfläche verbindet sich neu. | Die Sitzungen stehen als „fehlgeschlagen: Dienst beendet" da und lassen sich fortsetzen. |

Damit sind Schritt 15 und Schritt 23 durch.

## Station G – Sitzungen mit lokaler Quelle (Schritt 20)

Hier darf nichts über das Abo laufen. Der Beweis ist jeweils doppelt: die Quelle hat die Anfrage gesehen,
und das Feld der CLI im Kopf hat sich nicht bewegt.

**OpenCode mit Ollama**

| Marke | Tun | Erwartet |
|---|---|---|
| G1 | Ansicht „Profile", „+ Profil": CLI OpenCode, Quelle Ollama, ein Modell von diesem Rechner (kein `:cloud`). | Das Profil nennt „lokal" und steht nicht als „nicht startbar" da. |
| G2 | Auf der Seite des Profils „Neue Sitzung", die Probeaufgabe geben. | OpenCode nennt das Modell von Ollama. Die Datei entsteht. In einer Konsole zeigt `ollama ps` das Modell als geladen. |
| G3 | Ollama beenden (Symbol im Infobereich), 15 Sekunden warten. | Das Profil wird von selbst „nicht startbar", mit Grund (Schritt 19, Punkt 5). Danach Ollama wieder starten. |

**Claude Code mit Strata**

| Marke | Tun | Erwartet |
|---|---|---|
| G4 | Die Prozentzahlen im Feld „Claude Code" notieren. Ansicht „Quellen", „+ Quelle": Art Strata, Adresse mit dem freien Port, Programm mit vollem Pfad, Argumente. „Starten". | Die Quelle wird „läuft" und zeigt ihre Modelle; an der Quelle steht „ohne Werkzeugaufrufe". |
| G5 | „+ Profil": CLI Claude Code, Quelle Strata, ein Modell aus ihrer Liste. | Startbar, mit dem Hinweis „ohne Werkzeugaufrufe". |
| G6 | Sitzung mit diesem Profil starten und eine reine Textfrage stellen, etwa „Erkläre in einem Satz, was ein Worktree ist." | Die Antwort kommt von Strata. Claude Code nennt das Modell der Quelle und nicht das Standardmodell des Abos. |
| G7 | `%LOCALAPPDATA%\TirNaNog\logs\quelle-<Kennung>.log` öffnen; das Feld „Claude Code" im Kopf ansehen. | Im Protokoll stehen die Anfragen dieser Sitzung, alle an das Modell der Quelle. Das Feld zeigt dieselben Zahlen wie in G4. |

Zwei Dinge sind in G6 und G7 ausdrücklich offen und gehören gemeldet, auch wenn sonst alles stimmt:

- **B3 (Vertrag 0004):** ersetzt Claude Code das Modell beim Start durch sein Standardmodell, weil die
  eigene Liste erlaubter Modelle es nicht kennt? Dann meldet die Quelle einen Fehler, und es kostet nichts.
- **F3 (Vertrag 0004):** fragt die Sitzung nebenher ein anderes Modell an (im Protokoll der Quelle ein
  fremder Modellname, oder das Feld „Claude Code" bewegt sich)?

Ist Strata nicht startbereit, zeigt „Claude Code mit Ollama" dasselbe mit Werkzeugaufrufen: Profil wie in
G5 mit der Quelle Ollama, die Probeaufgabe statt der Textfrage, B3 und F3 genauso ansehen.

## Station H – Aufräumen und Aufzeichnungen

1. Die Sitzungen beenden. Den Dienst beenden und ohne Aufzeichnung wieder starten:

   ```powershell
   dist\tirnanog.exe serve --stop
   ```

   ```powershell
   $env:TIRNANOG_RECORD_SIGNALS = $null; dist\tirnanog.exe serve
   ```

2. Unter `%LOCALAPPDATA%\TirNaNog\sessions\<Sitzung>\signale.jsonl` liegt je Sitzung eine Datei. Sie
   ansehen und sagen, welche als Testdaten ins Repository dürfen. Sie ersetzen die Testdaten, die bisher
   aus der Dokumentation gebaut sind.
3. Sitzungen, deren Aufzeichnung nicht bleiben soll: „Aus der Liste entfernen" löscht ihren Ordner mit.

## Prüfen

Die Abnahme ist durch, wenn zurückgemeldet ist:

1. Die Marken, die **nicht** wie erwartet waren, je mit einem Satz. Keine Marke heißt: alles wie erwartet.
2. Zu A3, B4 und C2 die Zahlenpaare (Hub und CLI), auch wenn sie übereinstimmen.
3. Zu B3 und F3 aus Station G je ein Satz.
4. Welche Aufzeichnungen freigegeben sind.
5. Ein Urteil zum Aussehen, falls etwas stört. Die Oberfläche ist seit dem 2026-12-11 im Entwurf „Ruhige
   Karten" umgebaut; dieses Urteil ist zugleich Punkt 6 der Prüfliste in Plan 0002. Dafür das Fenster einmal
   auf etwa 940 Pixel Breite ziehen und die fünf Ansichten und die Dialoge ansehen.

Danach übernimmt Claude: die Befunde in die Verträge 0003, 0004 und 0005 eintragen (als Nachträge zur
Abnahme), die freigegebenen Aufzeichnungen zu Testdaten machen, Abweichungen beheben und die Schritte 15,
20 und 23 im Plan abschließen.
