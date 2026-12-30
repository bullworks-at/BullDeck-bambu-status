# Bambu Status for BullDeck

*[Deutsche Version](README.md)*

A plugin in **Stream Deck plugin format** for [BullDeck](https://github.com/bullworks-at/bulldeck). It shows the status of a **Bambu Lab 3D printer** (A1, A1 mini, P1 …) on your home network on keys, and the camera image as **fullscreen on the tablet**. It **only displays** and never controls the printer.

**Windows only** (10/11).

## Keys

| Key | Shows |
|---|---|
| **Printer status** | selectable (pressing cycles): **progress** in % with bar and remaining time · **temperatures** nozzle / bed with target · **state** with colour (green printing, orange paused, blue finished, red error) |
| **Camera (fullscreen on tablet)** | opens the camera image across the whole tablet screen with job, state, progress and remaining time on top. Press again or tap the tablet to close. About 2 frames per second. If the tablet cannot show it (older app) the key shows "nicht verfügbar". |

## Setup

In a key's settings (applies to all keys of the plugin): the printer's **IP address**, **serial number** and **LAN access code** (on the printer under Settings → Network/WLAN), then **Save and connect**.

## Cloud mode, LAN mode and camera

- The printer reports its status over MQTT (port 8883). In **cloud mode** it keeps sending status reports according to community experience – this is not officially promised by Bambu Lab. If no data arrives, only **LAN mode with Developer Mode** helps.
- With current firmware the **camera** is only available in **LAN mode with Developer Mode**; otherwise the fullscreen view shows a notice.

## Privacy and security

- Talks **only to your printer** on the home network (TLS, ports 8883 and 6000) – no cloud, no telemetry.
- The **access code** is stored encrypted with Windows DPAPI, never shown and never logged.
- The printer's self-signed certificate is pinned on first connect; use **re-pin certificate** after replacing or resetting the printer.
- Camera frames only travel via BullDeck over Bluetooth to your tablet and are not stored.

## License

[PolyForm Strict 1.0.0](LICENSE). Bambu Lab is a trademark of the Bambu Lab group; this plugin is not affiliated with Bambu Lab and contains no logos.
