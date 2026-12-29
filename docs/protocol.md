# Strip format, version 1

The addon paints its state as colored cells. The companion reads only those pixels.
`addon/EdgeHUD/Protocol.lua` and `companion/src/EdgeHud.Core/Protocol.cs` both implement this page.

## Geometry

- 132 columns x 3 rows of cells, each 3 x 3 physical pixels: 396 x 9 pixels.
- 24 pixels in from the left edge of the game window, touching the bottom edge. The gap keeps
  the strip clear of the rounded corners Windows 11 gives windowed apps.
- Cells run left to right, top row first.

## Cells

Each cell carries 3 bits: red, green and blue, each fully on or fully off.

Cells 0 to 7 are fixed references: black, white, red, green, blue, cyan, magenta, yellow.
The decoder takes the midpoint between black and white as each channel's threshold, then checks
that all eight references read back correctly. That copes with HDR tone mapping, gamma and night
light as long as on and off stay distinguishable. If they don't, the frame is rejected.

Cells 8 to 395 carry 1164 bits, most significant bit first: 145 frame bytes, 4 bits unused.

## Frame

| Offset | Size | Field |
|---|---|---|
| 0 | 1 | Format version, `1` |
| 1 | 1 | Sequence number. Goes up by one, wrapping at 255, on every paint, heartbeats included |
| 2 | 1 | Message type. `1` = character. Unknown types are ignored |
| 3 | 1 | Message id. All pages of a message share it |
| 4 | 1 | Page index, from 0 |
| 5 | 1 | Page count, 1 to 32 |
| 6 | 1 | Payload length `n`, 0 to 136 |
| 7 | n | Payload |
| 7+n | 2 | CRC-16/CCITT-FALSE of everything before it, big-endian |

The rest is zero.

## Payload

A list of fields: id (1 byte), length (1 byte), value. Integers are big-endian, text is UTF-8,
cut at 48 bytes on a character boundary. Decoders skip ids they don't know.

| Id | Field | Type |
|---|---|---|
| 1 | Character name | text |
| 2 | Realm | text, may be empty |
| 3 | Class token, such as `HUNTER` | text |
| 4 | Level | u8 |
| 5 | Current XP | u32 |
| 6 | XP needed for this level | u32, `0` at the level cap |
| 7 | Rested XP | u32 |
| 8 | Zone | text |
| 9 | Subzone | text, may be empty |
| 10 | Level cap | u8 |

**A missing field means the game did not let the addon read it.** The HUD shows it as unavailable.

## Timing

- At most one paint every 0.25 seconds.
- A paint happens when the data changed, plus a heartbeat every 2 seconds.
- The companion treats data as stale when the sequence number hasn't moved for 6 seconds.

## Adding data later

New fields for the character get new ids. Bigger or slower data, such as the quest log, gets its
own message type so it doesn't delay XP. Neither needs a new format version; a change to
geometry or the frame header does.
