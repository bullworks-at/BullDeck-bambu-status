# Bambu Status für BullDeck

*[English version](README.en.md)*

Ein Plugin im **Stream-Deck-Plugin-Format** für [BullDeck](https://github.com/bullworks-at/bulldeck). Es zeigt den Status eines **Bambu-Lab-3D-Druckers** (A1, A1 mini, P1 …) aus deinem Heimnetz auf Tasten und das Kamerabild als **Vollbild am Tablet**. Es **zeigt nur an** und steuert den Drucker nicht.

**Läuft nur unter Windows** (10/11).

## Tasten

| Taste | Anzeige |
|---|---|
| **Druckerstatus** | wählbar (Drücken schaltet weiter): **Fortschritt** in % mit Balken und Restzeit · **Temperaturen** Düse / Bett mit Sollwert · **Zustand** mit Farbe (grün druckt, orange pausiert, blau fertig, rot Fehler) |
| **Kamera (Vollbild am Tablet)** | öffnet das Kamerabild über den ganzen Bildschirm des Tablets, oben Auftrag, Zustand, Fortschritt und Restzeit. Nochmal drücken oder am Tablet tippen schließt. Etwa 2 Bilder je Sekunde. Kann das Tablet die Vollbild-Anzeige nicht (ältere App), steht „nicht verfügbar“ auf der Taste. |

## Einrichten

In den Einstellungen einer Taste (gilt für alle Tasten des Plugins):

- **IP-Adresse** des Druckers (am besten im Router fest vergeben)
- **Seriennummer** (am Drucker unter Einstellungen → Gerät)
- **LAN-Zugangscode** (am Drucker unter Einstellungen → Netzwerk/WLAN)

Dann **Speichern und verbinden**. Unter „Verbindung“ steht, ob Daten ankommen.

## Cloud-Modus, LAN-Modus und Kamera

- Der Drucker meldet seinen Status im Heimnetz über MQTT (Port 8883). Im **Cloud-Modus** schickt er die Statusmeldungen nach bisherigen Erfahrungen weiter – offiziell zugesagt ist das von Bambu Lab nicht. Kommen keine Daten, hilft nur der **LAN-Modus mit Developer Mode**.
- Das **Kamerabild** liefert der Drucker mit aktueller Firmware nur im **LAN-Modus mit Developer Mode**. Im Cloud-Modus zeigt die Vollbild-Anzeige stattdessen einen Hinweis.
- Steuerbefehle schickt das Plugin nie.

## Datenschutz und Sicherheit

- Das Plugin spricht **nur mit deinem Drucker** im Heimnetz (TLS, Ports 8883 und 6000) – keine Cloud, keine Telemetrie.
- Der **Zugangscode** wird mit Windows-DPAPI verschlüsselt gespeichert (nur dein Windows-Benutzer kann ihn lesen), nie angezeigt und nie protokolliert.
- Der Drucker hat ein selbst ausgestelltes Zertifikat. Beim ersten Verbinden merkt sich das Plugin seinen Fingerabdruck und nimmt danach nur noch genau dieses Zertifikat an. Wurde der Drucker getauscht oder zurückgesetzt: **Zertifikat neu merken**.
- Kamerabilder gehen nur über BullDeck per Bluetooth an dein Tablet und werden nirgends gespeichert.
- Protokoll: `%LOCALAPPDATA%\bullworks-at\BambuStatus\bambu-status.log`.

## Bauen

- `pack.ps1` – baut und verpackt als `.streamDeckPlugin` (braucht das .NET 10 SDK).
- `test.bat` – automatische Tests.

## Lizenz

[PolyForm Strict 1.0.0](LICENSE). Bambu Lab ist eine Marke der Bambu Lab-Unternehmensgruppe; dieses Plugin steht in keiner Verbindung zu Bambu Lab und enthält keine Logos.
