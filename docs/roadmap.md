# Roadmap

Future milestones for the Unity engine in `Unity_DF_Alternative/`. Kept short; details are worked out when a milestone starts.

## Done

1. `RES` directory reader
2. Level parser and ASCII map
3. Walkable 3D level, untextured
4. Palette and wall/tile texture decode; textured level 1 (walls, floor, ceiling), checked against the game in DOSBox for handedness and tile axes
5. All levels textured: wall-set starts and tile start from `INIT` (0 missing faces across all 35 levels), two-row walls, masked walls (type-6 shapes as faces, alpha clip); checked pixel for pixel on levels 1 and 0
6. Floor and ceiling under wall cells with a masked face (no more black sliver through level 0's broken palisade)
7. Doors, floor triggers, wall switches (E) and exits between levels, driven by the levels' trigger lists; walked through on levels 1 and 18
8. Wall overlays: switch and lock pictures (892 drawn across M), pixel-checked on levels 1 and 18
9. On-screen play log (L)
10. Spot check: one level per wall set (0, 40, 18, 47, 36, 9, 33, 21, 49, 42, 30, 44, 14, 45 for sets 0–13), rendered from the spawn. All 14 look coherent with no placeholder quads. Level 45's lower right (x 6–13, y 6–13) is open up to the map edge, so the dark map-edge debug faces show there.
11. Items, inventory and locks: items lie in the level as sprites, E picks them up (kept across levels), and a lock opens with its key. Walked through on level 21: switch, silver moon key, lock, door.

## Next

- **Kind 0 records ("decals").** 173 in M, all face 0, position 0, flags 0x10, with the high byte of 0x08 on a wall texture. Not wall pictures; meaning unknown.
- **Overlay half.** Which half of the face an even overlay position is on is not settled (`WallOverlays.EvenPositionHalf`); check level 1's pictures in the game.
- **Sky.** Levels with ceiling tile −1 show the background colour and no ceiling; sky art is not drawn yet.
- **Other trigger operations.** Effects, set wall, sound, music, text, plot flags, cutscenes, events and NPC spawns are logged but not run.
- **World map.** Exits to level 99 (the world map) are logged and ignored.
- **Map edges.** Some levels (for example 45) are open up to the edge of the grid, where we draw dark debug faces. What the game shows there is unknown (sky, nothing, or unreachable).
- **Inventory screen**, dropping items, keys being used up, and items carried by NPCs (20 in M, after NPCs exist).
