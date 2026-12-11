// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using DreamForge.Formats;
using DreamForge.World;
using UnityEngine;

namespace DreamForge.Interaction
{
    /// <summary>
    /// SECTION: saved progress.
    ///
    /// What the player changed, kept between Play sessions in a small readable JSON file. Items are kept the way
    /// the original game keeps them (docs/formats/saves.md, "Items on a level's floor" and "Items carried"):
    ///   levels      for each level whose items changed, the complete list of items lying on its floor:
    ///               {type, x, y, cell}. x and y are grid units (cell + fraction, kept to 1/65536 like the game's
    ///               16.16 numbers); cell is y * width + x, as the game also stores it. The list is in the game's
    ///               order: the level's spawns, a picked-up item deleted, a dropped item added at the end. When the
    ///               level is read again this list REPLACES its item spawns, as a save's LEVnnn.DAT does.
    ///   party       each party member's 21 item slots (12 backpack slots, 2 rings, 2 hands, body, head, neck,
    ///               quiver, wrists) as item types, -1 = empty, the same layout as the character record in SAVE.DAT
    ///   plot_flags  the plot flags that are set (conversations set and test them)
    ///   inventory   the engine's shared inventory list (I). NOT the game's: the game has one item on the
    ///               cursor and the backpacks, nothing else
    /// The file is "progress-&lt;game&gt;.json" in Unity's persistent data folder (<see cref="FilePath"/>; on
    /// Windows %USERPROFILE%\AppData\LocalLow\&lt;company&gt;\&lt;product&gt;\), never in the repository. It is
    /// written every time something in it changes. When Play starts it is read and the inventory restored; the
    /// party's item slots go back when the party's save is read (<see cref="ApplyTo(SaveGame)"/>); each level
    /// gets its saved floor list before it is built (<see cref="ApplyTo(int, LevelPlay)"/>). F9 in Play (or the
    /// Interactor's context menu "Clear saved progress") clears it; everything goes back to the data on the next Play.
    ///
    /// Still the engine's own file, not the game's save format: nothing here reads or writes SAVE.DAT or LEVnnn.DAT.
    /// Version 2 files (picked_up spawn indices and a dropped list) are still read and turned into floor lists
    /// when their level loads.
    ///
    /// To extend it to other state (doors, levers, NPC positions):
    ///   1. find how the game keeps it (the level's LEVnnn.DAT in a save holds the whole level record, so a
    ///      changed door is likely in its cells or records) and keep it the same way, per level;
    ///   2. record changes where they happen (LevelPlay raises events: ItemTaken, ItemDropped, WallChanged; doors
    ///      keep SavedDoorStates) and call <see cref="Save"/>;
    ///   3. put them back in <see cref="ApplyTo(int, LevelPlay)"/>, which runs before the level is built;
    ///   4. write it in <see cref="Save"/>, read it in <see cref="Load"/>, reset it in <see cref="Clear"/>.
    /// Unknown fields are ignored when reading, so adding one keeps old files readable; raise
    /// <see cref="Version"/> if an existing field changes meaning.
    /// </summary>
    public sealed class ProgressSave
    {
        /// <summary>The file layout's version. 1: flags and conversation item changes. 2: picked-up spawn indices
        /// and a dropped list. 3: each changed level's whole floor list, and the party's item slots.</summary>
        public const int Version = 3;

        /// <summary>An item on a level's floor, as saved.</summary>
        public struct FloorItem
        {
            public int Type;
            /// <summary>Grid units, rounded to 1/65536 (the game's 16.16).</summary>
            public Vector2 Position;
        }

        /// <summary>A party member's item slots, as saved.</summary>
        public sealed class PartySlots
        {
            public int Slot;
            public string Name;
            public int[] Items;
        }

        public readonly HashSet<int> Flags = new HashSet<int>();
        /// <summary>The shared inventory list as saved (restored when Play starts).</summary>
        public readonly List<int> Inventory = new List<int>();
        /// <summary>Changed levels: level number to its whole floor list.</summary>
        public readonly SortedDictionary<int, List<FloorItem>> Levels = new SortedDictionary<int, List<FloorItem>>();
        public readonly List<PartySlots> Party = new List<PartySlots>();
        readonly Dictionary<int, int> widths = new Dictionary<int, int>();

        // version 2 files, kept until their level loads and is turned into a floor list
        readonly HashSet<(int level, int spawn)> oldPickedUp = new HashSet<(int, int)>();
        readonly List<(int level, FloorItem item)> oldDropped = new List<(int, FloorItem)>();

        public string Game { get; }
        public string FilePath { get; }
        /// <summary>Whether a file was found and read when this was loaded.</summary>
        public bool LoadedFromFile { get; private set; }
        /// <summary>The live inventory list, copied into the file on every save (set by the Interactor).</summary>
        public Inventory LiveInventory { get; set; }
        /// <summary>The live party, whose item slots are copied into the file on every save (set when it loads).</summary>
        public SaveGame LiveParty { get; private set; }

        public ProgressSave(string game, string folder = null)
        {
            Game = game;
            FilePath = Path.Combine(folder ?? Application.persistentDataPath, $"progress-{game}.json");
        }

        public string Summary => $"{Flags.Count} plot flags, {Inventory.Count} items in the shared list, " +
                                 $"{Levels.Count} levels with changed items ({Levels.Values.Sum(l => l.Count)} items on their floors), " +
                                 $"{Party.Count} party members' item slots";

        /// <summary>Rounds to the game's 16.16 fixed point (1/65536 of a cell).</summary>
        public static float Fixed(float v) => Mathf.Round(v * 65536f) / 65536f;
        static Vector2 Fixed(Vector2 v) => new Vector2(Fixed(v.x), Fixed(v.y));

        // ---- reading and writing ----

        /// <summary>Reads the file for <paramref name="game"/>; an empty record if there is none or it can't be read.</summary>
        public static ProgressSave Load(string game, string folder = null)
        {
            var p = new ProgressSave(game, folder);
            if (!File.Exists(p.FilePath)) { Debug.Log($"[PROGRESS] no saved progress yet ({p.FilePath})"); return p; }
            try
            {
                var o = MiniJson.Obj(MiniJson.Parse(File.ReadAllText(p.FilePath)));
                foreach (var v in MiniJson.List(o, "plot_flags")) if (TryInt(v, out int f)) p.Flags.Add(f);
                if (o != null && o.ContainsKey("inventory"))
                    foreach (var v in MiniJson.List(o, "inventory")) { if (TryInt(v, out int i)) p.Inventory.Add(i); }
                else
                {
                    // version 1 files: only the items conversations gave or took
                    foreach (var v in MiniJson.List(o, "items_given")) if (TryInt(v, out int i)) p.Inventory.Add(i);
                    foreach (var v in MiniJson.List(o, "items_taken")) if (TryInt(v, out int i)) p.Inventory.Remove(i);
                }
                foreach (var v in MiniJson.List(o, "levels"))
                {
                    var e = MiniJson.Obj(v);
                    if (!TryInt(Field(e, "level"), out int lv)) continue;
                    var floor = new List<FloorItem>();
                    foreach (var iv in MiniJson.List(e, "floor"))
                        if (ReadItem(MiniJson.Obj(iv), out var it)) floor.Add(it);
                    p.Levels[lv] = floor;
                }
                foreach (var v in MiniJson.List(o, "party"))
                {
                    var e = MiniJson.Obj(v);
                    if (!TryInt(Field(e, "slot"), out int slot)) continue;
                    var items = MiniJson.List(e, "items").Select(x => TryInt(x, out int i) ? i : -1).ToArray();
                    if (items.Length != Character.ItemSlots) continue;
                    p.Party.Add(new PartySlots { Slot = slot, Name = MiniJson.Text(Field(e, "name")) ?? "", Items = items });
                }
                // version 2
                foreach (var v in MiniJson.List(o, "picked_up"))
                {
                    var e = MiniJson.Obj(v);
                    if (TryInt(Field(e, "level"), out int lv) && TryInt(Field(e, "spawn"), out int sp)) p.oldPickedUp.Add((lv, sp));
                }
                foreach (var v in MiniJson.List(o, "dropped"))
                {
                    var e = MiniJson.Obj(v);
                    if (TryInt(Field(e, "level"), out int lv) && ReadItem(e, out var it)) p.oldDropped.Add((lv, it));
                }
                p.LoadedFromFile = true;
                Debug.Log($"[PROGRESS] loaded {p.Summary} from {p.FilePath}" +
                          (p.oldPickedUp.Count + p.oldDropped.Count > 0 ? $" (version 2 items: {p.oldPickedUp.Count} picked up, {p.oldDropped.Count} dropped)" : ""));
            }
            catch (Exception e) when (e is IOException || e is FormatException)
            {
                Debug.LogError($"[PROGRESS] {p.FilePath} could not be read ({e.Message}); starting with nothing saved");
            }
            return p;
        }

        static bool ReadItem(Dictionary<string, object> e, out FloorItem it)
        {
            it = default;
            if (!TryInt(Field(e, "type"), out int ty) || !TryFloat(Field(e, "x"), out float x) || !TryFloat(Field(e, "y"), out float y)) return false;
            it = new FloorItem { Type = ty, Position = Fixed(new Vector2(x, y)) };
            return true;
        }

        static object Field(Dictionary<string, object> o, string key) => o != null && o.TryGetValue(key, out var v) ? v : null;
        static bool TryInt(object v, out int i) => int.TryParse(MiniJson.Text(v), NumberStyles.Integer, CultureInfo.InvariantCulture, out i);
        static bool TryFloat(object v, out float f) => float.TryParse(MiniJson.Text(v), NumberStyles.Float, CultureInfo.InvariantCulture, out f);
        // six decimals hold 1/65536 steps exactly enough to read back the same 16.16 value
        static string Num(float f) => f.ToString("0.######", CultureInfo.InvariantCulture);
        static string Ints(IEnumerable<int> xs) => "[" + string.Join(", ", xs.Select(x => x.ToString(CultureInfo.InvariantCulture))) + "]";
        static string Quote(string s) => "\"" + (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

        /// <summary>Writes the file now (with the live inventory and party, if set).</summary>
        public void Save()
        {
            if (LiveInventory != null) { Inventory.Clear(); Inventory.AddRange(LiveInventory.Items); }
            if (LiveParty != null) SnapshotParty();
            var b = new StringBuilder();
            b.Append("{\n");
            b.Append($"  \"version\": {Version},\n");
            b.Append($"  \"game\": {Quote(Game)},\n");
            b.Append($"  \"saved\": \"{DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}\",\n");
            b.Append($"  \"plot_flags\": {Ints(Flags.OrderBy(f => f))},\n");
            b.Append($"  \"inventory\": {Ints(Inventory)},\n");
            b.Append("  \"party\": [");
            b.Append(string.Join(",", Party.Select(c => $"\n    {{\"slot\": {c.Slot}, \"name\": {Quote(c.Name)}, \"items\": {Ints(c.Items)}}}")));
            b.Append(Party.Count > 0 ? "\n  ],\n" : "],\n");
            b.Append("  \"levels\": [");
            b.Append(string.Join(",", Levels.Select(kv =>
            {
                int w = widths.TryGetValue(kv.Key, out int ww) ? ww : 0;
                var items = kv.Value.Select(it =>
                {
                    string cell = w > 0 ? $", \"cell\": {Mathf.FloorToInt(it.Position.y) * w + Mathf.FloorToInt(it.Position.x)}" : "";
                    return $"\n        {{\"type\": {it.Type}, \"x\": {Num(it.Position.x)}, \"y\": {Num(it.Position.y)}{cell}}}";
                });
                return $"\n    {{\"level\": {kv.Key}, \"floor\": [{string.Join(",", items)}{(kv.Value.Count > 0 ? "\n    " : "")}]}}";
            })));
            b.Append(Levels.Count > 0 ? "\n  ]" : "]");
            // version 2 entries whose level hasn't been loaded since: kept so they aren't lost
            if (oldPickedUp.Count > 0)
                b.Append(",\n  \"picked_up\": [" + string.Join(", ", oldPickedUp.Select(k => $"{{\"level\": {k.level}, \"spawn\": {k.spawn}}}")) + "]");
            if (oldDropped.Count > 0)
                b.Append(",\n  \"dropped\": [" + string.Join(", ", oldDropped.Select(d => $"{{\"level\": {d.level}, \"type\": {d.item.Type}, \"x\": {Num(d.item.Position.x)}, \"y\": {Num(d.item.Position.y)}}}")) + "]");
            b.Append("\n}\n");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllText(FilePath, b.ToString());
            }
            catch (IOException e) { Debug.LogError($"[PROGRESS] could not write {FilePath}: {e.Message}"); }
        }

        void SnapshotParty()
        {
            Party.Clear();
            for (int i = 0; i < LiveParty.Party.Length; i++)
            {
                var c = LiveParty.Party[i];
                if (c.IsEmpty) continue;
                Party.Add(new PartySlots { Slot = i, Name = c.Name, Items = (int[])c.Items.Clone() });
            }
        }

        /// <summary>Forgets everything and deletes the file. Levels already loaded keep their state until Play restarts.</summary>
        public void Clear()
        {
            Flags.Clear();
            Inventory.Clear();
            Levels.Clear();
            Party.Clear();
            oldPickedUp.Clear();
            oldDropped.Clear();
            try { if (File.Exists(FilePath)) File.Delete(FilePath); }
            catch (IOException e) { Debug.LogError($"[PROGRESS] could not delete {FilePath}: {e.Message}"); }
            Debug.Log($"[PROGRESS] cleared ({FilePath})");
        }

        // ---- putting it back ----

        /// <summary>Restores the saved shared inventory into <paramref name="inventory"/> (when Play starts, before any level).</summary>
        public void ApplyTo(Inventory inventory)
        {
            foreach (int i in Inventory) inventory.Add(i);
        }

        /// <summary>
        /// The party's save was read: puts the saved item slots back into each party member with the same slot and
        /// name (a different save's party is left alone), and from then on saves the party's slots.
        /// </summary>
        public void ApplyTo(SaveGame party)
        {
            int restored = 0, skipped = 0;
            foreach (var s in Party)
            {
                if (s.Slot < 0 || s.Slot >= party.Party.Length) { skipped++; continue; }
                var c = party.Party[s.Slot];
                if (c.IsEmpty || c.Name != s.Name) { skipped++; continue; }
                Array.Copy(s.Items, c.Items, Character.ItemSlots);
                restored++;
            }
            if (restored + skipped > 0)
                Debug.Log($"[PROGRESS] party item slots put back for {restored} members" +
                          (skipped > 0 ? $", {skipped} saved members not in this party (left as the save has them)" : ""));
            LiveParty = party;
        }

        /// <summary>
        /// Level <paramref name="level"/> was just read: if its items changed in an earlier session, its floor
        /// list replaces the item spawns; then its changes are recorded. Runs before the level is built.
        /// </summary>
        public void ApplyTo(int level, LevelPlay play)
        {
            widths[level] = play.Level.Width;
            if (Levels.TryGetValue(level, out var floor))
            {
                play.SetFloorItems(floor.Select(it => (it.Type, it.Position)));
                Debug.Log($"[PROGRESS] level {level}: the saved floor list replaces the item spawns ({floor.Count} items)");
            }
            else if (oldPickedUp.Any(k => k.level == level) || oldDropped.Any(d => d.level == level))
            {
                // a version 2 file: take the picked-up spawns away, add the drops, and keep the result as a floor list
                var picked = new HashSet<int>(oldPickedUp.Where(k => k.level == level).Select(k => k.spawn));
                var list = play.FloorItems.Where(it => !picked.Contains(it.SpawnIndex))
                               .Select(it => (it.Type, it.Position)).ToList();
                list.AddRange(oldDropped.Where(d => d.level == level).Select(d => (d.item.Type, d.item.Position)));
                play.SetFloorItems(list);
                oldPickedUp.RemoveWhere(k => k.level == level);
                oldDropped.RemoveAll(d => d.level == level);
                Record(level, play);
                Debug.Log($"[PROGRESS] level {level}: version 2 entries turned into a floor list ({list.Count} items)");
            }
            play.ItemTaken += _ => Record(level, play);
            play.ItemDropped += _ => Record(level, play);
        }

        // ---- changes (each one saves) ----

        /// <summary>An item was picked up from or dropped on the level: its whole floor list is saved again.</summary>
        void Record(int level, LevelPlay play)
        {
            Levels[level] = play.FloorItems.Select(it => new FloorItem { Type = it.Type, Position = Fixed(it.Position) }).ToList();
            Save();
        }

        public void SetFlag(int flag, bool on)
        {
            bool changed = on ? Flags.Add(flag) : Flags.Remove(flag);
            if (changed) Save();
        }

        /// <summary>A conversation gave or took an item, or a party member's slots changed.</summary>
        public void InventoryChanged() => Save();
    }
}
