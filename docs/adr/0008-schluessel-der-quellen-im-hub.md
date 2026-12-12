# ADR 0008 – Schlüssel der Quellen im Hub, hinter einem Passwort

## Status

Angenommen · 2026-12-12

## Kontext

Bis hierher galt ohne Ausnahme für eigene Daten: der Hub speichert keine Zugangsdaten (Vertrag 0001,
„Geheimnisse"; Vertrag 0004, „Keine Zugangsdaten in Profilen oder Quellen"). Für Quellen im Netz kennt er
deshalb nur den Namen einer Umgebungsvariable (Vertrag 0008, Regel 23): der Nutzer setzt sie im System und
startet den Dienst neu, damit der sie sieht.

Der Nutzer will Schlüssel im Hub eintragen. Der Hub soll die eine Stelle sein, an der alles rund um die
Coding-Agenten geregelt wird, und er soll später auch unter Linux und macOS laufen und entfernte Rechner
bedienen. Systemvariablen von Hand passen dazu nicht.

## Anforderungen

- Der Schlüssel wird einmal im Hub eingetragen und kommt ohne Neustart des Dienstes zur Sitzung.
- Der Speicher arbeitet unter Windows, Linux und macOS gleich.
- Der Abo-Schutz bleibt: eine Sitzung ohne Quelle bekommt keinen Schlüssel.
- Der Hub ruft weiterhin keinen Anbieter und kein Modell auf.
- Ein Schlüssel verlässt den Hub nur in die Umgebung der Sitzung, die ihn braucht.

## Optionen

1. **Bei der Regel bleiben** – nur Namen von Variablen. Nichts zu schützen; dafür bleibt der Umweg über die
   Systemeinstellungen und der Neustart des Dienstes, je Rechner einzeln.
2. **Das Schloss des Systems** – Datenschutz von Windows, Schlüsselbund, Schlüsselring. Fragt nie nach
   einem Passwort; dafür je System eine eigene Anbindung, auf einem Server ohne Anmeldung am Bildschirm gar
   keine, und kein Schutz vor Programmen unter derselben Anmeldung.
3. **Ein eigener Speicher mit Passwort** – überall dieselben Verfahren der Laufzeit. Schützt auch vor
   Programmen unter derselben Anmeldung, solange er zu ist; dafür schließt der Nutzer nach jedem Start des
   Dienstes auf, und ein vergessenes Passwort lässt sich nicht zurückholen.
4. **Eine Schlüsseldatei mit Dateirechten** – fragt nie und startet unbeaufsichtigt; schützt aber nur so
   weit wie die Dateirechte.

## Entscheidung

Gewählt wird Option 3, weil sie als einzige auf jedem System gleich arbeitet und den Schlüssel auch dann
schützt, wenn jemand den Datenordner oder die Platte hat. Die Einzelheiten stehen in Vertrag 0009.

- Die Ausnahme vom Grundsatz ist eng: gespeichert wird nur der Schlüssel einer Quelle, den der Nutzer
  selbst einträgt. Profile bekommen weiterhin keine Zugangsdaten, und die Anmeldung einer CLI fasst der
  Hub weiterhin nicht an.
- Schreiben ja, lesen nein: keine Methode, kein Befehl und keine Ansicht gibt einen Schlüssel zurück.
- Der Weg über die Umgebungsvariable bleibt als zweiter Weg. Wer den Speicher nicht aufschließen will oder
  kann – etwa auf einem Server, der unbeaufsichtigt startet –, behält ihn.
- Eigene Kryptografie baut der Hub nicht: AES-256-GCM und PBKDF2 kommen aus der Laufzeit.

## Konsequenzen

- Positiv: ein Ort für Schlüssel, ohne Systemeinstellungen und ohne Neustart des Dienstes.
- Positiv: derselbe Speicher auf jedem System; der Datenordner lässt sich mitnehmen.
- Positiv: zu ist zu – auch ein Programm unter der Anmeldung des Nutzers kommt dann nicht an die Schlüssel.
- Negativ: nach jedem Start des Dienstes ist einmal aufzuschließen; bis dahin starten Profile an
  geschützten Quellen nicht.
- Negativ: ein vergessenes Passwort heißt, alle Schlüssel neu einzutragen.
- Negativ: der Hub hält jetzt Geheimnisse. Ein Fehler, der einen Wert in ein Protokoll, eine Antwort oder
  eine Datei schreibt, wäre ein Sicherheitsfehler; die Tests in Vertrag 0009 suchen gezielt danach.
- Negativ: ist der Speicher offen, kann die CLI einer gebundenen Sitzung den Schlüssel lesen, und ein
  Programm unter derselben Anmeldung auch. Das war bei der Umgebungsvariable schon so.
- Die Verträge 0001, 0004 und 0008 bekommen an den betroffenen Stellen einen Verweis auf Vertrag 0009.
