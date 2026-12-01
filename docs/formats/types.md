# Type tables

## Shape numbers

Every 3D object is drawn with a shape from `RES3`:

```
shape = kind_base + type_base + frame × views + view
```

`kind_base` values are `u16` in `INIT`:

| Kind | Offset (S) | S | Offset (M, P) | M | P |
|---|---|---|---|---|---|
| NPC | 0x06 | 0 | 0x0E | 25 | 3 |
| Object | 0x08 | 2169 | 0x10 | 1946 | 1565 |
| Item | 0x0A | 3316 | 0x12 | 2726 | 2110 |
| Effect | 0x0C | 4158 | 0x14 | 2976 | 2383 |

Shapes below the NPC base are shared effects.

## Wall sets and tiles in `RES4` (in `INIT`)

Checked in M; P not yet checked. Not in official documentation: these fields were found in the game's own `INIT` and confirmed against the levels (see [levels.md](levels.md#drawing-a-wall-type-likely)).

| Offset (M) | Type | Field |
|---|---|---|
| 0x16 | `u16` | `RES4` entry of floor/ceiling tile 0 (M: 976) |
| 0x2A | `u16` × 15 | `RES4` entry where each wall set starts: sets 0–13, then the end of set 13 |

Wall set *s* is the block of entries from table entry *s* up to, but not including, table entry *s* + 1. The last value equals the tile start. M's values are 0, 130, 177, 227, 277, 317, 357, 427, 517, 657, 759, 819, 896, 946, 976. A block holds both wall textures (type 5) and column shapes (type 6). A level's wall-face texture numbers, and the overlays of its wall switches and locks, count from the start of its set's block.

- **Monsters, M and P:** 6 views. The walk block is 4 frames × 6 views, with views 2 and 4 empty (the back view, 3, is used instead). Attack and death frames follow.
- **Monsters, S:** 8 views, all drawn. The walk block is usually 4 frames, then 8 more.
- **Objects with 16 views** in S use 8 shapes.
- **Objects with 16 views in M also have only 8 pictures** *(inferred from data, not observed in game)*: view v uses picture v mod 8.
  - The bar's pictures turn through half a turn in 22.5° steps: 0 is end-on, 4 the full side, and 5–7 mirror 3–1.
  - A counter block looks the same after 180°.
  - Shapes 8–15 after a 16-view type's base belong to the next type: the bar's are the chair's.

## NPC types (`NPCS.DAT`)

`u32 count`, then records of 0x58 bytes (M, P) or 0x45 (S).

| Offset (M, P) | Offset (S) | Type | Field |
|---|---|---|---|
| 0x00 | 0x00 | `char[20]` | name |
| 0x14 | 0x14 | `u16` | shape base |
| 0x16 | – | `u16` | height *(likely)* |
| 0x18 | 0x16 | `u16` | collision radius, as a fraction of a cell |
| 0x1A | 0x18 | `u8` | views |
| 0x1B | 0x19 | `u8` | walk frames |
| 0x1E, 0x1F | 0x1E, 0x1F | `u8` ×2 | damage dice and sides *(likely)* |
| 0x30 | 0x1D | `u8` | hit dice |
| 0x31 | 0x21 | `s8` | armour class |
| 0x32 | 0x22 | `u8` | THAC0 |
| 0x34 | 0x23 | `u32` | experience value |
| 0x40 | 0x31 | `u32` | resistances (half damage); S: one word for resistances and immunities |
| 0x44 | – | `u32` | immunities |
| 0x48 | 0x35 | `u32` | flags given to new NPCs |
| 0x50 | 0x3D | `u16[4]` | sounds *(likely)* |

## Item types (`OBJECTS.DAT`)

`u32 count`, then records of 0x41 bytes.

| Offset | Type | Field |
|---|---|---|
| 0x00 | `char[40]` | name |
| 0x28 | `u16` | shape base |
| 0x2A | `u8` | views |
| 0x2D | `u16` | inventory icon: `RES1` entry *(likely)* |
| 0x2F | `u8` | kind |
| 0x30 | `u8` | weight *(likely)* |
| 0x31 | `s8` | container number |
| 0x34 | `s8` | armour class change when worn *(likely)* |
| 0x35 | `u8` | hands needed *(likely)* |
| 0x36 | `u8` | speed *(likely)* |
| 0x37 | `u8` | magic plus |
| 0x38–0x3A | `u8` ×3 | damage: dice, sides, bonus |
| 0x3B–0x3D | `u8` ×3 | the same against large creatures *(the bonus is unconfirmed)* |

**Armour class *(likely)*.** Byte 0x34 (`s8`) is non-zero only on armour (35 items), shields (6), three helms and the protection items (a ring, bracers, gauntlets, cloaks).
- Its values match the published AD&D table: leather and padded −2 (AC 8), ring mail −3, chain and elven chain −5, banded and bronze plate −6, plate −7, shield −1. The exception is scale mail, −5 here and AC 6 in the rules.
- The magic plus (0x37) appears to make armour and shields better. Drizzt's chain mail (item 349) is −5 with +4, as in his published mithral chain mail +4.
- **Unclear (fork):** the cloaks of protection hold −1 with a plus of 1 or 2, and the ring of protection −1 with 0, so how a cloak's or ring's plus counts is not known. The engine applies the plus to armour and shields only.
- The engine also uses the published dexterity adjustment, which is not from the game data.

The inventory icon is a `RES1` entry, a 16 × 32 picture *(likely)*. 13 of 14 items checked show what their names say: swords (Twinkle glowing blue), armour, helms, shield, bow, potion, the Guenhwyvar figurine.
- **The mage spell book (item 52)** has icon 0, a sack. The original shows it as `RES2` 11, a gold book *(observed)*.
- **Picture on the character's figure:** `RES1` entry *icon* + 360 (see [images.md](images.md#the-character-screen-m-observed)). Armour has two pictures, *icon* + 360 and the next entry, for tall and short figures *(inferred)*.
- **Weight (+0x30):** the unit looks like half-pounds: long sword 8, chain mail 80, shield 20, against the published 4, 40 and 10 lb *(inferred)*.

Kind 12 is a key *(likely)*: all 18 kind-12 items in M are named "… KEY", and every lock's key item is one of them.

An item lying on the floor is drawn with shape *item base* + *shape base* (view 0) from `RES3`. Item and object shapes stand on row 127 of the 192-row shape space *(likely)*: 203 of M's 248 item shapes have row 127 as their lowest drawn row. NPC shapes stand on row 191.

## Object types (in `INIT`)

| | M, P | S |
|---|---|---|
| Count (`u16`) at | 0x5C | 0x24 |
| Record | 10 bytes | 7 bytes |
| Shape base (`u16`) | +0 | +0 |
| Views (`u8`) | +4 | +4 |
| Frames (`u8`, 0 = static) | +5 | +5 |
| Stacking height (`u8`) | +7 | – |
| Height offset (`s16`) | +8 *(likely)* | – |

Drawing objects and NPCs *(likely)*:
- **Object height offset.** This is inferred from M's data and checked only in renders. The offset (+8) appears to be how many rows the shape is lowered, negated.
  - 163 types have −64. Their shapes end on row 127, so −64 puts them on the floor.
  - 20 types have 0, and their shapes end on row 191 already.
  - 17 types have 191, and their shapes start at row 0. These hang from the ceiling (stalactites, lamps). On two-row levels they hang from the top of the upper row.
- **NPC placement.** An NPC's 104-wide canvas is centred on its spawn and stands on row 191. Flyers are drawn higher in the shape itself.
- **NPC types with no body.** Five types have 0 views or radius 0, are spawned in M, and are left undrawn: Drizzt, Matron Mother, Galeb Duhr and two priestesses. They look like script characters.
- **Views and facing.** A spawn's facing (0–7) appears to be a heading of facing × 45°, clockwise from y + 1. Views are evenly spaced, view 0 is the front, and the view number rises clockwise seen from above. The view shown is the angle between the heading and the direction to the viewer, divided by 360° ÷ views and rounded.
  - **Evidence for facing:** 11 of the 14 NPCs standing against exactly one wall face away from it.
  - **Evidence for the view order:** a Gnoll's six views show it facing the viewer, facing the viewer's left, a three-quarter back view facing left, its back, then the same on the right.
  - **Checked in renders:** level 1's bar and bench are rows of 16-view pieces. They come out whole from the front and from the side. With the opposite rotation, the bar shows its back to the stools.
- **Empty views.** The pattern varies among six-view NPC types in M:
  - 18 draw all six views.
  - 13 leave views 2 and 4 empty, as above.
  - 18 draw only views 0, 1 and 5.

  For an empty view, the engine uses the nearest drawn view, preferring the one towards the back. Spider Mage draws only views 2–4.
- **Facing checked in the game (level 1).** The innkeeper faces you from everywhere you can stand: the bar blocks the way behind it. He is one of the types that draw only views 0, 1 and 5, so he never shows a back. Sprites are not plain billboards: the 16-view bar pieces only join into one counter when each piece turns with its facing.
- **Collision.** Checked in the game: the bar, tables, chairs and other objects block the player. The size each one blocks is *inferred*:
  - **NPCs:** the radius at 0x18 is taken as 1/65,536ths of a cell (like spawn fractions). 80 of M's types have 28,466 (0.43 of a cell); the rest have 0.
  - **Objects:** object types have no size field. Each object blocks a circle as wide as its widest drawn view. A bar piece is a thin slice from the front and the bar's full depth from the side.
  - **Hanging objects** (height offset 191) don't block.

Object types have no names. Effect types are 7-byte records: shape base at +0, views at +4, frames at +5.
