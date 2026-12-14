# Vertrag 0009 – Schlüsselspeicher: die Schlüssel der Quellen im Hub

Status: **Angenommen** · 2026-12-12 · V1: b), überall ein Passwort · V2 bis V6: jeweils a) ·
Entscheidung: `docs/adr/0008-schluessel-der-quellen-im-hub.md` · Bau: `docs/plans/0004-schluesselspeicher.md` ·
offen: die Nachträge N1 bis N6 aus dem Bau von Schritt 2, N7 bis N11 aus dem Bau von Schritt 3, N12 bis
N15 aus dem Bau von Schritt 4, N16 bis N19 aus dem Bau von Schritt 5, N20 bis N27 aus dem Bau von
Schritt 6, N28 aus dem Review vor dem ersten Push und N29 aus Plan 0006, Schritt 4 – mit N29 f aus
Schritt 15 und N29 g aus Schritt 41 – (zur Abnahme, unten)

## Zweck

Eine Quelle im Netz (Vertrag 0008, Teil C) braucht einen Schlüssel. Heute setzt der Nutzer ihn als
Umgebungsvariable des Systems, nennt dem Hub nur ihren Namen und startet den Dienst neu, damit der sie
sieht (Vertrag 0008, Regel 23). Der Nutzer will das im Hub erledigen: den Schlüssel einmal eintragen, und
der Hub gibt ihn den Sitzungen, die ihn brauchen.

Dieser Vertrag legt fest, wo der Schlüssel liegt, wer ihn schreibt, wer ihn liest und wohin er nie gelangt.
Aufrufer sind Oberfläche und Befehlszeile; gelesen wird nur vom Dienst.

**Vorgabe des Nutzers:** der Speicher hängt an keinem Betriebssystem. Er arbeitet unter Windows, Linux und
macOS gleich.

**Nicht Teil dieses Vertrags:** die Anmeldung der CLIs selbst (sie bleibt in der CLI, der Hub liest keine
Anmeldedatei), Zertifikate für entfernte Rechner und Sitzungen zwischen CLIs (eigene Verträge).

## Was sich an abgenommenen Regeln ändert

| Wo | Heute | Mit diesem Vertrag |
|---|---|---|
| Vertrag 0001, „Geheimnisse" | „der Hub speichert keine Zugangsdaten" | Ausnahme: den Schlüssel einer Quelle, den der Nutzer selbst einträgt, verschlüsselt nach Regel 1 |
| Vertrag 0004, „Keine Zugangsdaten in Profilen oder Quellen" | gilt für beide | gilt weiter für Profile; eine Quelle der Art `compatible` kann einen gespeicherten Schlüssel haben |
| Vertrag 0008, Regel 23 und V7 | der Hub kennt nur den Namen einer Variable | die Variable bleibt als zweiter Weg (V3); ein gespeicherter Schlüssel geht vor |

**Unverändert:** der Abo-Schutz (Vertrag 0004, Regel 21; Vertrag 0008, Regel 5) – eine Sitzung ohne Quelle
bekommt keinen Schlüssel, und die Schlüsselvariablen fallen aus ihrer Umgebung. Der Hub ruft weiterhin
keinen Anbieter und kein Modell auf; er benutzt den Schlüssel selbst nie.

## Regeln

1. **Ablage** (V1 b).
   - **Der Speicher.** Die Schlüssel liegen verschlüsselt im Datenordner des Hubs, in der Ablage des
     Dienstes (Tabelle `source_keys`: Kennung der Quelle, verschlüsselter Wert, Zeitpunkt). Verschlüsselt
     wird mit AES-256-GCM unter einem zufälligen Hauptschlüssel, den der Dienst beim Anlegen des Speichers
     erzeugt. Die Kennung der Quelle geht als Zusatzwert in die Verschlüsselung ein: ein Wert, der unter
     Quelle A abgelegt ist, lässt sich unter Quelle B nicht lesen, und ein veränderter Wert gar nicht.
   - **Das Schloss.** Der Hauptschlüssel liegt nie offen in der Ablage, sondern verpackt unter einem
     Passwort, das nur der Nutzer kennt: daraus entsteht ein Schlüssel über PBKDF2 mit HMAC-SHA-256,
     mindestens 600 000 Runden und einem zufälligen Salz je Speicher. Das Passwort selbst speichert der Hub
     nicht, auch nicht verkürzt.
   - **Auf jedem System gleich.** Der Hub benutzt dafür nur die Verfahren der Laufzeit, nichts vom
     Betriebssystem: kein Datenschutz von Windows, kein Schlüsselbund, kein Schlüsselring. Eigene
     Kryptografie hat er nicht.
2. **Auf und zu.** Nach jedem Start des Dienstes ist der Speicher zu. Der Nutzer schließt ihn mit dem
   Passwort auf; dann bleibt er offen, bis der Dienst endet oder der Nutzer ihn zuschließt. Von selbst
   schließt er sich nicht.
3. **Schreiben ja, lesen nein.** Es gibt eine Methode, die einen Schlüssel setzt, und eine, die ihn löscht.
   Keine Methode, kein Befehl und keine Ansicht gibt ihn zurück – auch nicht teilweise, auch nicht seine
   Länge.
4. **Wer liest.** Nur der Dienst, nur beim Start einer Sitzung, nur den Schlüssel der Quelle, an die das
   Profil dieser Sitzung gebunden ist.
5. **Wo der Wert steht.** In der Ablage (verschlüsselt), im Speicher des Dienstes während des Starts und in
   der Umgebung des gestarteten Prozesses. Sonst nirgends: nicht in einer anderen Tabelle, in keinem
   Protokoll, keiner Mitteilung, keiner Antwort mit `--json`, keiner Aufzeichnung, keiner Startdatei, auf
   keiner Befehlszeile, in keinem Plan und in keiner Fehlermeldung. Für das Passwort gilt dasselbe, und es
   steht auch in keiner Ablage.
6. **Vorrang** (V3). Hat die Quelle einen gespeicherten Schlüssel, gilt er. Sonst gilt, wenn genannt, die
   Variable aus Regel 23 wie bisher. Sonst hat die Quelle keinen Schlüssel.
7. **Start einer Sitzung** (ersetzt für gespeicherte Schlüssel den Text von Regel 23):
   - Braucht die CLI den Wert unter eigenem Namen (Claude Code: `ANTHROPIC_AUTH_TOKEN`; beschriebene CLIs:
     wo `{key}` steht), entschlüsselt der Dienst und setzt diese Variable für genau diese Sitzung.
   - Nimmt die CLI den **Namen** einer Variable (Codex: `env_key`; OpenCode: `{env:…}`), nennt der Adapter
     ihr den festen Namen `TIRNANOG_SOURCE_KEY` (V4), und der Dienst setzt diese Variable für genau diese
     Sitzung auf den Wert.
   - `TIRNANOG_SOURCE_KEY` fällt aus jeder Sitzung, die nicht so gebunden ist, auch wenn der Nutzer sie
     selbst gesetzt hätte.
   - Ist der Speicher zu oder der Wert nicht lesbar, ist das Profil nicht startbar, mit Grund (Regel 10).
8. **Was die Sitzung damit sieht.** Der Schlüssel steht in der Umgebung der CLI und erbt sich an alles, was
   sie startet: Shell-Befehle, Werkzeuge, Hooks. Das ist bei der Variable aus Regel 23 heute genauso. Die
   Oberfläche sagt es am Feld (Text unten).
9. **Löschen.** `source.remove` löscht den Schlüssel der Quelle mit; das geht auch bei geschlossenem
   Speicher. Ein Export des Speichers existiert nicht.
10. **Zu, vergessen, beschädigt.**
    - *Zu:* Quellen mit gespeichertem Schlüssel sagen „Schlüsselspeicher ist zu", ihre Profile sind nicht
      startbar, mit diesem Grund. Einen Schlüssel speichern geht erst nach dem Aufschließen. Alles andere
      im Hub läuft, auch Abo-Profile und Quellen ohne Schlüssel.
    - *Passwort vergessen:* einen Weg zurück gibt es nicht; der Hub kennt kein Passwort und hat keinen
      zweiten Schlüssel. `secrets.reset` leert den Speicher, die Schlüssel trägt der Nutzer neu ein. Sonst
      geht nichts verloren.
    - *Beschädigt:* ein einzelner Wert, der sich nicht lesen lässt, zeigt an seiner Quelle „Schlüssel nicht
      lesbar – neu eintragen"; die anderen bleiben.
11. **Der Datenordner wandert mit.** Auf einen anderen Rechner oder ein anderes System kopiert, ist der
    Speicher dort mit demselben Passwort lesbar.

## Schnittstelle

### Typen

`ModelSource` (Vertrag 0008) bekommt drei Felder; `keyVariable` bleibt.

```jsonc
{
  "key": "store",                        // store | variable | none – woher der Schlüssel beim Start käme
  "keySetAt": "2026-12-12T11:40:00Z",    // wann er zuletzt gespeichert wurde; sonst null
  "keyProblem": null                     // ein Satz, wenn der Speicher zu oder der Wert nicht lesbar ist; sonst null
}
```

Bei Quellen, die nicht `compatible` sind, ist `key` immer `none`.

Der Stand des Speichers:

```jsonc
{
  "state": "open",           // none (kein Passwort gesetzt) | locked | open
  "keys": 2                  // wie viele Schlüssel gespeichert sind
}
```

### Methoden

| Methode | Parameter | Antwort | Wirkung |
|---|---|---|---|
| `source.setKey` | `{ "sourceId": "…", "key": "…" }` | `ModelSource` | verschlüsselt und speichert; ersetzt einen vorhandenen. Der Speicher muss offen sein |
| `source.clearKey` | `{ "sourceId": "…" }` | `ModelSource` | löscht; geht auch bei geschlossenem Speicher |
| `secrets.status` | – | Stand | liest nur |
| `secrets.setPassword` | `{ "password": "…", "current"?: "…" }` | Stand | ohne Speicher: legt ihn an und lässt ihn offen. Mit Speicher: ändert das Passwort; `current` ist dann Pflicht, auch wenn er offen ist |
| `secrets.unlock` | `{ "password": "…" }` | Stand | schließt auf, bis der Dienst endet oder `secrets.lock` kommt |
| `secrets.lock` | – | Stand | schließt zu; laufende Sitzungen behalten, was sie haben |
| `secrets.reset` | `{ "confirm": true }` | Stand | löscht alle gespeicherten Schlüssel und das Passwort |

- `source.setKey` und `source.clearKey` nur für Quellen der Art `compatible` (Vertrag 0008, N67); sonst
  `-32011` mit `field: "sourceId"`.
- `key`: Leerraum an beiden Enden fällt weg (ein eingefügter Zeilenumbruch); danach 1 bis 4096 Zeichen
  ohne Steuerzeichen, sonst `-32011` mit `field: "key"`. Die Meldung nennt den Wert nicht.
- **Passwort:** mindestens 12 Zeichen, höchstens 256, ohne Steuerzeichen; Leerraum an den Enden zählt mit.
  Ein falsches Passwort ergibt einen Fehler ohne weiteren Hinweis. Nach fünf Fehlversuchen wartet der
  Dienst vor jedem weiteren, erst eine Sekunde, dann je doppelt so lang bis höchstens eine Minute; ein
  richtiges Passwort setzt das zurück.
- `source.setKey` ohne Speicher oder bei geschlossenem Speicher antwortet mit einem Fehler, der sagt, was
  zuerst zu tun ist (Passwort setzen oder aufschließen).
- `source.setKey`, `source.clearKey` und `source.remove` lösen `source.changed` aus; jede Änderung am Stand
  des Speichers löst `secrets.changed` aus, und mit ihr `source.changed` für die betroffenen Quellen.
  Mitteilungen tragen weder Schlüssel noch Passwort.
- Die Parameter von `source.setKey`, `secrets.setPassword` und `secrets.unlock` schreibt der Dienst in kein
  Protokoll.

Der Steuerkanal ist wie bisher nur für den angemeldeten Benutzer zu öffnen (`CurrentUserOnly`); über ein
Netz gehen Schlüssel und Passwort in diesem Vertrag nie.

### Befehlszeile

```text
tirnanog source key <quelle>            fragt im Terminal nach dem Schlüssel, ohne ihn anzuzeigen
tirnanog source key <quelle> --clear    löscht ihn
tirnanog secrets                        zeigt den Stand und die Zahl der Schlüssel
tirnanog secrets password               setzt das Passwort oder ändert es (fragt dann erst nach dem alten)
tirnanog secrets unlock                 fragt nach dem Passwort und schließt auf
tirnanog secrets lock                   schließt zu
tirnanog secrets reset                  leert den Speicher nach Rückfrage
```

- Schlüssel und Passwort fragt der Befehl immer im Terminal ab, ohne sie anzuzeigen; ein neues Passwort
  zweimal. Als Argument werden sie mit Exit 2 abgewiesen: sie stünden im Verlauf der Shell.
- Ohne Terminal liest der Befehl eine Zeile von der Standardeingabe, etwa aus der Zwischenablage:
  `Get-Clipboard | tirnanog source key mammouth`.
- Ist der Speicher zu, fragt `tirnanog source key` zuerst nach dem Passwort und schließt auf.
- `tirnanog source ls` bekommt die Spalte `SCHLÜSSEL`: `gespeichert`, `Variable <NAME>`, `Speicher zu`,
  `nicht lesbar`, `fehlt` (die Variable ist genannt, aber nicht gesetzt) oder `-`.

### Oberfläche

Im Dialog einer Quelle der Art „Kompatibel" ersetzt ein Feld **„Schlüssel"** das heutige Feld für den Namen
der Variable:

- ein verdecktes Eingabefeld; einen Knopf zum Anzeigen gibt es nicht (V5);
- darunter der Stand: „gespeichert am 12.12.2026", „aus der Variable MAMMOUTH_API_KEY", „Speicher ist zu",
  „nicht lesbar – neu eintragen" oder „kein Schlüssel";
- der Satz „Der Schlüssel liegt verschlüsselt im Datenordner. Eine Sitzung über diese Quelle bekommt ihn;
  die CLI und was sie startet, können ihn lesen.";
- „Schlüssel entfernen", wenn einer gespeichert ist;
- eingeklappt „Stattdessen aus einer Umgebungsvariable" mit dem bisherigen Feld (V3).

Das Feld wird beim Öffnen des Dialogs nie vorbelegt. Die Karte der Quelle in „Quellen" zeigt denselben
Stand in einer Zeile.

Der Speicher an der Oberfläche:

- **Erstes Mal:** wer einen Schlüssel speichern will und noch kein Passwort hat, bekommt den Dialog
  „Passwort für den Schlüsselspeicher" – zwei verdeckte Felder und der Satz „Dieses Passwort kann niemand
  zurückholen. Ist es weg, trägst du die Schlüssel neu ein."
- **Zu:** über der Liste in „Quellen" steht „Der Schlüsselspeicher ist zu" mit „Aufschließen …". Derselbe
  Dialog erscheint, wenn man ein Profil startet, das am geschlossenen Speicher hängt; nach dem
  Aufschließen startet es.
- **Offen:** in „Quellen" eine Zeile „Schlüsselspeicher offen" mit „Zuschließen" und „Passwort ändern …".

Aufbau und Farben wie die übrigen Dialoge (Richtung A, Farben nur in `Theme.xaml`).

## Was der Speicher schützt und was nicht

| Gegen | Geschützt? |
|---|---|
| andere Benutzer dieses Rechners | ja |
| eine gestohlene Platte, eine Sicherung oder Kopie des Datenordners | ja, solange das Passwort nicht bekannt und nicht zu erraten ist |
| eine CLI in einem Abo-Profil oder an einer anderen Quelle | ja – sie bekommt den Schlüssel nicht |
| Protokolle, Bildschirmfotos, die Oberfläche | ja – Schlüssel und Passwort werden nie angezeigt oder geschrieben |
| ein Programm unter deiner Anmeldung, solange der Speicher zu ist | ja |
| ein Programm unter deiner Anmeldung, wenn der Speicher offen ist | **nein** – es kann den Speicher des Dienstes oder die Umgebung einer laufenden Sitzung lesen |
| die CLI einer gebundenen Sitzung und was sie startet | **nein** – sie braucht ihn und kann ihn lesen (Regel 8) |
| ein Programm, das deine Tasten mitliest | **nein** – es sieht das Passwort bei der Eingabe |

Der Preis: nach jedem Start des Dienstes – Neustart des Rechners, neue Fassung, Absturz – schließt du
einmal auf. Auf einem Server, der unbeaufsichtigt neu startet, starten Profile an geschützten Quellen erst
danach.

## Fehler und Grenzen

- **Ein Schlüssel je Quelle**, höchstens 4096 Zeichen. Mehrere Schlüssel, Ablaufdaten und ein Wechsel nach
  Plan gibt es nicht; ein neuer Wert ersetzt den alten.
- **Ein Speicher, ein Passwort** je Datenordner.
- **Werte im Speicher des Dienstes.** Solange der Speicher offen ist, hält der Dienst den Hauptschlüssel;
  ein Schlüssel steht dort als Text, solange ein Start läuft, das Passwort, solange es geprüft wird. Ein
  gezieltes Überschreiben kann die Laufzeit nicht zusagen; der Dienst hält nichts länger als nötig.
- **Systeme ohne die Verfahren.** Fehlt dem System AES-GCM (unter Linux: eine zu alte oder fehlende
  OpenSSL-Bibliothek), gibt es dort keinen Speicher; die Methoden antworten mit dem Grund, und die Variable
  aus Regel 23 bleibt der Weg.
- **Tests und Probedienste** schreiben nie in den wirklichen Datenordner (verlegt über `TIRNANOG_DATA`).
  Testwerte sind erfunden und sehen nicht wie ein Schlüssel eines Anbieters aus. Einen wirklichen Schlüssel
  und das wirkliche Passwort gibt nur der Nutzer ein, nie Claude.
- **Was der Hub weiterhin nicht tut:** die Anmeldung einer CLI speichern oder lesen, einen Schlüssel prüfen
  (dafür müsste er den Anbieter fragen), Schlüssel zwischen Rechnern abgleichen.

## Module

| Modul | Was dazukommt |
|---|---|
| `TirNaNog.Core` | Form von Schlüssel und Passwort, Herkunft (`store`, `variable`, `none`), Stand des Speichers, die Wartezeit nach Fehlversuchen, der feste Name aus Regel 7 – ohne Ein- und Ausgabe |
| `TirNaNog.Dienst` | der Speicher (AES-GCM und PBKDF2 der Laufzeit, verträglich mit Native AOT, auf allen Systemen gleich), `source.setKey`, `source.clearKey`, die Methoden `secrets.*`, das Lesen beim Start |
| `TirNaNog.Adapters` | Codex und OpenCode nennen bei einem gespeicherten Schlüssel den festen Namen; den Wert sieht weiterhin kein Adapter (Vertrag 0008, N62) |
| `TirNaNog.Protocol` | die Methoden, die drei Felder der Quelle und der Stand des Speichers |
| `TirNaNog` | `source key`, die Spalte in `source ls`, `secrets` |
| `TirNaNog.App` | das Feld im Dialog, der Stand auf der Karte, die Dialoge für Passwort und Aufschließen |

## Wie geprüft wird

Alles außer dem Fenster läuft auch in der CI unter Linux.

- Regeln ohne Ein- und Ausgabe: Form von Schlüssel und Passwort, Vorrang, Herkunft, Wartezeit.
- Speicher: hin und zurück; ein Wert der Quelle A lässt sich unter B nicht lesen; ein veränderter Wert
  ergibt „nicht lesbar"; falsches Passwort; Wartezeit nach Fehlversuchen (mit gestellter Uhr); Passwort
  ändern; Leeren; ein Datenordner, der kopiert wurde, öffnet sich mit demselben Passwort.
- Zu ist zu: nach dem Start des Dienstes ist kein Profil an einer geschützten Quelle startbar, nach
  `secrets.unlock` sind es alle; Abo-Profile starten immer.
- Am ganzen Dienst mit erfundenen Werten: Schlüssel und Passwort stehen in keiner Antwort, keiner
  Mitteilung, keiner Datei des Datenordners im Klartext und in keinem Protokoll; eine Sitzung an der Quelle
  hat den Schlüssel in der Umgebung, eine Sitzung ohne Quelle und eine an einer anderen Quelle nicht;
  `source.remove` löscht ihn.
- Befehlszeile: Schlüssel und Passwort als Argument werden abgewiesen; von der Standardeingabe werden sie
  genommen.
- Fenster gegen einen Probedienst: die Felder sind nach dem Speichern leer, der Stand stimmt, ein Profil am
  geschlossenen Speicher fragt nach dem Passwort und startet danach.
- **Nur der Nutzer kann prüfen:** eine wirkliche Sitzung über Mammouth oder Open WebUI mit gespeichertem
  Schlüssel (das ist Schritt 15 aus Plan 0003, dann ohne Umgebungsvariable).

## Nachträge aus dem Bau von Schritt 2 (der Speicher in der Ablage) – N1 bis N6, zur Abnahme

- **N1 Die Wartezeit weist ab, sie verzögert nicht.** Kommt ein Versuch vor Ablauf der Wartezeit, lehnt der
  Dienst ihn sofort ab und nennt, in wie vielen Sekunden der nächste geht – auch wenn das Passwort stimmt.
  Geprüft wird das Passwort dabei nicht. Eine Antwort, die bis zu einer Minute ausbleibt, hielte die
  Verbindung des Aufrufers fest.
- **N2 Was als Fehlversuch zählt.** Ein falsches Passwort bei `secrets.unlock` und ein falsches bisheriges
  bei `secrets.setPassword`. Der Zähler steht nur im Speicher des Dienstes: ein Neustart setzt ihn zurück.
- **N3 Die Ablage.** Neben `source_keys` steht die Tabelle `secret_vault` mit einer Zeile: Fassung der Form,
  Salz, Rundenzahl und der verpackte Hauptschlüssel. Die Rundenzahl steht dort, damit sie später steigen
  kann; ein neu gesetztes Passwort bekommt immer die aktuelle (600 000). Jeder Wert trägt eine eigene
  zufällige Nonce.
- **N4 Ein beschädigter Speicher sagt das.** Passt die Zeile in `secret_vault` nicht zur Form, meldet der
  Dienst „beschädigt" statt „Passwort stimmt nicht"; der Ausweg ist `secrets.reset`.
- **N5 Ein neuer Speicher beginnt leer.** Legt `secrets.setPassword` einen Speicher an, löscht es Reste in
  `source_keys`: ohne den alten Hauptschlüssel wären sie nie mehr lesbar.
- **N6 Das Passwort gilt, wie es getippt ist.** Der Dienst gleicht Zeichenformen nicht an. Wer den
  Datenordner auf ein anderes System mitnimmt und im Passwort Zeichen wie Umlaute hat, muss sie dort in
  derselben Form eingeben; manche Systeme setzen sie beim Tippen anders zusammen. Buchstaben ohne
  Zusatzzeichen, Ziffern und Satzzeichen sind davon nicht betroffen.

### Nachweis zu Schritt 2

`SecretStoreTests`, 21 Fälle, alle auf jedem System (unter Linux in der CI mit OpenSSL): anlegen, speichern
und lesen; nach einem neuen Start zu, nach dem Aufschließen lesbar; falsches Passwort; Wartezeit nach fünf
Fehlversuchen mit gestellter Uhr; Passwort ändern nur mit dem bisherigen; leeren bei geschlossenem
Speicher; ein Wert, der unter eine andere Quelle geschoben wurde, und ein veränderter Wert sind nicht
lesbar; im Datenordner steht weder der Schlüssel noch das Passwort im Klartext (gesucht als UTF-8 und
UTF-16, mit Gegenprobe an der Kennung der Quelle); ein kopierter Datenordner öffnet sich mit demselben
Passwort. Am Dienst hängt der Speicher noch nicht; das ist Schritt 3.

## Nachträge aus dem Bau von Schritt 3 (die Methoden am Dienst) – N7 bis N11, zur Abnahme

- **N7 Der Fehler des Speichers hat eine eigene Nummer.** Der Vertrag nannte für die Ablehnungen des
  Speichers keine. Sie kommen als `-32019` mit `data.kind`, damit Befehlszeile und Oberfläche ohne den
  Wortlaut entscheiden können, was als Nächstes zu tun ist:

  | `kind` | Wann |
  |---|---|
  | `none` | es gibt noch keinen Speicher: erst ein Passwort setzen |
  | `locked` | der Speicher ist zu: erst aufschließen |
  | `wrongPassword` | das Passwort stimmt nicht (auch das bisherige beim Ändern) |
  | `wait` | nach zu vielen falschen Passwörtern ist der nächste Versuch noch nicht dran (N1) |
  | `invalidPassword` | das neue Passwort hat nicht die verlangte Form |
  | `currentRequired` | zum Ändern fehlt das bisherige Passwort |
  | `unconfirmed` | `secrets.reset` ohne `confirm: true` |
  | `unavailable` | auf diesem System fehlt das Verfahren, oder die Ablage ist beschädigt (N4) |

  Ein Schlüssel in falscher Form und eine Quelle anderer Art bleiben bei `-32011` mit `field`, wie abgenommen.
- **N8 `source.remove` meldet weiter `source.removed`.** Der Vertrag schrieb `source.changed`; eine entfernte
  Quelle hat aber keinen Stand mehr, den man mitteilen könnte. Ging ein gespeicherter Schlüssel mit, kommt
  dazu `secrets.changed` mit der neuen Zahl.
- **N9 Mitgeteilt wird nur, was sich geändert hat.** `secrets.changed` kommt, wenn sich Stand oder Zahl der
  Schlüssel ändern – nicht beim Zuschließen eines schon geschlossenen Speichers, nicht beim Ersetzen eines
  Schlüssels (die Zahl bleibt; dafür kommt `source.changed` mit dem neuen `keySetAt`) und nicht beim Ändern
  des Passworts. `source.clearKey` ohne gespeicherten Schlüssel ändert nichts und teilt nichts mit.
- **N10 Fehlende Parameter nennen nur ihren Namen.** Fehlt `key`, `password` oder ist einer davon kein Text,
  antwortet der Dienst mit `-32602` und dem Namen des Parameters. Der Dienst liest diese drei von Hand aus
  der Anfrage, nicht über den allgemeinen Leser: dessen Fehlermeldungen können Teile der Anfrage zitieren.
- **N11 Was im Protokoll des Dienstes steht.** Dass ein Schlüssel für eine Quelle gespeichert oder gelöscht
  wurde (mit der Kennung der Quelle) und dass der Speicher ein Passwort bekam, auf- oder zugeschlossen oder
  geleert wurde. Nie ein Wert, nie eine Länge, kein abgelehnter Versuch.

### Nachweis zu Schritt 3

`SecretServiceTests`, 16 Fälle über die echte Pipe mit dem echten Client, jeder mit eigenem Datenordner:
ohne Speicher keine gespeicherten Schlüssel, und `source.setKey` sagt, was zuerst zu tun ist; ein Passwort
legt den Speicher an und lässt ihn offen; ein gespeicherter Schlüssel steht an der Quelle (`key: store`,
`keySetAt`) und geht der Variable vor; löschen fällt auf die Variable zurück; zuschließen kennzeichnet genau
die Quellen mit gespeichertem Schlüssel; ein geschlossener Speicher nimmt keinen Schlüssel, lässt aber
löschen; `source.remove` löscht den Schlüssel auch bei geschlossenem Speicher; nach einem neuen Start des
Dienstes ist der Speicher zu, bis das Passwort ihn öffnet; fünf falsche Passwörter kosten eine Wartezeit
(gestellte Uhr); Passwort ändern nur mit dem bisherigen, die Schlüssel bleiben; Passwort und Schlüssel in
falscher Form werden abgelehnt, ohne dass die Meldung sie nennt; nur `compatible` nimmt einen Schlüssel;
leeren nur mit Bestätigung. Ein Fall spricht roh mit dem Dienst, führt alle sieben Methoden samt
Ablehnungen aus und sucht danach drei Passwörter und drei Schlüssel in jeder Antwort, jedem Fehler, jeder
Mitteilung, im Protokoll des Dienstes und in allen Dateien des Datenordners (UTF-8 und UTF-16) – ohne
Treffer, mit Gegenprobe an der Kennung der Quelle an allen vier Orten. Den Start einer Sitzung berührt
dieser Schritt nicht: dass der Schlüssel in die Umgebung der CLI kommt, ist Schritt 4.

## Nachträge aus dem Bau von Schritt 4 (der Start einer Sitzung) – N12 bis N15, zur Abnahme

- **N12 Wie der feste Name zur CLI kommt.** Liegt der Schlüssel im Speicher, nennt der Dienst dem Adapter
  an der Stelle, an der sonst die Variable des Nutzers steht, den Namen `TIRNANOG_SOURCE_KEY`. Die Adapter
  bleiben damit, wie sie sind: sie kennen nur einen Namen, nie einen Wert. Codex und OpenCode sagen in
  ihrer Bindung zusätzlich, dass die CLI die Variable selbst liest; nur dann setzt der Dienst
  `TIRNANOG_SOURCE_KEY` in der Sitzung. Bei Claude Code und beschriebenen CLIs steht der Wert nur unter
  deren eigenem Namen. Die Variable des Nutzers bekommt die CLI bei gespeichertem Schlüssel nicht mehr
  genannt, und sie muss dann auch nicht gesetzt sein.
- **N13 Zweite Sicherung beim Start.** Ob ein Profil startbar ist, rechnet der Dienst aus dem Stand der
  Quelle. Unmittelbar vor dem Start liest er den Speicher noch einmal: ist er inzwischen zu oder der Wert
  nicht lesbar, startet nichts, mit diesem Grund. Wurde der Schlüssel in dem Augenblick gespeichert oder
  gelöscht, startet ebenfalls nichts („Der Schlüssel der Quelle hat sich gerade geändert. Starte noch
  einmal."), statt die CLI auf die falsche Variable zeigen zu lassen.
- **N14 Die Gründe am Profil nennen die Quelle.** „Der Schlüsselspeicher ist zu. Schließe ihn auf: dort
  liegt der Schlüssel der Quelle *Name*." und „Der gespeicherte Schlüssel der Quelle *Name* ist nicht
  lesbar; trage ihn neu ein." Ändert sich der Stand des Speichers, kommt für die betroffenen Profile
  `profile.changed`.
- **N15 `TIRNANOG_SOURCE_KEY` fällt auch aus Verwaltungssitzungen** (Installieren, Aktualisieren und
  Entfernen einer CLI, Vertrag 0008, Teil B). Anders als bei den Schlüsselvariablen des Abo-Schutzes
  schreibt der Hub dazu keinen Hinweis in die Sitzung.

### Nachweis zu Schritt 4

`SecretLaunchTests`, 9 Fälle am ganzen Dienst mit Attrappen statt Programmen (gestartet wird nichts):
Claude Code bekommt den gespeicherten Schlüssel als `ANTHROPIC_AUTH_TOKEN` und nirgends sonst, und er steht
danach in keiner Antwort, keiner Mitteilung und keiner Datei des Datenordners; der gespeicherte Schlüssel
gilt vor der Variable, nach dem Löschen gilt wieder die Variable; Codex und OpenCode bekommen den Namen
`TIRNANOG_SOURCE_KEY` genannt und den Wert in genau dieser Variable; eine erfundene beschriebene CLI
bekommt ihn, wo `{key}` steht; aus einer Sitzung ohne Quelle, an einer Quelle ohne Schlüssel und an einer
mit der Variable des Nutzers fällt `TIRNANOG_SOURCE_KEY` heraus, auch wenn sie gesetzt war; am
geschlossenen Speicher ist das Profil nicht startbar, mit Grund, ein Profil ohne Quelle startet weiter, und
nach dem Aufschließen startet es wieder; ein nicht lesbarer Wert hält den Start an, bis der Schlüssel neu
eingetragen ist; nur Codex und OpenCode melden, dass die CLI die Variable selbst liest. Der vorhandene Test
zur Verwaltungssitzung erwartet `TIRNANOG_SOURCE_KEY` jetzt unter den gestrichenen Variablen. Mit einer
wirklichen CLI und einem wirklichen Schlüssel ist nichts davon gelaufen; das bleibt beim Nutzer (Prüfliste
in Plan 0004).

## Nachträge aus dem Bau von Schritt 5 (die Befehlszeile) – N16 bis N19, zur Abnahme

- **N16 `keyProblem` sagt auch, wenn die Variable fehlt.** Nennt eine Quelle eine Variable, die beim Start
  des Dienstes nicht gesetzt war, steht dort „Die Variable *NAME* ist nicht gesetzt." Nur so kann
  `source ls` `fehlt` zeigen: maßgeblich ist die Umgebung des Dienstes, nicht die der Befehlszeile. Den
  Wert der Variable liest dabei niemand aus; geprüft wird nur, ob sie gesetzt ist.
- **N17 Ohne Terminal: je Frage eine Zeile, in der Reihenfolge der Fragen.** `secrets password` liest beim
  Anlegen eine Zeile (das neue Passwort, ohne Wiederholung), beim Ändern zwei (erst das bisherige, dann das
  neue). `source key` liest genau eine Zeile, den Schlüssel; was danach kommt, bleibt liegen. Ist der
  Speicher zu, schließt `source key` ohne Terminal **nicht** auf – die eine Zeile wäre sonst das Passwort –,
  sondern nennt `tirnanog secrets unlock`.
- **N18 `source key` prüft, bevor es fragt.** Gibt es keinen Speicher, die Quelle nicht oder ist sie nicht
  von der Art `compatible`, sagt der Befehl das und fragt nach nichts. Einen Speicher legt er nicht selbst
  an; er nennt `tirnanog secrets password`.
- **N19 Kleinigkeiten an `secrets`.** `secrets reset` kennt `--yes` und leert dann ohne Rückfrage; ohne
  Terminal und mit `--json` ist `--yes` Pflicht (wie bei `mcp apply`). `secrets unlock` an einem offenen
  Speicher fragt nicht. Am Terminal bricht Esc die Eingabe ab; die Fragen gehen auf die Fehlerausgabe,
  damit die Standardausgabe sauber bleibt. `source key <quelle> --clear` nennt die Variable, die danach
  wieder gilt.

### Nachweis zu Schritt 5

`SecretsCommandTests`, 27 Fälle, der Dienst mit Attrappen, das Terminal eine Attrappe, die Fragen festhält:
Schlüssel und Passwort als Argument enden mit Exit 2 und stehen nicht in der Meldung; `secrets` zeigt den
Stand und den nächsten Befehl; ein neues Passwort wird am Terminal zweimal gefragt, zwei verschiedene
Eingaben und ein zu kurzes ändern nichts; ohne Terminal kommt das Passwort als Zeile, beim Ändern erst das
alte; `secrets unlock` mit falschem und richtigem Passwort; `secrets reset` nur nach einem Ja oder mit
`--yes`; `source key` am Terminal, am geschlossenen Speicher (fragt erst das Passwort), ohne Terminal (eine
Zeile – und die gestartete Sitzung hat genau diesen Wert) und mit `--clear`; `source ls` zeigt
`gespeichert`, `Speicher zu`, `nicht lesbar`, `Variable <NAME>`, `fehlt` und `-`. Kein Fall findet ein
Passwort oder einen Schlüssel in der Ausgabe.

Am Probedienst (eigener Datenordner, eigene Pipe, erfundene Werte über die Standardeingabe, Dienst danach
beendet): `secrets`, `secrets password`, `source key`, `secrets lock`, `secrets unlock` mit falschem und
richtigem Passwort, `source key --clear`, `secrets reset` mit und ohne `--yes` liefen wie beschrieben;
`source ls` zeigte nacheinander `-`, `gespeichert` und `Speicher zu`; Schlüssel und Passwort als Argument
endeten mit Exit 2. Passwort, falsches Passwort und Schlüssel standen in keiner Datei des Datenordners
(je 0 Treffer), die Kennung der Quelle als Gegenprobe in zweien. Das war die Fassung aus dem Bauordner,
nicht die AOT-Fassung aus `dist\` (Schritt 7). Die verdeckte Eingabe an einem wirklichen Terminal hat
niemand geprüft; sie steht in der Prüfliste des Plans.

## Nachträge aus dem Bau von Schritt 6 (die Oberfläche) – N20 bis N27, zur Abnahme

- **N20 Der Stand nennt auch die fehlende Variable.** Zu den fünf Ständen kommt „aus der Variable *NAME* –
  sie ist nicht gesetzt" (aus N16). Der Stand heißt im Dialog der Quelle und auf ihrer Karte („Verbindung",
  Zeile „Schlüssel") gleich.
- **N21 „Schlüssel entfernen" gilt erst mit „Übernehmen".** Bis dahin steht am Feld „wird beim Übernehmen
  entfernt", und der Knopf heißt „Doch behalten". Ein neu eingegebener Schlüssel geht vor. Am Feld steht
  auch sonst, was der Dialog gleich tut: „der eingegebene wird gespeichert" oder „der eingegebene ersetzt
  den gespeicherten". Liegt schon ein Schlüssel im Speicher, sagt die Beschriftung des Feldes, dass ein
  leeres Feld ihn lässt, wie er ist.
- **N22 Erst der Speicher, dann die Quelle, dann der Schlüssel.** Soll der Dialog einen Schlüssel speichern,
  fragt er zuerst nach dem Passwort (anlegen oder aufschließen). Bricht der Nutzer dort ab, ist nichts
  geändert, und der Dialog der Quelle bleibt offen mit dem Satz „Ohne offenen Schlüsselspeicher lässt sich
  der Schlüssel nicht speichern. Es wurde nichts geändert." Lehnt der Dienst erst den Schlüssel ab, steht
  die neue Quelle schon; der nächste Versuch ändert sie, statt sie ein zweites Mal einzutragen.
- **N23 Der Weg über die Variable ist aufgeklappt, wenn er gerade gilt.** Sonst ist er eingeklappt, wie
  der Vertrag sagt. Unter dem Feld steht „Ein gespeicherter Schlüssel geht vor."
- **N24 Ein Profil am geschlossenen Speicher gilt in der Oberfläche als startbar.** Sie erkennt es daran,
  dass sein Grund mit „Der Schlüsselspeicher ist zu." beginnt (`SecretRules.WaitsForUnlock`); ein neues
  Feld im Protokoll gibt es dafür nicht. In der Liste steht „Schlüsselspeicher zu: Passwort beim Start"
  statt „nicht startbar", „Neue Sitzung" bleibt bedienbar, und nach „Starten" im Dialog „Neue Sitzung"
  kommt der Dialog „Aufschließen", der das Profil nennt. Ein Abbruch dort startet nichts. Ein nicht
  lesbarer Schlüssel bleibt „nicht startbar".
- **N25 Die Zeile über der Liste.** Ohne Speicher gibt es sie nicht. Zu steht sie in der Farbe der
  Rückfragen und nennt die Zahl der Schlüssel; offen sagt sie, wie lange das so bleibt. „Leeren" bietet die
  Oberfläche nicht an: der Dialog „Aufschließen" nennt dafür `tirnanog secrets reset`.
- **N26 Die Dialoge für das Passwort.** „Passwort ändern …" fragt das bisherige und das neue zweimal. Ein
  Dialog mahnt erst, wenn auch die Wiederholung dasteht; lehnt der Dienst ab, bleibt er offen und zeigt
  dessen Grund. Die Rückfrage vor dem Entfernen einer Quelle sagt, dass ihr gespeicherter Schlüssel mit
  gelöscht wird.
- **N27 Zwei neue Stile im Theme, keine neue Farbe:** das verdeckte Feld (gebaut wie das Textfeld) und der
  eingeklappte Abschnitt.

### Nachweis zu Schritt 6

`SecretBoardTests`, 15 Fälle, für die Texte und Regeln der Ansicht: die Stände am Feld, was der Dialog
gleich tut, die Zeile über der Liste, ein Profil am geschlossenen Speicher (startbar, „nicht lesbar"
nicht), die drei Dialoge für das Passwort. Dazu je eine Prüfung in `SecretRulesTests` und
`SecretLaunchTests`, dass der Grund des Dienstes an der Regel aus N24 erkannt wird.

Am Fenster, in drei Läufen gegen je einen Probedienst mit eigenem Datenordner und eigener Pipe, ohne Maus
und Tastatur des Nutzers (Bild über `PrintWindow`, Handgriffe über UI Automation). Die Quellen der Probe
gibt es nicht (`.example`), Passwort und Schlüssel waren erfunden, und die CLI der Probe war eine
beschriebene „Probe-Shell": PowerShell ohne Profil und ohne Modell. Keine Agent-CLI ist gestartet.

- Dialog der Quelle: Feld leer, Stand „kein Schlüssel", der Weg über die Variable eingeklappt und
  aufklappbar; mit eingegebenem Schlüssel „der eingegebene wird gespeichert".
- Erstes Mal: „Übernehmen" öffnet „Passwort für den Schlüsselspeicher"; zwei verschiedene Eingaben und
  eine zu kurze sperren „Speicher anlegen" mit Grund; danach sind beide Dialoge zu, über der Liste steht
  „Schlüsselspeicher offen", auf der Karte „gespeichert am 12.12.2026".
- Eine neue Quelle mit Schlüssel: Abbruch beim Passwort ließ den Dialog offen, und am Dienst gab es
  weder die Quelle noch einen Speicher (`source ls`, `secrets`); der zweite Versuch legte beides an.
- „Zuschließen": die Zeile „Der Schlüsselspeicher ist zu", auf der Karte „Speicher ist zu"; „Aufschließen …"
  öffnet ihn wieder. Bei 940 Pixel Breite bricht die Zeile um, die Knöpfe bleiben ganz zu sehen.
- Start am geschlossenen Speicher: das Profil steht als „Schlüsselspeicher zu: Passwort beim Start" da;
  nach „Starten" kommt „Aufschließen", ein falsches Passwort lässt den Dialog offen mit „Das Passwort
  stimmt nicht.", das richtige startet die Sitzung (`tirnanog ls`: eine Sitzung mit diesem Profil).
- „Passwort ändern …" zeigt drei verdeckte Felder; „Schlüssel entfernen" merkt vor und löscht mit
  „Übernehmen" (Karte danach „kein Schlüssel").
- Was ein Vorleseprogramm über UI Automation bekommt: jedes verdeckte Feld heißt wie seine Beschriftung,
  und sein Inhalt wird nicht geliefert.
- Nach jedem Lauf, Oberfläche und Dienst beendet: Passwort, zweites, falsches und zu kurzes Passwort und
  der Schlüssel standen in keiner Datei des Datenordners, auch nicht im Ordner des eingebetteten Browsers
  (je 0 Treffer in 192, 183 und 177 Dateien; im zweiten und dritten Lauf lag der Schlüssel dabei im
  Speicher), die Kennung der Quelle als Gegenprobe in zweien.

Nicht geprüft: die Bedienung mit wirklicher Tastatur (Reihenfolge mit Tab, Eingabe, Esc), ein wirkliches
Vorleseprogramm, ein wirklicher Schlüssel an einer wirklichen Quelle, der Neustart des Dienstes am Fenster
und die Fassung aus `dist\` (Schritt 7). Das steht in der Prüfliste des Plans.

### Nachweis zu Schritt 7 (die ausgelieferte Fassung)

Schritt 7 bringt keinen Nachtrag. `scripts\publish.ps1` hat `dist\` am 12.12.2026 aus dem Stand `4c969d3`
neu gebaut: Exit 0, keine Warnung im Bau, `tirnanog.exe` (Native AOT) und `TirNaNog.App.exe` signiert, beide
„Valid"; `tirnanog --version` nennt `0.1.0+4c969d3…`. Davor lief aus `dist\` der Hub des Nutzers; er ist mit
dessen Zustimmung beendet worden (keine Sitzung offen), und dieselbe Fassung war vorher in einem eigenen
Ordner gebaut und geprüft.

Das ausgelieferte `tirnanog.exe` als Dienst und als Befehl, an einem Probedienst mit eigenem Datenordner,
eigener Pipe und eigenem Katalog. Passwörter und Schlüssel waren erfunden und kamen über die
Standardeingabe; die Quelle gibt es nicht (`.example`), und die CLI der Probe war PowerShell ohne Profil und
ohne Modell.

- `secrets` ohne Speicher: „noch nicht angelegt". `secrets password` legt ihn an, `source key mammut`
  speichert, `source ls` zeigt „gespeichert".
- `secrets lock`: „zu, 1 Schlüssel"; `profile ls` nennt das Profil an der Quelle „nein: Der Schlüsselspeicher
  ist zu. …", `new` mit diesem Profil endet mit Exit 1 und demselben Satz.
- `secrets unlock` mit falschem Passwort: Exit 1, „Das Passwort stimmt nicht."; mit dem richtigen: „offen,
  1 Schlüssel"; `secrets --json` gibt `{"state":"open","keys":1}`.
- `secrets password` mit bisherigem und neuem Passwort ändert es; das alte schließt danach nicht mehr auf
  (Exit 1).
- Dienst beendet und neu gestartet: der Speicher ist zu, `source ls` zeigt „Speicher zu"; das neue Passwort
  schließt auf.
- `new --profile probe-an-mammut` startet die Sitzung. Sie hat den Fingerabdruck (SHA-256) ihrer Variable
  mit dem des gespeicherten Schlüssels verglichen und nur das Urteil in eine Datei geschrieben: „gleich",
  dazu die Adresse der Quelle mit `/v1`. Der Schlüssel kommt also entschlüsselt und unverändert in der
  Sitzung an.
- `source key mammut --clear` und `secrets reset --yes` leeren; `secrets` sagt danach wieder „noch nicht
  angelegt".
- Im Datenordner, bei beendetem Dienst, einmal mit gespeichertem Schlüssel und einmal am Ende: Passwort,
  neues und falsches Passwort und der Schlüssel in 0 Dateien, die Kennung der Quelle als Gegenprobe in 2.

Die neu gebaute Oberfläche lief (aus dem eigenen Ordner, gleicher Stand) gegen einen Probedienst derselben
Fassung: „Quellen" mit offenem und geschlossenem Speicher, „Aufschließen …", im Dialog der Quelle „gespeichert
am 12.12.2026"; das Vorleseprogramm bekommt den Stand jetzt als Text.

Nicht geprüft: Linux und macOS (dort läuft der Speicher erst in der CI nach dem ersten Push), ein
wirklicher Schlüssel an einer wirklichen Quelle und die verdeckte Eingabe an einem wirklichen Terminal
(Schritt 8 und die Prüfliste des Plans).

## Nachtrag vom 2026-12-12 – aus dem Review vor dem ersten Push (N28, zur Abnahme)

- **N28 Auch hinter einer unbekannten Option wird nichts wiederholt** (ergänzt N17; Befund 13 des
  Reviews). `--password=<wert>` oder `--key=<wert>` wurde abgewiesen, die Meldung nannte aber die ganze
  Option samt Wert. Jetzt nennt „unbekannte Option" bei jedem Befehl nur den Namen bis zum
  Gleichheitszeichen. Nachweis: `SecretsCommandTests`, vier Aufrufe, je als `--option=wert` und als
  `--option wert`: Exit 2, der Name steht in der Meldung, der Wert nicht.

## Nachtrag vom 2026-12-12 – ein Schlüssel bleibt nie ohne seine Quelle (N29, zur Abnahme)

Aus Plan 0006, Schritt 4 (Befund 8 des ersten Reviews). Regel 9 sagt, `source.remove` lösche den Schlüssel
der Quelle mit. Das tat es in zwei Schritten: erst die Quelle aus der Ablage, dann ihr Schlüssel.

Was daran falsch war:

- Endete der Dienst zwischen beiden Schritten (Absturz, Stromausfall, ein Fehler der Ablage beim zweiten),
  blieb ein Schlüssel unter einer Kennung zurück, die es nicht mehr gab. Niemand sah ihn: `source.list`
  nennt nur Quellen, `secrets.status` nur eine Zahl.
- Die Kennung einer Quelle entsteht aus ihrem Namen. Legte der Nutzer später wieder eine Quelle dieses
  Namens an – auch mit einer **anderen Adresse** –, bekam sie die alte Kennung und damit den alten
  Schlüssel: er wäre beim nächsten Start an den neuen Anbieter gegangen. Nachgestellt: Quelle „Mammut" an
  `api.mammut.example` mit Schlüssel, Zeile der Quelle aus der Ablage genommen, neue Quelle „Mammut" an
  `api.zweite.example` – sie zeigte „gespeichert".
- Derselbe Zustand entsteht ohne Abbruch, wenn der Dienst die Zeile einer Quelle beim Start nicht mehr lesen
  kann: er überspringt sie, hält ihre Kennung für frei, und der Schlüssel liegt noch darunter.

Was jetzt gilt:

- **N29 a – erst der Schlüssel, dann die Quelle.** `source.remove` löscht den Schlüssel, bevor die Quelle aus
  der Ablage geht. Endet der Dienst dazwischen, bleibt eine Quelle ohne Schlüssel; das zeigt `source.list`,
  und der Nutzer trägt ihn neu ein oder entfernt die Quelle noch einmal. Scheitert das Löschen des
  Schlüssels oder das der Quelle mit einem Fehler der Ablage, ist die Quelle nicht entfernt: sie steht weiter
  in der Liste, und der Aufruf meldet den Fehler.
- **N29 b – eine neue Quelle beginnt ohne gespeicherten Schlüssel.** `source.add` löscht, was unter der
  neuen Kennung im Speicher liegt, bevor die Quelle in die Ablage kommt; das geht wie in Regel 9 auch bei
  geschlossenem Speicher. Lässt es sich nicht löschen, entsteht die Quelle nicht. Damit bekommt auch ein
  Schlüssel, der aus einem früheren Abbruch oder von einer nicht mehr lesbaren Quelle zurückgeblieben ist,
  keine neue Quelle.
- **N29 c – nur eine Quelle der Art `compatible` hat einen gespeicherten Schlüssel, auch beim Lesen.** Liegt
  unter der Kennung einer Quelle anderer Art ein zurückgebliebener Schlüssel (etwa unter `ollama`, wenn es
  einmal eine Quelle „Ollama" im Netz gab), zeigt die Quelle ihn nicht – das galt schon –, und der Start
  einer Sitzung liest ihn nicht. Bisher ging er auch dann an keine Sitzung, das Profil startete aber nicht
  („Der Schlüssel der Quelle hat sich gerade geändert"), und der Nutzer konnte ihn nicht löschen.
- **N29 d – was eine Kennung betrifft, läuft nacheinander** (ergänzt am 2026-12-13 nach dem Review vor dem
  Push). `source.add`, `source.remove`, `source.key.set` und `source.key.clear` laufen unter derselben Sperre
  des Dienstes. Eine neue Quelle ist für niemanden da, bevor der Schlüssel unter ihrer Kennung gelöscht und
  sie in der Ablage ist – sonst fände ein Start, der gerade läuft, die neue Adresse und noch den alten
  Schlüssel. Ein Entfernen gibt die Kennung erst frei, wenn Schlüssel und Quelle weg sind – sonst löschte es
  am Ende die Zeile einer Quelle, die inzwischen unter derselben Kennung entstanden ist. Es prüft unter der
  Sperre noch einmal, dass es die gemeinte Quelle trifft, und antwortet sonst mit `-32011`. Ein Schlüssel
  wird nur gespeichert, solange die Quelle sicher die geprüfte ist: `source.key.set` prüft sie einmal, unter
  der Sperre, und speichert dort. Der Aufruf nennt die Quelle nur mit ihrer Kennung; wurde sie ersetzt,
  **bevor** er eintrifft, gilt er der neuen. Das zu verhindern hieße, dass der Client mitschickt, welche
  Adresse er gezeigt hat (wie bei `mcp.apply`); das ist nicht Teil dieses Nachtrags.
- **N29 e – ein Aufruf, der an der Ablage scheitert, bekommt eine Antwort** (ergänzt am 2026-12-13). Bisher
  blieb jeder Fehler, der keiner des Protokolls ist, ohne Antwort, und der Aufrufer wartete, bis seine
  Verbindung endete. Jetzt antwortet der Dienst mit `-32603`; die Meldung und sein Protokoll nennen die
  Methode und die Art des Fehlers, nicht dessen Text. Das gilt für jede Methode (Vertrag 0002, „Fehler").
- **N29 f – was an der Anfrage falsch ist, geht dem Stand des Speichers vor** (ergänzt am 2026-12-13, Plan
  0006, Schritt 15, zur Abnahme). `source.key.set` und `source.key.clear` prüfen erst die Quelle – `set`
  danach die Form des Schlüssels – und lesen erst dann, unter derselben Sperre, den Stand des Speichers.
  Antwortet der Speicher nicht (etwa weil seine Tabelle in der Ablage fehlt), bekommt eine unbekannte oder
  nicht passende Quelle weiter `-32011` mit ihrem Feld und nicht `-32603`; bisher fragte der Dienst den
  Stand zuerst. Für eine Quelle, die einen Schlüssel haben kann, bleibt es bei `-32603`, und der Fehler
  kommt, bevor etwas gespeichert oder gelöscht ist.
- **N29 g – auch der Stand der Quelle wird davor nicht gelesen** (ergänzt am 2026-12-14, Plan 0006,
  Schritt 41, zur Abnahme; Befund aus dem Review vor dem zweiten Push). N29 f galt nur für die Tabelle des
  Speichers selbst. Zur Prüfung der Quelle gehörte aber ihr ganzer Stand, und für den fragt der Dienst,
  ob unter ihr ein Schlüssel liegt – in der Tabelle der Schlüssel. Fehlte die, bekam ein Schlüssel in
  falscher Form bei `source.key.set` `-32603` statt `-32011` mit `field: "key"`. Jetzt prüft `set` die
  Quelle, ohne ihren Stand zu lesen, dann die Form des Schlüssels, und liest erst danach aus der Ablage.
  `source.key.clear` braucht den Stand weiterhin, weil es ihn zurückgibt, wenn nichts zu löschen war; dort
  ändert sich nichts.
- Beide Schritte in **einem** Zug der Ablage gibt es weiterhin nicht: Quellen und Schlüssel liegen in
  derselben Datei, gehören aber zwei Modulen mit je eigener Verbindung. Die Reihenfolge macht den Abbruch
  ungefährlich, nicht unmöglich.

Was bleibt:

- **Ein zurückgebliebener Schlüssel wird nicht von selbst gelöscht**, solange keine Quelle seine Kennung
  bekommt: er zählt in `secrets.status` mit und geht mit `secrets.reset`. Beim Start aufzuräumen wäre
  falsch – der Schlüssel einer Quelle, deren Zeile der Dienst gerade nicht lesen kann, ginge dabei verloren.
- **Die einmal von selbst angelegte Quelle für Ollama** (Vertrag 0004, Regel 11) entsteht, bevor der
  Speicher angeschlossen ist, und räumt deshalb nicht auf. Für sie gilt N29 c.
- **Ein Fehler der Ablage zwischen beiden Schritten kostet den Schlüssel** (aus dem Review vor dem Push,
  offen in Plan 0006). Scheitert bei `source.remove` das Löschen der Quelle, nachdem ihr Schlüssel schon
  gelöscht ist, bleibt die Quelle ohne Schlüssel – derselbe Stand wie nach einem Abbruch. Scheitert bei
  `source.add` das Ablegen der Quelle, ist ein Schlüssel unter ihrer Kennung trotzdem gelöscht; gehörte er
  einer Quelle, deren Zeile der Dienst gerade nicht lesen kann, ist er verloren. Und `source.remove` löscht
  in der Ablage zwei Zeilen nacheinander (Quelle, gemerkter Prozess); scheitert die zweite, steht die Quelle
  bis zum nächsten Start noch in der Liste, in der Ablage aber nicht mehr. Abhilfe wäre ein gemeinsamer Zug
  der Ablage über beide Module; ob das gebaut wird, entscheidet der Nutzer.

Nachweis:

- `SourceRemovalTests`, am unveränderten Code alle vier rot: ein Schlüssel ohne Quelle (Zeile gelöscht, und
  Zeile unlesbar gemacht) geht nicht an eine neue Quelle derselben Kennung mit anderer Adresse, der
  Speicher zählt danach 0; scheitert das Löschen des Schlüssels, steht die Quelle weiter in Liste und
  Ablage; der Schlüssel geht, solange die Quelle noch in der Ablage steht. Dazu: eine Quelle entsteht nicht,
  solange sich ein Schlüssel unter ihrer Kennung nicht löschen lässt. Und zu N29 c: ein Schlüssel unter der
  Kennung `ollama`, danach die von selbst angelegte Quelle für Ollama – sie zeigt keinen Schlüssel, ihr
  Profil startet, und der Wert steht in keiner Variable und keinem Argument der Sitzung (vor der Änderung
  scheiterte der Start).
- Zu N29 d und e, am Stand davor alle rot: während `source.add` den Schlüssel löscht, nennt die Liste die
  neue Quelle noch nicht; eine Quelle, die angelegt wird, während eine derselben Kennung entfernt wird,
  steht danach in Liste und Ablage; ein Entfernen trifft keine Quelle, die die Kennung inzwischen bekommen
  hat; solange ein Schlüssel geändert wird, wird die Quelle nicht entfernt; und über die wirkliche Pipe: ein
  `source.add`, das an der Ablage scheitert, wird mit `-32603` beantwortet, ohne den Text des Fehlers, und
  die Quelle steht nicht in der Liste.
- Gegenprobe: jede der fünf Änderungen zu N29 d und e einzeln zurückgenommen – 3, 2, 1, 1 und 1 der elf
  Tests scheitern.
- Zu N29 f, drei Tests in `SecretServiceTests` über die wirkliche Pipe, mit einer Ablage, der im Lauf die
  Tabelle `secret_vault` genommen wird: eine Quelle der Art Ollama und eine unbekannte bekommen bei `set`
  und `clear` `-32011`; ein Schlüssel in falscher Form bekommt `-32011` mit `field: "key"`; eine Quelle mit
  gespeichertem Schlüssel bekommt bei beiden `-32603`, und ihr Schlüssel liegt danach unverändert in der
  Ablage. Am Stand davor die ersten beiden rot (`-32603` statt `-32011`). Gegenprobe mit sechs
  Veränderungen (Stand vor der Prüfung der Quelle, vor der Prüfung des Schlüssels, nach dem Löschen, gar
  nicht gelesen), jede rot.
- Zu N29 g: die ersten beiden dieser Tests laufen jetzt je zweimal, einmal ohne die Tabelle `secret_vault`,
  einmal ohne `source_keys`. Am Stand davor rot: der Schlüssel in falscher Form ohne `source_keys`
  (`-32603` statt `-32011`), 1 von 21, zwei Läufe. Mit der Korrektur die fünf Klassen zum Speicher und zu
  den Quellen 118 Tests, 0 rot, drei Läufe. Gegenprobe mit sechs Veränderungen (der Stand der Quelle
  wieder vor der Prüfung des Schlüssels; die Art der Quelle oder die Quelle selbst nicht geprüft; jede Art
  erlaubt; die Änderung vor der Prüfung; der Stand des Speichers vor der Form des Schlüssels), jede rot.
  Nicht geprüft: die AOT-Fassung an diesem Fall – der Weg ist derselbe wie bei N29 f.
- Native AOT: die Befehlszeile aus dem Arbeitsstand, mit `scripts\publish.ps1 -Out` in einen Scratch-Ordner
  gebaut (signiert, „Valid"), als Dienst mit eigenem Datenordner und eigener Pipe; Passwort und Schlüssel
  erfunden, zur Laufzeit erzeugt und nie ausgegeben. Der gewöhnliche Weg: das Protokoll nennt „Schlüssel der
  Quelle mammut gelöscht" vor „Quelle mammut entfernt", der Speicher zählt 0. Der Abbruch: Dienst beendet,
  die Zeile der Quelle aus der Ablage genommen (1 Schlüssel bleibt), Dienst neu gestartet – „zu, 1
  Schlüssel", keine Quelle `mammut`; `source.add` für „Mammut" an `api.zweite.example` ergibt die Kennung
  `mammut` ohne Schlüssel, und nach dem Aufschließen zählt der Speicher 0. Keine Ausgabe und keine Zeile
  des Protokolls nennt einen der Werte.
- Nicht geprüft: ein wirklicher Absturz des Dienstes zwischen beiden Schritten (nachgestellt ist der Zustand
  danach) und ein wirklicher Fehler der Ablage (nachgestellt sind ein Löschen, das scheitert, und eine
  fehlende Tabelle). N29 c, d und e sind nur in den Tests belegt, nicht an der AOT-Fassung; die Probe lief
  vor diesen Änderungen. Zwei Aufrufe, die wirklich zur selben Zeit eintreffen, sind nicht nachgestellt –
  die Tests legen den zweiten Aufruf gezielt in die Lücke.

## Entscheidungen

1. **V1 Welches Schloss hat der Speicher? – entschieden am 2026-12-12: b).**
   a) Das Schloss des Systems, wo es eines gibt, sonst ein Passwort. Verworfen.
   **b) Überall ein Passwort.** Auf jedem System dasselbe Verhalten und der stärkere Schutz; dafür schließt
   der Nutzer nach jedem Start des Dienstes auf.
   c) Überall eine Schlüsseldatei mit Dateirechten. Verworfen.

**V2 bis V6 – entschieden am 2026-12-12: jeweils a).**

2. **V2 Was kommt hinein?**
   a) Nur die Schlüssel der Quellen.
   b) Zusätzlich frei benannte Geheimnisse, die ein Profil in seine Umgebung setzen darf (etwa ein Token für
   ein Werkzeug). Die Schlüsselvariablen des Abo-Schutzes und die einer CLI blieben auch dann gesperrt.
   Das öffnet Vertrag 0004 an einer zweiten Stelle und bekäme einen eigenen Nachtrag.
3. **V3 Bleibt der Weg über die Umgebungsvariable?**
   a) Ja, als zweiter Weg; ein gespeicherter Schlüssel geht vor. Wer den Speicher nicht aufschließen will
   oder kann – etwa ein Server, der unbeaufsichtigt startet –, hat damit weiter einen Weg.
   b) Nein; vorhandene Quellen mit Variable zeigen „Schlüssel fehlt", bis der Schlüssel eingetragen ist.
4. **V4 Unter welchem Namen bekommen Codex und OpenCode den Schlüssel?**
   a) Fest `TIRNANOG_SOURCE_KEY`.
   b) Unter einem Namen, den der Nutzer je Quelle wählt.
5. **V5 Lässt sich ein gespeicherter Schlüssel wieder anzeigen?**
   a) Nein. Wer ihn braucht, holt ihn beim Anbieter.
   b) Ja, nach erneuter Eingabe des Passworts.
6. **V6 Die Entscheidung festhalten:**
   a) Mit der Abnahme entsteht ein ADR „Schlüssel der Quellen im Hub", der die Ausnahme vom Grundsatz
   begründet, und die drei Stellen aus der Tabelle oben bekommen einen Verweis.
   b) Nur dieser Vertrag.
