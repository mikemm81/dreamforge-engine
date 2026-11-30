# HD texture overrides

The engine can draw your own upscaled wall, floor and ceiling textures in place of the originals. This is for personal use. **The HD folder holds game art: it lives outside this repository and must never be committed.**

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
```

- **One file per `RES4` entry,** named `<entry number>.png` with no leading zeros, e.g. `19.png` or `996.png`.
- **Any size works.** Keep the original's shape: walls are 64 × 192 (one half of a face), tiles 64 × 64. The engine maps the file onto the same face with the same coordinates, using smooth filtering.
- **Keep transparency** in masked walls and overlays (dartboard, banners), which are drawn with cut-out transparency.
- **Partial sets work.** Only entries with a file in `RES4\` change; everything else stays original.
- **Changes need a restart:** new files are picked up when Play starts.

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

- **Only `RES4` is overridden** (walls, floor and ceiling, wall overlays). Sprites (`RES3`), portraits and the play screen are not yet.
- **The face check will fail for overridden faces.** It compares rendered walls with the decoded originals (`[CHECK]` at the start of Play).
