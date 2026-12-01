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
| 0x2F | `u8` | kind (see [Equipping](#equipping-m)) |
| 0x30 | `u8` | weight, in half-pounds *(observed)* |
| 0x31 | `s8` | container number |
| 0x34 | `s8` | armour class change when worn *(likely)* |
| 0x35 | `u8` | hands needed *(likely)*: 2 on the quarterstaff, two-handed sword, halberd, composite bow and javelin of lightning |
| 0x36 | `u8` | speed *(likely)* |
| 0x37 | `u8` | magic plus |
| 0x38–0x3A | `u8` ×3 | damage: dice, sides, bonus |
| 0x3B–0x3D | `u8` ×3 | the same against large creatures *(the bonus is unconfirmed)* |

**Armour class *(likely)*.** Byte 0x34 (`s8`) is non-zero only on armour (35 items), shields (6), three helms and the protection items (a ring, bracers, gauntlets, cloaks).
- Its values match the published AD&D table: leather and padded −2 (AC 8), ring mail −3, chain and elven chain −5, banded and bronze plate −6, plate −7, shield −1. The exception is scale mail, −5 here and AC 6 in the rules.
- The magic plus (0x37) appears to make armour and shields better. Drizzt's chain mail (item 349) is −5 with +4, as in his published mithral chain mail +4.
- **The plus counts for any item with a non-zero 0x34** *(observed for a cloak)*. The cloak of protection (−1, plus 2) counts −3 in the original: a cleric with DEX 9 and a shield went from AC 7 to 6 when it replaced his padded armour, and the elf with DEX 18 went from 1 to 3 when it replaced her elven chain mail. The ring of protection has a plus of 0, so it is the same either way.
- **Two-handed items** *(observed)*. While one hand holds an item with 0x35 = 2, the other hand's item doesn't count. A shield next to the composite bow left the elf at AC 1, and taking the bow away made it 0. The manual says items in the other hand are "unavailable". This was seen with the bow in the right hand only.
- The engine also uses the published dexterity adjustment, which is not from the game data. It fits every AC seen: −4 at DEX 18, 0 at DEX 9.

The inventory icon is a `RES1` entry, a 16 × 32 picture *(likely)*. 13 of 14 items checked show what their names say: swords (Twinkle glowing blue), armour, helms, shield, bow, potion, the Guenhwyvar figurine.
- **The mage spell book (item 52)** has icon 0, a sack. The original shows it as `RES2` 11, a gold book *(observed)*.
- **Picture on the character's figure:** `RES1` entry *icon* + 360 (see [images.md](images.md#the-character-screen-m-observed)). Armour has two pictures, *icon* + 360 and the next entry, for tall and short figures *(inferred)*.
- **Weight (+0x30) is in half-pounds** *(observed)*. The original's message bar shows half the value: long sword 8 "WEIGHT:4", mace 20 "10", cloak 2 "1", mage scroll 1 "0.5".

### Equipping (M)

**How the original was observed:** in DOSBox, the quick-start save, by moving items with the mouse on the character screen and reading the screen. The party is an elf fighter/mage and a human cleric. Nothing was decompiled.

**Kinds and slots** *(from data)*. `OBJECTS.DAT` has no class or race mask. The kind byte (0x2F) says where an item is worn:

| Kind | Items | Slot |
|---|---|---|
| 2 | shields | a hand |
| 3 | helms | head (17) |
| 4 | armour | body (16) |
| 5 | rings | rings (12, 13) |
| 6 | necklaces | neck (18) *(likely)* |
| 7 | bracers and gauntlets | wrists (20); a built-in character wears bracers there |
| 8 | cloaks and robes | body (16) *(observed)* |
| 9 | mace, quarterstaff, warhammer: exactly the blunt weapons | a hand |
| 10, 11 | edged and throwing weapons | a hand |
| 13, 15 | sling stones, arrows and bolts | a hand |
| 1 | containers; the two named QUIVER | shoulder (19); built-in characters wear them there |

Kind 0 holds everything else. That includes the bows, crossbow, slings, pick axe and javelin, which have damage dice.

**Seen in the original:**
- **Hands take anything.** A long sword went into the cleric's hand and was drawn there, swapping out his mace. A mage scroll went into a hand.
- **Armour and cloaks share the body slot.** A cloak dropped on the body swapped out the armour. So save slot 18 is not a cloak slot. The manual's areas are head, neck, hands, wrists, shoulder, body and two rings, which fits 18 being the neck.
- **Where on the figure doesn't matter for worn items.** A cloak dropped on the head went to the body, and armour dropped over a hand went to the body.
- **An item that isn't worn goes to the hand it is dropped on, or else the right hand.** A shield dropped on the empty left fist went to the left hand. A shield, then a scroll, dropped on the head each went to the right hand, the second one swapping out the first.
- **A shield is accepted next to a two-handed bow**, but it doesn't count (see above).

**From the manual** (the class pages and "Character Mannequins"):
- Clerics use mace, flail, staff, sling and war hammer.
- Mages use dagger and staff, and cannot wear armour.
- Fighters, paladins, rangers and thieves use all weapons.
- A centaur wears only centaur armour, and a kenku only kenku armour. No other race can wear kenku armour.
- Up to two rings go on the hand pictures. The neck takes amulets.
- A weapon a class can't use is held "in hand" but not "ready".

**From AD&D 2nd edition** *(inferred; neither the data nor the manual says)*:
- Mages and thieves use no shields.
- Thieves wear only leather, padded or elven chain armour.

**The engine** (`EquipRules`):
- It routes drops as observed.
- It checks the rules above. A multi-class character may use what any of their classes may.
- It refuses a class-illegal equip; the item stays where it was.
- **Fork:** the original was seen to *accept* the cleric's long sword. A setting (`enforceClassRules`) turns the class checks off, which gives the original's behaviour for hands. Whether the original refuses armour on a mage was not seen: the quick start has no pure mage.
- Matching items to the manual's weapon lists (DAGGER, STAFF, SLING, FLAIL, MACE, HAMMER; LEATHER, PADDED, ELVEN CHAIN; CENTAUR, KENKU) uses the item names, because the data has no such field.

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
