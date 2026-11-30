# HD texture overrides

The engine can draw your own upscaled wall, floor and ceiling textures, and sprites (NPCs, furniture and objects, items), in place of the originals. This is for personal use. **The HD folder holds game art: it lives outside this repository and must never be committed.**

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

## Exporting everything at once

In Play mode, right-click **LevelLoader** and choose **Export ALL HD originals (every level)**. It loads every level in turn and writes every wall, tile and overlay texture, and every sprite picture any level draws, to `originals\RES4\` and `originals\RES3\`, once each, with transparency kept.

Two manifests say where each file is used, starting with the list of levels:
- `originals\RES4ll textures.txt`
- `originals\RES3ll sprites.txt`

For *Menzoberranzan* that is 35 levels: 609 textures (8.4 MB, 259 of them with transparency) and 929 sprite pictures (5.3 MB). Afterwards the level state is reset and level 1 is loaded.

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

- **Overridden so far:** walls, floor and ceiling, and wall overlays (`RES4`), and sprites (`RES3`). Portraits, item icons and the play screen are not overridden yet.
- **The face check will fail for overridden faces.** It compares rendered walls with the decoded originals (`[CHECK]` at the start of Play).
