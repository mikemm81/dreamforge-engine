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

While a conversation is open, walking, the mouse zones and the party keys (1–4) are paused.

"In front": the item is the one E would pick up (the nearest within 1 cell, in a 60° cone ahead, or at your feet). The character is the nearest within 1.5 cells (**Interactor → Talk Reach**), in a 45° cone, with no wall in between.

## The data files

The JSON files are made by an extractor from your own copy of the game. They hold game text: **they live outside the repository and must never be committed.** Name their folder in `data-path.txt`:

```
menzo.extracted = /path/to/extracted
```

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
| `[plural\|singular]` | The first form is shown. |
| `actions` | `set_flag`, `clear_flag`, `toggle_flag`: change a plot flag. `give_item`: adds the item to the inventory list. `take_item`: removes it if carried. Other actions (`recruit`, `npc_leaves`, `music`, `cinematic`, `drop_item`) are not done yet: the on-screen log says "(not done yet: …)". |

**Not done yet:**
- **Plot flags:** NOT FROM DATA where the game keeps them. They live for the Play session only: they start clear and aren't saved.
- **Item counts:** `has_item` checks whether one is carried, not how many. Tests on item 65535 ("party has 4 x GEM") never hold.
- **Not read:**
  - `variants`: wording per class or race; the "anyone" text is shown.
  - `speech`: the voice.
  - `dialogue_screen`.

**Checked:**
- **Random runs:** all 31 extracted conversations, 200 runs each with random flags and choices. Every run ended, none looped, and the longest took 21 steps.
- **In Play, level 1:** looking at the innkeeper names him. Both T and the talk cursor start his conversation. It steps through its flag tests to the party's line and ends.
- **A choice menu:** the captain of the guards' menu shows its choices with "(Leave)", and picking one follows its branch.
- **Items:** a dropped scimitar was named, examined and picked up with E.

## Scripts

All in `Runtime/Interaction/` unless noted. Each starts with a comment saying what it does and how to extend it.

| Section | Script |
|---|---|
| Input / raycast | `Interactor.cs`: what's in front, the look label, X and T, the talk cursor's target. It also holds the loaded data. |
| Item handling | `ItemCatalog.cs` (items.json), `ItemExamineCard.cs` (the card) |
| Inventory | `World/InventoryPanel.cs` (the list, now with names and categories from items.json, and X) and `Inventory` in `World/LevelPlay.cs` |
| Dialogue data | `DialogueData.cs` (loading, matching, the conversation's rules), `DialogueWorld.cs` (plot flags and items) |
| Dialogue UI | `DialogueBox.cs` |
| Shared | `MiniJson.cs` (a small JSON reader), `ExtractedData.cs` (finding the files) |

`LevelLoader` adds the components to LevelWalk when Play starts, like the other panels. The scene file is unchanged.
