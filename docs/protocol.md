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
| 2 | 1 | Message type. `1` = character, `2` = status, `3` = quest, `4` = quest list, `5` = trainer, `6` = professions, `7` = materials, `8` = recipes, `9` = dungeon run, `10` = kills, `11` = guide step, `12` = cooldowns, `13` = open window. Unknown types are ignored |
| 3 | 1 | Message id. All pages of a message share it |
| 4 | 1 | Page index, from 0 |
| 5 | 1 | Page count, 1 to 32 |
| 6 | 1 | Payload length `n`, 0 to 136 |
| 7 | n | Payload |
| 7+n | 2 | CRC-16/CCITT-FALSE of everything before it, big-endian |

The rest is zero.

Pages of one message are sent in order, but pages of another type can come in between.

## Payload

A list of fields: id (1 byte), length (1 byte), value. Integers are big-endian, text is UTF-8,
cut at 48 bytes on a character boundary. Decoders skip ids they don't know.

### Character (1)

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

### Status (2)

| Id | Field | Type |
|---|---|---|
| 1 | Character name. The companion ignores the message when it isn't the current character's | text |
| 2 | Money in copper | u32 |
| 3 | Free slots in ordinary bags | u8 |
| 4 | Total slots in ordinary bags | u8 |
| 5 | Durability of the most worn item in percent, rounded up | u8 |
| 6 | Broken items | u8 |
| 7 | Unspent talent points | u8 |
| 8 | Whether the class trainer's list has been seen, `0` or `1` | u8 |
| 9 | Spells the trainer can teach now | u8 |
| 10 | Next level with a new spell. Missing when there is none | u8 |

### Quest (3)

One message per quest, so progress in one quest doesn't resend the others.

| Id | Field | Type |
|---|---|---|
| 1 | Quest id | u32 |
| 2 | Title | text |
| 3 | Level | u8 |
| 4 | Flags: `1` ready to turn in, `2` failed | u8 |
| 5 | An objective, repeated: done (u16), needed (u16), finished (u8), text cut at 80 bytes | |
| 6 | XP for turning it in at the current level | u32 |

### Quest list (4)

| Id | Field | Type |
|---|---|---|
| 1 | Character name, as in Status | text |
| 2 | The ids of all quests in log order, u32 each, at most 60 | |

The list decides which quests exist. A quest that isn't in it is forgotten. A list without field 2 means the
log could not be read; an empty field 2 means the log is empty.

### Trainer (5)

Only sent once the class trainer's list has been seen.

| Id | Field | Type |
|---|---|---|
| 1 | Character name, as in Status | text |
| 2 | A spell the trainer can teach now, repeated: level it needs (u8), rank or `0` (u8), name (text) | |

### Professions (6)

| Id | Field | Type |
|---|---|---|
| 1 | Character name, as in Status | text |
| 2 | How many there are. Missing when they could not be read | u8 |
| 3 | A profession, repeated: skill line id (u16), skill (u16), current maximum (u16), name (text) | |

### Materials (7)

Only the ones you have, out of the list in `Materials.lua`.

| Id | Field | Type |
|---|---|---|
| 1 | Character name, as in Status | text |
| 2 | How many kinds there are. Missing when they could not be counted | u8 |
| 3 | A material, repeated: item id (u32), in the bags (u16), in the character's and the account bank (u16) | |

### Recipes (8)

Only the ones you know, out of the list in `Recipes.lua`.

| Id | Field | Type |
|---|---|---|
| 1 | Character name, as in Status | text |
| 2 | How many you know. Missing when they could not be read | u8 |
| 3 | The spell id of a recipe you know, repeated | u32 |
| 4 | Side: `1` Alliance, `2` Horde. Missing when unknown | u8 |

### Dungeon run (9)

Outside of dungeons only field 1 is there.

| Id | Field | Type |
|---|---|---|
| 1 | Character name, as in Status | text |
| 2 | The game's id for the dungeon, `0` when hidden | u32 |
| 3 | The dungeon's name | text |
| 4 | The game's id of the map you are on | u32 |
| 5 | First pull, in seconds since 1970. Missing before it. The companion runs the clock | u32 |
| 6 | XP gained | u32 |
| 7 | Money gained, in copper | u32 |

### Kills (10)

Apart from the run, so XP and money don't resend them. Fields 2 and 5 say which run they belong to; the
companion ignores them when they don't match. Only field 1 is there before the first pull.

| Id | Field | Type |
|---|---|---|
| 1 | Character name, as in Status | text |
| 2 | Dungeon id | u32 |
| 5 | First pull | u32 |
| 8 | A finished encounter, repeated: encounter id (u32), seconds after the first pull (u16) | |
| 9 | A kind of enemy that died, repeated, at most 80: sum of its name (u32), seconds after the first pull (u16) | |

The sum starts at 0 and for each byte of the name becomes sum x 31 + byte, modulo 2^32. The companion compares it
with its boss names, because not every boss has an encounter.

### Guide step (11)

What the RestedXP addon shows. Only field 1 is there without it or without a guide in it. At most 12 lines.

| Id | Field | Type |
|---|---|---|
| 1 | Character name, as in Status | text |
| 2 | The guide's name | text |
| 3 | A step, repeated, the one you are on first: number (u16), flags (u8, `1` goes on besides that one), title or nothing (text) | |
| 4 | A line of the step before it, repeated: flags (u8, `1` done, `2` only information), text cut at 160 bytes | |

### Cooldowns (12)

Times are in seconds since 1970, or `0` when it is ready now. The companion runs the clock.

| Id | Field | Type |
|---|---|---|
| 1 | Character name, as in Status | text |
| 2 | Where the hearthstone goes | text |
| 3 | When the hearthstone is ready | u32 |
| 4 | A craft with a long cooldown that the character knows, repeated: spell or item id (u32), when it is ready (u32, `1` when hidden), name (text) | |

### Open window (13)

| Id | Field | Type |
|---|---|---|
| 1 | Character name, as in Status | text |
| 2 | The window: `0` none of these, `1` a profession or its trainer, `2` the class trainer | u8 |
| 3 | The profession's skill line, as in Professions | u32 |

## Timing

- At most one paint every 0.25 seconds.
- A paint happens when the data changed, plus a heartbeat every 2 seconds. The heartbeat repeats the
  character and two of the other messages in turn, so a companion that starts later catches up.
- Character goes first, then status, the open window, the dungeon run, the guide step, the trainer's spells, professions, cooldowns, quests, materials and recipes.
- RestedXP tells nobody when its step changes, so the addon looks twice a second.
- The companion treats data as stale when the sequence number hasn't moved for 6 seconds.

## Adding data later

New fields get new ids. Bigger or slower data gets its own message type so it doesn't delay XP. Neither needs a new format version; a change to
geometry or the frame header does.
