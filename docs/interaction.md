# Interaction: look, examine, pick up, talk

The engine's interaction layer: look at what's in front, examine an item, pick it up into the inventory list, and talk to a character in a dialogue box. Item and dialogue data come from JSON files, not from code.

**None of this is the original game's interface.** The look label, examine card and dialogue box are the engine's own stand-ins until the game's own screens are drawn. Reaches, cones and keys are NOT FROM DATA.

## Controls

| Key or mouse | What it does |
|---|---|
| (looking) | The bottom of the 3D view names the item or character in front, with the keys that apply. |
| X | Examine the item in front: name, category, stats, text. X again, Esc or walking away closes it. With the inventory list open (I), X examines the selected carried item. |
| E | Pick up the item in front (unchanged). It goes into the inventory list (I). |
| T | Talk to the character in front. |
| Mouse | Over a character in reach, the cursor becomes the talk cursor (`RES0` 58, frame 1); a click starts the conversation. |
| 1–9, click | Pick a dialogue choice. |
| Space, Enter | Continue (a line with no choices) or end. |
| Esc | End the conversation. |
| Click a weapon box | Attack with that weapon. The boxes are the two hand boxes above each portrait: the weapon's picture, dark while it recovers, a damage burst on a hit. *NOT FROM DATA*: their size and place, the burst's look. |
| Click a monster | The cursor is a sword over a monster; a click attacks, combat picks the weapon. |
| F5 | Save now, in the game's save format, with the party's position. |
| F9 | Clear the saved progress (the remake's save folder and side file). The LevelWalk Interactor's context menu also has **Clear saved progress**. |

While a conversation is open, walking, the mouse zones and the party keys (1–4) are paused.

"In front": the item is the one E would pick up (the nearest within 1 cell, in a 60° cone ahead, or at your feet). The character is the nearest within 1.5 cells (**Interactor → Talk Reach**), in a 45° cone, with no wall in between.

## The data files

The JSON files are made by an extractor from your own copy of the game. They hold game text: **they must never be committed.**

**Where the engine looks:**
1. The folder named in `data-path.txt`, if there is one:

   ```
   menzo.extracted = /path/to/extracted
   ```

2. Otherwise the project's own copy, `Unity_DF_Alternative/ExtractedData/<game>/`.
   - Copy `items.json` and `dialogue.json` there (the README too, for reference).
   - The folder is gitignored and outside `Assets`, so Unity doesn't import it and git doesn't see it.

| File | Shape |
|---|---|
| `items.json` | a list of `{"id", "name", "category", ...}`. `id` is the OBJECTS.DAT record number. Every other field is a stat. |
| `dialogue.json` | a list of `{"id", "speaker", "nodes": [{"id", "text", "choices": [{"text", "next"}]}]}` |

**Fallback samples.** When a file is missing, the engine uses a sample instead:
- The samples are `Assets/DreamForge/Resources/DreamForge/items.sample.json` and `dialogue.sample.json`.
- They hold placeholder entries, marked SAMPLE, in the same shape.
- Each file falls back on its own.
- The console says which file was used: `[ITEMS] … from …`, `[DIALOGUE] … from …`.

### Items

- **Name:** from `items.json`, otherwise from OBJECTS.DAT.
- **The examine card** shows every field except `id`, `name` and `category`. It hides these fields, which describe pictures or provenance: `category_source`, `kind`, `inventory_icon`, `shape_base`, `views`, `container`.
- **Damage** objects `{dice, sides, bonus}` show as `1d8+1`.
- **Item text:** a `text` or `description` field is shown at the bottom.
- **Written descriptions:** if there is none, the text comes from `item_descriptions.jsonl` in the same folder as `items.json` (`ExtractedData/menzo/`, gitignored). One JSON object per line; a line's `id` is matched to the item's id in `items.json`; a line with no match by id falls back to `source_name` (else `item`) against the item's name, ignoring case. `description` is shown. Items with no line show just the card. To update, overwrite the file (e.g. copy `~/ai/output/dreamforge/items_v2.jsonl` over it) and re-enter Play mode; the console logs `[ITEMS] n items got a written description`. Items that share a name share a description only when the file has no line for their own id.

### Conversations

A conversation starts at `start`, or at its first node. A choice's `next` names the next node; `null` ends the conversation.

**Which conversation a character gets:**
1. the one whose `npc_type` (or `npc`) is the character's NPC type number;
2. otherwise the one whose `speaker` is the NPC type's name in NPCS.DAT, ignoring case.

**The extracted file's extra fields** are followed (see its README):

| Field | What the engine does |
|---|---|
| choice text `""` | An automatic step, taken without asking. |
| `condition_data` | `flag_set`, `flag_clear`, `has_item`, `negate`. The first automatic choice whose test holds is taken. A menu shows only the choices whose test holds. |
| `menu`, `end` | `menu`: the player picks. `end`: the conversation is over after this node. |
| node `speaker` | `npc` or `portrait N`: the conversation's speaker. *Assumed for `portrait N`*: the character speaking with face N. The dialogue box draws that face at the left: RES1 entry 720 + N, read from the game files at run time (nothing is copied into the repo). Which RES1 entry "portrait N" means is *assumed*: the same pool as the party portraits, checked only by eye (portrait 22 in the innkeeper's talk shows a bearded face). If the picture can't be read, a grey "?" box shows instead. Lines spoken by `npc` with no face number show no picture. `party`: "Party". Anything else is shown as written. |
| `variants` | On lines and choices: the first wording whose test (a class such as `ranger`, a race such as `dwarf`, or `anyone`) a party member passes. That member says it: their name replaces the speaker, or prefixes the choice. A multiclass character passes for each of their classes. Classes and races come from the loaded save. |
| `[plural\|singular]` | The plural form, or the singular when the party has one member. *Inferred*: the README says "unless only one party member is able", which the engine takes as "is in the party". |
| `actions` | `set_flag`, `clear_flag`, `toggle_flag`: change a plot flag. `give_item`: adds the item to the inventory list. `take_item`: removes it if carried. Other actions (`recruit`, `npc_leaves`, `music`, `cinematic`, `drop_item`) are not done yet: the on-screen log says "(not done yet: …)". |

### Saved progress

The remake saves in the game's own save format, so a save can go from the DOS game to the remake and back. See [formats/saves.md](formats/saves.md) for the format.

- **Where:** `saves/<game>/SAVE00/` in Unity's persistent data folder (SAVE.DAT and one LEVnnn.DAT per level the save has a file for). It is never in the repository. On Windows the persistent data folder is `%USERPROFILE%\AppData\LocalLow\<company>\<product>\`; the `[PROGRESS]` console line at the start of Play shows the full path.
- **What's written:** the loaded save's bytes with the known fields changed:
  - plot flags
  - each party member's 21 item slots (backpack, rings, hands, worn)
  - level, position and angle
  - each level file's item list
  - door positions (open or closed)
  - NPCs killed in the remake (there is no combat yet; `LevelPlay.Kill` is the entry point)
  - cells marked as mapped on the automap: each cell the party stood in and its neighbours (only added, never cleared)

  Everything else (spells, the party's hit points, where NPCs stand, the automap bytes) is passed through as it was. A level the party has been on gets a level file if the save had none.
- **What's read from a level file:** the floor items, open doors, and each NPC's place, facing, and whether it is dead or gone (dead and gone NPCs aren't drawn).
- **When:** on every change (a flag, a pickup, a drop, a backpack move, a conversation item) and with **F5**. Only F5 and those changes record the party's position.
- **Which save Play starts from:** the remake's own folder if there is one. Otherwise it's the game folder's SAVEnn (the party panel's save folder setting, or the first one found).
- **To play a remake save in the DOS game:** copy the folder's files into one of the game's SAVEnn folders. `SAVE00` is the quick save (Shift+R); `SAVE01`–`SAVE10` are the Load screen's slots. A save made from someone else's is titled REMAKE SAVE.
- **To load a save someone sent you:** press F9 (or **Clear saved progress** on the Interactor), put their files in a SAVEnn folder of the game folder, point the party panel's save folder at it, and restart Play. You can also copy them straight into the remake's `saves/<game>/SAVE00/`.
- **Clearing:** F9 deletes the remake's folder and side file and saves nothing more that session. The next Play starts from the game folder's save.
- **Side file:** `progress-<game>.json` next to it is a readable copy of what was saved, plus two things the game's format has no place for:
  - **The shared inventory list (I).** The game has only the cursor and the backpacks. Items left there don't reach the DOS game.
  - **Levels whose items changed but have no level file in the save.** The game writes a level file only for levels it has been on, and the remake can't make one from scratch yet: the NPC and object state in it isn't decoded. Those changes stay in the remake until then.
- **Older files:** JSON-only progress (versions 1–3) is still read. Its flags, backpacks and item changes go into the first save.

**Checked:**
- **Round trip:** seven save folders (the shipped quick start, a quick save from level 0, five step saves) written back byte for byte identical.
- **Replay:** replaying a drop and a pickup on a level file gives the game's own next file.
- **Game → remake:** a quick save the DOS game wrote with the potion of speed lying in the inn was copied into the remake's slot. Play showed the potion at the game's position (6.6669, 3.6411) with its sprite, Dulcineao's backpack slot 4 empty, and plot flags 128 and 129.
- **Remake → game:**
  1. In the remake, picked the potion up, put it in slot 4 and saved with F5.
  2. Loaded that folder in the DOS game (in DOSBox, on a copy of the game). It started at the remake's position, with the floor empty and the potion in Dulcineao's backpack.
  3. A save written by the remake's writer with a potion added on the floor also loaded. The game showed the potion and, when it quick-saved, wrote it back the same way.
- **Restart:** a save made from SAVE01 (no level files) came back after restarting Play: slot 4 empty, the potion in the shared list. F9 deleted both files, and the next Play started from SAVE01 again.
- **Plot flags:** flag 66 (set by conversation 12) was written to SAVE.DAT as byte 8 bit 2, which is the bit order checked in the game (see formats/saves.md). It was read back after restarting Play. The conversation's branch test on 66 was checked with the earlier JSON save: it takes n35 when clear and n30 when set.

To save more state later (doors, levers, NPC positions), see the top comment of `ProgressSave.cs`.

**Not done yet:**
- **Level files for levels the save has never been on:** built from LEVELS.DAT when the remake saves such a level (formats/saves.md, "A level the game hasn't saved"). Items, door states and kills are carried over from the remake; NPCs (with hit points rolled as the game does) and objects are written as freshly spawned, and only the cells the party walked (with their neighbours) are marked on the automap.
- **The item on the cursor and the shared list:** the game's cursor item is passed through unchanged, and the remake's shared list isn't written to the game's save. An item left there doesn't reach the DOS game.
- **Item counts:** `has_item` checks whether one is carried, not how many. Tests on item 65535 ("party has 4 x GEM") never hold.
- **Not read:** `speech` (the voice) and `dialogue_screen`.
- **Variant tests on stats and sex:** the README lists alignment, sex and stats (17+ or below 10) as possible tests, but the extracted file only uses classes, races and `anyone`. Only those three are handled.

**Checked:**
- **Random runs:** all 31 extracted conversations, 200 runs each with random flags and choices. Every run ended, none looped, and the longest took 21 steps.
- **In Play, level 1:** looking at the innkeeper names him. Both T and the talk cursor start his conversation. It steps through its flag tests to the party's line and ends.
- **A choice menu:** the captain of the guards' menu shows its choices with "(Leave)", and picking one follows its branch. With the quick-start party, the choice's wording is Dulcineao's (an elf fighter/mage), with "our" for two members.
- **Conversation 20 (the Rizzen key guard):** shows his line, then ends on Continue.
- **Items:** a dropped scimitar was named, examined and picked up with E.

## Scripts

All in `Runtime/Interaction/` unless noted. Each starts with a comment saying what it does and how to extend it.

| Section | Script |
|---|---|
| Input / raycast | `Interactor.cs`: what's in front, the look label, X and T, the talk cursor's target. It also holds the loaded data. |
| Item handling | `ItemCatalog.cs` (items.json), `ItemExamineCard.cs` (the card) |
| Inventory | `World/InventoryPanel.cs` (the list, now with names and categories from items.json, and X) and `Inventory` in `World/LevelPlay.cs` |
| Dialogue data | `DialogueData.cs` (loading, matching, the conversation's rules), `DialogueWorld.cs` (plot flags and items) |
| Saved progress | `ProgressSave.cs` (saves in the game's format through Formats/SaveFolder.cs, plus a readable side file) |
| Dialogue UI | `DialogueBox.cs` |
| Shared | `MiniJson.cs` (a small JSON reader), `ExtractedData.cs` (finding the files) |

`LevelLoader` adds the components to LevelWalk when Play starts, like the other panels. The scene file is unchanged.

### Combat screen pieces

`WeaponBoxes.cs` draws the boxes, handles their clicks and shows the bursts; `MouseControls` shows the sword cursor and sends monster clicks to combat. Everything combat decides comes through `ICombatInput` (ready fraction, attack by box, attack with any ready weapon, which monster the sword shows for, a `Hit` event). Until combat sets `WeaponBoxes.Combat`, `StandInCombat` answers with a fixed 1.5 s ready time and fixed damage 5 (*NOT FROM DATA*, changes nothing in the game); its "monsters" are NPCs in reach with no conversation.
