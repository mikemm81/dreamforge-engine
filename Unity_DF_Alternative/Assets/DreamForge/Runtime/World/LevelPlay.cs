// SPDX-License-Identifier: GPL-3.0-only
// What happens when the player moves about a level: floor triggers, trigger lists, doors, wall switches
// and exits. Record fields and trigger operations are from docs/formats/levels.md; how they combine at
// run time is INFERRED from the data (see the notes on each constant and method) and not traced in the game.
using System;
using System.Collections.Generic;
using System.Linq;
using DreamForge.Formats;
using UnityEngine;

namespace DreamForge.World
{
    public static class RecordKind
    {
        // docs/formats/levels.md, cell records, column M.
        public const byte Decal = 0, Door = 1, WallSwitch = 2, FloorTrigger = 3, Lock = 4, Spinner = 6,
                          Exit = 8, Examine = 10, UsedUp = 11;
    }

    public static class TriggerOp
    {
        // docs/formats/levels.md, trigger lists.
        public const byte Open = 0, Close = 1, Toggle = 2, Effect = 3, SetWall = 4, Sound = 5, Music = 6, Text = 7,
                          SetFlag = 8, ClearFlag = 9, ToggleFlag = 10, Cutscene = 11, Event = 12, SpawnNpc = 13;
    }

    /// <summary>Where an exit sends the player (docs/formats/levels.md: bytes 0x06, 0x07, 0x08).</summary>
    public struct ExitTarget
    {
        public int Level;
        public Vector2Int Cell;
        /// <summary>Turn in steps of 45 degrees (high byte of 0x08).</summary>
        public int Turn;
        public CellRecord Record;

        public static ExitTarget From(CellRecord r) => new ExitTarget
        {
            Level = r.Arg6,
            Cell = new Vector2Int(r.Arg7, r.Overlay & 0xFF),
            Turn = (r.Overlay >> 8) & 0xFF,
            Record = r,
        };
    }

    /// <summary>What the player carries; kept across levels. Item numbers are OBJECTS.DAT indices.</summary>
    public sealed class Inventory
    {
        readonly List<int> items = new List<int>();
        public IReadOnlyList<int> Items => items;
        public void Add(int item) => items.Add(item);
        public bool Has(int item) => items.Contains(item);
        public void RemoveAt(int index) => items.RemoveAt(index);
    }

    /// <summary>An item lying in the level (from the level's item spawns).</summary>
    public sealed class WorldItem
    {
        public int Type;
        /// <summary>Position in grid units (cell + u16 fraction / 65536).</summary>
        public Vector2 Position;
        public bool Taken;
        /// <summary>Set by the loader: the item's sprite, hidden when taken.</summary>
        public GameObject Sprite;
        /// <summary>
        /// Index of this item in the level's item spawn list, or -1 for an item dropped by the player or put back
        /// from saved progress. For messages only: the save keeps the floor list itself, not spawn indices.
        /// </summary>
        public int SpawnIndex = -1;
        /// <summary>The NPC carrying this item (it lies at the NPC's exact spawn position), or null if it's on the floor.</summary>
        public WorldNpc Holder;
    }

    /// <summary>An NPC at its spawn or saved place (drawn only; no behaviour yet).</summary>
    public sealed class WorldNpc
    {
        /// <summary>Index in the level's NPC list (spawn order, which a save's LEVnnn.DAT keeps).</summary>
        public int Index;
        public int Type;
        public Vector2 Position;
        public int Facing;
        /// <summary>Killed (in the save it came from, or by <see cref="LevelPlay.Kill"/>): not drawn, not in the way.</summary>
        public bool Dead;
        /// <summary>Not in the level for another reason (the save's "gone" flag): not drawn, not in the way.</summary>
        public bool Gone;
        public bool Present => !Dead && !Gone;
        /// <summary>Set by the loader: the NPC's invisible collider, removed when it dies.</summary>
        public GameObject Blocker;
        /// <summary>Items spawned at this NPC's exact position: carried by it (documented).</summary>
        public readonly List<int> Carried = new List<int>();
        public GameObject Sprite;
    }

    /// <summary>A static object at its spawn (furniture, pillars and so on; drawn only).</summary>
    public sealed class WorldObject
    {
        public int Type;
        public Vector2 Position;
        public int Facing;
        public GameObject Sprite;
    }

    public sealed class LevelPlay
    {
        /// <summary>Documented: target level 99 in M is the world map (not implemented).</summary>
        public const int WorldMapLevel = 99;

        readonly Level lv;
        readonly Dictionary<Vector2Int, List<CellRecord>> records = new Dictionary<Vector2Int, List<CellRecord>>();
        readonly Dictionary<Vector2Int, Door> doors = new Dictionary<Vector2Int, Door>();

        /// <summary>Raised when the player walks into an exit; the loader changes level.</summary>
        public event Action<ExitTarget> ExitTaken;
        /// <summary>Each message as it happens (the on-screen log listens).</summary>
        public event Action<string> Said;
        /// <summary>Raised when the player picks an item up.</summary>
        public event Action<WorldItem> ItemTaken;

        readonly Inventory inventory;
        readonly ItemTypes itemTypes;
        readonly List<WorldItem> items = new List<WorldItem>();
        /// <summary>The level this play state belongs to (changed in place by set wall and the enabled flags).</summary>
        public Level Level => lv;
        public IReadOnlyList<WorldItem> Items => items;
        readonly List<WorldNpc> npcs = new List<WorldNpc>();
        readonly List<WorldObject> objects = new List<WorldObject>();
        public IReadOnlyList<WorldNpc> Npcs => npcs;
        public IReadOnlyList<WorldObject> Objects => objects;

        /// <summary>Documented: a spawn's position is its cell plus the u16 fraction / 65536, in grid units.</summary>
        static Vector2 SpawnPosition(Spawn s) => new Vector2(s.X + s.XFraction / 65536f, s.Y + s.YFraction / 65536f);
        /// <summary>Item spawns at an NPC's exact position: carried by that NPC (documented), not lying about.</summary>
        public int CarriedItems { get; private set; }

        /// <summary>NPC spawns by exact 16.16 position, for the "carried by" rule.</summary>
        readonly Dictionary<(int, int), WorldNpc> npcAt = new Dictionary<(int, int), WorldNpc>();
        /// <summary>Every item of the level in the game's order, carried ones included (what a save's LEVnnn.DAT lists).</summary>
        readonly List<WorldItem> gameOrder = new List<WorldItem>();
        static int Fixed(float v) => Mathf.RoundToInt(v * 65536f);

        /// <summary>Adds an item in the game's order: carried by the NPC at its exact position, else on the floor.</summary>
        WorldItem AddItem(int type, Vector2 position, int spawnIndex)
        {
            var it = new WorldItem { Type = type, Position = position, SpawnIndex = spawnIndex };
            if (npcAt.TryGetValue((Fixed(position.x), Fixed(position.y)), out var holder))
            {
                it.Holder = holder;
                holder.Carried.Add(type);
                CarriedItems++;
            }
            else items.Add(it);
            gameOrder.Add(it);
            return it;
        }
        /// <summary>Everything that happened, newest last (also sent to the console with a [PLAY] prefix).</summary>
        public readonly List<string> Log = new List<string>();

        public LevelPlay(Level level, Inventory inventory = null, ItemTypes itemTypes = null)
        {
            lv = level;
            this.inventory = inventory ?? new Inventory();
            this.itemTypes = itemTypes;
            foreach (var n in lv.NpcSpawns ?? Array.Empty<Spawn>())
            {
                var w = new WorldNpc { Index = npcs.Count, Type = n.Type, Position = SpawnPosition(n), Facing = n.Facing };
                npcs.Add(w);
                var key = (n.X * 65536 + n.XFraction, n.Y * 65536 + n.YFraction);
                if (!npcAt.ContainsKey(key)) npcAt[key] = w;
            }
            foreach (var o in lv.ObjectSpawns ?? Array.Empty<Spawn>())
                objects.Add(new WorldObject { Type = o.Type, Position = SpawnPosition(o), Facing = o.Facing });
            var itemSpawns = lv.ItemSpawns ?? Array.Empty<Spawn>();
            for (int i = 0; i < itemSpawns.Length; i++)
            {
                var sp = itemSpawns[i];
                AddItem(sp.Type, SpawnPosition(sp), i);
            }
            foreach (var r in lv.Records)
            {
                var c = new Vector2Int(r.X, r.Y);
                if (!records.TryGetValue(c, out var list)) records[c] = list = new List<CellRecord>();
                list.Add(r);
            }
        }

        /// <summary>
        /// Wall cells with a door record. INFERRED from data, not in docs: a door is a record of kind 1 on a
        /// wall cell (257 of 261 in M; the other four, all in level 0, sit on open cells and are ignored).
        /// </summary>
        public static HashSet<Vector2Int> DoorCells(Level lv, List<string> ignored = null)
        {
            var set = new HashSet<Vector2Int>();
            foreach (var r in lv.Records)
            {
                if (r.Kind != RecordKind.Door) continue;
                if (r.X < lv.Width && r.Y < lv.Height && !lv.At(r.X, r.Y).IsOpen) set.Add(new Vector2Int(r.X, r.Y));
                else ignored?.Add($"door record at ({r.X}, {r.Y}) is not on a wall cell; ignored");
            }
            return set;
        }

        public void AddDoor(Door d) => doors[d.Cell] = d;
        public IReadOnlyDictionary<Vector2Int, Door> Doors => doors;

        public IEnumerable<CellRecord> At(Vector2Int c) =>
            records.TryGetValue(c, out var l) ? l : (IEnumerable<CellRecord>)Array.Empty<CellRecord>();

        /// <summary>True when the cell can't be walked into (a wall, or a door that isn't fully open).</summary>
        public bool Blocks(Vector2Int c)
        {
            if (c.x < 0 || c.y < 0 || c.x >= lv.Width || c.y >= lv.Height) return true;
            if (doors.TryGetValue(c, out var d)) return !(d.WantsOpen && d.IsFullyOpen);
            return !lv.At(c.x, c.y).IsOpen;
        }

        // ---- player events ----

        /// <summary>
        /// INFERRED from data, not in docs: an enabled floor trigger runs its list (0x02) when the player steps
        /// onto the cell and its second list (0x03, if not -1) on stepping off. Level 18 puts a floor trigger
        /// on each side of most doors, each toggling the door: one opens it on the way in, the other closes it
        /// behind you. An exit on an open cell is taken on stepping onto it.
        /// </summary>
        /// <summary>Cells the party has stood in this visit (saved progress marks them and their neighbours as mapped).</summary>
        public readonly HashSet<Vector2Int> Visited = new HashSet<Vector2Int>();

        public void EnterCell(Vector2Int c)
        {
            Visited.Add(c);
            foreach (var r in At(c))
            {
                if (r.Kind == RecordKind.FloorTrigger && r.Enabled && r.Trigger >= 0)
                    RunList(r.Trigger, $"floor trigger ({c.x}, {c.y}) entered");
                else if (r.Kind == RecordKind.Exit)
                    TakeExit(r, "stepped onto");
            }
        }

        public void LeaveCell(Vector2Int c)
        {
            foreach (var r in At(c))
                if (r.Kind == RecordKind.FloorTrigger && r.Enabled && r.Trigger2 >= 0)
                    RunList(r.Trigger2, $"floor trigger ({c.x}, {c.y}) left");
        }

        /// <summary>
        /// The player walked into wall cell <paramref name="c"/>. INFERRED from data, not in docs: an exit on a
        /// wall cell is taken by walking into it. 189 of M's 208 exits sit on wall cells at the edge of a
        /// passage (the inn's door in level 1, the edges of the outdoor maps), and the target cell is open.
        /// </summary>
        public void Bump(Vector2Int c)
        {
            foreach (var r in At(c))
                if (r.Kind == RecordKind.Exit) { TakeExit(r, "walked into"); return; }
        }

        /// <summary>
        /// The player uses face <paramref name="face"/> of wall cell <paramref name="c"/> (the face they look at).
        /// INFERRED from data, not in docs: an enabled wall switch (flag 4) on that face runs its trigger list;
        /// switches without flag 4 are pictures only (level 1's banners). A lock needs its key item (0x06),
        /// and there is no inventory yet. Returns true if anything was there to use.
        /// </summary>
        /// <summary>Whether <see cref="Use"/> would do something on face <paramref name="face"/> of
        /// <paramref name="c"/> (an enabled switch with a list, an enabled lock, an examine spot). No side effects.</summary>
        public bool CanUse(Vector2Int c, int face)
        {
            foreach (var r in At(c))
            {
                if (r.Face != face) continue;
                if (r.Kind == RecordKind.WallSwitch && r.Enabled && r.Trigger >= 0) return true;
                if (r.Kind == RecordKind.Lock && r.Enabled) return true;
                if (r.Kind == RecordKind.Examine) return true;
            }
            return false;
        }

        public bool Use(Vector2Int c, int face)
        {
            foreach (var r in At(c))
            {
                if (r.Face != face) continue;
                if (r.Kind == RecordKind.WallSwitch && r.Enabled && r.Trigger >= 0)
                {
                    RunList(r.Trigger, $"wall switch ({c.x}, {c.y}) face {face} used");
                    return true;
                }
                if (r.Kind == RecordKind.Lock && r.Enabled)
                {
                    // INFERRED from data, not in docs: the lock's key item (0x06) is an OBJECTS.DAT index (all
                    // 11 key values in M are kind-12 "... KEY" items, 10 of them spawned near their locks).
                    // NOT FROM DATA: the key is kept, and each use with it runs the lock's list (a toggle).
                    if (inventory.Has(r.Arg6))
                    {
                        Say($"unlocked ({c.x}, {c.y}) with the {ItemName(r.Arg6)}");
                        if (r.Trigger >= 0) RunList(r.Trigger, $"lock ({c.x}, {c.y})");
                    }
                    else Say($"locked: needs the {ItemName(r.Arg6)} (item {r.Arg6})");
                    return true;
                }
                if (r.Kind == RecordKind.Examine)
                {
                    Say($"examine ({c.x}, {c.y}): picture {(r.Overlay >> 8) & 0xFF} (not shown yet)");
                    return true;
                }
            }
            return false;
        }

        // ---- items ----

        /// <summary>
        /// NOT FROM DATA (the level data has no pickup rule; saves keep an "item on the cursor", which suggests
        /// the game picks items up with the mouse): E picks up the nearest item within <paramref name="reach"/>
        /// cells that is in front of the player, or right at their feet. Returns null if there is none.
        /// </summary>
        public WorldItem PickUp(Vector2 gridPos, Vector2 gridForward, float reach)
        {
            var best = NearestItem(gridPos, gridForward, reach);
            return best != null && Take(best) ? best : null;
        }

        /// <summary>The item <see cref="PickUp"/> would take, without taking it (null if none): also what the look label names.</summary>
        public WorldItem NearestItem(Vector2 gridPos, Vector2 gridForward, float reach)
        {
            WorldItem best = null;
            float bestD = float.MaxValue;
            foreach (var it in items)
            {
                if (it.Taken) continue;
                Vector2 d = it.Position - gridPos;
                float dist = d.magnitude;
                if (dist > reach) continue;
                if (dist > 0.35f && Vector2.Dot(d / dist, gridForward.normalized) < 0.5f) continue;
                if (dist < bestD) { bestD = dist; best = it; }
            }
            return best;
        }

        /// <summary>Picks up <paramref name="it"/> (the hand cursor clicked on it). False if it is already taken.</summary>
        public bool Take(WorldItem it)
        {
            if (it == null || it.Taken) return false;
            it.Taken = true;
            inventory.Add(it.Type);
            Say($"picked up the {ItemName(it.Type)} (item {it.Type})");
            ItemTaken?.Invoke(it);
            return true;
        }

        /// <summary>
        /// NOT FROM DATA: drops inventory entry <paramref name="index"/> so it lies at <paramref name="gridPos"/>
        /// (grid units). It stays in the level for the Play session; Interaction.ProgressSave keeps it across
        /// sessions (it listens to <see cref="ItemDropped"/>).
        /// </summary>
        public WorldItem Drop(int index, Vector2 gridPos)
        {
            if (index < 0 || index >= inventory.Items.Count) return null;
            int type = inventory.Items[index];
            inventory.RemoveAt(index);
            var it = new WorldItem { Type = type, Position = gridPos };
            items.Add(it);
            gameOrder.Add(it);
            Say($"dropped the {ItemName(type)} (item {type})");
            ItemDropped?.Invoke(it);
            return it;
        }

        /// <summary>Raised when the player drops an item; the loader gives it a sprite.</summary>
        public event Action<WorldItem> ItemDropped;

        /// <summary>
        /// The items lying on the floor, in the order the game keeps them (docs/formats/saves.md, "Items on a
        /// level's floor"): the spawns in spawn order, a picked-up item deleted, a dropped item added at the end.
        /// Items carried by NPCs are not in it.
        /// </summary>
        public IEnumerable<WorldItem> FloorItems => items.Where(it => !it.Taken);

        /// <summary>The level's whole item list as the game saves it: <see cref="FloorItems"/> and the items NPCs
        /// carry, in the game's order.</summary>
        public IEnumerable<WorldItem> SavedItems => gameOrder.Where(it => !it.Taken);

        /// <summary>
        /// Replaces the level's items with a saved list (type and grid position each, in the game's order), as a
        /// save's LEVnnn.DAT replaces the level's spawns in the game. An item at an NPC's exact spawn position is
        /// carried by it, as with spawns. No inventory change, no events. Call it before the level is built so
        /// the items get their sprites then.
        /// </summary>
        public void SetItems(IEnumerable<(int type, Vector2 position)> saved)
        {
            items.Clear();
            gameOrder.Clear();
            foreach (var n in npcs) n.Carried.Clear();
            CarriedItems = 0;
            foreach (var (type, position) in saved) AddItem(type, position, -1);
        }

        /// <summary>
        /// Puts the NPCs where a save's level file has them (place, facing, killed or gone), as the game reads them
        /// instead of the spawns. Matched by index; an entry for another type is skipped (a level file that doesn't
        /// fit). Items are matched to carriers at these places afterwards, so call it before <see cref="SetItems"/>
        /// and before the level is built. Returns how many NPCs were set.
        /// </summary>
        public int SetNpcStates(IEnumerable<(int index, int type, Vector2 position, int facing, bool dead, bool gone)> saved)
        {
            int set = 0;
            foreach (var s in saved)
            {
                if (s.index < 0 || s.index >= npcs.Count || npcs[s.index].Type != s.type) continue;
                var n = npcs[s.index];
                n.Position = s.position;
                n.Facing = s.facing;
                n.Dead = s.dead;
                n.Gone = s.gone;
                set++;
            }
            npcAt.Clear();
            foreach (var n in npcs)
            {
                var key = (Fixed(n.Position.x), Fixed(n.Position.y));
                if (!npcAt.ContainsKey(key)) npcAt[key] = n;
            }
            return set;
        }

        /// <summary>Raised when an NPC is killed (the save listens).</summary>
        public event Action<WorldNpc> NpcKilled;

        /// <summary>
        /// Kills an NPC: it stops being drawn and saved progress records it the game's way. There is no combat
        /// yet; this is what combat will call (and what tests call). Items it carries stay with it, as they did when
        /// the party killed gnolls in the game (the item list didn't change).
        /// </summary>
        public void Kill(WorldNpc n)
        {
            if (n == null || n.Dead) return;
            n.Dead = true;
            if (n.Sprite != null) n.Sprite.SetActive(false);
            if (n.Blocker != null) n.Blocker.SetActive(false);
            Say($"NPC {n.Index} (type {n.Type}) killed");
            NpcKilled?.Invoke(n);
        }

        public string ItemName(int type) => itemTypes != null ? itemTypes.Name(type).ToLowerInvariant() : $"item {type}";

        // ---- trigger lists ----

        public void RunList(int index, string cause)
        {
            if (index < 0 || index >= lv.TriggerLists.Length) { Say($"{cause}: trigger list {index} does not exist"); return; }
            var list = lv.TriggerLists[index];
            Say($"{cause}: trigger list {index} ({list.Actions.Length} action(s))");
            foreach (var a in list.Actions)
            {
                var c = new Vector2Int(a.X, a.Y);
                switch (a.Operation)
                {
                    case TriggerOp.Open: SetCell(c, true, false); break;
                    case TriggerOp.Close: SetCell(c, false, false); break;
                    case TriggerOp.Toggle: SetCell(c, false, true); break;
                    case TriggerOp.SetWall: SetWall(c, a.Argument); break;
                    default:
                        Say($"  op {a.Operation} at ({a.X}, {a.Y}) args {a.Argument} {a.Argument2}: not implemented");
                        break;
                }
            }
        }

        /// <summary>
        /// Open, close or toggle what is at a cell. INFERRED from data, not in docs: on a door this opens or
        /// closes it; on anything else it sets or clears the enabled flag (4) of the cell's records. Level 18
        /// uses close on floor triggers (lists 38, 41, 43, 45) after they've fired once.
        /// </summary>
        void SetCell(Vector2Int c, bool open, bool toggle)
        {
            if (doors.TryGetValue(c, out var d))
            {
                bool to = toggle ? !d.WantsOpen : open;
                d.SetOpen(to);
                Say($"  door ({c.x}, {c.y}) {(to ? "opens" : "closes")}");
                return;
            }
            bool any = false;
            foreach (var r in At(c))
            {
                bool on = toggle ? !r.Enabled : open;
                r.Flags = (byte)(on ? r.Flags | 0x04 : r.Flags & ~0x04);
                Say($"  record kind {r.Kind} at ({c.x}, {c.y}) {(on ? "enabled" : "disabled")}");
                any = true;
            }
            if (!any) Say($"  nothing at ({c.x}, {c.y}) to {(toggle ? "toggle" : open ? "open" : "close")}");
        }

        /// <summary>
        /// INFERRED from data, not in docs: "set wall" (op 4) gives the target cell the wall type in its first
        /// argument (0 = open); the second argument is 0 in all 26 uses in M. 21 uses set 0, 14 of them on
        /// level 30's type-13 walls, each next to the switch that runs it (secret passages). Level 10's pairs
        /// put the cell's own type back (1 at (6, 10), 2 at (12, 11)), and level 35 closes an open cell behind
        /// you (type 1 or 4) when it spawns an NPC, then opens it again from another trigger.
        /// </summary>
        void SetWall(Vector2Int c, int wallType)
        {
            if (c.x < 0 || c.y < 0 || c.x >= lv.Width || c.y >= lv.Height)
            {
                Say($"  set wall ({c.x}, {c.y}): outside the map");
                return;
            }
            int was = lv.At(c.x, c.y).WallType;
            lv.SetWallType(c.x, c.y, wallType);
            Say($"  wall ({c.x}, {c.y}) set to type {wallType & 0x3F} (was {was})");
            WallChanged?.Invoke(c);
        }

        /// <summary>Raised when a trigger list changes a cell's wall type; the loader rebuilds the geometry.</summary>
        public event Action<Vector2Int> WallChanged;

        /// <summary>Door states (true = open) kept while the level isn't loaded.</summary>
        public readonly Dictionary<Vector2Int, bool> SavedDoorStates = new Dictionary<Vector2Int, bool>();

        /// <summary>Remembers whether each door is open (or opening), before its objects are destroyed.</summary>
        public void SaveDoorStates()
        {
            foreach (var kv in doors) if (kv.Value != null) SavedDoorStates[kv.Key] = kv.Value.WantsOpen;
        }

        /// <summary>Forgets the door objects (the loader re-adds them on a rebuild).</summary>
        public void ClearDoors() => doors.Clear();

        void TakeExit(CellRecord r, string how)
        {
            var t = ExitTarget.From(r);
            Say($"exit ({r.X}, {r.Y}) {how}: level {t.Level} cell ({t.Cell.x}, {t.Cell.y}) turn {t.Turn} x 45 deg");
            ExitTaken?.Invoke(t);
        }

        void Say(string s)
        {
            Log.Add(s);
            Debug.Log("[PLAY] " + s);
            Said?.Invoke(s.Trim());
        }
    }
}
