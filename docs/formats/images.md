# Palettes, sprites, textures and shapes

## Palettes (`COLORS`)

`u8 count`, then `count` × 768 bytes: 256 RGB triples with 6 bits per component (0–63).

**Converting to 8 bits (a convention of this project, not part of the format).** The tools and the engine use `v × 255 / 63` with integer division, which covers the full range: 0 → 0, 63 → 255. The hardware-literal alternative, `v << 2`, tops out at 252. The two give different values, so anything that compares pixels must use the same one.

| Game | Palettes | Which to use |
|---|---|---|
| S | 15 | 0 for sprites, shapes and walls |
| M | 41 | 0 for sprites, portraits and 3D art. Some full-screen pictures need another, not yet identified |
| P | 94 | 2 for common art; area = `wall_set + 4` (see [levels.md](levels.md)); examine picture + 65; dialogue scene = script number + 18 |

## Sprites (type 1)

Eight-byte header, then one continuous compressed stream:

| Type | Field |
|---|---|
| `s16` | number of sprites |
| `s16` | height |
| `u8` | width ÷ 8 |
| `u8` | transparent colour, `0xFF` = none |
| `u8` | compression |
| `u8` | flag |

Each sprite is `height × width` bytes, left to right and top to bottom. A large picture is stored as many sprites of height 1, one per row.

Type 2 has the same header, at the end of the data.

## Fonts (type 2)

In M the type 2 entries are `RES0` 0–10, and all are fonts. Checked on all 11; `tools/res_fonts.py` and the engine decode them identically.
- **Header length 136:** a 128-byte table, then the 8-byte sprite header above (128 sprites, height 11–15, width 8 or 16, transparent `0xFE`, LZSS).
- **The table holds each character code's width:** how far the pen moves after it. Space is 3, `A` is 4 in fonts 0 and 1.
- **Glyph *c* is sprite *c*.** The pixel stream is the same as type 1.
- **On the character screen *(observed)*:** font 0 (white, 8 × 12) writes every text, with each character starting where the previous one's width ends. Font 1 (black) writes the number on the armour class shield.

## The character screen (M) *(observed)*

How it was observed: black-box. I ran the original in DOSBox with the quick-start save, clicked a portrait and took Ctrl+F5 screenshots of both views. Those are 640 × 400, each game pixel doubled across. Then I matched the decoded pictures and text against them pixel by pixel. The engine's version of both views matches those screenshots at every pixel (colour rounding ±1 aside).

- **Layout:**
  - The screen is 320 × 400, in four 80-pixel columns. Party slot *n* is column *n*.
  - An empty slot shows `RES2` 2 (a spider web, 80 × 400).
  - In the quick-start save the party is in slots 1 and 2, so webs fill columns 0 and 3.
- **Every column** draws `RES2` 0 (80 × 400, the statistics background). The paperdoll view draws only its first 114 rows. On top go:

  | What | Where (column-local) |
  |---|---|
  | name, font 0, centred: x = (80 − width) ÷ 2 | y 2 |
  | portrait (48 × 80) | (3, 16) |
  | hit point bar, colour 67, 4 wide, full = 80 tall | x 51, rows 16–95 |
  | `RES2` 6, gold shield; armour class in font 1 at (61, 22) | (56, 16) |
  | `RES2` 7 frame 0, a clock (5 frames, white to red) | (68, 16) |
  | switch box: `RES2` 5 in the paperdoll view; in the statistics view it is part of `RES2` 0 | (56, 67), 24 × 29 |

  Clicking the switch box flips that column between the two views. A right click closes the screen. Esc and clicking a portrait don't.
- **Paperdoll view:**
  - **The mannequin** (`RES2` 12–19, 80 × 182) is at (0, 114). The backpack grid (`RES2` 10, 80 × 104) is at (0, 296): 4 × 3 cells 18 × 34 apart, the item icon at (5, 1) in its cell.
  - **The mage spell book (item 52, icon 0)** shows as `RES2` 11, a gold book 24 × 35, over its whole cell.
  - **Worn pictures are `RES1` entry *icon* + 360, drawn at the mannequin's top left.** Seen for armour 560 and 550, helms 532 and 528, a long sword (400) and a mace (397), all matching pixel for pixel.
    - The left hand's picture (shield 391) is mirrored: pixel x lands on 78 − x.
    - The mannequin is drawn first, then the armour; the shield goes over the armour. The helm and the right hand's weapon overlap nothing else, so their order is not known.
    - *Inferred:* the +360 rule holds across the data. The 17 helm icons 163–179 line up with the 17 helm pictures 523–539, and ring icons 67–72 fall on the empty stubs 427–432 (rings aren't drawn).
- **Statistics view:**
  - **Font 0 throughout.** Class names are joined by `/`. Both value columns use two digits (`09`), and `18/39` for exceptional strength.

  | Line | y | x |
  |---|---|---|
  | classes; `LEVEL` + two spaces + levels joined by `/`; alignment; race and sex | 123, 136, 149, 162 | centred |
  | abilities (labels T 50–55) | 184 + 12 *i* | label 12; values right-aligned to 44 and 67 |
  | `A.C. n` | 260 | centred |
  | `H.P. cur/max` | 274 | centred, but one pixel right: x = (81 − width) ÷ 2 (both characters) |
  | `TOTAL XP`, `XP TO NEXT LEVEL` | 294, 347 | centred |
  | one row per class, 11 apart, centred on 320 (total) and 373 (to next); two classes: 314/325, 367/378 | | class name right-aligned to 34, number to 67 |

  The "to next level" values (14,498, 2,498 and 19,996) are the published AD&D 2nd edition experience tables. Those tables are not in the data.
- **Inferred, not observed:**
  - **Which mannequin each race and sex uses:**
    - 12: a man with a black panther, for drow (Drizzt and Guenhwyvar)
    - 13: a centaur, 80 × 286, which includes its own grid
    - 14: a kenku
    - 15 and 16: a tall man and woman
    - 17 and 18: a short man and woman, for halflings, gnomes and dwarves (19 is a copy of 18)

    The armour of the two quick-start characters hides whether they wear 15 or 16.
  - **Armour comes in pairs of pictures, a tall one and a short one.** The second of each pair starts 19 rows lower, and the short mannequins' heads are 19 rows lower and their fists 18. The engine uses the second picture on short mannequins and lowers helms by 19 rows and weapons by 18.
  - **The hit point bar shrinks from the top.**
  - **The left ability column is current, the right is the maximum.** They are equal in every screenshot.
- **Not known (forks):**
  - **Which clock picture a weight gives.** Both quick-start characters show frame 0, carrying 34 and 69 weight units (`OBJECTS.DAT` +0x30).
  - **Where the quiver, necklace and wrist pictures sit, and in what order they are drawn.** They have figure pictures at *icon* + 360, like the rest. The engine draws them at the mannequin's top left in this order: quiver, body, wrists, neck, head, then the hands. On short figures it lowers them by the fist or head drop. Cloaks and robes come in tall/short pairs like armour. Rings have no figure picture: `RES1` 427–432 are header-only.
  - The equip rules are in [types.md](types.md#equipping-m).

**Header-only entries (M).** Eight type 1 entries in `RES1` (427–432, 481, 583) end right after the 8-byte header and hold no pixels. A decoder that keeps reading takes the next entry's data. Checked: the engine's decoder and `tools/res_sprites.py` agree on all 972 type 1 entries in M's `RES0`, `RES1`, `RES2`, `RES7` and `RES8`, and both skip these eight.

## The play screen and character screen (M) *(likely)*

Found by looking at the pictures with palette 0, and measured from their own black areas.

- **`RES2` entry 95 is the play screen.** It is 320 × 400 pixels, stored as 400 rows. It has:
  - a black 256 × 256 viewport at (32, 4) for the 3D view
  - four black 48 × 80 boxes, the size of a portrait, at (4, 312), (57, 301), (215, 300) and (268, 312)
  - an arrow pad and command buttons
- **The pixel shape agrees with the walls.** On a 4:3 display a 320 × 400 pixel is 5/3 as wide as it is tall, the same texel shape found on level 1's dartboard (see [levels.md](levels.md)). The title screen (`RES0` 11) is also 320 × 400.
- **Not known (forks):**
  - which party slot goes in which box (the engine fills them left to right)
  - where the game writes names and hit points
- **Controls on the play screen** (measured; what each button does is a guess):
  - **Arrow pad:** a 3 × 3 grid at about (134, 289)–(186, 368).

    | | Left | Middle | Right |
    |---|---|---|---|
    | Top | turn left | double arrow | turn right |
    | Middle | turn around left | forward | turn around right |
    | Bottom | strafe left | back | strafe right |

  - **Left of the pad:** a column of four buttons: a list, an arrow into a figure, a parchment marked N (likely the map) and an arrow out of a figure. What they do is not known.
  - **Top corners:** each has a small framed bar above a web emblem. The top-right one, at (292, 3), 26 × 15, is taken as the menu button (your suggestion). What the top-left one does is not known.
- **Cursors *(likely)*.** `RES0` entry 58 holds 14 pictures of 16 × 32:

  | Picture | Looks like |
  |---|---|
  | 0 | a pointer |
  | 1 | a speech bubble with "?" (talk) |
  | 2 | a sword (attack) |
  | 3, 4, 5 | turn left, forward, turn right |
  | 6, 7 | turn around left, turn around right |
  | 8, 9, 10 | strafe left, back, strafe right |
  | 11 | a golden hand |
  | 12, 13 | two small figures (not identified) |

  The movement arrows are the arrow pad's eight. Not in the data: where the view's movement zones are, and each cursor's click point.
- **Observed in the original (DOSBox, black-box).** I drove the game with synthetic key and mouse input and found the cursor in screenshots by template matching against `RES0` 58.
  - **Movement is smooth and continuous** while a key or the mouse button is held: frames 140 ms apart show the room receding gradually, with no whole-cell jumps.
  - **Hovering over the 3D view always shows the pointer.** The arrow cursor appears only while the left button is held.
  - **The held zones are a 3 × 3 grid**, the same layout as the arrow pad: turn left / forward / turn right; turn around left / pointer / turn around right; strafe left / back / strafe right. Boundaries are at 5/16 and 11/16 of the view in both directions (±1/32).
  - **Turning is about 53° per second**, measured on the compass strip. Holding the turn-around zone turns continuously, not a single 180°.
  - **The compass:** W is our yaw 180, N is yaw 270, E is yaw 0.
  - **The opening screen confirms:** the women's portrait offset (+48), and that party slots fill the portrait boxes left to right. HP is a vertical orange bar beside each portrait, with no names. Hand-slot icons sit above each portrait.
  - **The play-screen frame is purple** in the original. Its colours 104–127 show as palette 0's colours 152–175, a shift of +48. Checked pixel by pixel against a DOSBox screenshot: the mean error per pixel drops from 80 to 23, and most of what remains is the empty portrait boxes. What sets the shift (an interface colour option, the party, the area) is not known.
  - **Projection *(observed)*.** First I made a fair comparison: our view rendered at 5:3, in the same pixel layout as the DOSBox screenshot (pixels doubled across), from the save's spot.
    - At equal width the original's whole view was about 0.66 as tall as ours: walls 85 vs 128 pixels, and the painting and chairs the same. It was not only the sprites.
    - The painting was 1.11 times as wide in the original.
    - Both fit one angle of about 82° across and down the 256 × 256 viewport, which the 4:3 display stretches 5/3 wide.
    - With that projection, the painting's height on screen puts the eye at 0.6 of a row (with an eye height of 0.5 it sits 3–5 pixels high).
    - The engine now uses the original projection (82°) and eye 0.6. Sprite scale is unchanged.
  - **Keys:** the left/right arrows strafe (the compass stays put while the view slides), keypad 9 turns right and the up arrow walks.
  - **Movement speed (rough):** strafing about 2.3 cells in 1.5 s, roughly 1.5 cells (5 m) a second. Measured by matching the view against our renders from known spots. Not applied yet (ours walks at 4 m/s).
  - **Outside the inn at night (level 0), a drow fighter attacks at once.** The party could not move toward the buckets of water two cells south of the door. The view was dark red there (meaning unknown), and a green splat with the damage number showed on the portrait that was hit.
  - **Pickup in the original is still not observed.** No item could be reached. The engine's hand-cursor pickup is unconfirmed against the original.
- **`RES2` entry 90 is *not* the character screen.** It has a black 150 × 203 box at (4, 7) and stone text panels. The real character screen is built from 80-pixel columns: see "The character screen" above.

## Walls and tiles (`RES4`)

| | Walls | Floor/ceiling tiles |
|---|---|---|
| M, P (type 5) | `u16 192`, then 64 columns of 192 bytes, top to bottom | 64 × 64 bytes (see the note below) |
| S (type 6) | 64 columns of 128 bytes | 64 × 64 bytes |

Tell them apart by unpacked size: 12,290 and 4,098 bytes (M, P), or 8,192 and 4,096 (S). Whether tiles are stored by row or by column is unconfirmed.

How a level picks its textures is covered in [levels.md](levels.md#drawing-a-wall-type-likely). That includes which wall type face uses which texture, where wall set 0 starts, and which entry a tile number means. All of it is *likely*: inferred from M's data and tested on level 1. The axes of the floor and ceiling tiles are confirmed in the game, but whether a tile is also mirrored or turned 180° is not.

**Tile size in M and P.** The header gives 4,098 as the unpacked size, but each entry's data decodes to only 64 × 64 = 4,096 bytes. The other 2 bytes aren't stored in the entry. A decoder that keeps going to 4,098 reads past the end of the entry into the next entry's header, and on the last tile, which has nothing after it, the data runs out. That is the `RES4` entry that "doesn't decode" in [resources.md](resources.md). Stop decoding a tile after 4,096 bytes, and don't read past the end of an entry. Checked against every tile in M's `RES4` (85 tiles, all LZSS); P not yet checked.

**Wall size in M and P: the 2 extra bytes here are real.** A wall's 12,290 bytes are 64 × 192 = 12,288 pixels plus 2 more, just as a tile's stated 4,098 is 4,096 plus 2. The two cases are different. A wall's extra 2 bytes are stored: they are the leading `u16`, which is 192, the column height. A wall decodes to all 12,290 bytes, with that height first and then the pixels. A tile's extra 2 bytes are the over-count described above and aren't stored. Checked against every wall in M's `RES4` (474 walls, all LZSS, all starting with 192).

## Column shapes (type 6 in M and P, type 7 in S)

Creatures, objects, items and masked wall overlays. Only drawn pixels are stored, as vertical runs.

| Offset | Type | Field |
|---|---|---|
| 0x00 | `u16` | canvas width |
| 0x02 | `u16` | first column present |
| 0x04 | `u16` | last column present |
| 0x06 | `u16` | first row |
| 0x08 | `u16` | last row (about one past the end) |
| 0x0A | `u16[last − first + 1]` | offset of each column's run list, from the start of the shape |

A run list is a series of `u16 end × 2`, `s16 source`, `u16 start × 2`, and ends when the first value is 0. For rows `start` to `end − 1`, the pixel is the byte at `source + row`.

Rows are in a space 192 high (M, P) or 128 high (S, *likely*), the same as the walls. Shapes of 16 bytes or less are empty placeholders.
