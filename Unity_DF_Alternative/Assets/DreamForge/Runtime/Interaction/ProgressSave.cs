// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using DreamForge.World;
using UnityEngine;

namespace DreamForge.Interaction
{
    /// <summary>
    /// SECTION: saved progress.
    ///
    /// What the player changed, kept between Play sessions in a small readable JSON file:
    ///   plot_flags  the plot flags that are set (conversations set and test them)
    ///   inventory   the items carried (the inventory list, I), in order
    ///   picked_up   items picked up from a level: {level, spawn}, where spawn is the item's index in that
    ///               level's item spawn list (WorldItem.SpawnIndex), the same every time the level is read
    ///   dropped     items dropped by the player: {id, level, type, x, y} (grid units); the id is this file's
    ///               own, so picking the item up again removes the right entry
    /// The file is "progress-&lt;game&gt;.json" in Unity's persistent data folder (<see cref="FilePath"/>; on
    /// Windows %USERPROFILE%\AppData\LocalLow\&lt;company&gt;\&lt;product&gt;\), never in the repository. It is
    /// written every time something in it changes. When Play starts it is read and the inventory restored; each
    /// level, when it is first loaded in a session, gets its picked-up items removed and its dropped items put
    /// back before it is built (<see cref="ApplyTo(int, LevelPlay)"/>). F9 in Play (or the Interactor's context
    /// menu "Clear saved progress") clears it; the levels go back to their original layout on the next Play.
    ///
    /// NOT FROM DATA: this is the engine's own file, not the game's save format. The game's saves (SAVE01...)
    /// are read for the party, but where they keep plot flags and level state isn't known yet, and nothing
    /// writes them. Items moved into a character's backpack on the character sheet leave the inventory list,
    /// and backpacks aren't saved here, so such an item is lost on restart (the sheet's own saving is a later job).
    ///
    /// To extend it to other state (doors, levers, NPC positions):
    ///   1. add a list here, keyed the stable way the items are: level number plus the thing's index in the
    ///      level data (a door by its cell, a lever by cell and face, an NPC by its spawn index), never a Unity
    ///      object or a runtime id;
    ///   2. record changes where they happen (LevelPlay raises events: ItemTaken, ItemDropped, WallChanged; doors
    ///      keep SavedDoorStates) and call <see cref="Save"/>;
    ///   3. put them back in <see cref="ApplyTo(int, LevelPlay)"/>, which runs before the level is built;
    ///   4. write it in <see cref="Save"/>, read it in <see cref="Load"/>, reset it in <see cref="Clear"/>.
    /// Unknown fields are ignored when reading, so adding one keeps old files readable; raise
    /// <see cref="Version"/> if an existing field changes meaning.
    /// </summary>
    public sealed class ProgressSave
    {
        /// <summary>The file layout's version, written into the file. 1: flags and conversation item changes only.</summary>
        public const int Version = 2;

        /// <summary>An item the player dropped, as saved.</summary>
        public sealed class Drop
        {
            public int Id, Level, Type;
            public Vector2 Position;
        }

        public readonly HashSet<int> Flags = new HashSet<int>();
        /// <summary>The carried items as saved (restored into the inventory list when Play starts).</summary>
        public readonly List<int> Inventory = new List<int>();
        /// <summary>Picked-up level items: (level, spawn index).</summary>
        public readonly HashSet<(int level, int spawn)> PickedUp = new HashSet<(int, int)>();
        public readonly List<Drop> Dropped = new List<Drop>();
        int nextDropId = 1;

        public string Game { get; }
        public string FilePath { get; }
        /// <summary>Whether a file was found and read when this was loaded.</summary>
        public bool LoadedFromFile { get; private set; }
        /// <summary>The live inventory list, copied into the file on every save (set by the Interactor).</summary>
        public Inventory LiveInventory { get; set; }

        public ProgressSave(string game, string folder = null)
        {
            Game = game;
            FilePath = Path.Combine(folder ?? Application.persistentDataPath, $"progress-{game}.json");
        }

        public string Summary => $"{Flags.Count} plot flags, {Inventory.Count} items carried, {PickedUp.Count} picked up, {Dropped.Count} dropped";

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
                foreach (var v in MiniJson.List(o, "picked_up"))
                {
                    var e = MiniJson.Obj(v);
                    if (TryInt(Field(e, "level"), out int lv) && TryInt(Field(e, "spawn"), out int sp)) p.PickedUp.Add((lv, sp));
                }
                foreach (var v in MiniJson.List(o, "dropped"))
                {
                    var e = MiniJson.Obj(v);
                    if (!TryInt(Field(e, "id"), out int id) || !TryInt(Field(e, "level"), out int lv) || !TryInt(Field(e, "type"), out int ty)) continue;
                    if (!TryFloat(Field(e, "x"), out float x) || !TryFloat(Field(e, "y"), out float y)) continue;
                    p.Dropped.Add(new Drop { Id = id, Level = lv, Type = ty, Position = new Vector2(x, y) });
                    p.nextDropId = Math.Max(p.nextDropId, id + 1);
                }
                p.LoadedFromFile = true;
                Debug.Log($"[PROGRESS] loaded {p.Summary} from {p.FilePath}");
            }
            catch (Exception e) when (e is IOException || e is FormatException)
            {
                Debug.LogError($"[PROGRESS] {p.FilePath} could not be read ({e.Message}); starting with nothing saved");
            }
            return p;
        }

        static object Field(Dictionary<string, object> o, string key) => o != null && o.TryGetValue(key, out var v) ? v : null;
        static bool TryInt(object v, out int i) => int.TryParse(MiniJson.Text(v), NumberStyles.Integer, CultureInfo.InvariantCulture, out i);
        static bool TryFloat(object v, out float f) => float.TryParse(MiniJson.Text(v), NumberStyles.Float, CultureInfo.InvariantCulture, out f);
        static string Num(float f) => f.ToString("0.#####", CultureInfo.InvariantCulture);

        /// <summary>Writes the file now (with the live inventory, if set).</summary>
        public void Save()
        {
            if (LiveInventory != null) { Inventory.Clear(); Inventory.AddRange(LiveInventory.Items); }
            string Ints(IEnumerable<int> xs) => "[" + string.Join(", ", xs.Select(x => x.ToString(CultureInfo.InvariantCulture))) + "]";
            var b = new StringBuilder();
            b.Append("{\n");
            b.Append($"  \"version\": {Version},\n");
            b.Append($"  \"game\": \"{Game}\",\n");
            b.Append($"  \"saved\": \"{DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}\",\n");
            b.Append($"  \"plot_flags\": {Ints(Flags.OrderBy(f => f))},\n");
            b.Append($"  \"inventory\": {Ints(Inventory)},\n");
            b.Append("  \"picked_up\": [");
            b.Append(string.Join(",", PickedUp.OrderBy(k => k.level).ThenBy(k => k.spawn).Select(k => $"\n    {{\"level\": {k.level}, \"spawn\": {k.spawn}}}")));
            b.Append(PickedUp.Count > 0 ? "\n  ],\n" : "],\n");
            b.Append("  \"dropped\": [");
            b.Append(string.Join(",", Dropped.Select(d => $"\n    {{\"id\": {d.Id}, \"level\": {d.Level}, \"type\": {d.Type}, \"x\": {Num(d.Position.x)}, \"y\": {Num(d.Position.y)}}}")));
            b.Append(Dropped.Count > 0 ? "\n  ]\n" : "]\n");
            b.Append("}\n");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllText(FilePath, b.ToString());
            }
            catch (IOException e) { Debug.LogError($"[PROGRESS] could not write {FilePath}: {e.Message}"); }
        }

        /// <summary>Forgets everything and deletes the file. Levels already loaded keep their state until Play restarts.</summary>
        public void Clear()
        {
            Flags.Clear();
            Inventory.Clear();
            PickedUp.Clear();
            Dropped.Clear();
            nextDropId = 1;
            try { if (File.Exists(FilePath)) File.Delete(FilePath); }
            catch (IOException e) { Debug.LogError($"[PROGRESS] could not delete {FilePath}: {e.Message}"); }
            Debug.Log($"[PROGRESS] cleared ({FilePath})");
        }

        // ---- putting it back ----

        /// <summary>Restores the saved carried items into <paramref name="inventory"/> (when Play starts, before any level).</summary>
        public void ApplyTo(Inventory inventory)
        {
            foreach (int i in Inventory) inventory.Add(i);
        }

        /// <summary>
        /// Level <paramref name="level"/> was just read: removes the items picked up from it, puts back the items
        /// dropped in it, and starts recording its changes. Runs before the level is built.
        /// </summary>
        public void ApplyTo(int level, LevelPlay play)
        {
            int removed = 0, placed = 0, missing = 0;
            foreach (var k in PickedUp)
                if (k.level == level) { if (play.RemoveSpawned(k.spawn)) removed++; else missing++; }
            foreach (var d in Dropped)
                if (d.Level == level) { play.Place(d.Type, d.Position, d.Id); placed++; }
            if (removed + placed + missing > 0)
                Debug.Log($"[PROGRESS] level {level}: {removed} picked-up items removed, {placed} dropped items put back" +
                          (missing > 0 ? $", {missing} saved pick-ups not found in the level" : ""));
            play.ItemTaken += it => Taken(level, it);
            play.ItemDropped += it => Dropped_(level, it);
        }

        // ---- changes (each one saves) ----

        void Taken(int level, WorldItem it)
        {
            if (it.SpawnIndex >= 0) PickedUp.Add((level, it.SpawnIndex));
            else if (it.DropId >= 0) Dropped.RemoveAll(d => d.Id == it.DropId);
            Save();
        }

        void Dropped_(int level, WorldItem it)
        {
            it.DropId = nextDropId++;
            Dropped.Add(new Drop { Id = it.DropId, Level = level, Type = it.Type, Position = it.Position });
            Save();
        }

        public void SetFlag(int flag, bool on)
        {
            bool changed = on ? Flags.Add(flag) : Flags.Remove(flag);
            if (changed) Save();
        }

        /// <summary>A conversation gave or took an item: the inventory changed.</summary>
        public void InventoryChanged() => Save();
    }
}
