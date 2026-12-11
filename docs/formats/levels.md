# Levels (`LEVELS.DAT`)

`u32 count`, then `count` × `u32` offsets. Levels: S 32, M 56 (21 of them identical placeholders), P 43.

## Parts of a level, in order

| Part | Size |
|---|---|
| Prefix: `u8 0` and seven `u32` section offsets. **Ignore it**: in M it is out of date for 21 levels | 0x1D |
| Header | 0x824 (S: 0x2A4) |
| Map cells | width × height × 2 |
| For each map column: `s16 n`, then `n` cell records | 2 + n × 16 (S: n × 10) |
| NPC spawns, object spawns, item spawns | 11 each |
| Trigger lists | 50 × 26 |
| `s16 width`, `s16 height` again | 4 |
| Automap | width × height |
| `u32 n`, then automap notes | 4 + n |

Read the parts in sequence.

## Header

| Offset (M, P) | Offset (S) | Type | Field |
|---|---|---|---|
| 0x001 | 0x001 | `s16` | width |
| 0x003 | 0x003 | `s16` | height |
| 0x005 | | `s16` | ceiling tile, −1 = sky |
| 0x007 | | `s16` | floor tile |
| 0x009 | | `u8` | 0 = walls are two rows high |
| 0x00A | | 64 × 0x20 | wall types |
| 0x80A | 0x28A | `s16` | number of NPCs |
| 0x80C | 0x28C | `s16` | number of **items** |
| 0x80E | 0x28E | `s16` | number of **objects** |
| 0x810 | | `u8` | sky, `0xFF` = indoors |
| 0x811 | | `u8` | wall set |
| 0x818, 0x819 | | `u8` ×2 | plain ceiling and floor colours |
| 0x81A | 0x29A | `s16` | light *(likely)* |
| 0x81C | 0x29C | `u8` | music (S: `u16`) |

S also has `s16` sky tile at 0x290 (−1 = outdoors), and at 0x292 three `s16` monster types that come back elsewhere when killed.

The counts are in the order NPC, item, object, but the spawn lists are in the order NPC, object, item.

A wall type (M, P) has four faces. Each has four `s16` texture numbers, counted from the start of the wall set: left and right half of the lower row, then of the upper row *(the order within a face is likely)*.

### Drawing a wall type *(likely)*

Nothing in this section has been traced in the game. It was inferred from M's data and then tested on level 1. Built this way, level 1 is a coherent room: two-texture pictures such as a double door and a fireplace come out whole and the right way round. Each face of that room was rendered square-on and compared pixel for pixel with the decoded textures.

- **Which face is which.** Face 0 is the wall cell's side facing x − 1, face 1 faces y + 1, face 2 faces x + 1 and face 3 faces y − 1. Evidence: records that sit on a wall face (decals, wall switches, things to examine) carry a face number, byte 0x0E. On wall cells with exactly one open neighbour, that number matches the open side in 207 of 219 cases.
- **Halves and rows.** A face is two textures wide. The left half is on the left as seen from the open cell, looking at the face. One row is one wall texture, 192 pixels high, so a face is 128 × 192 texels per row. When the header byte 0x009 is 0 there are two rows, with the upper row on top of the lower. The upper-row order is supported only by how well the two textures join (288 of 388 lower/upper pairs join better this way round). Level 1 has one row, so it doesn't test it.
- **Wall set start (confirmed).** Texture numbers count from the start of the level's wall set (header 0x811) in `RES4`. The starts come from a table in `INIT` (see [types.md](types.md#wall-sets-and-tiles-in-res4-in-init)). That table is the game's own data, not official documentation. Four independent checks agree with it:
  - the starts the levels had already pinned down: set 0 at 0, set 7 at 427, set 8 at 517
  - every set's block holds all the numbers its levels use
  - every face number lands on a wall texture or a column shape, and every wall-switch or lock overlay on a column shape. Across all 35 real levels that is 7,680 face halves: 6,338 walls, 1,342 shapes, none missing.
  - the textures of each wall type form coherent pictures

  A face whose number lands on a column shape (type 6) is a masked wall. Most of these shapes cover the full 64 × 192 canvas; some have a ragged top.
- **Texel shape.** This was inferred from data, then confirmed by eye against the game in DOSBox on level 1's dartboard. A wall texel is shown about 5/3 as wide as it is tall.
  - The dartboard disc (overlay 43) is 33 texels wide and 53 tall, so it is round only when a texel is 1.61× as wide as tall.
  - 5/3 is a texel twice as wide as tall in 320 × 200 pixels, shown on a 4:3 screen, where a pixel is 0.833 as wide as it is tall.
  - With square texels a face is 2 : 3 (narrow) and the dartboard a tall oval. At 5/3 a face is 10 : 9.
  - Sprites use the same texel shape as walls.
  - Floor tiles are square in their plane, one per cell, so they are unaffected.
- **Floor and ceiling tiles (confirmed).** Tile number *n* is `RES4` entry *tile start* + *n*. The tile start is in `INIT` (M: 976), and every tile number used in M lands on a tile entry. A tile's top row lies towards y − 1 and its left column towards x − 1. Only the axes are confirmed, by level 1 in the game: facing y + 1, the floor boards (along the tile's rows) run left to right and the ceiling boards (along the tile's columns) run towards and away. Whether a tile is also mirrored or turned 180° is not known.
- **Handedness.** Checked in the game on level 1: facing y + 1, x − 1 is on the left. Standing in the inn facing the door at (6, 6), the fireplace at x = 1 is on the left. Seen from above with x to the right, y therefore increases upwards, so a map printed with y going down is the level's mirror image.

## Map cells

Two bytes per cell, row by row: cell (x, y) starts at byte 2 × (y × width + x).

| Byte | Bits | Meaning |
|---|---|---|
| 0 | 0x3F | wall type, 0 = open |
| 0 | 0x40 | seen this frame (run time) |
| 1 | 0x04 | mapped: shown on the automap (saved levels; see [saves.md](saves.md#the-automap-seen-in-the-game)) |
| 0 | 0x80 | has a blocking record |
| 1 | 0x08 | M: wall that vanishes while you stand in it |
| 1 | 0x20 | P: hazard |

## Cell records (M, P)

| Offset | Type | Field |
|---|---|---|
| 0x00 | `u8` | kind |
| 0x01 | `u8` | flags: 4 enabled, 0x10 drawn, 0x40 locked, low two bits door type or state |
| 0x02 | `s8` | trigger list to run, −1 = none |
| 0x03 | `s8` | floor trigger: list to run on leaving. Lock: difficulty |
| 0x04, 0x05 | `u8` ×2 | y, x |
| 0x06 | `u8` | door: position 0–8. Lock: key item. Exit: target level. Spinner: 0 = turn 180° |
| 0x07 | `u8` | door: speed. Exit: target x |
| 0x08 | `s16` | wall overlay (`RES4`). Exit: low byte target y, high byte turn × 45°. Examine: high byte picture |
| 0x0A–0x0D | `u8` ×4 | clickable area: x, y, width, height |

**Clickable area: units unknown (fork).** Across M's switches, x + width reaches 192 but y + height stays at about 63 or less. The level 21 switch at (21, 42) has 43, 24, 17, 13; common values are 40, 23, 21, 17 and 0, 0, 192, 63. That suggests a 192 × 64 space, but a wall face is 128 × 192 texels, so how the area maps onto a face is not known. The engine's hand cursor covers the whole face of a usable wall for now.
| 0x0E | `u8` | wall face 0–3 |
| 0x0F | `u8` | 0–1 upper row, 2–3 lower row |

S has the first eight bytes the same and two more arguments.

| Kind | M | P |
|---|---|---|
| 0 | decal | decal |
| 1 | door | door |
| 2 | wall switch | wall switch |
| 3 | floor trigger | floor trigger |
| 4 | lock | lock |
| 6 | spinner | spinner |
| 7 | – | forced movement |
| 8 | exit (also S) | pit |
| 9 | – | exit |
| 10 | examine | – |
| 11 | used up | examine |

Target level 99 in M is the world map.

## Spawns

`s16 type`, `s16 x`, `u16 x fraction`, `s16 y`, `u16 y fraction`, `u8 facing` (0–7).

An item placed at exactly an NPC's position is carried by that NPC (M).

## Trigger lists

`u8 count` (0–5), then five actions of five bytes: `u8 operation`, `u8 y`, `u8 x`, `u8 argument`, `u8 argument 2`.

| Op | Action | Op | Action |
|---|---|---|---|
| 0 | open or enable | 7 | show text |
| 1 | close or disable | 8 | set plot flag |
| 2 | toggle | 9 | clear plot flag |
| 3 | fire an effect | 10 | toggle plot flag |
| 4 | set wall | 11 | cutscene |
| 5 | sound | 12 | raise an event |
| 6 | music | 13 | spawn an NPC |

### Doors, triggers and exits at run time *(likely)*

Nothing here has been traced in the game. It was inferred from M's data, built that way, and walked through in the Unity engine on levels 1 and 18.

- **Doors.** A door is a record of kind 1 on a wall cell: 257 of the 261 in M are on wall cells with the blocking bit set, and all start at position 8, taken as closed. The other four, all in level 0, sit on open cells. The door cell's wall type gives its faces. Nothing suggests a door opens when you walk into it. All but 8 records are the target of a trigger list: 233 by toggle, 19 by open and 1 by toggle and set wall.
- **Floor triggers.** An enabled floor trigger (flag 4) runs its list (0x02) when you step onto its cell, and its second list (0x03, if not −1) when you step off. Level 18 puts one on each side of most doors, each toggling the door: one opens it on the way in, the other closes it behind you.
- **Open, close and toggle.** Trigger operations 0–2 open, close or toggle a door. On any other cell they set or clear the enabled flag of the records there. Level 18 uses this to disable a floor trigger after it has fired once.
- **Set wall.** Operation 4 gives the target cell the wall type in its first argument; 0 makes it open. The second argument is 0 in all 26 uses in M.
  - 21 uses set 0. Fourteen of these are on level 30's type-13 walls, each next to the switch that runs it, so they work as secret passages.
  - Level 10's pairs put the cell's own type back: 1 at (6, 10), 2 at (12, 11).
  - Level 35 closes an open cell (type 1 or 4) in the same list that spawns an NPC. Another floor trigger opens it again.
  - Level 24's lock (0, 43) opens wall (1, 42), behind which (1, 41) is an exit to (1, 39) in the same level.
  - The engine rebuilds the level's geometry when a wall changes. The level 30 targets also have the 0x80 cell bit set although no record is on them, so that bit is not only "has a blocking record".
- **Operations M doesn't use.** No trigger list in M's 35 real levels uses operations 5 (sound), 7 (show text) or 8–10 (plot flags). Operation 12 (raise an event) is used 11 times, with argument 2–42 and cell (0, 0). Examine records (kind 10) carry only a picture number, in the high byte of 0x08 (2–20).
- **Wall switches and locks.** A wall switch with flag 4 runs its list when used on its face (0x0E). Switches without flag 4 are pictures only, for example level 1's banners. A lock (kind 4) is mounted on a wall face. It holds a key item (0x06) and a list that toggles its door.
- **Wall overlays.** A wall switch (kind 2) or lock (kind 4) shows a picture on its face (0x0E). The overlay number at 0x08 counts from the start of the wall set, like face texture numbers. It lands on a 64 × 192 column shape in 874 of 877 switches and all 35 locks; the other three have overlay 0, face 0 and position 0. The shape covers one half-row of the face. The row is documented (position 0–1 upper, 2–3 lower). Which half an even position is on is not known: the engine puts it on the viewer's left, by analogy with the face's texture order. Switches without flag 4, such as level 1's dart board and pictures, are drawn but do nothing. The clickable area (0x0A–0x0D) is the shape's drawn bounds: top row, left column, height, width. Kind 0 records (called decals above) have face 0 and position 0 throughout, and the high byte of 0x08 lands on a wall texture, so they are not wall pictures. What they are is unknown.
- **Items and keys.** An item spawn's type is an `OBJECTS.DAT` index. Its position is the cell plus the `u16` fraction ÷ 65,536. A lock's key item (0x06) is an `OBJECTS.DAT` index too: all 11 key values in M are items of kind 12, named "… KEY". Ten of them are spawned as items in a level with their lock, or the level next to it. 142 is carried by an NPC and 148 is never spawned. The level data says nothing about how items are picked up. Saves store an "item on the cursor", which suggests the mouse. The engine uses its E key. Whether a key is used up, and what using a lock again does, is unknown. The engine keeps the key and runs the lock's list on every use, like a switch.
- **Exits.** 189 of M's 208 exits are on wall cells and are taken by walking into the wall, for example the inn's door in level 1 and the edges of the outdoor maps. The rest are on open cells and are taken by stepping onto them. The target cell (0x06 level, 0x07 x, low byte of 0x08 y) is an open cell in all but a few cases: some of level 44's exits to cells in the same level. The turn (high byte of 0x08, × 45°) fits a turn relative to your heading: with turn 0, links such as the inn door and the edges between levels 18 and 21 leave you facing on into the new level. Which way a 90° turn goes is not known.

## Extra files in *Stone Prophet*

- **`LEVINFO`**: 16 records of 0x801 bytes, each the "walls two rows high" byte and 64 wall types, for the 4 × 4 regions of the 256 × 256 level.
- **`TABLES`**: 15 records of 0x12400 bytes, one per wall set: four shading tables of 0x900 bytes and one table of 0x10000 bytes of unknown use.

## Saved levels (`LEVnnn.DAT`)

The same order, with these differences (M):

- the section offsets are correct;
- the cell records come in two sets of per-column lists, with a byte (moving doors) between them; the doors are the second set;
- live NPCs, objects and items replace the spawns. Each kind is stored as all its 16-byte positions, then all its state records: 0x2E bytes per NPC, 0x24 per object or item. A `u16` count precedes the objects.

The fields of the M records, and how to build a saved level from `LEVELS.DAT`, are in [saves.md](saves.md#npcs-checked-against-data-and-in-the-game).

State records in P are 0x32 and 0x2C bytes. In S a live NPC, object, item or effect is one 0x16-byte record.
