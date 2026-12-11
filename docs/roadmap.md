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
12. Set wall (trigger operation 4): secret walls open and close (levels 10, 24, 30, 35), and the geometry is rebuilt.
13. NPCs and objects drawn as sprites at their spawns (759 NPC and 5,678 object spawns, 0 missing shapes), standing on the floor or hanging from the ceiling. They are only drawn, with no behaviour yet.
14. Inventory list (I) and dropping items (G). A dropped key no longer opens its lock until it is picked up again.
15. Sprite facing: NPCs and objects show the view for their spawn facing and the viewer's angle.
16. Level state kept across level changes for the session: doors, set walls, enabled flags, and picked-up and dropped items. Exits within a level (level 24's teleport) keep it too. Nothing is written to disk yet.
17. Proportions: walls use a texel aspect of 5/3, which makes level 1's dartboard round; checked by eye against DOSBox. Row height, texel aspect and cell size can be changed live, and - and = step the texel aspect while walking. Sprites use the same texel shape, which fixes sprites drawn twice too wide since the sprites commit.
18. Collision: objects and NPCs block the player (checked in the game: the bar, tables and chairs block). An arrival inside one is moved to a clear spot.
19. Camera: eye height 0.5 of a row (was 0.6) and a 60° vertical field of view, both live in the inspector. At 0.6 the bar and tables you stand against were below the bottom of the screen. View selection was not inverted: renders from the room show the fronts, and no sprite in any level picks an empty view from any of 64 angles. The eye height is not from data; confirm against DOSBox.
20. Billboarding fixed: sprite cards only turned to the camera in hand-made test renders. Under URP the per-object camera callback gets no camera in normal frames, so in play the cards stayed fixed and went edge-on or vanished from the side and behind. Cards now turn from the render pipeline's per-camera hook. Checked over real frames on level 21: a Derro and a column, walked around in full circles and rendered from 8 angles, always face the camera. The Derro's picture changes with the angle.
21. Party: the party is loaded from a save (the first `SAVEnn` folder, or the one set in the inspector). A panel shows portraits, names, classes and hit points, P toggles it, and 1–4 or C open a read-only character sheet: race, sex, alignment, classes and levels, XP, HP, base AC, THAC0, abilities, equipment and backpack. The C# reader matches `tools/save_dump.py` line for line on both saves, and Drizzt reads as his published statistics.
22. Start where the save is: the party's save gives the level, position and facing. A Start At Saved Position switch (on by default) falls back to Level Number. Checked: the engine starts at the save's exact 16.16 position (6.5, 4.5) and (6.088, 4.5), yaw 180.
23. Armour class on the character sheet: base AC plus each worn item's AC byte, the magic plus of armour and shields, and the published dexterity adjustment, with the breakdown shown. An independent Python calculation gives the same result for all 10 characters in the quick-start save (Dulcineao 1, Aldicow 7, Drizzt −3).
24. The game's play screen (`RES2` 95) around the 3D view, which is drawn in the screen's 256 × 256 viewport, with the party portraits in its four boxes. H toggles it. The character screen is item 30.
25. Moving items: on the character sheet, click an item, then an empty slot on any member's sheet (1–4 switch members), or Put to send it to the shared inventory. A shared item clicked goes into a backpack slot. While the sheet is open the mouse is free and walking stops. Checked by driving the same click handlers: each move lands in the right slot, taken, empty and full slots are refused, and the total item count never changes. Weight and carrying rules aren't known yet, so none apply.
26. Portrait effects: the 48 × 80 effect sets in `RES0` play over a portrait, on the game screen, the party panel and the sheet. The transparent pixels of every frame match `res_sprites.py`. Nothing starts them yet; that waits on spells and status. O cycles through them on the selected character for testing.
29. 16-view objects use 8 pictures *(inferred from data, not observed in game)*: view v draws picture v mod 8.
30. The game's own character screen: four 80-pixel columns (empty slots show a web), each a paperdoll (mannequin, worn armour, helm and hand items, the backpack grid) or the statistics, flipped by the switch box. A portrait click opens it and a right click closes it; V switches to the engine's sheet with the shared inventory. Matches DOSBox screenshots of the original at every pixel; see images.md, "The character screen". Items move by click between backpack cells and every worn slot. Hands, body (armour, cloak or robe), head, neck, quiver and wrists are redrawn on the figure; rings go on the hand runes. AC follows at once. Equipping follows the original's observed routing and the manual's class and race rules; see types.md, "Equipping". Not known yet: what weight the clock shows.
31. HD overrides for all 2D art: portraits, item icons and worn pictures, mannequins, the character and play screens, cursors and portrait effects (`RES0`, `RES1`, `RES2`), one PNG per picture, partial sets allowed. Fonts stay original unless switched on. Another export writes every 2D picture with manifests; see hd-textures.md.
32. Interaction layer *(engine's own interface, not the original's)*: a look label names the item or character in front, X examines an item (name, category, stats from `items.json`), E picks it up into the inventory list, and T or the talk cursor opens a dialogue box that follows the extracted `dialogue.json` (automatic steps, flag and item tests, menus, item and flag actions). Samples stand in until the files exist; see interaction.md. Plot flags, the inventory and picked-up and dropped items are saved between Play sessions (F9 clears).
    - Before this, the bar read 16 pictures from its first shape, so its views 8–15 were the chair's pictures.
    - Checked by rendering from 16 points around the bar: all 16 views appear, and every one uses the bar's own pictures (`RES3` 1966–1973).
27. Mouse and keyboard like the original:
    - **Mouse:** the game's own cursor is always visible, with no mouse lock. The 3D view is split into a 3 × 3 grid of zones laid out like the arrow pad, each showing its arrow cursor. Holding the left button moves or turns continuously and follows the cursor between zones; turn-around zones turn 180° per click; the middle zone uses, like E.
    - **Clicks:** the arrow pad works too. Portraits open the character sheet. The top-right button opens a menu: Load works; Save, Options and Quit are stubs.
    - **Keys:** W/S and up/down move, A/D strafe, the left/right arrows turn, and the keypad works like the arrow pad.
    - **Live settings:** zone boundaries and speeds. M toggles free mouse look, a developer option that is off by default.
    - **Checked** with queued mouse and key events: holding forward walked out through the inn door; sliding into turn left turned at 90° a second; releasing stopped; the menu opened and Load returned to the save's spot; a portrait click opened that member's sheet.
    - The attack cursor waits for combat.
28. Matched to the original, observed in DOSBox (see images.md, "Observed in the original"):
    - **Movement** is smooth; a step option exists and is off.
    - **View zones** have boundaries at 5/16 and 11/16. The cursor stays the pointer until the button is held, then shows the zone's arrow.
    - **Turn-around zones** turn continuously while held.
    - **Turning** is 53° a second.
    - **Hand cursor:** over an item in reach (pixel-accurate) or a usable wall, the cursor is the hand. A click picks up the item or uses the wall.
    - **Checked with queued mouse events:** the level 21 key was picked up by clicking its pixels (60 px above them shows the pointer); the level 21 switch opened its door; a held turn-around turned 160°.

## Next


- **Kind 0 records ("decals").** 173 in M, all face 0, position 0, flags 0x10, with the high byte of 0x08 on a wall texture. Not wall pictures; meaning unknown.
- **Overlay half.** Which half of the face an even overlay position is on is not settled (`WallOverlays.EvenPositionHalf`); check level 1's pictures in the game.
- **Sky.** Levels with ceiling tile −1 show the background colour and no ceiling; sky art is not drawn yet.
- **Show text, sound and plot flags (operations 5, 7–10) are unused in M's levels.** No trigger list in M uses them, and examine spots carry a picture number, not text. Their arguments (y, x, argument, argument 2) can't be pinned down from M's data, so they stay logged. They need *Stone Prophet* or *Strahd* data, or a DOSBox check. Operation 12 (raise an event, 11 uses, argument 2–42) is handled by the program.
- **Other trigger operations.** Effects, sound, music, text, plot flags, cutscenes, events and NPC spawns are logged but not run.
- **World map.** Exits to level 99 (the world map) are logged and ignored.
- **Map edges.** Some levels (for example 45) are open up to the edge of the grid, where we draw dark debug faces. What the game shows there is unknown (sky, nothing, or unreachable).
- **Inventory screen** with the game's icons, and keys being used up. Level state lasts for the Play session; saving it to disk is not done. Items carried by NPCs (20 in M) are kept on their NPC but not drawn.
- **Sprite animation.** NPCs and objects show frame 0 of the view for their facing. Animated objects (frames > 0) and items lying in other views are not done.
- **Stacking.** Items lying on furniture (object stacking height, INIT +7) are drawn on the floor.
