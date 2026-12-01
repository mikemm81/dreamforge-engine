# HD texture overrides

The engine can draw your own upscaled art in place of the originals: wall, floor and ceiling textures, sprites (NPCs, furniture and objects, items), and the 2D art of the screens (portraits, item icons, the paperdoll, the character and play screens, cursors). This is for personal use. **The HD folder holds game art: it lives outside this repository and must never be committed.**

## Where the folder is

- **If `data-path.txt` has a `<game>.hd` line, that folder is used**, for example:

  ```
  menzo.hd = D:\Games\menzo_hd
  ```

- **Otherwise it is the game folder's name plus `_hd`, next to it.** For example, `menzo.install = D:\Games\menzo` gives `D:\Games\menzo_hd`.

The Unity console shows the folder in use on the `[HD]` line when overrides load. In the inspector, **LevelWalk → HD textures → Hd Overrides** switches them off.

## Layout and names

```
<HD folder>\
  originals\RES4\   exported originals, to upscale from (the engine never reads these)
     10.png  11.png  ...  996.png
     level 01 textures.txt    where each entry is used
  RES4\             your upscaled files: the engine reads these
     19.png  ...
  originals\RES3\   exported sprite originals (with transparency)
     1048.png  ...  level 01 sprites.txt
  RES3\             your upscaled sprites: the engine reads these
```

- **One file per `RES4` entry,** named `<entry number>.png` with no leading zeros, e.g. `19.png` or `996.png`.
- **Any size works.** Keep the original's shape: walls are 64 × 192 (one half of a face), tiles 64 × 64. The engine maps the file onto the same face with the same coordinates, using smooth filtering.
- **Keep transparency** in masked walls and overlays (dartboard, banners), which are drawn with cut-out transparency.
- **Partial sets work.** Only entries with a file in `RES4\` change; everything else stays original.
- **Changes need a restart:** new files are picked up when Play starts.

## Sprites (`RES3`)

- **One file per `RES3` entry,** named `<entry number>.png` in `RES3\`. Keep the transparency.
- **Multi-view sprites:** every view of a sprite is its own entry. An NPC has 6 views, chairs and tables 8, the bar pieces 16, and each view is a separate picture. The export's list says which thing and view each file is ("NPC 50 INNKEEPER, view 0 of 6"). View 0 is the front, and views go clockwise seen from above.
- **Shared entries:** one entry can serve several things, so replacing it changes all of them. The list shows every user.
- **Size:** any. A sprite keeps its original size in the world, collision and click area, all worked out from the original picture. The HD file only adds detail.
- **What's drawn:** only frame 0 (standing still), since nothing is animated yet.
- **Export:** right-click **LevelLoader** in Play mode and choose **Export this level's sprites for HD**. It writes `originals\RES3\` and `level NN sprites.txt`.

Level 1 draws 95 sprite pictures, among them:

| Entries | What |
|---|---|
| 1048, 1049, 1053 | the innkeeper (front and two three-quarter views; his other views are empty) |
| 1958–1965 | a table (object 78, 8 views) |
| 1966–1981 | the bar pieces (16 views) |
| 2577–2592 | object types 181 and 182 (8 views each) |

## Screens, portraits, icons and cursors (`RES0`, `RES1`, `RES2`)

Everything the interface draws from game art can be overridden the same way, one picture per file:

```
<HD folder>\
  RES0\   cursors, portrait effects (fonts only if switched on, see below)
  RES1\   item icons, pictures worn on the paperdoll, portraits
  RES2\   character screen parts, mannequins, play screen
```

**Names:**
- **An entry that holds one picture:** `<entry>.png`, e.g. `RES1\40.png` (the long sword's icon) or `RES2\95.png` (the play screen).
- **An entry that holds several pictures:** `<entry>_<frame>.png`, counting from 0. This covers the cursors (`RES0\58_0.png` is the pointer, `58_11.png` the hand), the clock (`RES2\7_0.png` … `7_4.png`), the portrait effects (`RES0\54_0.png` …) and font glyphs.

The export's manifests use the same names.

**What uses what:**

| Where | Pictures |
|---|---|
| Character screen | `RES2` 0 (statistics column and top of the paperdoll view), 2 (empty slot, spider web), 5 (switch box), 6 (AC shield), 7 (clock), 10 (backpack grid), 11 (spell book), 12–18 (mannequins); `RES1` portraits, item icons and worn pictures |
| Paperdoll | worn picture = `RES1` *icon* + 360. Armour, cloaks and robes have a second picture (*icon* + 361) for short figures |
| Play screen | `RES2` 95 (frame, buttons, arrow pad); portraits from `RES1` |
| Portraits | `RES1` 720–767 (men), 768–802 (women) |
| Cursors | `RES0` 58, frames 0–11 |
| Portrait effects | `RES0` 54–57, 77–81 |

**How overrides are drawn:**
- **Any size works.** Each picture keeps its original place and size on screen, and its click area comes from the original. The HD file only adds detail.
- **Partial sets work.** Only pictures that have a file change.
- **Keep the transparency** for icons, worn pictures, mannequin parts and cursors.
- **The character screen** is composed at 4 × 320 × 400 once any of its art has an override (**CharacterScreen → Hd Scale**). Pictures without a file are drawn as blocks of their original pixels, so they look exactly as before.
- **The play screen** (`RES2\95.png`) is used as it is. Its 256 × 256 viewport area is cut out so the 3D view shows through. The export writes it with the purple frame colours the original shows (colours 104–127 shifted by 48); start from that.
- **New files are picked up when Play starts.**

### Fonts are not overridden by default

`RES0` 0–10 are the game's fonts, 8 to 12 pixels high. An upscaler that invents detail makes them look worse, so **the engine always draws text from the original glyphs**:
- The export still writes them, one file per glyph (`RES0\0_65.png` is "A" of font 0). The manifest flags each one as `FONT … FLAGGED`.
- Files for them in `RES0\` are ignored unless you switch on **LevelWalk → HD textures → Hd Fonts**.

### Exporting all of it

In Play mode, right-click **LevelLoader** and choose **Export ALL remaining art for HD (RES0, RES1, RES2, RES7, RES8)**. Every picture goes to `originals\<RES>\` as PNG with transparency, in palette 0, the one the engine draws them with. Each folder gets a `manifest.txt` listing, for each file: size, transparency, whether the engine draws it, and what it is (item names, portrait numbers, cursor names, character-screen parts). Blank pictures (empty font cells, empty frames) are skipped.

*Menzoberranzan*:

| File | Entries | Pictures | Size | Notes |
|---|---|---|---|---|
| `RES0` | 109 | 1,231 | 1.1 MB | 896 of them are font glyphs (flagged); 560 blank pictures skipped |
| `RES1` | 629 | 629 | 1.1 MB | 8 entries are header-only and have no picture |
| `RES2` | 207 | 415 | 0.8 MB | 24 blank pictures skipped |
| `RES7` | 3 | 10 | 20 KB | not drawn by the engine yet |
| `RES8` | 27 | 27 | 60 KB | not drawn by the engine yet |

`RES3` and `RES4` have their own export (below).

## Exporting everything at once

In Play mode, right-click **LevelLoader** and choose **Export ALL HD originals (every level)**. It loads every level in turn and writes every wall, tile and overlay texture, and every sprite picture any level draws, to `originals\RES4\` and `originals\RES3\`, once each, with transparency kept.

Two manifests say where each file is used, starting with the list of levels:
- `originals\RES4\all textures.txt`
- `originals\RES3\all sprites.txt`

For *Menzoberranzan* that is 35 levels: 609 textures (8.4 MB, 259 of them with transparency) and 929 sprite pictures (5.3 MB). Afterwards the level state is reset and level 1 is loaded.

## Upscaling the exports

`tools/hd_upscale.py` turns the exported originals into override files in one run:

```
python tools/hd_upscale.py <HD folder> --models <folder with the model files>
```

- **What it reads and writes:** every `originals\RES<n>\*.png` in the HD folder, to `RES<n>\` with the same name, so the engine picks them up. Each output is exactly 4× the original, RGBA.
- **Fonts are skipped:** every file a `manifest.txt` flags (`RES0` 0–10 in *Menzoberranzan*) is left alone and listed in `upscale_skipped_fonts.txt`.
- **Resumable:** files whose output already exists are skipped; `--force` redoes them. A file that fails is reported at the end and the run goes on.
- **Needs** an NVIDIA GPU with PyTorch (CUDA build), plus `spandrel`, `numpy` and `Pillow`. This is the only tool that is not standard library only.
- **Models are not included.** Download them from [OpenModelDB](https://openmodeldb.info/) and check each one's licence. By default the tool uses `1x-DitherDeleterV3-Smooth.pth` (removes the ordered dither first) and `4x-Fatal-Pixels.pth` (made for pixel art); `--pre`, `--model` and `--no-pre` pick others. Any 4× model that spandrel can load works.
- **Speed:** about 0.3–0.5 s per 64 × 192 picture on a mid-range GPU once the models are loaded. The full *Menzoberranzan* export without the fonts is about 2,950 pictures, roughly 15–25 minutes.

How it keeps transparency clean:
1. Under transparent pixels it copies in the nearest visible colour, so the model does not pull the black background into the edges (no dark halo).
2. Colour: the clean-up model, then the 4× model.
3. Transparency: the 4× model run on the mask alone, faint fringes cut off, and the result kept within half an original pixel of the original outline. Without that last step the model fills narrow gaps, such as between a stool's legs, with a semi-transparent haze.

## Exporting a level's originals

In Play mode, right-click the **LevelLoader** component on **LevelWalk** and choose **Export this level's textures for HD**. That writes the current level's original textures to `originals\RES4\`, with a list of where each is used.

Level 1 (the inn, wall set 0) uses 15 entries:

| Entry | What |
|---|---|
| 10, 11 | inn door, left and right half |
| 15, 16 | plank wall (two variants) |
| 19 | plank wall with a window |
| 30, 31 | bottle shelves behind the bar, left and right half |
| 32, 33 | fireplace, left and right half |
| 43 | dartboard (overlay, with transparency) |
| 44 | bear banner (overlay, with transparency) |
| 45 | framed painting (overlay, with transparency) |
| 995 | ceiling (tile 19) |
| 996 | floor (tile 20) |

## Notes

- **Overridden:**
  - walls, floor and ceiling, and wall overlays (`RES4`)
  - sprites (`RES3`)
  - all 2D art the interface draws (`RES0`, `RES1`, `RES2`), except fonts unless switched on
- **Not overridable yet:** `RES7` and `RES8` are exported but not drawn by the engine yet. The engine's own sheet (V) and its text labels use Unity's font, not game art.
- **Checked:** with a blue-tinted 4× `RES2\6.png` (the AC shield), the character screen differed from the original only inside the two shields: 6,192 pixels at 4×, none elsewhere. The digits on the shield stayed the original font. With a recoloured `RES0\58_0.png`, cursor 0 came from the file and the other cursors stayed original.
- **The face check will fail for overridden faces.** It compares rendered walls with the decoded originals (`[CHECK]` at the start of Play).
