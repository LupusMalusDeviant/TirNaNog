# Plan 0004 – Schlüsselspeicher

Stand: 2026-12-12 · Vertrag: `docs/contracts/0009-schluesselspeicher.md` (abgenommen am 2026-12-12, V1 b),
V2 bis V6 jeweils a) · Entscheidung: `docs/adr/0008-schluessel-der-quellen-im-hub.md` · berührt die
Verträge 0001, 0004 und 0008

## Ziel

Der Nutzer trägt den Schlüssel einer Quelle im Hub ein, und eine Sitzung über diese Quelle bekommt ihn –
ohne Umgebungsvariable im System und ohne Neustart des Dienstes.

Abnahmekriterium: an einer Quelle der Art „Kompatibel" wird im Fenster ein Schlüssel gespeichert; eine
Sitzung über diese Quelle läuft damit; nach einem Neustart des Dienstes ist der Speicher zu, das Profil
fragt nach dem Passwort und startet danach. Der Schlüssel steht dabei in keiner Antwort, keiner Mitteilung,
keinem Protokoll und in keiner Datei im Klartext.

Der Plan ist in drei Stufen geschnitten. Jede endet mit grünem `brokkr verify`; benutzbar ist der Speicher
nach Stufe B über die Pipe, nach Stufe C für den Nutzer.

Kein Test und kein Probedienst schreibt in den wirklichen Datenordner. Testwerte für Schlüssel und Passwort
sind erfunden und sehen nicht wie ein Schlüssel eines Anbieters aus. Einen wirklichen Schlüssel und das
wirkliche Passwort gibt nur der Nutzer ein.

## Schritte

Erledigt: `[erledigt]` vor die Triage-Marke setzen, am besten mit `brokkr plan done <plan> <schritt>`.

### Stufe A – Regeln und Speicher

1. [erledigt] [Claude-prüfbar] `Core`: Form von Schlüssel und Passwort (Vertrag 0009, „Methoden"), Herkunft `store`,
   `variable`, `none` mit dem Vorrang aus Regel 6, Stand des Speichers `none`, `locked`, `open`, die
   Wartezeit nach Fehlversuchen, der feste Name `TIRNANOG_SOURCE_KEY`. Ohne Ein- und Ausgabe. Tests: jede
   Regel mit einem gültigen und einem ungültigen Fall.
2. [erledigt] [Claude-prüfbar] `Dienst`: der Speicher in der Ablage – Hauptschlüssel erzeugen und unter dem Passwort
   verpacken (PBKDF2, HMAC-SHA-256, mindestens 600 000 Runden, zufälliges Salz), Werte mit AES-256-GCM und
   der Kennung der Quelle als Zusatzwert, Tabelle `source_keys`. Anlegen, aufschließen, zuschließen,
   Passwort ändern, leeren, Wartezeit mit gestellter Uhr. Tests auf jedem System: hin und zurück; ein Wert
   der Quelle A lässt sich unter B nicht lesen; ein veränderter Wert ist nicht lesbar; falsches Passwort;
   ein kopierter Datenordner öffnet sich mit demselben Passwort; im Klartext steht nichts in der Ablage.

### Stufe B – Am Dienst

3. [erledigt] [Claude-prüfbar] `Protocol`, `Dienst`: `source.setKey`, `source.clearKey`, `secrets.status`,
   `secrets.setPassword`, `secrets.unlock`, `secrets.lock`, `secrets.reset`; die Felder `key`, `keySetAt`,
   `keyProblem` an der Quelle; `secrets.changed` und `source.changed`; `source.remove` löscht den Schlüssel
   mit. Tests am ganzen Dienst: Schlüssel und Passwort stehen in keiner Antwort, keiner Mitteilung, keinem
   Protokoll und keiner Datei des Datenordners im Klartext; Fehler nennen den Wert nicht.
4. [erledigt] [Claude-prüfbar] Start einer Sitzung (Regel 7): Vorrang des gespeicherten Schlüssels; `{key}` und
   `ANTHROPIC_AUTH_TOKEN` aus dem Speicher; Codex und OpenCode bekommen den Namen `TIRNANOG_SOURCE_KEY`
   (`Adapters`), der Dienst setzt den Wert; die Variable fällt aus jeder anderen Sitzung; ein Profil am
   geschlossenen Speicher ist nicht startbar, mit Grund. Tests mit erfundenen Programmen: die Sitzung an
   der Quelle hat den Wert in der Umgebung, eine ohne Quelle und eine an einer anderen Quelle nicht;
   kein Adapter sieht den Wert (Vertrag 0008, N62).

### Stufe C – Bedienung

5. [erledigt] [Claude-prüfbar] Befehlszeile: `tirnanog source key <quelle>` und `--clear`, `tirnanog secrets` mit
   `password`, `unlock`, `lock`, `reset`, die Spalte `SCHLÜSSEL` in `source ls`. Eingabe ohne Anzeige im
   Terminal, eine Zeile von der Standardeingabe ohne Terminal, Schlüssel und Passwort als Argument mit
   Exit 2 abgewiesen. Am Probedienst prüfen.
6. [erledigt] [Claude-prüfbar] Oberfläche: das Feld „Schlüssel" im Dialog der Quelle mit Stand, Satz, „Schlüssel
   entfernen" und dem eingeklappten Weg über die Variable; der Stand auf der Karte; die Dialoge „Passwort
   für den Schlüsselspeicher" und „Aufschließen"; Hinweis und Zeile in „Quellen"; der Start eines Profils
   am geschlossenen Speicher fragt nach dem Passwort und startet danach. Aufbau wie die übrigen Dialoge
   (Richtung A, Farben nur in `Theme.xaml`). Am Fenster gegen einen Probedienst prüfen, mit Bild.
7. [erledigt] [Claude-prüfbar] Ausgelieferte Fassung: `dist\` neu bauen und signieren; das ausgelieferte
   `tirnanog.exe` (Native AOT) legt an einem Probedienst einen Speicher an, speichert, schließt zu, schließt
   auf. Nachweis im Vertrag.
8. [braucht Nutzer/Unreal/Hardware] Abnahme am Rechner: das eigene Passwort setzen, den Schlüssel einer
   wirklichen Quelle im Netz eintragen, eine Sitzung darüber führen, den Dienst neu starten, aufschließen.
9. [braucht Nutzer/Unreal/Hardware] Abnahme der Nachträge aus dem Bau und dieses Plans.

## Risiken

- **Ein Wert gerät in ein Protokoll.** Der Dienst protokolliert Anfragen; die Parameter der drei Methoden
  mit Schlüssel oder Passwort müssen dort fehlen. Schritt 3 prüft das am ganzen Dienst, nicht nur an der
  Stelle, an der es gebaut wird.
- **AES-GCM fehlt auf einem System.** Unter Linux braucht die Laufzeit dafür OpenSSL; die CI unter Ubuntu
  zeigt es. Fehlt es, greift die Grenze aus dem Vertrag (kein Speicher, die Variable bleibt).
- **Native AOT.** Die Verfahren kommen aus der Laufzeit und sind mit AOT verträglich; belegt ist das erst
  mit Schritt 7 am ausgelieferten Programm.
- **600 000 Runden kosten Zeit.** Jedes Aufschließen und jedes Setzen des Passworts dauert spürbar. Tests
  schließen deshalb so selten wie möglich auf; die Rundenzahl senken sie nicht.
- **Die Wartezeit nach Fehlversuchen** steht nur im Speicher des Dienstes. Ein Neustart des Dienstes setzt
  sie zurück. Das ist bekannt und wird, falls es stört, ein Nachtrag.
- **Das Passwort im Speicher des Dienstes** ist Text, bis die Laufzeit ihn freigibt (Vertrag 0009, „Fehler
  und Grenzen").
- **Die Dialoge am Fenster prüfen.** Meldungsfenster werden auf diesem Rechner binnen Sekunden von selbst
  beantwortet; die Dialoge dieses Plans sind eigene Fenster und keine Meldungsfenster.
- **Abo-Schutz.** `TIRNANOG_SOURCE_KEY` darf in keiner Sitzung ohne Bindung stehen. Schritt 4 prüft das
  gegen jede Art von Profil.

## Prüfliste für den Nutzer

1. In „Quellen" an einer Quelle der Art „Kompatibel" einen Schlüssel eintragen; beim ersten Mal das
   Passwort setzen. Erwartet: das Feld ist danach leer, der Stand sagt „gespeichert am …".
2. Ein Profil an dieser Quelle starten und in der CLI eine Frage stellen. Erwartet: die Quelle antwortet.
3. Den Dienst beenden und neu starten (`tirnanog serve --stop`, dann das Fenster öffnen). Erwartet: in
   „Quellen" steht „Der Schlüsselspeicher ist zu".
4. Das Profil starten. Erwartet: der Dialog „Aufschließen", nach dem Passwort startet die Sitzung.
5. Ein Abo-Profil starten, während der Speicher zu ist. Erwartet: es startet wie immer.
6. `tirnanog source ls` und `tirnanog secrets` ansehen. Erwartet: Stand und Zahl, nie ein Wert.
7. In einem Terminal `tirnanog secrets unlock` und `tirnanog source key <quelle>` aufrufen und tippen oder
   einfügen. Erwartet: die Frage steht da, von der Eingabe ist nichts zu sehen, Rücktaste löscht, Esc bricht
   ab. Die verdeckte Eingabe am wirklichen Terminal hat kein Test geprüft (Schritt 5 prüft sie mit einer
   Attrappe und die Standardeingabe am Probedienst).
8. Die Dialoge „Quelle bearbeiten", „Passwort für den Schlüsselspeicher" und „Aufschließen" nur mit der
   Tastatur bedienen (Tab, Eingabe, Esc) und, wenn zur Hand, mit einem Vorleseprogramm. Erwartet: die
   Reihenfolge folgt den Feldern von oben nach unten, Eingabe drückt den hervorgehobenen Knopf, Esc bricht
   ab, und von einem verdeckten Feld wird nur der Name gelesen. Schritt 6 hat das nur über UI Automation
   geprüft, nicht mit wirklichen Tasten.
9. In „Quellen" „Passwort ändern …" mit dem bisherigen und einem neuen Passwort durchführen, dann
   zuschließen und mit dem neuen aufschließen. Erwartet: das alte Passwort öffnet nicht mehr, die Schlüssel
   sind noch da. Am Fenster hat Schritt 6 nur den Dialog gezeigt; das Ändern selbst prüfen die Tests am
   Dienst.
