# Bambu Status (BullDeck-Plugin)

Status eines Bambu-Lab-Druckers (A1 u. a.) aus dem Heimnetz auf Tasten, Kamerabild als Vollbild am Tablet.
Kennung `com.github.bullworks-at.bambustatus`. Allgemeine Regeln: siehe `..\..\CLAUDE.md`.

## Strenge Regeln

- **Nur lesen** – nie Steuerbefehle an den Drucker schicken (einzige Anfrage: `pushall`).
- Nur mit dem eigenen Drucker sprechen, keine Cloud, keine Telemetrie. Zugangscode DPAPI-verschlüsselt (`Secret.cs`) in den globalen Einstellungen (`codeEnc`), nie protokollieren, nie an die Einstellungsseite zurückgeben.
- Keine Bambu-Logos.

## Aufbau

- `src/Mqtt.cs` – eigener MQTT-3.1.1-Client (CONNECT/SUBSCRIBE/PUBLISH QoS 0/PINGREQ), `PrinterTls` (TLS, Zertifikat wird beim ersten Verbinden gemerkt = `pin`, SHA-256 des Zertifikats).
- `src/Printer.cs` – Verbindung Port 8883, Benutzer `bblp`, Passwort LAN-Zugangscode, Thema `device/<Seriennummer>/report`, `pushall` auf `…/request`; Neuverbinden 5 s → 60 s. `src/PrinterState.cs` – führt Teilmeldungen (`print`) zusammen.
- `src/Camera.cs` – Port 6000, 80-Byte-Anmeldung, Bilder mit 16-Byte-Kopf (Länge LE); nur solange die Vollbild-Anzeige offen ist. Mit aktueller Firmware nur im LAN-Modus mit Developer Mode.
- `src/View.cs` (Texte/Farben), `src/KeyImages.cs` (SVG), `src/BambuStatusPlugin.cs` (Protokoll). Aktionen `.status` (Einstellung `show`: progress | temps | state, Drücken schaltet weiter) und `.camera` (Manifest `BullDeckRequires: ["fullscreen"]`, BullDeck-Ereignis `bulldeck.fullscreen` open/frame/text/close, höchstens 2 Bilder/s).
- Tests: `tests/BambuStatus.Tests` (`test.bat`). Protokoll: `%LOCALAPPDATA%\bullworks-at\BambuStatus\bambu-status.log`.
- Hochladen und Release: `push.bat` eine Ebene höher in `BullDeck-Projekte`.
