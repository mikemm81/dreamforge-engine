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
| F9 | Clear the saved progress (plot flags and conversation items). The LevelWalk Interactor's context menu also has **Clear saved progress**. |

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
| node `speaker` | `npc` or `portrait N`: the conversation's speaker. *Assumed for `portrait N`*: the character speaking with face N, which isn't drawn yet. `party`: "Party". Anything else is shown as written. |
| `variants` | On lines and choices: the first wording whose test (a class such as `ranger`, a race such as `dwarf`, or `anyone`) a party member passes. That member says it: their name replaces the speaker, or prefixes the choice. A multiclass character passes for each of their classes. Classes and races come from the loaded save. |
| `[plural\|singular]` | The plural form, or the singular when the party has one member. *Inferred*: the README says "unless only one party member is able", which the engine takes as "is in the party". |
| `actions` | `set_flag`, `clear_flag`, `toggle_flag`: change a plot flag. `give_item`: adds the item to the inventory list. `take_item`: removes it if carried. Other actions (`recruit`, `npc_leaves`, `music`, `cinematic`, `drop_item`) are not done yet: the on-screen log says "(not done yet: …)". |

### Saved progress

What the player changes is kept between Play sessions in the engine's own small file. It is not the game's save format.

- **Plot flags.**
- **The items carried** (the inventory list).
- **Items picked up from each level.** Each is keyed by the level and its index in the level's item spawn list, which is the same every time the level is read.
- **Items dropped,** with the level and position.

Details:
- **Where:** `progress-<game>.json` in Unity's persistent data folder, never in the repository. On Windows that's `%USERPROFILE%\AppData\LocalLow\<company>\<product>\`; the `[PROGRESS]` console line at the start of Play shows the full path.
- **When it's written:** as soon as anything in it changes (a flag, a pickup, a drop, a conversation item).
- **When it's read:** when Play starts, which restores the inventory list. Each level, when it's first loaded in a session, has its picked-up items removed and its dropped items put back before it's built.
- **Clearing:** F9 in Play, or **Clear saved progress** on the Interactor. Levels already loaded keep their state until Play restarts; after that, every level is back to its original layout and the inventory is empty.
- **Not kept:** items moved into a character's backpack on the character sheet leave the inventory list, and backpacks aren't saved, so such an item is lost on restart.
- **Older files:** version 1 files (flags and conversation items only) are still read.

The file is plain JSON:

```
{
  "version": 2,
  "game": "menzo",
  "saved": "2026-12-10 19:26:52",
  "plot_flags": [],
  "inventory": [48],
  "picked_up": [
    {"level": 2, "spawn": 0},
    {"level": 2, "spawn": 1}
  ],
  "dropped": [
    {"id": 1, "level": 2, "type": 413, "x": 4.5, "y": 4.5}
  ]
}
```

To save more state later (doors, levers, NPC positions), see the top comment of `ProgressSave.cs`.

**Checked (restart tests):**
- **Plot flags:**
  1. Cleared the progress, then ran conversation 12 (the bazaar merchant). It took the "flag clear" branch (n65 → n35) and set flag 66.
  2. After a restart, the same conversation took the "flag set" branch (n65 → n30).
  3. After clearing and restarting, it went back to n35.
- **Items, on level 2** (level 1 has no items lying on the floor):
  1. Picked up the composite bow and the quiver, then dropped the quiver at another spot, (4.5, 4.5).
  2. Restarted Play and loaded level 2. The bow was in the inventory and gone from its spawn point. The quiver lay at (4.5, 4.5), not at its spawn point and not in the inventory. 7 items lay in the level, where it started with 8.
  3. Picking the dropped quiver up again removed its drop entry.
  4. Cleared and restarted: the inventory was empty, and level 2 had its original 8 items, with the bow and quiver back at their spawn points.

**Not done yet:**
- **Plot flags in the game's own saves:** where the game keeps them isn't known, so they aren't read from or written to SAVE01 and the others.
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
| Saved progress | `ProgressSave.cs` (plot flags, inventory, picked-up and dropped items between sessions) |
| Dialogue UI | `DialogueBox.cs` |
| Shared | `MiniJson.cs` (a small JSON reader), `ExtractedData.cs` (finding the files) |

`LevelLoader` adds the components to LevelWalk when Play starts, like the other panels. The scene file is unchanged.
