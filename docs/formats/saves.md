# Saves (`SAVE.DAT`)

## *Menzoberranzan*

| Part | Size |
|---|---|
| Name | 50 |
| State block: plot flags first (32 bytes), later position, level and options | 0x2F2F |
| Ticks, clock | 4 + 4 |
| Item on the cursor | 4 |
| Party | 4 × 0x41C |
| Effects: `u32 n`, then `n` records of 0x10 + 0x24 | 4 + n × 0x34 |
| Game time | 4 |
| 94 containers, each `capacity` × `s16` items, 1 byte of slot bits, `capacity` extra bytes | varies |
| State | 0x14 |
| Built-in characters | 9 × 0x41C |
| State | 0x10 |

Container capacities are in the program, not in the save. Level and position in the state block: `s32` level at 0x38, `s32` y at 0x3C, `s32` x at 0x40 (16.16), `s32` angle at 0x44.

**The clock *(likely)*:** the `u32` at 0x2F65 (the second of "ticks, clock") looks like the hour of day in 16.16.
- In 10 test saves it is 0x150000 (21:00) or 0x170000 (23:00), always on the hour.
- Slot 10 of the lab, at 21:00, shows a night sky on level 4 (see [../lab.md](../lab.md)).
- The ticks before it and the game time after the effects both grew by 2818 between a 21:00 and a 23:00 save. How many ticks make an hour is not known yet.

- **Checked against data.** Both M sample saves hold level 1, y 4.5 and x 6.5 or 6.088 (grid units, as in spawns), and angle 180. Those positions are in the middle of the inn.
- **Angle *(likely)*.** The angle is taken as degrees, with the same convention as spawn facing (0 = towards y + 1, clockwise). 180 then faces the bar. Not checked in the game.

### The save folder and the level files (`LEVnnn.DAT`)

A save is a folder, `SAVEnn\`. `SAVE00` is the quick save (the S key), `SAVE01`–`SAVE10` are the ten slots of the Save and Load screens. Next to `SAVE.DAT` the game writes one `LEVnnn.DAT` per level the party has been on, with *nnn* the level number (`LEV001.DAT` = level 1, the inn).

- **Observed.** A quick save made right after loading the shipped quick start held only `LEV001.DAT`. A quick save made later in a game that had been to level 0 held `LEV000.DAT` and `LEV001.DAT`. The shipped quick start (`SAVE01`) has no level file at all.
- **Inferred.** A level without a file in the save is read from `LEVELS.DAT` as shipped; a level with one is read from the file instead. Not traced in the program.

A `LEVnnn.DAT` is a whole level record in the layout of [levels.md](levels.md): the same prefix, header, cells and cell records, then the spawn lists, trigger lists, automap and notes. The prefix's seven section offsets are rewritten to fit. What changes from `LEVELS.DAT` *(checked against data)*:

- The header is the same apart from one byte (0x81A: 0 → 1 in every file seen; meaning unknown, perhaps "saved").
- Cells the party has seen get bits 0x0040 (and most of them 0x0400) set.
- The cell records gain a second set of column lists (below).
- The NPC, object and item spawns become live records (below).
- The trigger lists are unchanged.
- The automap section keeps its size: the `s16` width and height, one byte per cell (0x80 for a cell not seen yet, where `LEVELS.DAT` has 0xFF), then the notes. Nothing follows the notes. An earlier note here about 4–8 KB after them was a misreading of the section offsets.

#### Items on a level's floor *(checked against data and in the game)*

The item section holds `n` items, where `n` is the item count in the header (`s16` at 0x80C), in two tables:

1. `n` × 16 bytes: `s32 x`, `s32 y` (16.16 fixed point, grid units, the same position a spawn gives), then two `u32` that are memory addresses from the running game *(likely)*:
   - **The address of the item's 36-byte record:** 0x00201B58 + 0x24 × *index*.
   - **The address of its type's `OBJECTS.DAT` record (0x41 bytes):** 0x0005FD05 + 0x41 × *type*.

   Both formulas hold for every item in both saves that have items, across six types. Whether the game reads them back or sets them again on loading isn't known, so a writer should store them as the formulas give.
2. `n` × 36 bytes: `u16` 0, `u16 cell` (= *y* × level width + *x*), `s16 type` (the `OBJECTS.DAT` item), then bytes that were 0 apart from `u16` 0x0114 at +18 in every item seen (meaning unknown).

**Writing a floor list *(checked against the game's own bytes)*.** To change the list:
1. Set the item count in the header.
2. Write the two tables: items that are still there keep their bytes; a new one gets the fields above.
3. Add the change in size to the prefix offsets of the trigger and automap sections.

Nothing else in the file depends on the items. Replaying the potion steps this way gives exactly the game's next file in the prefix, the header and everything from the item section on:
- baseline + drop gives the "dropped" file
- "dropped" − pickup gives the "picked up" file

The NPC and object sections change between any two saves by themselves (run-time state), so they were left out of that comparison.

**Saves written by the remake load in the game *(checked in the game)*.**
- A copy of a quick save with a potion of speed added to `LEV001.DAT` and taken out of a backpack loaded from the Load screen. The potion lay on the floor at the given spot, the backpack slot was empty, and the game's own next quick save held the potion exactly as written.
- A save the remake made in Play also loaded: it held a picked-up potion put back in the backpack, an empty floor and a new position. The game started at that position, with the potion in the backpack.

**Angle *(observed)*.** Angle 180 shows W on the game's compass (the quick start, facing the bar), 270 shows S, and 0 shows E. So 0 and 180 are opposite, as the remake has it; whether 90 is N is not checked.

**Round trip.** `Runtime/Formats/SaveFolder.cs` keeps each file as its bytes and changes only known fields in place. Reading and writing back every save folder on hand gave identical bytes for every file: the shipped quick start, a quick save from level 0, and five step saves. The check is `SaveFolderChecks.RoundTrip`.

How the list changes, from five quick saves of the sandboxed game taken a step apart on level 1 (no spawned items there):

| Step | Item list in `LEV001.DAT` |
|---|---|
| Baseline | 0 items, 9,110 bytes |
| Potion of speed (type 64) taken from a backpack onto the cursor | unchanged |
| Potion dropped on the floor | 1 item: type 64 at (6.6669, 3.6411), cell 45 (3 × 13 + 6); the file grows by 52 bytes |
| Potion picked up again | 0 items: the entry is deleted and the file is the baseline size again |

On level 0 of the other save, the 27 items are the 27 spawns of `LEVELS.DAT` in spawn order, with the same positions to the last bit.

So **the floor list is the whole truth**. The game does not mark picked-up spawns; it deletes them from the list. A dropped item is added at the end, with its exact position. There is no stable id: an item's index changes when one before it is taken.

#### Cell records and doors *(checked in the game)*

The layout:
1. A first set of *width* column lists (for each column, `s16 n` then `n` × 16-byte records): every record except the doors.
2. A byte, 0 in every file seen (levels.md calls it "moving doors").
3. A second set of *width* column lists in the same form: the **doors** (kind 1), each under its own column, in their `LEVELS.DAT` order.

When the game reads a level from `LEVELS.DAT`:
- it moves every door into the second set: all 43 on level 18, and the 4 on level 0;
- it sets flag 4 (enabled) on every exit (kind 8): all 8 exits of levels 0, 1 and 18.

A level read back from a level file keeps its records as stored.

**Door state.** A door's state is its position byte (+6).
- In `LEVELS.DAT` it is 8 (closed).
- On level 18, stepping onto the floor trigger before the portcullis at (2, 5) raised it, and the next quick save had 0 there. That was the only change in the cell records.
- The remake reads a position below 4 as open *(guessed threshold; 1–7 would be a door caught moving)*. It writes 0 or 8.

Both directions were checked, each a quick save (sandbox only):
- **Remake → game.** The remake opened the door the same way in Play and saved. In the game the portcullis was up, and the game's next quick save kept position 0 with byte-identical cell records.
- **Game → remake.** The game's own save with the door open, given to the remake, opened that door in Play and no other.
- **Closing.** Closing the door in the remake and saving changed exactly one byte of the game's file, the position, to 8.

#### NPCs *(checked against data and in the game)*

All positions, then all records, with no count (the header's NPC count is used):

1. `n` × 16 bytes:
   - `s32 x`, `s32 y` (16.16, grid units)
   - address of the NPC's record: 0x002084D0 + 0x2E × *index*
   - address of its `NPCS.DAT` record (0x58 bytes): 0x0005DAF4 + 0x58 × *type*

   Both addresses hold for all 27 NPCs seen, on two levels.
2. `n` × 0x2E bytes:

| Offset | Type | Field |
|---|---|---|
| +0 | `u16` | angle in degrees: (360 − 45 × spawn facing) mod 360 for an NPC that hasn't moved (facings 0–4 and 6 seen); the game keeps it up to date as NPCs turn |
| +2 | `u16` | cell: *y* × width + *x*, kept in step with the position when an NPC moves |
| +4 | `s16` | type (`NPCS.DAT`) |
| +6 | `u16` | animation frame *(likely)*: 0–6, changes from save to save; 0 after a kill |
| +8 | `u16` | a running tick count *(likely)*: grows between saves, near-equal for NPCs of one level; a killed NPC's stops |
| +14 | `u32` | flags: starts as the type's "flags given to new NPCs" (`NPCS.DAT` 0x48); bits below |
| +18 | `u16` | 0xD4 for every NPC (a height? *unknown*) |
| +36 | `s16` | state: 0 idle, 2 fighting the party, 3 dead *(seen in the game)* |
| +38 | `s16` | hit points: rolled when the game first reads the level, 0 or less once killed (0, −1 and −3 seen) |
| +40 | 6 bytes | 0xFF ×6 |

Bits seen in the flags (as a `u32`):
- **0x20000000:** a fighting type, idle (drow fighters, gnolls, bugbears and the other monsters start with it).
- **0x10000000:** replaces 0x20000000 once the NPC has noticed the party (the gnolls and the bugbear that came at it).
- **0x40000000:** walking human.
- **0x08000000:** innkeeper, captain and the other talking types.
- **0x80000000:** the "T/F" types, the level-4 innkeeper and other scripted ones.
- **0x00000800:** killed *(seen in the game)*. Set together with state 3.
- **0x02000000:** not in the level. The game sets it when it loads the level *(seen in the game)*:
  - on every NPC whose hit points are 0 or less and which wasn't killed (two gnolls given 0 and −5 in a test copy were gone, and only the bugbear behind them attacked);
  - from the plot state for some: the innkeeper of level 1 had it when flag 69 was set, and he wasn't behind the bar. The level-4 innkeeper had it in the game's own fresh file.

  The remake's first fresh files wrote 0 hit points, so the game set this bit on every monster of a level they built (all drow fighters of level 0, all hook horrors of level 18) and those monsters weren't there. That's fixed: fresh files now roll hit points (below).

**Hit points of a new NPC** *(guessed from data)*: in the game's own fresh files of levels 4 and 18 (80 monsters of five types) every value is even and lies within 2 × (hit dice)d8, with means close to that (gnolls, 2 dice: 10–32; bugbears and derro, 3: 8–44; hook horrors, 5: 24–58). Types with no hit dice, and the 0x80000000 types, had 0. `LevelSave.RollHitPoints` rolls that.

##### Killed and moved NPCs *(seen in the game)*

On a copy of a save (black-box), the party was put on level 4 by a gnoll and fought: the fighter's and the cleric's weapons were each clicked, then the gnoll. Quick saves before and after the fight differed only in the NPC records and in seen bits (the item and object sections were unchanged: nothing was dropped). Two gnolls and a bugbear had died:

| | before | after |
|---|---|---|
| state (+36) | 2 (the one fighting) or 0 | 3 |
| hit points (+38) | 18, 26, 32 | 0, −3, −1 |
| flags (+14) | 0x10000000 | 0x10000800 |
| frame (+6) | 2 or 0 | 0 |

A dead NPC stays in the list, in its place, where it died: the two that came over had moved, their positions and cell (+2) changed and their angle kept (in a second fight, recorded in DOSBox-X, the same three turned on the way: see [lab.md](../lab.md#status-2026-12-11)). Loading that save and quick-saving again left the three records as they were.

The remake (`LevelSave.Npcs`, `LevelSave.SetNpcDead`, `ProgressSave`):
- **Reads:** each NPC's place, facing, killed (flag 0x800 or state 3) and gone (flag 0x02000000). Dead and gone NPCs aren't drawn, can't be talked to and don't block the way.
- **Writes a kill** as the game does: state 3, frame 0, flag 0x800, hit points 0 if they were above. There is no combat in the remake yet; `LevelPlay.Kill` is what it will call.
- **Game → remake:** the game's after-fight save, given to the remake, drew 28 NPCs, leaving out the three killed and the gone innkeeper, with the others where the game had them.
- **Remake → game:** in that Play, `Kill` on gnoll 28 saved a level file 3 bytes different from the game's (+15, +36, +38 of that record). Loaded in the sandboxed game, the gnoll stayed dead: its record was byte-identical in the game's next quick save, while the gnolls and bugbear around it came at the party.
- **Fresh files:** a remake-built `LEV004.DAT` with rolled hit points, loaded in the game with the party by the same gnoll: the gnoll attacked at once ("GNOLL SWINGS AND MISSES"), and the game's quick save had no 0x02 bit except on the level-4 innkeeper, as in its own fresh file.

#### Objects *(checked against data and in the game)*

An `s16` count, then all positions, then all records:

1. `n` × 16 bytes:
   - `s32 x`, `s32 y` (16.16, grid units)
   - address of the object's record: 0x00204588 + 0x24 × *index*
   - address of its `INIT` object type (10 bytes): 0x000681EC + 10 × *type*
2. `n` × 0x24 bytes:

| Offset | Type | Field |
|---|---|---|
| +0, +2, +4 | `u16` ×3 | angle (as for NPCs), cell, type |
| +6 | `u16` | animation frame *(likely)*: 0 when built, 1 on level 0's objects 121–132 after the game had run a moment |
| +12 | `u16` | 0x10 on level 1's two type-2 objects, 0 on everything else; types 0, 1 and 2 have identical `INIT` records *(unknown)* |
| +18 | `u16` | height: 0xD4 less the `INIT` stacking heights (+7) of the objects listed **before** it at exactly the same spot. All 8 stacked objects on level 1 fit (for example, an object on a type-1 object, stacking height 76, has 0xD4 − 76 = 0x88) |
| +32 | `u16` | 0x40, or 0 for types whose `INIT` height offset (+8) is 0. The 20 types with offset 191 haven't been seen |

On level 0, all 133 objects of the user's quick save are exactly as these rules give from the spawns.

#### The automap *(seen in the game)*

What the game's automap screen shows comes from the cells, not from the automap section:
- **Cell bit 0x0400** (second byte, mask 0x04): the cell is mapped. The game sets it on every cell it has shown the party and keeps it.
- **Cell bit 0x0040** (first byte, mask 0x40): seen in the current frame, as [levels.md](levels.md) says. Many cells saved with it have it cleared again in the next save.

How it was checked, on level 4 (outdoors) in the sandboxed game, from one quick save:
- **Unchanged (control):** the map showed the area the party had seen.
- **Every automap byte set back to 0x80, cell bits kept:** the same map.
- **Every 0x0400 bit cleared, automap bytes kept:** only the party's current view was on the map.
- **Bits written by the remake:** with the bits cleared, the remake marked a strip of cells it had walked through (x 39–51, y 20–22) and its own cell. The game's map showed that strip, apart from the party's view.

The automap section's bytes *(partly unknown)*: 0x80 for a cell the game hasn't recorded yet, otherwise a value that depends on the cell's wall type and where it is:
- **Open cells:** 0x2E on the outdoor levels 0 and 4, 0x2F on levels 1 and 18.
- **Walls:** mostly 0x01, sometimes 0x02, 0x03 or 0x04. One wall type can get 0x01 and 0x03 on the same level, so it may record which faces were seen *(guessed)*.
- **Wall type 63:** 0x2E on level 4 for all its cells, seen or not.

The game fills these bytes in itself, and the map doesn't need them. The remake passes them through and leaves them at 0x80 in files it builds.

The remake (`LevelSave.MappedCells`, `LevelSave.SetMapped`, `ProgressSave`):
- **Bits it sets:** 0x0400 on every cell the party has stood in and on that cell's eight neighbours. It never clears one.
- **Why that's an approximation:** the game maps everything in view. The remake has no view model, and the game extends the map itself once it runs the save.
- **Level files:** a level the party has been on now gets a level file, as the game writes one for every level it has been on.
- **Reading:** the remake doesn't read the bits back, because it has no map screen. Loading a save keeps them.

#### A level the game hasn't saved *(checked in the game)*

`LevelSave.FromLevel` builds the file the game would write for a level straight after reading it from `LEVELS.DAT`. It sets out the parts in sequence, because the `LEVELS.DAT` prefix can't be trusted:
- header (0x81A set to 1) and cells unchanged
- cell records with the doors moved to the second set and every exit enabled, as the game does
- NPCs, objects and items as above from the spawns, with frame, tick count and state at 0, and hit points rolled for the fighting types
- triggers unchanged
- automap all unseen

The checks:
- **Against data.** It builds all 56 levels of M. For levels 0, 1 and 18 it gives the size of every section of the game's own fresh files, and the cell records, items and triggers are byte-identical (level 0's objects too). Every other difference is run-time state: seen bits, the automap, frames and tick counts, NPCs that walked, and level 1's object +12. The check is `SaveFolderChecks.FreshLevel`.
- **In the game.** A copy of the quick start (no level files) was given a built `LEV000.DAT` with one helm (type 163) added to its floor at (30.5, 15.6). The party stood at the inn door. Walking out took it to level 0 at (30.5, 14.5), and the helm lay ahead. The game's next quick save had a `LEV000.DAT` whose cell records, objects, items (with the helm) and triggers were byte-identical to the built file. The header and automap differed only where the party had looked, and the NPCs only in frames, tick counts and the 0x02 flag bit above (set because that file had no hit points; see the NPC flags).

The remake now uses this when it saves a level whose items changed and the save it started from has no file for that level (`ProgressSave`, through `LevelLoader.FreshSavedLevel`). 

**Checked from Play, then in the game.** The remake started from the shipped quick start, which has no level files.
1. The party took the inn door's exit to level 0.
2. E (`UseFacing`) picked up the nearest item: type 115 at (32.375, 14.375), list index 8.
3. The item was dropped half a cell ahead, at (31.7, 14.875).
4. Saving (F5's `Save`) wrote `LEV000.DAT`: 27 items, without the picked-up entry and with the dropped one at the end, in 29,952 bytes (one item fewer, one more).

That save folder was copied to a slot of the sandboxed game and loaded from the Load screen. The game started on level 0, and its next quick save had:
- the same 27 items in the same order; the item section, cell records and triggers were byte-identical
- objects that differed only at +6 on objects 121–132 (0 → 1, an animation frame *(likely)*)
- NPCs, header and automap that differed in the run-time fields described above
- the party position snapped from (31.7, 14.375) to the cell centre (31.5, 14.5)

#### Items carried *(checked in the game)*

Carried items are in the character records (see below): each slot holds an `OBJECTS.DAT` type, or −1. Taking the potion out of the second party member's backpack slot 4 turned that `s16` from 64 into −1 (`SAVE.DAT` offset 0x2F6D + 0x41C + 0x40 + 2 × 4). The item on the cursor is an `s16` type at state block + 0x2F37, the first 2 bytes of the "item on the cursor" field: −1 when empty, 64 while the potion was held.

#### Plot flags *(checked in the game)*

The first 32 bytes of the state block hold 256 flag bits: flag *n* is bit *n* mod 8 of byte *n* / 8, **lowest bit first** (flag 21 = byte 2, mask 0x20). These are the same numbers the conversations test (`dialogue.json`'s `flag`).

How it was checked:
1. The innkeeper's conversation, at the start of the quick start, branches on flags 69, 52, 22 and 21 in turn.
2. A copy of the quick start with only byte 2 mask 0x20 added was loaded in the sandboxed game, and the party talked to him. He said his flag-21 line: "Stay not a moment longer. I cannot give you your reward while the town yet suffers…".
3. Read highest bit first, that bit would be flag 18, which his conversation doesn't test.
4. Control: a copy with byte 8 mask 0x04 added (flag 69 if read highest bit first) gave the ordinary line of the "nothing set" path, so the game didn't see flag 69.
5. With byte 8 mask 0x20 (flag 69, lowest bit first) the game behaved differently: the opening speech didn't play, and the innkeeper wasn't behind the bar.

Other flags seen:
- The shipped quick start has flag 128 set.
- The opening speech in the inn sets flag 129.

The conversations use flags 0–89; 128 and up are set by other things.

Other bytes that changed in those steps *(unknown)*:
- state block + 0x2EEC: 1 → 2 (item on the cursor) → 0 (dropped) → 2 (picked up)
- state block + 0x2EF4: 0 → 1 while the potion lay on the floor
- the clock words, every time

#### How this was observed

Black-box only:
- The game folder was copied into a scratch folder. `game.gog` was mounted read-only from its own place.
- DOSBox ran the copy, so every save was written to the copy. The original saves were never opened for writing.
- Keys and mouse clicks were posted to the DOSBox window, and screenshots were taken of that window only.
- The quick start (`SAVE01`) was loaded, then quick-saved with S after each step.
- Each save folder was copied off and compared byte by byte with a small script. The user's own quick save (`cloud_saves/SAVE00`) was only read.

## *Stone Prophet*

The same, with a state block of 0x36EC bytes, effect records of 0x10 + 0x2C, and 8 bytes of version text at the end.

## *Strahd's Possession*

9,288 bytes if no effects are active.

| Part | Size |
|---|---|
| Name | 50 |
| Plot flags | 32 |
| Level, x, y (16.16), angle | 4 × 4 |
| State | 2 + 2 + 4 + 2 |
| Ticks, clock | 4 + 4 |
| Held item, a bit | 2 + 1 |
| Party | 4 × 0x248 |
| Effects: `u32 n`, then `n` records | 4 + n × 0x16 |
| State, game time | 8 + 4 |
| 62 containers, each `capacity` × `s16` items and 1 byte of slot bits | varies |
| State | 4 + 4 + 15 |
| Built-in characters | 10 × 0x248 |
| State | 16 |

## Character record

0x41C bytes in M and P, 0x248 in S. The first 0x6A bytes are the same in all three.

| Offset | Type | Field |
|---|---|---|
| 0x00 | `char[16]` | name |
| 0x10 | `u16` | status; 0x8000 = slot empty (M, P: or dead) |
| 0x12 | `s8` | portrait *(likely)* |
| 0x13 | `u8` | sex *(likely)* |
| 0x14 | `u8` | race |
| 0x15 | `s8[3]` | classes, −1 = none |
| 0x1A | `u8` | alignment |
| 0x1B | `s8` | base armour class |
| 0x1C, 0x1E | `s16` ×2 | hit points, maximum |
| 0x20 | `s16[3]` | level in each class |
| 0x26 | `u32[3]` | experience in each class |
| 0x32 | `u8` ×12 | strength, dexterity, constitution, intelligence, wisdom, charisma: base and current value of each |
| 0x3E, 0x3F | `u8` ×2 | exceptional strength, base and current |
| 0x40 | `s16[12]` | backpack items, −1 = empty |
| 0x58 | `s16[2]` | rings *(likely)* |
| 0x5C | `s16[2]` | right and left hand |
| 0x60–0x68 | `s16` ×5 | body (armour, cloak or robe: they share it, *observed*), head, neck *(likely)*, shoulder (quiver), wrists (bracers, gauntlets) |
| 0x6A | 8 rows | mage spells, then 8 rows of cleric spells: 18 bytes a row, or 10 in S |

THAC0 is a `u8` at 0x18A (M, P) or 0x10A (S). After it come timers and lasting effects: 58 in M and P, 26 in S.

### Reading a character (M) *(checked against data)*

Checked with `tools/save_dump.py` on two saves of M, the shipped quick start and a quick save.

- **Where the records are.** The party is at 50 + 0x2F2F + 12 = 0x2F6D. The built-in characters are the 9 records just before the last 0x10 bytes of the file, so they can be found without the container capacities. The ninth built-in record is all zeros.
- **Empty party slot:** status 0x8000 and every other byte 0xFF.
- **Anchors that agree:**
  - Drizzt, built-in 4: race 8, class 2, level 15, 2,250,000 XP, abilities 13, 20, 15, 17, 17, 14, alignment 4.
  - The quick-start save, titled "elf fighter/mage, human cleric", holds a race 5 with classes 0 and 4 and a race 0 with class 3.
- **Names *(likely: each list is in the order that matches every anchor)*.** In the text file `T` (see [text.md](text.md)):
  - race *r* is entry 15 + *r*: human, half-elf, halfling, gnome, dwarf, elf, centaur, kenku, drow
  - class *c* is entry 24 + *c*: fighter, paladin, ranger, cleric, mage, thief
  - sex *s* is entry 30 + *s*: male, female
  - alignment *a* is entry 32 + *a*: lawful good, lawful neutral, neutral good, true neutral, chaotic good, chaotic neutral

  Drizzt comes out as a male chaotic good drow ranger. The built-ins' races match their portraits and gear: a kenku face, a centaur wearing centaur armour, a bearded dwarf and gnome. Dialogue tests number these lists differently (see [scripts.md](scripts.md#who-speaks)).
- **Sheet labels** in `T`: entries 50–55 are STR, DEX, CON, INT, WIS, CHA, then AGE, A.C., LEV, LEVS, H.P., TOTAL XP, XP TO NEXT LEVEL, LEVEL (56–63).
- **Item slots** hold `OBJECTS.DAT` item types: Drizzt holds the scimitars Icingdeath and Twinkle and carries the Guenhwyvar figurine, and a quiver slot holds a quiver.
- **Exceptional strength** is non-zero only with strength 18 (39, 50 and 52 in the samples).
- **Base armour class** is 10 in every sample. The AC from armour is not stored here.
- **THAC0 (0x18A)** is 15 and 16 for the party in the samples and 0 for every built-in character. It looks like it is worked out when a character joins.
- **Status** bits 0x08 and 0x10 are set on two built-ins; their meaning is unknown.
- **Portraits *(likely)*.** `RES1` entries 720 on are single 48 × 80 pictures (palette 0).
  - Entries 720–767 are men's faces (720 + 36 to 39 are drow, 760 a centaur, 761 a kenku), and 768–802 are women's.
  - Men's portrait numbers fit 720 + *portrait*: Drizzt 47 is a drow, the kenku 41 a kenku, the centaur 40 a centaur.
  - Women's portrait numbers point at men's faces that way. 768 + *portrait* gives two women, one of them an elf as the character is. So a woman's portrait is taken as 720 + 48 + *portrait*. Not checked in the game.
  - Later entries repeat the faces in another order, then hold NPC portraits.
  - `RES0` entries 54–57 and 77–81 are sets of 5 to 10 pictures of 48 × 80, with a transparent colour: shrinking rings (blue, pink, green: 54–56 have the same shape), coloured crescents (57), golden swirls (77), bubbles and sparkles (78–81). They are probably spell effects drawn over a portrait. Which spell or state uses which set, the frame rate and whether they loop are not known.
