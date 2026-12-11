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
    /// SECTION: saved progress, in the game's own save format.
    ///
    /// The remake saves into a real Menzoberranzan save folder (SAVE.DAT and LEVnnn.DAT, see
    /// docs/formats/saves.md and Formats/SaveFolder.cs), so a save can go from the remake to the DOS game and back:
    ///   - Play starts from the remake's own save folder if there is one, otherwise from the game folder's SAVEnn
    ///     (the party panel's choice). To load a save someone sent you, clear the progress (F9) and put the save in
    ///     the game folder's SAVEnn (or point the party panel's save folder at it).
    ///   - Every change (a plot flag, a pickup, a drop, a backpack move, a conversation item) and F5 write the folder
    ///     again. It is the loaded save's bytes with the known fields changed: plot flags, the party's 21 item slots,
    ///     level, position and angle, and each level file's floor list. Every other byte (spells, hit points, NPC
    ///     state, the automap...) is the loaded save's, unchanged.
    ///   - To play it in the DOS game, copy the folder over one of the game's SAVEnn folders (SAVE00 is the quick
    ///     save, loaded with Shift+R; SAVE01-SAVE10 are the Load screen's slots).
    /// The folder is "saves/&lt;game&gt;/SAVE00" in Unity's persistent data folder (<see cref="SaveFolderPath"/>;
    /// on Windows %USERPROFILE%\AppData\LocalLow\&lt;company&gt;\&lt;product&gt;\), never in the repository.
    ///
    /// Beside it, "progress-&lt;game&gt;.json" (<see cref="FilePath"/>) is a readable dump of what was saved, plus what
    /// the game's format has no place for:
    ///   inventory   the engine's shared inventory list (the game has only the cursor and the backpacks)
    ///   levels      every level whose items changed: its whole item list {type, x, y, cell} in the game's order.
    ///               For a level with a level file in the save this is a copy; for one without (a level the save
    ///               had never been on) it is the only record: a level file can't be made from scratch yet, because
    ///               its NPC and object state isn't decoded (docs/formats/saves.md).
    ///
    /// Plot flags: flag n = bit n % 8 of byte n / 8 (checked in the game). Older JSON-only files (versions 1-3)
    /// are still read: their flags, backpacks and item changes are carried into the first save.
    ///
    /// To extend it to other state (doors, levers, NPC positions): find where the game's save keeps it, add a field
    /// to Formats/SaveDat or LevelSave, read it in <see cref="ApplyTo(int, LevelPlay)"/> or
    /// <see cref="ApplyTo(SaveGame, string)"/>, and write it in <see cref="Save"/>.
    /// </summary>
    public sealed class ProgressSave
    {
        /// <summary>The JSON file's layout. 1: flags and conversation items. 2: picked-up spawns, dropped list.
        /// 3: floor lists and party slots in JSON only. 4: the game's save folder is the save; JSON is a dump.</summary>
        public const int Version = 4;
        /// <summary>The save's title when the remake makes a save from someone else's.</summary>
        public const string Title = "REMAKE SAVE";

        /// <summary>An item of a level's list, as saved.</summary>
        public struct FloorItem
        {
            public int Type;
            /// <summary>Grid units, rounded to 1/65536 (the game's 16.16).</summary>
            public Vector2 Position;
        }

        /// <summary>A party member's item slots (JSON versions 3, read for older files only).</summary>
        sealed class PartySlots { public int Slot; public string Name; public int[] Items; }

        public readonly HashSet<int> Flags = new HashSet<int>();
        /// <summary>The shared inventory list (restored when Play starts).</summary>
        public readonly List<int> Inventory = new List<int>();
        /// <summary>Levels whose items changed: level number to its whole item list, in the game's order.</summary>
        public readonly SortedDictionary<int, List<FloorItem>> Levels = new SortedDictionary<int, List<FloorItem>>();
        readonly Dictionary<int, int> widths = new Dictionary<int, int>();
        /// <summary>Each level's play state this session (doors are read from it when saving).</summary>
        readonly Dictionary<int, LevelPlay> plays = new Dictionary<int, LevelPlay>();

        /// <summary>
        /// GUESSED threshold: a stored door position below 4 counts as open. The game was seen to write 8 for a
        /// closed door and 0 for an open one; positions in between are a door caught moving.
        /// </summary>
        static bool DoorIsOpen(int position) => position < 4;

        /// <summary>The doors of every level played this session, by cell: true = open (or opening).</summary>
        Dictionary<int, Dictionary<Vector2Int, bool>> DoorStates()
        {
            var all = new Dictionary<int, Dictionary<Vector2Int, bool>>();
            foreach (var kv in plays)
            {
                var states = new Dictionary<Vector2Int, bool>(kv.Value.SavedDoorStates);
                foreach (var d in kv.Value.Doors) if (d.Value != null) states[d.Key] = d.Value.WantsOpen;
                if (states.Count > 0) all[kv.Key] = states;
            }
            return all;
        }

        /// <summary>The NPCs killed in every level played this session, by index.</summary>
        Dictionary<int, List<int>> KilledNpcs()
        {
            var all = new Dictionary<int, List<int>>();
            foreach (var kv in plays)
            {
                var dead = kv.Value.Npcs.Where(n => n.Dead).Select(n => n.Index).ToList();
                if (dead.Count > 0) all[kv.Key] = dead;
            }
            return all;
        }

        /// <summary>
        /// Cells to mark as mapped, by level: every cell the party has stood in this session, with its eight
        /// neighbours. An APPROXIMATION: the game marks everything in view (seen in the game), and the remake has
        /// no view model for that; the game extends the map itself once it runs the save.
        /// </summary>
        Dictionary<int, List<(int x, int y)>> MappedCells((int level, Vector2 position, float yaw)? where)
        {
            var all = new Dictionary<int, List<(int, int)>>();
            foreach (var kv in plays)
            {
                var stood = new HashSet<Vector2Int>(kv.Value.Visited);
                if (where.HasValue && where.Value.level == kv.Key)
                    stood.Add(new Vector2Int(Mathf.FloorToInt(where.Value.position.x), Mathf.FloorToInt(where.Value.position.y)));
                if (stood.Count == 0) continue;
                var cells = new HashSet<(int, int)>();
                foreach (var c in stood)
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++) cells.Add((c.x + dx, c.y + dy));
                all[kv.Key] = cells.ToList();
            }
            return all;
        }
        readonly List<PartySlots> oldParty = new List<PartySlots>();
        readonly HashSet<(int level, int spawn)> oldPickedUp = new HashSet<(int, int)>();
        readonly List<(int level, FloorItem item)> oldDropped = new List<(int, FloorItem)>();
        int fileVersion;
        bool cleared;
        /// <summary>True after <see cref="Clear"/>: nothing is saved until Play restarts.</summary>
        public bool Cleared => cleared;

        public string Game { get; }
        /// <summary>The JSON dump.</summary>
        public string FilePath { get; }
        /// <summary>The remake's save folder, in the game's format.</summary>
        public string SaveFolderPath { get; }
        public string SaveDatPath => Path.Combine(SaveFolderPath, "SAVE.DAT");
        /// <summary>The save this session started from (the remake's own or the game folder's), changed in place as
        /// the game goes on; null until the party's save is read.</summary>
        public SaveFolder Base { get; private set; }
        public bool BaseIsOwn { get; private set; }
        public bool LoadedFromFile { get; private set; }
        public Inventory LiveInventory { get; set; }
        public SaveGame LiveParty { get; private set; }
        /// <summary>Where the party is now: level, grid position, yaw in degrees (set by the Interactor).</summary>
        public Func<(int level, Vector2 position, float yaw)?> LivePosition { get; set; }
        /// <summary>Builds a level file from LEVELS.DAT for a changed level the base save has none for (LevelLoader.FreshSavedLevel).</summary>
        public Func<int, LevelSave> FreshLevel { get; set; }

        public ProgressSave(string game, string folder = null)
        {
            Game = game;
            string root = folder ?? Application.persistentDataPath;
            FilePath = Path.Combine(root, $"progress-{game}.json");
            SaveFolderPath = Path.Combine(root, "saves", game, "SAVE00");
        }

        public string Summary => $"{Flags.Count} plot flags, {Inventory.Count} items in the shared list, " +
                                 $"{Levels.Count} levels with changed items";

        public static float Fixed(float v) => Mathf.Round(v * 65536f) / 65536f;
        static Vector2 Fixed(Vector2 v) => new Vector2(Fixed(v.x), Fixed(v.y));

        // ---- reading ----

        /// <summary>Reads the JSON side file for <paramref name="game"/> (the save folder is read when the party loads).</summary>
        public static ProgressSave Load(string game, string folder = null)
        {
            var p = new ProgressSave(game, folder);
            if (!File.Exists(p.FilePath)) { Debug.Log($"[PROGRESS] no side file yet ({p.FilePath})"); return p; }
            try
            {
                var o = MiniJson.Obj(MiniJson.Parse(File.ReadAllText(p.FilePath)));
                TryInt(Field(o, "version"), out p.fileVersion);
                if (o != null && o.ContainsKey("inventory"))
                    foreach (var v in MiniJson.List(o, "inventory")) { if (TryInt(v, out int i)) p.Inventory.Add(i); }
                else
                {
                    foreach (var v in MiniJson.List(o, "items_given")) if (TryInt(v, out int i)) p.Inventory.Add(i);
                    foreach (var v in MiniJson.List(o, "items_taken")) if (TryInt(v, out int i)) p.Inventory.Remove(i);
                }
                foreach (var v in MiniJson.List(o, "levels"))
                {
                    var e = MiniJson.Obj(v);
                    if (!TryInt(Field(e, "level"), out int lv)) continue;
                    var list = new List<FloorItem>();
                    foreach (var iv in MiniJson.List(e, p.fileVersion >= 4 ? "items" : "floor"))
                        if (ReadItem(MiniJson.Obj(iv), out var it)) list.Add(it);
                    p.Levels[lv] = list;
                }
                if (p.fileVersion < 4)
                {
                    // flags and backpacks were kept only here before version 4
                    foreach (var v in MiniJson.List(o, "plot_flags")) if (TryInt(v, out int f)) p.Flags.Add(f);
                    foreach (var v in MiniJson.List(o, "party"))
                    {
                        var e = MiniJson.Obj(v);
                        if (!TryInt(Field(e, "slot"), out int slot)) continue;
                        var items = MiniJson.List(e, "items").Select(x => TryInt(x, out int i) ? i : -1).ToArray();
                        if (items.Length == Character.ItemSlots) p.oldParty.Add(new PartySlots { Slot = slot, Name = MiniJson.Text(Field(e, "name")) ?? "", Items = items });
                    }
                }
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
                Debug.Log($"[PROGRESS] side file (version {p.fileVersion}): {p.Summary}");
            }
            catch (Exception e) when (e is IOException || e is FormatException)
            {
                Debug.LogError($"[PROGRESS] {p.FilePath} could not be read ({e.Message}); starting without it");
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
        static string Num(float f) => f.ToString("0.######", CultureInfo.InvariantCulture);
        static string Ints(IEnumerable<int> xs) => "[" + string.Join(", ", xs.Select(x => x.ToString(CultureInfo.InvariantCulture))) + "]";
        static string Quote(string s) => "\"" + (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

        // ---- putting it back ----

        /// <summary>Restores the shared inventory into <paramref name="inventory"/> (when Play starts, before any level).</summary>
        public void ApplyTo(Inventory inventory)
        {
            foreach (int i in Inventory) inventory.Add(i);
        }

        /// <summary>
        /// The party's save was read from <paramref name="savePath"/>: its folder becomes the base of every save
        /// from now on, and its plot flags are taken (an older JSON file's flags and backpacks are added).
        /// </summary>
        public void ApplyTo(SaveGame party, string savePath)
        {
            LiveParty = party;
            try { Base = SaveFolder.Read(Path.GetDirectoryName(savePath)); }
            catch (Exception e) when (e is IOException || e is InvalidDataException)
            {
                Debug.LogError($"[PROGRESS] {savePath}: the save folder can't be read ({e.Message}); nothing will be saved in the game's format");
                return;
            }
            BaseIsOwn = string.Equals(Path.GetFullPath(savePath), Path.GetFullPath(SaveDatPath), StringComparison.OrdinalIgnoreCase);
            foreach (int f in Base.Save.Flags()) Flags.Add(f);
            int restored = 0;
            foreach (var s in oldParty)
            {
                if (s.Slot < 0 || s.Slot >= party.Party.Length) continue;
                var c = party.Party[s.Slot];
                if (c.IsEmpty || c.Name != s.Name) continue;
                Array.Copy(s.Items, c.Items, Character.ItemSlots);
                restored++;
            }
            oldParty.Clear();
            Debug.Log($"[PROGRESS] save folder {(BaseIsOwn ? "(the remake's own)" : "(the game's)")} {Path.GetDirectoryName(savePath)}: " +
                      $"'{Base.Save.Title}', level files {(Base.Levels.Count > 0 ? string.Join(", ", Base.Levels.Keys) : "none")}, " +
                      $"plot flag bits {string.Join(" ", Base.Save.Flags())}" + (restored > 0 ? $"; {restored} members' backpacks from the older side file" : ""));
        }

        /// <summary>
        /// Level <paramref name="level"/> was just read: its items come from the save's level file if it has one
        /// (as in the game), else from the side file if they changed there; then its changes are recorded.
        /// Runs before the level is built.
        /// </summary>
        public void ApplyTo(int level, LevelPlay play)
        {
            widths[level] = play.Level.Width;
            plays[level] = play;
            if (Base != null && Base.Levels.TryGetValue(level, out var file))
            {
                // doors: the loader builds them after this, opening those marked open here
                int open = 0;
                foreach (var d in file.DoorPositions())
                    if (DoorIsOpen(d.Value)) { play.SavedDoorStates[new Vector2Int(d.Key.x, d.Key.y)] = true; open++; }
                if (open > 0) Debug.Log($"[PROGRESS] level {level}: {open} door(s) open in the save's LEV{level:000}.DAT");
                // NPCs: where the save has them, and which are dead or gone (before the items, which follow carriers)
                try
                {
                    var npcs = file.Npcs();
                    int set = play.SetNpcStates(npcs.Select(n => (n.Index, n.Type, new Vector2((float)n.GridX, (float)n.GridY), n.Facing, n.Dead, n.Gone)));
                    Debug.Log($"[PROGRESS] level {level}: NPCs from the save's LEV{level:000}.DAT ({set} of {play.Npcs.Count}; " +
                              $"{npcs.Count(n => n.Dead)} dead, {npcs.Count(n => n.Gone && !n.Dead)} gone)");
                }
                catch (InvalidDataException e) { Debug.LogWarning($"[PROGRESS] level {level}: NPCs left at their spawns: {e.Message}"); }
                play.SetItems(file.FloorItems().Select(it => (it.Type, new Vector2((float)it.GridX, (float)it.GridY))));
                Debug.Log($"[PROGRESS] level {level}: items from the save's LEV{level:000}.DAT ({file.ItemCount}, {play.CarriedItems} of them carried by NPCs)");
            }
            else if (Levels.TryGetValue(level, out var list))
            {
                play.SetItems(list.Select(it => (it.Type, it.Position)));
                Debug.Log($"[PROGRESS] level {level}: items from the side file ({list.Count}; no level file for it in the save)");
            }
            else if (oldPickedUp.Any(k => k.level == level) || oldDropped.Any(d => d.level == level))
            {
                var picked = new HashSet<int>(oldPickedUp.Where(k => k.level == level).Select(k => k.spawn));
                var items = play.SavedItems.Where(it => !picked.Contains(it.SpawnIndex)).Select(it => (it.Type, it.Position)).ToList();
                items.AddRange(oldDropped.Where(d => d.level == level).Select(d => (d.item.Type, d.item.Position)));
                play.SetItems(items);
                oldPickedUp.RemoveWhere(k => k.level == level);
                oldDropped.RemoveAll(d => d.level == level);
                Record(level, play);
                Debug.Log($"[PROGRESS] level {level}: version 2 entries turned into an item list ({items.Count})");
            }
            play.NpcKilled += _ => Save();
            play.ItemTaken += _ => Record(level, play);
            play.ItemDropped += _ => Record(level, play);
        }

        // ---- writing ----

        /// <summary>Writes the save folder (game format) and the side file now.</summary>
        public void Save()
        {
            if (cleared) return;
            if (LiveInventory != null) { Inventory.Clear(); Inventory.AddRange(LiveInventory.Items); }
            var notWritten = WriteSaveFolder();
            WriteSideFile(notWritten);
        }

        /// <summary>Changes the base save's known fields to the game's state and writes it as the remake's save
        /// folder. A changed level with no level file in the base gets one built from LEVELS.DAT. Returns the changed levels
        /// still without one (kept in the side file only).</summary>
        List<int> WriteSaveFolder()
        {
            if (Base == null) return Levels.Keys.ToList();
            var doorStates = DoorStates();
            var killed = KilledNpcs();
            var where = LivePosition?.Invoke();
            var mapped = MappedCells(where);
            // a level that changed or that the party has been on (items, a door that isn't closed, a kill, cells
            // walked) and the base save has no file for gets the file the game would have written on arrival, as the
            // game writes one for every level it has been on
            var changed = Levels.Keys.Concat(doorStates.Where(kv => kv.Value.Values.Any(open => open)).Select(kv => kv.Key))
                                     .Concat(killed.Keys).Concat(mapped.Keys).Distinct();
            foreach (int l in changed)
                if (!Base.Levels.ContainsKey(l))
                    try { var fresh = FreshLevel?.Invoke(l); if (fresh != null) Base.Levels[l] = fresh; }
                    catch (InvalidDataException e) { Debug.LogWarning($"[PROGRESS] level {l}: no level file built: {e.Message}"); }
            var missing = Levels.Keys.Where(l => !Base.Levels.ContainsKey(l)).ToList();
            var s = Base.Save;
            if (!BaseIsOwn && !s.Title.StartsWith(Title, StringComparison.Ordinal)) s.Title = Title;
            for (int f = 0; f < SaveDat.PlotFlagBytes * 8; f++) s.SetFlag(f, Flags.Contains(f));
            if (LiveParty != null)
                for (int m = 0; m < SaveGame.PartySize; m++)
                    if (!LiveParty.Party[m].IsEmpty)
                        for (int k = 0; k < Character.ItemSlots; k++) s.SetPartyItem(m, k, LiveParty.Party[m].Items[k]);
            if (where.HasValue)
            {
                s.Level = where.Value.level;
                s.X = where.Value.position.x;
                s.Y = where.Value.position.y;
                s.Angle = Mathf.RoundToInt(Mathf.Repeat(where.Value.yaw, 360f)) % 360;
            }
            foreach (var kv in Levels)
                if (Base.Levels.TryGetValue(kv.Key, out var file))
                    file.SetFloorItems(kv.Value.Select(it => new SavedFloorItem { Type = it.Type, X = SaveDat.Fixed(it.Position.x), Y = SaveDat.Fixed(it.Position.y) }).ToList());
            foreach (var kv in doorStates)
                if (Base.Levels.TryGetValue(kv.Key, out var file))
                {
                    // a door keeps its stored byte while it is on the same side of half open; otherwise 0 or 8
                    var stored = file.DoorPositions();
                    var set = new Dictionary<(int x, int y), int>();
                    foreach (var d in kv.Value)
                    {
                        var key = (d.Key.x, d.Key.y);
                        if (!stored.TryGetValue(key, out int was) || DoorIsOpen(was) != d.Value)
                            set[key] = d.Value ? LevelSave.DoorOpen : LevelSave.DoorClosed;
                    }
                    if (set.Count > 0) file.SetDoorPositions(set);
                }
            // kills: an NPC already dead in the file keeps its bytes (the game's own hit points and flags)
            foreach (var kv in killed)
                if (Base.Levels.TryGetValue(kv.Key, out var file))
                {
                    var stored = file.Npcs();
                    foreach (int i in kv.Value)
                        if (i < stored.Count && !stored[i].Dead) file.SetNpcDead(i);
                }
            // mapped cells: only ever added, so the game's own map is kept
            foreach (var kv in mapped)
                if (Base.Levels.TryGetValue(kv.Key, out var file)) file.SetMapped(kv.Value);
            try
            {
                Base.Write(SaveFolderPath);
                BaseIsOwn = true;
            }
            catch (IOException e) { Debug.LogError($"[PROGRESS] could not write {SaveFolderPath}: {e.Message}"); }
            return missing;
        }

        void WriteSideFile(List<int> notInSaveFolder)
        {
            var b = new StringBuilder();
            b.Append("{\n");
            b.Append($"  \"version\": {Version},\n");
            b.Append($"  \"game\": {Quote(Game)},\n");
            b.Append($"  \"saved\": \"{DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}\",\n");
            b.Append("  \"note\": \"The save is the game-format folder saves/<game>/SAVE00 next to this file. This is a readable copy, plus the shared inventory and levels the save folder has no level file for.\",\n");
            b.Append($"  \"plot_flags\": {Ints(Flags.OrderBy(f => f))},\n");
            b.Append($"  \"inventory\": {Ints(Inventory)},\n");
            b.Append("  \"party\": [");
            var party = LiveParty?.Party.Select((c, i) => (c, i)).Where(t => !t.c.IsEmpty).ToList();
            if (party != null)
                b.Append(string.Join(",", party.Select(t => $"\n    {{\"slot\": {t.i}, \"name\": {Quote(t.c.Name)}, \"items\": {Ints(t.c.Items)}}}")));
            b.Append(party != null && party.Count > 0 ? "\n  ],\n" : "],\n");
            b.Append("  \"levels\": [");
            b.Append(string.Join(",", Levels.Select(kv =>
            {
                int w = widths.TryGetValue(kv.Key, out int ww) ? ww : 0;
                var items = kv.Value.Select(it =>
                {
                    string cell = w > 0 ? $", \"cell\": {Mathf.FloorToInt(it.Position.y) * w + Mathf.FloorToInt(it.Position.x)}" : "";
                    return $"\n        {{\"type\": {it.Type}, \"x\": {Num(it.Position.x)}, \"y\": {Num(it.Position.y)}{cell}}}";
                });
                bool inFolder = !notInSaveFolder.Contains(kv.Key);
                return $"\n    {{\"level\": {kv.Key}, \"in_save_folder\": {(inFolder ? "true" : "false")}, \"items\": [{string.Join(",", items)}{(kv.Value.Count > 0 ? "\n    " : "")}]}}";
            })));
            b.Append(Levels.Count > 0 ? "\n  ]" : "]");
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

        /// <summary>Forgets everything: deletes the side file and the remake's save folder, and saves nothing more
        /// this session. The next Play starts from the game folder's save.</summary>
        public void Clear()
        {
            Flags.Clear();
            Inventory.Clear();
            Levels.Clear();
            oldParty.Clear();
            oldPickedUp.Clear();
            oldDropped.Clear();
            Base = null;
            cleared = true;   // nothing more is saved this session: the next Play starts from the game folder's save
            try
            {
                if (File.Exists(FilePath)) File.Delete(FilePath);
                if (Directory.Exists(SaveFolderPath)) Directory.Delete(SaveFolderPath, true);
            }
            catch (IOException e) { Debug.LogError($"[PROGRESS] could not delete the saved progress: {e.Message}"); }
            Debug.Log($"[PROGRESS] cleared ({FilePath} and {SaveFolderPath})");
        }

        // ---- changes (each one saves) ----

        /// <summary>An item was picked up from or dropped on the level: its whole item list is saved again.</summary>
        void Record(int level, LevelPlay play)
        {
            Levels[level] = play.SavedItems.Select(it => new FloorItem { Type = it.Type, Position = Fixed(it.Position) }).ToList();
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
